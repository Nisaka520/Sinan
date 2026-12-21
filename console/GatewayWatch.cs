using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed class GatewayWatchError:Exception {
    internal readonly string Reason;
    internal GatewayWatchError(string reason,string message):base(message){Reason=reason;}
}

internal sealed class GatewayWatchFailure {
    public string reason,message;
}

internal sealed class GatewayWatchSession:IDisposable {
    static readonly byte[] Scope=Encoding.ASCII.GetBytes("RouteDeck/GatewayWatch/1");
    readonly object gate=new object();
    readonly long intervalMs;
    readonly byte[] encrypted;
    long due;
    bool stopped;
    Process process;

    internal readonly State Route;
    internal readonly LinuxProfile Login;
    internal readonly int Revision;
    internal bool UsesPassword {get{return encrypted!=null;}}

    internal static bool ValidInterval(int value){return value==120||value==300||value==600;}
    internal GatewayWatchSession(State route,LinuxProfile login,int revision,int interval,char[] password,int length){
        Catalog.Check(ValidInterval(interval)&&length>=0&&length<=256&&length<=password.Length,"定时联查授权无效。");
        Route=route;Login=login;Revision=revision;intervalMs=interval*1000L;
        if(length==0)return;
        // Each UTF-16 code unit is JSON-escaped in a mutable buffer.
        const string hex="0123456789abcdef";
        var bytes=new byte[length*6];
        try{
            for(int i=0;i<length;i++){
                int j=i*6,value=password[i];
                bytes[j]=(byte)'\\';bytes[j+1]=(byte)'u';
                bytes[j+2]=(byte)hex[value>>12];bytes[j+3]=(byte)hex[value>>8&15];
                bytes[j+4]=(byte)hex[value>>4&15];bytes[j+5]=(byte)hex[value&15];
            }
            encrypted=ProtectedData.Protect(bytes,Scope,DataProtectionScope.CurrentUser);
        }finally{Array.Clear(bytes,0,bytes.Length);}
    }
    internal bool TryBegin(long now){
        lock(gate){
            if(stopped||now<due)return false;
            due=Int64.MaxValue;
            return true;
        }
    }
    internal void Complete(long now,GatewayReadingData data){
        switch(data.status){
            case "ok":case "empty":break;
            case "auth":RejectAudit("网关代理接口未授权，本次统计不可用。");break;
            case "partial":RejectAudit("网关只返回部分连接信息。");break;
            case "missing":RejectAudit("网关缺少采集所需的 Python 3。");break;
            case "unavailable":RejectAudit("未能取得网关代理服务的连接统计。");break;
            default:RejectAudit("网关连接统计格式无效。");break;
        }
        lock(gate){if(!stopped)due=now+intervalMs;}
    }
    void RejectAudit(string message){
        Dispose();
        throw new GatewayWatchError("audit",message);
    }
    internal byte[] Input(string source,LinuxProfile login,string script){
        var start=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new{source,login.address,login.port,login.user}).TrimEnd('}')+",\"password\":\"");
        var tail=Encoding.UTF8.GetBytes("\"}\n"+script);
        byte[] secret;
        lock(gate){
            CheckActive();
            secret=ProtectedData.Unprotect(encrypted,Scope,DataProtectionScope.CurrentUser);
        }
        try{
            var wire=new byte[start.Length+secret.Length+tail.Length];
            Buffer.BlockCopy(start,0,wire,0,start.Length);
            Buffer.BlockCopy(secret,0,wire,start.Length,secret.Length);
            Buffer.BlockCopy(tail,0,wire,start.Length+secret.Length,tail.Length);
            return wire;
        }finally{Array.Clear(secret,0,secret.Length);}
    }
    void CheckActive(){if(stopped)throw new OperationCanceledException();}
    internal Process Launch(ProcessStartInfo start){
        lock(gate){
            CheckActive();
            process=Process.Start(start);
            return process;
        }
    }
    public void Dispose(){
        lock(gate){
            if(stopped)return;
            stopped=true;
            if(encrypted!=null)Array.Clear(encrypted,0,encrypted.Length);
            if(process!=null){
                try{if(!process.HasExited)process.Kill();}
                catch(InvalidOperationException){}
                catch(Win32Exception){}
                process=null;
            }
        }
    }
}

internal sealed partial class ConsoleHost {
    GatewayWatchSession gatewayWatch;
    bool GatewayWatching {get{return gatewayWatch!=null;}}
    bool GatewayReading {get;set;}

