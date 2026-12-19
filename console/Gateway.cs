using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed class GatewayReadingData {
    public string status,kernel;
    public int size,skipped;
    public int[] counts,udp;
    public int?[] stats;
    public int? cpu;
    public ProxySnapshot proxy;
    public AppRoute[] apps;
    public long seconds;
    public string[] states;
}

internal sealed partial class ConsoleHost {
    static string Collector(string name){
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
            return reader.ReadToEnd().Replace("\r","");
    }
    // No WebView value, address or process name can become part of the SSH script.
    internal static string GatewayScript(string pairs,out int size){
        var keys=pairs.Length==0?new string[0]:pairs.Split(',');
        size=keys.Length;
        Catalog.Check(size<=64&&keys.Distinct().Count()==size,"重复或过多的连接。");
        foreach(var key in keys){
            var ports=key.Split(':');
            Catalog.Check(ports.Length==2&&ports.All(p=>NumberField(p,65535)>0),"端口无效。");
        }
        return HostProbe.Script()+
            "if command -v python3 >/dev/null 2>&1; then\npython3 -I -B - <<'RD_COLLECT'\n"+
            Collector("ProbeGateway.py").Replace("__RD_PAIRS__",pairs)+
            "\nRD_COLLECT\nelse\nprintf 'metrics=-|-|-|-|-|-\\naudit=missing\\nproxy=-\\napps=\\nbytes=\\nudp=-\\n'\nfi\n";
    }
    internal static GatewayReadingData GatewayResult(string raw,int size,int skipped,string owners=null,bool requireTraffic=false){
        const string error="小主机数据格式无效，未保留结果。";
        Catalog.Check(!String.IsNullOrEmpty(raw)&&Encoding.UTF8.GetByteCount(raw)<=8192,error);
        var lines=raw.Replace("\r\n","\n").TrimEnd('\n').Split('\n');
        bool hasTraffic=owners!=null&&lines.Length==12;
        Catalog.Check(size>=0&&size<=64&&skipped>=0&&(hasTraffic||!requireTraffic&&lines.Length==(owners==null?8:10))&&
            lines[6].StartsWith("metrics=",StringComparison.Ordinal)&&lines[7].StartsWith("audit=",StringComparison.Ordinal),error);
        var sys=LinuxSnapshot.Parse(String.Join("\n",lines.Take(6)));
        var limits=new[]{1,1,100000000,100000,100,100};
        var fields=lines[6].Substring(8).Split('|');
        Catalog.Check(fields.Length==6||fields.Length==7,error);
        var stats=fields.Take(6).Select((v,i)=>v=="-"?(int?)null:NumberField(v,limits[i])).ToArray();
        int? cpu=fields.Length==6||fields[6]=="-"?(int?)null:NumberField(fields[6],100);
        var tokens=lines[7].Substring(6).Split('|');
        var status=tokens[0];
        int[] counts=null;
        if(status=="ok"||status=="partial"){
            Catalog.Check(size>0&&tokens.Length==11,error);
            counts=tokens.Skip(1).Select(t=>NumberField(t,size)).ToArray();
            // First five buckets are exclusive. The following counts overlap.
            int matched=size-counts[4],classified=matched-counts[3];
            int related=counts[5],relatedProxy=counts[8],relatedDirect=counts[9];
            Catalog.Check(counts.Take(5).Sum()==size&&counts[6]<=counts[0]&&counts[7]<=matched&&
                related<=matched&&relatedProxy<=counts[0]&&relatedDirect<=counts[1]&&
                relatedProxy+relatedDirect<=related&&related-relatedProxy-relatedDirect<=counts[2]+counts[3]&&
                (status!="partial"||classified==0),error);
        }else Catalog.Check(tokens.Length==1&&new[]{"auth","unavailable","invalid","missing","empty"}.Contains(status)&&
            (status!="empty"||size==0),error);
        ProxySnapshot proxy=null;
        AppRoute[] apps=null;
        int[] udp=null;
        if(owners!=null){
            ValidateAppRouteOwners(owners,size);
            proxy=ParseProxySnapshot(lines[8]);
            apps=ParseAppRoutes(owners,lines[9],counts,hasTraffic?lines[10]:null,proxy==null?-1:proxy.groups.Length);
            Catalog.Check(status!="ok"||proxy!=null,error);
            Catalog.Check(status!="partial"||proxy==null,error);
        }
        if(hasTraffic){
            Catalog.Check(lines[11].StartsWith("udp=",StringComparison.Ordinal),error);
            string value=lines[11].Substring(4);
            if(counts==null)Catalog.Check(value=="-",error);
            else{
                const int responseLimit=4*1024*1024;
                var fieldsUdp=value.Split(',');
                Catalog.Check(fieldsUdp.Length==4,error);
                udp=fieldsUdp.Select(v=>NumberField(v,responseLimit)).ToArray();
                Catalog.Check(udp.Sum()<=responseLimit&&(status!="partial"||udp.Take(3).Sum()==0),error);
            }
        }
        return new GatewayReadingData{status=status,size=size,skipped=skipped,counts=counts,udp=udp,stats=stats,cpu=cpu,proxy=proxy,apps=apps,
            kernel=sys.kernel,seconds=sys.seconds,
            states=sys.states.Select(x=>LinuxSnapshot.States[x]).ToArray()};
    }
    static string SessionError(int code,string ignored){
        switch(code){
            case 51:return "本机系统 Python 未安装 Paramiko。可留空密码使用 OpenSSH 公钥。";
            case 52:return "主机身份未知或变更。请先通过可信渠道核对 known_hosts 和指纹。";
            case 53:return "登录失败，请核对普通账户和密码。未自动重试。";
            case 54:return "未取得完整状态，请核对 Linux 登录权限。";
            default:return "连接失败或超时，请核对端口和本机 Python 环境。";
        }
    }
    internal static ProcessStartInfo SessionStart(){
        var root=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var python=new[]{"312","313","314","311","310"}.Select(v=>Path.Combine(root,"Python"+v,"python.exe")).FirstOrDefault(File.Exists);
        Catalog.Check(python!=null,"未找到系统安装的 Python。可留空密码使用 OpenSSH 公钥。");
        string code=Collector("GatewaySession.py");
        Catalog.Check(!code.Contains("\""),"内置会话不可用。");
        return new ProcessStartInfo(python,"-I -B -c \""+code+"\"");
    }
    internal static GatewayReadingData QueryGateway(State original,string file,LinuxProfile login,string password,
        GatewayWatchSession watch=null){
        login.Validate(original);
        var current=GatewayPath(original,file,login,watch,"保护路径已变化，请刷新后核对。");
        var data=ConnectionText(current,true).Split('|');
        Catalog.Check(data.Length==3,"未取得本机连接。");
        int skipped=NumberField(data[0],1000000),size;
        string body=GatewayScript(data[1],out size);
        ValidateAppRouteOwners(data[2],size);
        Catalog.Check(body.Length<=32768,"内置采样器超出长度限制。");
        ProcessStartInfo start;
        Func<int,string,string> error;
        bool withPassword=watch==null?!String.IsNullOrEmpty(password):watch.UsesPassword;
        if(!withPassword){
            var client=HostProbe.Client();
            if(watch!=null&&client==null)throw new GatewayWatchError("unsupported","未找到 OpenSSH。");
            Catalog.Check(client!=null,"未找到 OpenSSH。");
            start=new ProcessStartInfo(client,HostProbe.Arguments(current,login));
            error=HostProbe.Failure;
        }else{
            try{start=SessionStart();}
            catch(InventoryIssue e){if(watch==null)throw;throw new GatewayWatchError("unsupported",e.Message);}
            if(watch==null)
                body=new JavaScriptSerializer().Serialize(new{source=current.ip,login.address,login.port,login.user,password})+"\n"+body;
            error=SessionError;
        }
        string reason="connection";
        var bytes=watch!=null&&withPassword?watch.Input(current.ip,login,body):Encoding.UTF8.GetBytes(body);
        string raw;
        try{
            if(watch==null)raw=HostProbe.ExchangeText(start,20000,bytes,error);
            else raw=HostProbe.ExchangeText(start,20000,bytes,(code,stderr)=>{
                reason=GatewayTransportReason(withPassword,code,stderr);
                return error(code,stderr);
            },watch.Launch,withPassword);
        }catch(InvalidOperationException e){if(watch==null)throw;throw new GatewayWatchError(reason,e.Message);}
        finally{Array.Clear(bytes,0,bytes.Length);}
        GatewayPath(original,file,login,watch,"采样期间配置已变化，结果已丢弃。请刷新网卡。");
        try{return GatewayResult(raw,size,skipped,data[2],true);}
        catch{if(watch==null)throw;throw new GatewayWatchError("data","网关返回无效数据，已丢弃本次结果。");}
    }
    static State GatewayPath(State original,string file,LinuxProfile login,GatewayWatchSession watch,string error){
        try{
            var current=ReadOnlyProbe.Read(0);
            Catalog.Check(original.Same(current)&&login.address==current.active[0].gateway&&
                PathReference.Inspect(file,current,new Plan[2])[0]=="match",error);
            return current;
        }catch{if(watch==null)throw;throw new GatewayWatchError("path",error);}
    }
    internal static string GatewayTransportReason(bool withPassword,int code,string stderr){
        if(withPassword){
            switch(code){
                case 51:return "unsupported";
                case 52:return "identity";
                case 53:return "auth";
                case 54:return "data";
                default:return "connection";
            }
        }
        string message=(stderr??"").ToLowerInvariant();
        if(message.Contains("identification has changed")||message.Contains("host key verification failed")||message.Contains("strict checking"))return "identity";
        if(message.Contains("permission denied")||message.Contains("load key")||message.Contains("bad permissions"))return "auth";
        if(message.Contains("timed out"))return "timeout";
        return code==42||code==43?"data":"connection";
    }
    void OpenGateway(){
        int requested=revision;
        object result=null;
        inDialog=true;
        try{
            if(loading||observing||probing||PathReference.Inspect(ReferenceFile,state,plans)[0]!="match")return;
#if DECKTEST
            result=GatewayResult("kernel=6.1\nuptime=1728\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45\naudit=ok|2|0|0|0|1|1|2|2|1|0\nproxy=1,2|selector,n1,2,n1,n2|hysteria2,1,32,60;trojan,1,111,180\napps=Ppm|1,1,0\nbytes=2048,4194304;0,8192;-\nudp=1,2,0,1",3,1,"012",true);
#else
            using(var dialog=new GatewayWindow(state,ReferenceFile)){
                if(dialog.ShowDialog(this)==DialogResult.OK)result=dialog.Result;
            }
#endif
        }finally{
            inDialog=false;
            Emit(new{kind="gateway",revision=requested,result});
        }
    }
}
internal sealed class GatewayWindow:ScreenBase {
    internal object Result {get;private set;}
    readonly TextBox user,port,secret;
    readonly Label notice;
    readonly Button query,cancel;
    readonly State selected;
    readonly string reference;
    bool busy;
    internal GatewayWindow(State s,string file):base("枢径 RouteDeck    /    网关联查",658,395){
        StartPosition=FormStartPosition.CenterParent;
        selected=s;reference=file;
        LabelAt("核对保护网关    "+s.active[0].gateway,24,17,610,38,16,White,true);
        LabelAt("只读 SSH  ·  仅向这台网关发送固定查询和最多 64 组 TCP 端口号。",24,57,610,28,10,Dim);
        LabelAt("Linux 普通账户",24,100,370,24,10,White);
        LabelAt("SSH 端口",489,100,130,24,10,White);
        user=Input("普通账户",24,129,445);user.MaxLength=64;
        port=Input("SSH 端口",489,129,145);port.Text="22";port.MaxLength=5;
        LabelAt("本次登录密码    /    留空使用 OpenSSH 默认公钥或代理",24,178,610,24,10,White);
        secret=Input("仅本次登录密码",24,208,610);
        secret.UseSystemPasswordChar=true;secret.MaxLength=256;
        notice=LabelAt("只接受 known_hosts 已验证的主机。密码模式需系统 Python 和 Paramiko，密码不保存，也不传入网页。",24,247,610,57,10,Dim);
        query=ActionAt("查询一次",24,328,150,40,Amber);
        cancel=ActionAt("取消",501,328,133,40,PanelColor);
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        query.Click+=async delegate{await Submit();};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;else secret.Clear();};
    }
    async Task Submit(){
        if(busy)return;
        int value;
        if(!Int32.TryParse(port.Text,out value))value=0;
        var login=new LinuxProfile{user=user.Text.Trim(),port=value,address=selected.active[0].gateway};
        string password=secret.Text;
        secret.Clear();
        busy=true;query.Enabled=cancel.Enabled=user.Enabled=port.Enabled=secret.Enabled=false;
        try{
            notice.ForeColor=Dim;notice.Text="正在核对网卡、主机身份和连接样本，请稍候…";
            Result=await Task.Run(()=>ConsoleHost.QueryGateway(selected,reference,login,password));
        }catch(InventoryIssue e){notice.Text=e.Message;}
         catch(InvalidOperationException e){notice.Text=e.Message;}
         catch(TimeoutException){notice.Text="查询超时，已结束本次连接。";}
         catch{notice.Text="无法完成核对，请刷新网卡后再试。";}
        finally{
            password=null;busy=false;notice.ForeColor=Amber;
            query.Enabled=cancel.Enabled=user.Enabled=port.Enabled=secret.Enabled=true;
        }
        if(Result!=null)DialogResult=DialogResult.OK;
    }
}
}
