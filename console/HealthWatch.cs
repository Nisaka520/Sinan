using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RouteDeckLive {
// Only the native host decides what can raise a Windows notification.
internal sealed class WatchFinding {
    public readonly string code,level,title;
    internal WatchFinding(string key,string severity,string label){code=key;level=severity;title=label;}
    internal bool Alert {get{return level=="bad"||level=="warn";}}
    internal static WatchFinding Local(RouteSample sample){
        if(sample==null)return new WatchFinding("read","warn","无法读取当前路径");
        int[] c=sample.counts;
        if(c[1]>0)return new WatchFinding("other","bad","应用连接使用其他 IPv4 下一跳");
        if(sample.apps!=null&&sample.apps.Any(a=>a.v6Other>0))return new WatchFinding("v6other","bad","IPv6 目标的本机路由指向其他网卡");
        if(c[2]>0||(sample.ipv6!=null&&sample.ipv6[4]>0))return new WatchFinding("v6","warn","应用存在 IPv6 连接");
        if(c[3]+c[4]+sample.more>0||sample.ipv6==null)return new WatchFinding("scope","warn","部分连接或 IPv6 条件未核实");
        if(c[0]==0)return new WatchFinding("empty","idle","本次未见应用连接");
        return new WatchFinding("same","ok","样本下一跳与基准一致");
    }
    internal static WatchFinding Gateway(GatewayReadingData g){
        if(g==null)return new WatchFinding("read","warn","网关查询未完成");
        int[] c=g.counts;
        if(c!=null&&c[9]>0)return new WatchFinding("domain","bad","OpenAI 相关域名出现直连");
        if(c!=null&&c[1]>0)return new WatchFinding("direct","bad","应用样本中有直连出口");
        if(c!=null&&c[2]>0)return new WatchFinding("reject","bad","应用样本中有拒绝出口");
        if(g.stats[0]==0)return new WatchFinding("forward","bad","网关 IPv4 转发关闭");
        if(g.states[0]=="失败"||g.states[0]=="未运行")return new WatchFinding("service","bad","Mihomo 服务未正常运行");
        if(g.stats[5]>=90)return new WatchFinding("disk","warn","根分区占用达到 90%");
        if(g.stats[4]>=90)return new WatchFinding("memory","warn","内存占用达到 90%");
        if(g.cpu>=90)return new WatchFinding("cpu","warn","CPU 占用达到 90%");
        if(g.udp!=null&&g.udp[1]>0)return new WatchFinding("udpDirect","warn","来源地址有 UDP 直连记录，应用归属未知");
        if(g.status=="empty")return new WatchFinding("empty","idle","未见可比对的 IPv4 连接");
        if(c==null||g.status!="ok")return new WatchFinding("audit","warn","无法确认 Mihomo 出口");
        if(c[3]+c[4]+g.skipped>0)return new WatchFinding("incomplete","warn","部分连接未核实");
        return new WatchFinding("proxy","ok","本次样本均匹配代理");
    }
}

internal sealed partial class ConsoleHost {
    int localPeriod,gatewayPeriod,localGeneration;
    bool localReading,watchDisposed,notifyWatch;
    long nextLocal;
    WatchFinding localFlag,gatewayFlag;
    readonly Dictionary<string,long> lastBalloon=new Dictionary<string,long>();
    readonly Dictionary<string,Icon> watchIcons=new Dictionary<string,Icon>();
    ToolStripItem watchStop;
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    void SetUpWatchTray(ContextMenuStrip menu){
        menu.Items.Add("健康中心",null,delegate{OpenHealthPage();});
        watchStop=menu.Items.Add("停止健康监测",null,delegate{StopAllWatches();});
        watchStop.Enabled=false;
        tray.BalloonTipClicked+=delegate{OpenHealthPage();};
    }
    void OpenHealthPage(){
        if(inDialog||watchDisposed)return;
#if SWITCH
        if(compact)SetCompact(false,false);
#endif
        RestoreWindow();
        Emit(new{kind="watchOpen"});
    }
    Icon WatchIcon(string level){
        Icon found;
        if(watchIcons.TryGetValue(level,out found))return found;
        Color paint=level=="bad"?Color.FromArgb(242,85,86):level=="warn"?Color.FromArgb(250,171,60):
            level=="ok"?Color.FromArgb(34,202,168):Color.FromArgb(158,166,181);
        using(var bmp=new Bitmap(32,32)){
            using(var graphics=Graphics.FromImage(bmp))
            using(var fill=new SolidBrush(paint)){
                graphics.SmoothingMode=SmoothingMode.AntiAlias;
                graphics.DrawIcon(Icon,new Rectangle(0,0,29,29));
                graphics.FillEllipse(Brushes.Black,15,15,17,17);
                graphics.FillEllipse(fill,17,17,13,13);
            }
            IntPtr handle=bmp.GetHicon();
            try{using(var temp=Icon.FromHandle(handle))found=(Icon)temp.Clone();}
            finally{DestroyIcon(handle);}
        }
        watchIcons.Add(level,found);return found;
    }
    long localStamp,gatewayStamp;
    bool localExpired,gatewayExpired;
    static WatchFinding DisplayWatch(WatchFinding current,bool active,long at,long now){
        if(!active)return current;
        if(current==null)return new WatchFinding("waiting","idle","等待首次采样");
        if(at<=0||now<at||now-at>300000)return new WatchFinding("expired","idle","样本过期，等待复查");
        return current;
    }
    void CheckWatchAge(){
        long now=Ms(DateTime.UtcNow);
        bool local=localPeriod!=0&&localFlag!=null&&(now<localStamp||now-localStamp>300000);
        bool gateway=gatewayPeriod!=0&&gatewayFlag!=null&&(now<gatewayStamp||now-gatewayStamp>300000);
        if(local==localExpired&&gateway==gatewayExpired)return;
        if(local&&!localExpired)RecordWatch("local","expired","idle",now);
        if(gateway&&!gatewayExpired)RecordWatch("gateway","expired","idle",now);
        localExpired=local;gatewayExpired=gateway;
        UpdateWatchTray();
        Emit(new{kind="watchAge"});
    }
    void UpdateWatchTray(){
        if(watchDisposed)return;
        var active=localPeriod!=0||gatewayPeriod!=0;
        long now=Ms(DateTime.UtcNow);
        var findings=new[]{DisplayWatch(localFlag,localPeriod!=0,localStamp,now),
            DisplayWatch(gatewayFlag,gatewayPeriod!=0,gatewayStamp,now)}.Where(x=>x!=null).ToList();
        var primary=findings.FirstOrDefault(x=>x.level=="bad")??findings.FirstOrDefault(x=>x.level=="warn")
            ??findings.FirstOrDefault(x=>x.level=="idle")??findings.FirstOrDefault();
        watchStop.Enabled=active||primary!=null;
        tray.Text=primary==null?(active?"司南 · 正在采样":Text):"司南 · "+primary.title;
        try{tray.Icon=active||primary!=null?WatchIcon(primary==null?"idle":primary.level):Icon;}
        catch{tray.Icon=Icon;}
#if SWITCH
        if(primary==null&&!active){
            int slot=state==null||state.Problem()!=null?-1:Array.FindIndex(plans,p=>p!=null&&p.Same(state.Current()));
            tray.Text="司南 · "+(hasPending?"待核对快照":slot==0?"主路由直连":slot==1?"小主机分流":"网络管理中心");
            tray.Icon=WatchIcon(hasPending?"bad":slot==0?"ok":slot==1?"warn":"idle");
        }
        // The integrated tray stays available even when closing is set to exit.
        tray.Visible=true;
#else
        tray.Visible=minimize||active||primary!=null;
#endif
    }
    bool ShouldNotify(string source,WatchFinding previous,WatchFinding current,long now){
        if(!notifyWatch||current==null||!current.Alert||previous!=null&&previous.code==current.code)return false;
        string key=source+"|"+current.code;
        long last;
        if(lastBalloon.TryGetValue(key,out last)&&now-last<600000)return false;
        lastBalloon[key]=now;return true;
    }
    void SendWatch(string source,string stage,WatchFinding finding,object sample){
        if(watchDisposed||IsDisposed)return;
        bool local=source=="local";
        var previous=local?localFlag:gatewayFlag;
        long when=Ms(DateTime.UtcNow);
        bool expired=local?localExpired:gatewayExpired;
        long last=local?localStamp:gatewayStamp;
        if(!expired&&previous!=null&&stage=="sample"&&(when<last||when-last>300000)){
            RecordWatch(source,"expired","idle",when);
            expired=true;
        }
        if(stage=="started"&&finding!=null)RecordWatch(source,"started","idle",when);
        if(local){localStamp=when;localFlag=finding;localExpired=false;}
        else{gatewayStamp=when;gatewayFlag=finding;gatewayExpired=false;}
        if(stage!="sample"||expired||previous==null||finding==null||previous.code!=finding.code)
            RecordWatch(source,finding==null?stage:finding.code,finding==null?"idle":finding.level,when);
        UpdateWatchTray();
        if(ShouldNotify(source,previous,finding,clock.ElapsedMilliseconds)){
#if !DECKTEST
            try{
                tray.ShowBalloonTip(6000,local?"司南 · 连接路径":"司南 · 小主机",finding.title.TrimEnd('。')+"。请打开健康中心核对。",
                    finding.level=="bad"?ToolTipIcon.Error:ToolTipIcon.Warning);
            }catch{ /* The in-app event stays visible if the OS blocks notifications. */ }
#endif
        }
        Emit(WatchMessage(source,stage,revision,local?localPeriod:gatewayPeriod,notifyWatch,when,finding,sample));
    }
    static object WatchMessage(string source,string stage,int revision,int interval,bool notify,long when,WatchFinding finding,object sample){
        if(source=="gateway")sample=sample as GatewayReadingData;
        var local=sample as RouteSample;
        var gateway=sample as GatewayReadingData;
        var appNames=local!=null?local.AppNames:gateway!=null?gateway.AppNames:null;
        return new{kind="watch",source,stage,revision,interval,notify,when,finding,sample,appNames,labels=DisplayLabels(sample)};
    }
    void OnGatewayWatch(string stage,object result){
        if(watchDisposed)return;
        var data=result as GatewayReadingData;
        var failure=result as GatewayWatchFailure;
        WatchFinding finding=null;
        if(stage=="started"||stage=="sample")finding=WatchFinding.Gateway(data);
        else{
            gatewayPeriod=0;
            if(stage=="failed")finding=new WatchFinding(failure==null?"stopped":failure.reason,"bad",
                failure==null?"网关监测已中止":failure.message);
        }
        SendWatch("gateway",stage,finding,data);
    }
    void StopLocal(){
        localGeneration++;localPeriod=0;
        SendWatch("local","stopped",null,null);
    }
    void EndGateway(){
        if(GatewayWatching||GatewayReading||gatewayPeriod>0)StopGatewayWatch();
        if(gatewayFlag!=null||gatewayPeriod!=0)OnGatewayWatch("stopped",null);
    }
    void StopAllWatches(){
        if(localPeriod!=0||localFlag!=null)StopLocal();
        EndGateway();
    }
    void DisposeWatch(){
        watchDisposed=true;localGeneration++;localPeriod=0;
        StopGatewayWatch();
        tray.Icon=Icon;
        foreach(var icon in watchIcons.Values)icon.Dispose();
    }
    async Task WatchDispatch(string command){
        if(command=="watch|keep"||command=="watch|forget"){SetWatchArchive(command=="watch|keep");return;}
        if(command=="watch|stop"){StopAllWatches();return;}
        if(command=="watch|local|0"){StopLocal();return;}
        if(command=="watch|gateway|0"){EndGateway();return;}
        if(command=="watch|notify|1"||command=="watch|notify|0"){
            notifyWatch=command=="watch|notify|1";
            Emit(new{kind="watchNotify",enabled=notifyWatch});return;
        }
        var fields=command.Split('|');
        if(fields.Length!=3)return;
        bool local=fields[1]=="local";
        if(!local&&fields[1]!="gateway")return;
        if(!(local?new[]{"60","120","300"}:new[]{"120","300","600"}).Contains(fields[2]))return;
        if(local?localPeriod>0:gatewayPeriod>0)return;
        if(loading||observing||probing||state==null||PathReference.Inspect(ReferenceFile,state,plans)[0]!="match"||
            (local?localReading:GatewayReading||GatewayWatching)){
            SendWatch(fields[1],"cancelled",null,null);
            Error("请先确认保护基准匹配，并等待正在进行的核对结束。");return;
        }
        int seconds=Int32.Parse(fields[2]);
        if(local){
            localPeriod=seconds;localGeneration++;
            SendWatch("local","started",null,null);
            await PollLocal();
        }else{
            gatewayPeriod=seconds;
            gatewayFlag=null;gatewayExpired=false;UpdateWatchTray();
            try{await StartGatewayWatch(seconds);}
            catch{OnGatewayWatch("failed",null);}
        }
    }
    async Task WatchTick(){
        if(watchDisposed)return;
        CheckWatchAge();
        if(loading||inDialog||probing||observing||localReading||GatewayReading)return;
        try{
            if(GatewayWatching)await TickGatewayWatch();
            if(watchDisposed||inDialog||loading||localReading||localPeriod==0||GatewayReading)return;
            if(clock.ElapsedMilliseconds>=nextLocal)await PollLocal();
        }catch{
            if(GatewayWatching){StopGatewayWatch();OnGatewayWatch("failed",null);}
        }
    }
    async Task PollLocal(){
        if(localReading||localPeriod==0)return;
        int generation=localGeneration,config=revision;
        var current=state;
        var file=ReferenceFile;
        localReading=true;
        WatchFinding flag=null;
        RouteSample data=null;
        try{
#if DECKTEST
            await Task.Delay(12);
            data=ParseSummary("3|0|0|0|0|0|different|1|0|0|0|0");
#else
            var extra=extraApps;
            data=await Task.Run(()=>{
                var now=ReadOnlyProbe.Read(0);
                if(current==null||!current.Same(now)||PathReference.Inspect(file,now,new Plan[2])[0]!="match")return null;
                return ReadConnections(now,extra);
            });
#endif
            flag=data==null?new WatchFinding("drift","bad","接口或路径配置已变化"):WatchFinding.Local(data);
        }catch{flag=WatchFinding.Local(null);}
        finally{localReading=false;}
        if(watchDisposed||generation!=localGeneration||revision!=config||localPeriod==0)return;
        nextLocal=clock.ElapsedMilliseconds+localPeriod*1000L;
        if(data==null&&GatewayWatching)EndGateway();
        SendWatch("local","sample",flag,data);
    }
}
}