    async Task StartGatewayWatch(int interval){
        if(GatewayWatching||GatewayReading||inDialog)return;
        if(!GatewayWatchSession.ValidInterval(interval)||loading||probing||observing||
            PathReference.Inspect(ReferenceFile,state,plans)[0]!="match"){
            OnGatewayWatch("cancelled",null);
            return;
        }
        var selected=state;
        int selectedRevision=revision;
        inDialog=true;
        try{
            using(var dialog=new GatewayWatchWindow(selected,selectedRevision,interval,SavedGatewayLogin(selected))){
                if(dialog.ShowDialog(this)==DialogResult.OK)gatewayWatch=dialog.TakeSession();
            }
        }finally{inDialog=false;}
        if(IsDisposed||exiting){if(GatewayWatching)EndGatewayWatch();return;}
        if(gatewayWatch==null){OnGatewayWatch("cancelled",null);return;}
        await ReadGatewayWatch(true);
    }
    void StopGatewayWatch(){
        if(!GatewayWatching)return;
        EndGatewayWatch();
        if(!IsDisposed)OnGatewayWatch("stopped",null);
    }
    void EndGatewayWatch(){
        var session=gatewayWatch;
        gatewayWatch=null;
        session.Dispose();
    }
    async Task TickGatewayWatch(){
        if(!GatewayWatching||GatewayReading||inDialog||loading||probing||observing||exiting||IsDisposed)return;
        await ReadGatewayWatch(false);
    }
    async Task ReadGatewayWatch(bool first){
        var session=gatewayWatch;
        if(!session.TryBegin(clock.ElapsedMilliseconds))return;
        GatewayReading=true;
        string stage=first?"started":"sample";
        object result;
        try{
            if(session.Revision!=revision)throw new GatewayWatchError("path","网卡配置已刷新，请重新核对保护路径。");
#if DECKTEST
            await Task.Yield();
            var data=GatewayResult("kernel=6.1\nuptime=1728\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45|27\naudit=ok|2|0|0|0|1|1|2|2|1|0",3,1);
#else
            string reference=ReferenceFile;
            var extra=extraApps;
            var data=await Task.Run(()=>QueryGateway(session.Route,reference,session.Login,null,session,null,extra));
#endif
            if(session!=gatewayWatch||IsDisposed)return;
            if(session.Revision!=revision)throw new GatewayWatchError("path","联查期间网卡配置已刷新，结果已丢弃。");
            session.Complete(clock.ElapsedMilliseconds,data);
            result=data;
        }catch(Exception error){
            if(session!=gatewayWatch||IsDisposed)return;
            EndGatewayWatch();
            stage="failed";
            var classified=error as GatewayWatchError;
            result=classified!=null?new GatewayWatchFailure{reason=classified.Reason,message=classified.Message}:
                error is TimeoutException?new GatewayWatchFailure{reason="timeout",message="联查超时，定时联查已停止。"}:
                new GatewayWatchFailure{reason="connection",message="没有取得网关状态，定时联查已停止。"};
        }finally{GatewayReading=false;}
        OnGatewayWatch(stage,result);
    }
}

internal sealed class GatewayWatchWindow:ScreenBase {
    [DllImport("user32.dll",EntryPoint="GetWindowTextW",ExactSpelling=true)]
    static extern int CopyPassword(IntPtr window,IntPtr buffer,int capacity);
    readonly TextBox user,port,secret;
    readonly Label notice;
    readonly State route;
    readonly int revision,interval;
    GatewayWatchSession session;

    readonly GatewayLoginFields fields;
    internal GatewayWatchWindow(State selected,int generation,int seconds,LinuxProfile saved=null):base("司南 Sinan    /    授权定时网关联查",658,496){
        route=selected;revision=generation;interval=seconds;
        StartPosition=FormStartPosition.CenterParent;
        LabelAt("授权保护网关    "+route.active[0].gateway,24,17,610,38,16,White,true);
        LabelAt("本次会话每 "+(interval/60)+" 分钟只读联查，托盘中继续。节点名称仅在本机显示。",24,57,610,28,10,White);
        LabelAt("Linux 普通账户",24,100,370,24,10,White);
        LabelAt("SSH 端口",489,100,130,24,10,White);
        user=Input("普通账户",24,129,445);user.MaxLength=64;
        port=Input("SSH 端口",489,129,145);port.Text="22";port.MaxLength=5;
        LabelAt("本次会话登录密码    /    留空使用 OpenSSH 公钥或代理",24,178,610,24,10,White);
        secret=Input("仅本次会话登录密码",24,208,610);
        secret.UseSystemPasswordChar=true;secret.MaxLength=256;
        LabelAt("授权后会自动使用已核实的 known_hosts 登录。密码模式需要系统 Python 和 Paramiko，"
            +"密码以 Windows DPAPI 保护保存在内存，不写入磁盘或网页。任何失败都会停止，刷新网卡或退出也会撤销授权。",
            24,248,610,65,10,Amber);
        LabelAt("Mihomo 控制口    "+GatewayApi.Read(route).Summary()+"    ·    可在单次联查中修改",24,318,610,32,10,Green);
        notice=LabelAt("",24,362,610,49,10,Amber);
        var confirm=ActionAt("授权并启动",24,433,150,40,Amber);
        var cancel=ActionAt("取消",501,433,133,40,PanelColor);
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        fields=new GatewayLoginFields(selected,saved,user,port,secret,notice,confirm,
            "已载入该网关保存的 SSH 身份，核对后点「授权并启动」即可。");
        confirm.Click+=delegate{Authorize();};
        FormClosing+=delegate{ClearPassword();};
        Disposed+=delegate{if(session!=null)session.Dispose();};
    }
    void ClearPassword(){secret.Clear();secret.ClearUndo();}
    void Authorize(){
        var login=fields.Login();
        var chars=new char[257];
        var pin=GCHandle.Alloc(chars,GCHandleType.Pinned);
        try{
            login.Validate(route);
            int length=CopyPassword(secret.Handle,pin.AddrOfPinnedObject(),chars.Length);
            Catalog.Check(length==secret.TextLength,"未能读取本次密码，请重新输入。");
            session=new GatewayWatchSession(route,login,revision,interval,chars,length);
            DialogResult=DialogResult.OK;
        }catch(InvalidOperationException e){notice.Text=e.Message;}
         catch(InventoryIssue e){notice.Text=e.Message;}
         catch(CryptographicException){notice.Text="无法保护本次会话的密码，请重新输入或使用 OpenSSH 公钥。";}
        finally{
            Array.Clear(chars,0,chars.Length);
            pin.Free();
            ClearPassword();
        }
    }
    internal GatewayWatchSession TakeSession(){
        var confirmed=session;
        session=null;
        return confirmed;
    }
}
}
