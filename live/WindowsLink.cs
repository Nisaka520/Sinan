using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Security.Principal;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal static class ReadOnlyProbe {
    internal static State Read(int index){
        if(index<0)throw new ArgumentException();
        string body;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Inspect.ps1"))
        using(var reader=new StreamReader(stream))body=reader.ReadToEnd();
        if(body.Contains("\""))throw new InvalidOperationException("内置查询脚本格式无效");
        var command="-NoLogo -NoProfile -NonInteractive -Command \"& { $Index="+index.ToString(CultureInfo.InvariantCulture)+"; "+body+"\n}\"";
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),command){
            WorkingDirectory=Environment.SystemDirectory,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
        };
        start.EnvironmentVariables["PSModulePath"]=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\Modules");
        using(var p=Process.Start(start)){
            var stdout=p.StandardOutput.ReadToEndAsync();
            var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(12000)){
                try{p.Kill();}catch{}
                throw new TimeoutException("读取 Windows 网络配置超时");
            }
            if(p.ExitCode!=0||!Task.WaitAll(new Task[]{stdout,stderr},3000))
                throw new InvalidOperationException("无法读取网卡，请确认连接、IPv4 默认路由及系统网络组件");
            var result=new JavaScriptSerializer().Deserialize<State>(stdout.Result.Trim('\uFEFF','\n','\r',' '));
            if(result==null||result.active==null||result.saved==null||result.dns==null||
                result.v6Dns==null||result.v6Gateway==null)throw new InvalidDataException("接口数据不完整");
            return result;
        }
    }
}
// Never instantiated during tests or by the non-elevated configuration UI.
internal sealed class WindowsLink : IAdapter {
    public WindowsLink(){
        if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("尚未获得本次操作所需的管理员权限");
    }
    public State Read(int index){return ReadOnlyProbe.Read(index);}
    static void Execute(int index,string address,string operation){
        if(index<1||!Addr.Valid(address))throw new InvalidOperationException("地址或接口索引无效");
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"netsh.exe"),"interface ipv4 "+operation){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory
        };
        using(var p=Process.Start(start)){
            if(!p.WaitForExit(8000)){
                try{p.Kill();p.WaitForExit(1000);}catch{}
                throw new TimeoutException("系统配置写入超时");
            }
            if(p.ExitCode!=0)throw new InvalidOperationException("系统拒绝 "+operation.Split(' ')[0]+" "+operation.Split(' ')[1]+"（代码 "+p.ExitCode+"）");
        }
    }
    public void Add(int index,string gw,int metric,bool activeOnly){
        if(metric<1||metric>9999)throw new ArgumentException("路由跃点无效");
        Execute(index,gw,"add route prefix=0.0.0.0/0 interface="+index+" nexthop="+gw+" metric="+metric+" store="+(activeOnly?"active":"persistent"));
    }
    public void Remove(int index,string gw){
        Execute(index,gw,"delete route prefix=0.0.0.0/0 interface="+index+" nexthop="+gw);
    }
    public void SetDns(int index,string dns,string registration){
        if(!new[]{"none","primary","both"}.Contains(registration))throw new ArgumentException("DNS 注册方式无效");
        Execute(index,dns,"set dnsservers name="+index+" source=static address="+dns+" register="+registration+" validate=no");
    }
    public void AppendDns(int index,string dns,int order){
        if(order<2||order>4)throw new ArgumentException("DNS 顺序无效");
        Execute(index,dns,"add dnsservers name="+index+" address="+dns+" index="+order+" validate=no");
    }
}
}
