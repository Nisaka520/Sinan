using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Security.Principal;

namespace RouteDeckLive {
internal sealed class ReadOnlyProbe:IDisposable {
    internal static int RecoveryIndex(string adapterGuid){
        Guid expected=Guid.Parse(adapterGuid);
        var matches=System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n=>{Guid id;return Guid.TryParse(n.Id,out id)&&id==expected;}).ToArray();
        if(expected==Guid.Empty||matches.Length!=1)
            throw new InvalidOperationException("无法唯一定位快照中的原网卡。");
        var ipv4=matches[0].GetIPProperties().GetIPv4Properties();
        if(ipv4==null||ipv4.Index<1)throw new InvalidOperationException("原网卡 IPv4 尚未就绪。");
        return ipv4.Index;
    }
    PowerShellProbe fallback;
    bool disposed;
    internal readonly int adapter;
    internal ReadOnlyProbe(int index){
        if(index<0)throw new ArgumentException();
        adapter=index;
    }
    internal static State Read(int index){
        using(var session=new ReadOnlyProbe(index))return session.Next();
    }
    internal State Next(){
        if(disposed)throw new ObjectDisposedException("ReadOnlyProbe");
        if(fallback!=null)return fallback.Next();
        return PreferNative(()=>NativeProbe.Read(adapter),()=>{
            fallback=new PowerShellProbe(adapter);
            return fallback.Next();
        });
    }
    internal static State PreferNative(Func<State> read,Func<State> legacy){
        try{return read();}
        catch(NativeProbe.NoRoute){throw;}
        catch(Exception e){
            if(e is OutOfMemoryException || e is System.Threading.ThreadAbortException ||
               e is AccessViolationException || e is StackOverflowException)throw;
            // Never merge a partial native snapshot with an older observation.
            return legacy();
        }
    }
    public void Dispose(){
        if(!disposed && fallback!=null)fallback.Dispose();
        disposed=true;
    }
}
internal sealed class PowerShellProbe:IDisposable {
    readonly Process child;
    int sequence;
    internal readonly int adapter;
    internal PowerShellProbe(int index){
        if(index<0)throw new ArgumentException();
        adapter=index;
        string body;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Inspect.ps1"))
        using(var reader=new StreamReader(stream))body=reader.ReadToEnd();
        if(body.Contains("\""))throw new InvalidOperationException("内置查询脚本格式无效");
        var command="-NoLogo -NoProfile -NonInteractive -Command \"& { $BoundIndex="+index.ToString(CultureInfo.InvariantCulture)+"; "+body+"\n}\"";
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),command){
            WorkingDirectory=Environment.SystemDirectory,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
        };
        start.EnvironmentVariables["PSModulePath"]=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\Modules");
        child=Process.Start(start);
        child.ErrorDataReceived+=delegate{};
        child.BeginErrorReadLine();
    }
    internal State Next(){
        try{
            if(child.HasExited)throw new IOException();
            child.StandardInput.WriteLine("read");
            child.StandardInput.Flush();
            var line=child.StandardOutput.ReadLineAsync();
            // Module initialization can take longer than subsequent fresh CIM reads.
            if(!line.Wait(sequence==0?25000:12000))throw new TimeoutException("读取 Windows 网络配置超时，请稍后刷新。");
            var tag=(++sequence).ToString(CultureInfo.InvariantCulture)+"|";
            if(line.Result==null||!line.Result.StartsWith(tag,StringComparison.Ordinal))
                throw new InvalidOperationException("无法读取网卡，请确认连接、IPv4 默认路由及系统网络组件");
            var result=new JavaScriptSerializer().Deserialize<State>(line.Result.Substring(tag.Length));
            if(result==null||result.active==null||result.saved==null||result.dns==null||
                result.v6Dns==null||result.v6Gateway==null||(adapter!=0&&result.index!=adapter))
                throw new InvalidDataException("接口数据不完整或不一致");
            return result;
        }catch(IOException){throw new InvalidOperationException("Windows 查询进程已中断，请刷新配置。");}
    }
    public void Dispose(){
        try{
            try{child.StandardInput.Close();}catch(IOException){}
            if(!child.WaitForExit(800)){child.Kill();child.WaitForExit(1000);}
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}finally{child.Dispose();}
    }
}
#if !DECK
// Keep argument formatting independent of the administrative adapter and OS execution.
internal static class NetworkArgument {
    static void Validate(int index,string address){
        if(index<1||!Addr.Valid(address))throw new InvalidOperationException("地址或接口索引无效");
    }
    public static string Add(int index,string gw,int metric,bool activeOnly){
        Validate(index,gw);
        if(metric<1||metric>9999)throw new InvalidOperationException("路由跃点无效");
        return "add route prefix=0.0.0.0/0 interface="+index+" nexthop="+gw+" metric="+metric+" store="+(activeOnly?"active":"persistent");
    }
    public static string Remove(int index,string gw){
        Validate(index,gw);
        return "delete route prefix=0.0.0.0/0 interface="+index+" nexthop="+gw;
    }
    public static string SetDns(int index,string dns,string registration){
        Validate(index,dns);
        if(!new[]{"none","primary","both"}.Contains(registration))throw new InvalidOperationException("DNS 注册方式无效");
        return "set dnsservers name="+index+" source=static address="+dns+" register="+registration+" validate=no";
    }
    public static string AppendDns(int index,string dns,int order){
        Validate(index,dns);
        if(order<2||order>4)throw new InvalidOperationException("DNS 顺序无效");
        return "add dnsservers name="+index+" address="+dns+" index="+order+" validate=no";
    }
}
// Never instantiated during tests or by the non-elevated configuration UI.
internal sealed class WindowsLink : IAdapter,IDnsCache,IDisposable {
    ReadOnlyProbe session;
    public WindowsLink(){
        if(!BuildPolicy.CanChange&&!BuildPolicy.CanRescue)throw new InvalidOperationException("开发保护禁止网络写入");
        if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("尚未获得本次操作所需的管理员权限");
    }
    public State Read(int index){
        if(session!=null&&session.adapter!=index)throw new InvalidOperationException("事务接口不可更改");
        try{
            if(session==null)session=new ReadOnlyProbe(index);
            return session.Next();
        }catch{
            // A failed session cannot serve stale output to rollback. Retry in a new process.
            Dispose();
            throw;
        }
    }
    public void Dispose(){if(session!=null){session.Dispose();session=null;}}
    static void Execute(string operation){
#if ALLOW_CHANGE || (RESCUE && ALLOW_RESCUE)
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
#else
        throw new InvalidOperationException("开发构建不包含网络写入实现");
#endif
    }
    public void Flush(){
#if ALLOW_CHANGE || (RESCUE && ALLOW_RESCUE)
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"ipconfig.exe"),"/flushdns"){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory
        };
        using(var child=Process.Start(start)){
            if(!child.WaitForExit(5000)){try{child.Kill();}catch{}throw new TimeoutException("刷新 DNS 缓存超时");}
            if(child.ExitCode!=0)throw new InvalidOperationException("未能刷新 DNS 缓存");
        }
#else
        throw new InvalidOperationException("开发构建不包含网络写入实现");
#endif
    }
    public void Add(int index,string gw,int metric,bool activeOnly){Execute(NetworkArgument.Add(index,gw,metric,activeOnly));}
    public void Remove(int index,string gw){Execute(NetworkArgument.Remove(index,gw));}
    public void SetDns(int index,string dns,string registration){Execute(NetworkArgument.SetDns(index,dns,registration));}
    public void AppendDns(int index,string dns,int order){Execute(NetworkArgument.AppendDns(index,dns,order));}
}
#endif
}
