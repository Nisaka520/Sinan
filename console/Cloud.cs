using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed class CloudStatus {
    const string Sample =
        "PATH=/usr/bin:/bin; LC_ALL=C; export PATH LC_ALL\n"+
        "set -e\n"+
        "[ \"$(uname -s)\" = Linux ] || exit 42\n"+
        "printf 'RD-CLOUD-1\\n'\n"+
        "uname -r\n"+
        "awk 'NR==1 {sub(/\\..*/, \"\", $1); print $1}' /proc/uptime\n"+
        "awk 'NR==1 {print $1}' /proc/loadavg\n"+
        "awk '/^MemTotal:/ {print $2} /^MemAvailable:/ {a=$2} END {print a}' /proc/meminfo\n"+
        "df -Pkl / | awk 'NR==2 {print $2; print $4}'\n";
    const string PathError="未能确认此目标使用已记录的 IPv4 保护路径，请刷新并核对下一跳。";
    internal string kernel;
    internal long seconds,memoryKiB,availableKiB,diskKiB,diskAvailableKiB;
    internal decimal load;

    internal static bool PublicIPv4(string address){
        if(!Addr.Valid(address))return false;
        var p=address.Split('.').Select(s=>Int32.Parse(s,CultureInfo.InvariantCulture)).ToArray();
        int a=p[0],b=p[1],c=p[2];
        return a!=10&&!(a==100&&b>=64&&b<=127)&&!(a==169&&b==254)&&!(a==172&&b>=16&&b<=31)&&
            !(a==192&&(b==168||(b==0&&(c==0||c==2))||(b==88&&c==99)))&&
            !(a==198&&(b==18||b==19||(b==51&&c==100)))&&!(a==203&&b==0&&c==113);
    }
    internal static void Target(Asset asset,bool bound){
        Catalog.Check(asset!=null&&!asset.archived&&asset.kind=="cloud"&&bound,
            "仅可查询已绑定 SSH 身份的在用云资产。");
        Catalog.Check(PublicIPv4(asset.host),"云资产必须登记为有效公网 IPv4 地址。");
    }
    static long Number(string text,long max){
        long value;
        Catalog.Check(Int64.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value<=max,
            "云主机资源数据格式无效。");
        return value;
    }
    internal static CloudStatus Parse(string raw){
        const string bad="云主机状态格式无效，结果已丢弃。";
        Catalog.Check(!String.IsNullOrEmpty(raw)&&raw.Length<=512,bad);
        var rows=raw.Replace("\r\n","\n").TrimEnd('\n').Split('\n');
        Catalog.Check(rows.Length==8&&rows[0]=="RD-CLOUD-1"&&
            Regex.IsMatch(rows[1],@"\A[0-9A-Za-z_+.-]{1,64}\z"),bad);
        Catalog.Check(Regex.IsMatch(rows[3],@"\A[0-9]{1,7}\.[0-9]{2}\z"),bad);
        var value=new CloudStatus{kernel=rows[1],seconds=Number(rows[2],3155760000L),
            load=Decimal.Parse(rows[3],CultureInfo.InvariantCulture),
            memoryKiB=Number(rows[4],1L<<42),availableKiB=Number(rows[5],1L<<42),
            diskKiB=Number(rows[6],1L<<50),diskAvailableKiB=Number(rows[7],1L<<50)};
        Catalog.Check(value.memoryKiB>0&&value.availableKiB<=value.memoryKiB&&
            value.diskKiB>0&&value.diskAvailableKiB<=value.diskKiB,bad);
        return value;
    }
    internal static string Arguments(State source,LinuxProfile login){
        Catalog.Check(source!=null&&source.Problem()==null&&PublicIPv4(login.address),PathError);
        login.ValidateIdentity();
        string key=String.IsNullOrEmpty(login.identity)?"":" -o IdentitiesOnly=yes -i \""+login.identity.Replace('\\','/')+"\"";
        return "-F none -T -x -a -4 -o BatchMode=yes -o StrictHostKeyChecking=yes -o UpdateHostKeys=no"+
            " -o VerifyHostKeyDNS=no -o CanonicalizeHostname=no -o ProxyCommand=none -o ProxyJump=none"+
            " -o ClearAllForwardings=yes -o PermitLocalCommand=no -o ForwardAgent=no -o ControlMaster=no"+
            " -o PasswordAuthentication=no -o KbdInteractiveAuthentication=no -o PreferredAuthentications=publickey"+
            " -o ConnectTimeout=5 -o ConnectionAttempts=1 -o NumberOfPasswordPrompts=0"+
            key+" -b "+source.ip+" -p "+login.port.ToString(CultureInfo.InvariantCulture)+" -l "+login.user+" "+login.address+" sh -s";
    }
    internal static bool RouteMatches(State s,string sample){
        string expected=String.Join("|",s.ip,s.index.ToString(CultureInfo.InvariantCulture),s.active[0].gateway);
        return sample==expected+"\n"+expected;
    }
    static string LocalRoute(State s,string address){
        var assembly=typeof(CloudStatus).Assembly;
        string script;
        using(var stream=assembly.GetManifestResourceStream("CloudRoute.ps1"))
        using(var reader=new StreamReader(stream))script=reader.ReadToEnd();
        var system=Environment.SystemDirectory;
        var child=new ProcessStartInfo(Path.Combine(system,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoLogo -NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        child.EnvironmentVariables["PSModulePath"]=Path.Combine(system,@"WindowsPowerShell\v1.0\Modules");
        var input=Encoding.ASCII.GetBytes(s.ip+"|"+address+"\n");
        return HostProbe.ExchangeText(child,10000,input,(code,output)=>PathError).Replace("\r\n","\n").TrimEnd('\n');
    }
    internal static CloudStatus SampleOnce(Func<bool> path,Func<string> query){
        Catalog.Check(path(),PathError);
        string raw;
        try{raw=query();}
        finally{Catalog.Check(path(),"查询结束时无法确认原保护路径，结果已丢弃。");}
        return Parse(raw);
    }
    internal static CloudStatus Query(State original,string reference,LinuxProfile login){
        string client=HostProbe.Client();
        Catalog.Check(client!=null,"未找到系统 OpenSSH 或 Git for Windows 随附的 ssh.exe。");
        var ssh=new ProcessStartInfo(client,Arguments(original,login));
        ssh.EnvironmentVariables.Remove("SSH_AUTH_SOCK");
        ssh.EnvironmentVariables.Remove("SSH_SK_PROVIDER");
        Func<bool> path=()=>{
            try{
                var current=ReadOnlyProbe.Read(0);
                return original.Same(current)&&PathMatches(reference,current)&&
                    RouteMatches(current,LocalRoute(current,login.address));
            }catch{return false;}
        };
        return SampleOnce(path,()=>HostProbe.ExchangeText(ssh,12000,
            Encoding.ASCII.GetBytes(Sample),Failure));
    }
    internal static bool PathMatches(string file,State current){
        return PathReference.Inspect(file,current,new Plan[2])[0]=="match";
    }
    static string Failure(int code,string error){
        string message=HostProbe.Failure(code,error);
        return message.Contains("小主机")?"未取得云主机状态。请核对 OpenSSH 和绑定身份。":message;
    }
}
internal sealed class CloudWindow:ScreenBase {
    internal CloudStatus Result {get;private set;}
    bool busy;

    internal CloudWindow(Asset asset,int port,Func<CloudStatus> read):base("枢径 RouteDeck    /    云主机状态",660,357){
        StartPosition=FormStartPosition.CenterParent;
        LabelAt("确认自有云 Linux 主机",24,16,610,35,16,White,true);
        LabelAt(asset.name+"    /    "+asset.host+":"+port.ToString(CultureInfo.InvariantCulture),24,61,610,27,12,White);
        LabelAt("使用已绑定的 OpenSSH 公钥身份和已验证的主机密钥，读取内核、运行时间、负载、内存和根文件系统用量。",24,101,610,61,10,Dim);
        LabelAt("查询前后核对 Windows 为此 IPv4 地址选中的接口和网关。此检查无法验证网关之后的代理出口。",24,168,610,57,10,Dim);
        var message=LabelAt("仅当你拥有并管理此 Linux 主机时确认。",24,230,610,42,10,Dim);
        var query=ActionAt("确认自有并查询一次",24,286,192,40,Amber);
        var cancel=ActionAt("关闭",501,286,133,40,PanelColor);
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
        query.Click+=async delegate{
            if(busy||!query.Enabled)return;
            busy=true;query.Enabled=cancel.Enabled=false;
            message.Text="正在核对路径并查询…";
            try{Result=await Task.Run(read);}
            catch(InventoryIssue e){message.Text=e.Message;}
            catch(InvalidOperationException e){message.Text=e.Message;}
            catch(TimeoutException){message.Text="查询超时，已结束本次连接。";}
            catch{message.Text="查询未完成，请关闭窗口后重新核对。";}
            finally{busy=false;cancel.Enabled=true;}
            if(Result!=null)DialogResult=DialogResult.OK;
            else message.ForeColor=Amber;
        };
    }
}
}
