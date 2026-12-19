using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RouteDeckLive {
public sealed class LinuxProfile {
    public string address,user,identity;
    public int port;
    internal void Validate(State s){
        if(!s.connected||!s.hardware||s.addressCount!=1||!Addr.InLan(s.ip,s.prefix,address))
            throw new InvalidOperationException("请使用当前物理网卡所在子网内的单台主机 IPv4 地址。");
        ValidateIdentity();
    }
    internal void ValidateIdentity(){
        if(port<1||port>65535)throw new InvalidOperationException("端口应为 1 至 65535。");
        if(!Regex.IsMatch(user??"",@"\A[a-zA-Z_][a-zA-Z0-9_.-]{0,63}\z"))
            throw new InvalidOperationException("请填写 Linux 用户名，使用字母或下划线开头。");
        if(String.IsNullOrEmpty(identity))return;
        if(identity.Length>250||!Regex.IsMatch(identity,@"\A[A-Za-z]:\\[^:%$""<>|?*\x00-\x1f]+\z")||
            identity.EndsWith(@"\")||identity.Contains("..")||identity.TrimEnd()!=identity||
            new DriveInfo(identity.Substring(0,1)).DriveType!=DriveType.Fixed||!File.Exists(identity))
            throw new InvalidOperationException("请选择本机固定磁盘上的密钥文件，或留空使用已有身份。");
    }
}
internal sealed class LinuxSnapshot {
    internal static readonly string[] Units={"mihomo","sing-box","AdGuardHome","hostapd"};
    internal static readonly Dictionary<string,string> States=new Dictionary<string,string>{
        {"active","运行中"},{"inactive","未运行"},{"failed","失败"},{"activating","正在启动"},
        {"deactivating","正在停止"},{"reloading","重载中"},{"unknown","无法判断"},{"missing","未找到服务"},{"masked","已屏蔽"}
    };
    internal string kernel;
    internal long seconds;
    internal string[] states;
    internal static LinuxSnapshot Parse(string text){
        var bad=new InvalidOperationException("返回数据不符合状态格式，已丢弃本次结果。");
        if(String.IsNullOrEmpty(text)||text.Length>2048)throw bad;
        var lines=text.Replace("\r\n","\n").TrimEnd('\n').Split('\n');
        if(lines.Length!=2+Units.Length)throw bad;
        var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var line in lines){
            var a=line.Split('=');
            if(a.Length!=2||fields.ContainsKey(a[0]))throw bad;
            fields.Add(a[0],a[1]);
        }
        var data=new LinuxSnapshot();
        string up;
        if(!fields.TryGetValue("kernel",out data.kernel)||!Regex.IsMatch(data.kernel,@"\A[0-9a-zA-Z_+.-]{1,64}\z")||
           !fields.TryGetValue("uptime",out up)||!Int64.TryParse(up,NumberStyles.None,CultureInfo.InvariantCulture,out data.seconds)||
           data.seconds>3155760000L||Units.Any(k=>!fields.ContainsKey(k)||!States.ContainsKey(fields[k])))throw bad;
        data.states=Units.Select(k=>fields[k]).ToArray();
        return data;
    }
}
internal static class HostProbe {
    internal static string Client(){
        var windows=Path.Combine(Environment.SystemDirectory,@"OpenSSH\ssh.exe");
        var git=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Git\usr\bin\ssh.exe");
        return File.Exists(windows)?windows:File.Exists(git)?git:null;
    }
    internal static string Script(){
        using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("Status.sh"))
        using(var reader=new StreamReader(data,Encoding.ASCII,true))return reader.ReadToEnd().Replace("\r","").TrimEnd('\n')+"\n";
    }
    internal static string Arguments(State s,LinuxProfile p){
        p.Validate(s);
        var key=String.IsNullOrEmpty(p.identity)?"":" -o IdentitiesOnly=yes -i \""+p.identity.Replace('\\','/')+"\"";
        return "-F none -T -x -a -o BatchMode=yes -o StrictHostKeyChecking=yes -o UpdateHostKeys=no"+
            " -o VerifyHostKeyDNS=no -o ClearAllForwardings=yes -o ForwardAgent=no -o ControlMaster=no"+
            " -o PasswordAuthentication=no -o KbdInteractiveAuthentication=no -o PreferredAuthentications=publickey"+
            " -o ConnectTimeout=5 -o ConnectionAttempts=1 -o NumberOfPasswordPrompts=0"+
            key+" -4 -b "+s.ip+" -p "+p.port.ToString(CultureInfo.InvariantCulture)+" -l "+p.user+" "+p.address+" sh -s";
    }
    internal static string Failure(int exit,string err){
        string msg=(err??"").ToLowerInvariant();
        if(msg.Contains("identification has changed")||msg.Contains("host key verification failed")||msg.Contains("strict checking"))
            return "主机身份未知或已变化。请先通过可信渠道核实指纹和 known_hosts。";
        if(msg.Contains("permission denied")||msg.Contains("load key")||msg.Contains("bad permissions"))
            return "公钥认证未通过。请核对用户、密钥权限及已加载的身份。";
        if(msg.Contains("timed out"))return "连接超时。请核对地址和端口。";
        if(msg.Contains("connection refused"))return "目标拒绝连接。请核对 SSH 服务和端口。";
        if(exit==42)return "此设备未报告 Linux 系统。";
        if(exit==43)return "无法读取 Linux 内核版本或运行时间。";
        return "没有取得状态。请核对 OpenSSH 版本、网卡和小主机的登录权限。";
    }
    static async Task<string> Drain(StreamReader reader){
        // Consume both pipes concurrently even when a peer returns excessive output.
        var buffer=new char[1024];
        var output=new StringBuilder();
        int count;
        while((count=await reader.ReadAsync(buffer,0,buffer.Length).ConfigureAwait(false))>0){
            if(output.Length<=8192)output.Append(buffer,0,count);
        }
        return output.Length>8192?null:output.ToString();
    }
    static async Task Send(Stream input,byte[] bytes,bool clearInput){
        try{
            using(input)await input.WriteAsync(bytes,0,bytes.Length).ConfigureAwait(false);
        }catch(IOException){} // An early authentication failure may already have closed stdin.
        finally{if(clearInput)Array.Clear(bytes,0,bytes.Length);}
    }
    internal static string ExchangeText(ProcessStartInfo start,int timeout,byte[] bytes,Func<int,string,string> failure,
        Func<ProcessStartInfo,Process> launch=null,bool clearInput=false){
        start.CreateNoWindow=true;start.UseShellExecute=false;start.WorkingDirectory=Environment.SystemDirectory;
        start.RedirectStandardInput=start.RedirectStandardOutput=start.RedirectStandardError=true;
        start.StandardOutputEncoding=start.StandardErrorEncoding=Encoding.UTF8;
        start.EnvironmentVariables["SSH_ASKPASS_REQUIRE"]="never";
        start.EnvironmentVariables["LC_ALL"]="C";
        using(var process=launch==null?Process.Start(start):launch(start)){
            try{
                var output=Drain(process.StandardOutput);
                var error=Drain(process.StandardError);
                var sent=Send(process.StandardInput.BaseStream,bytes,clearInput);
                if(!process.WaitForExit(timeout)||!Task.WaitAll(new Task[]{output,error,sent},1000))
                    throw new TimeoutException("查询超时，已结束本次连接。");
                if(process.ExitCode!=0)throw new InvalidOperationException(failure(process.ExitCode,error.Result));
                if(output.Result==null||error.Result==null)throw new InvalidOperationException("返回内容过长，已丢弃。");
                return output.Result;
            }finally{
                try{if(!process.HasExited){process.Kill();process.WaitForExit(1000);}}catch(InvalidOperationException){}
            }
        }
    }
    internal static LinuxSnapshot Exchange(ProcessStartInfo start,int timeout){
        return LinuxSnapshot.Parse(ExchangeText(start,timeout,Encoding.ASCII.GetBytes(Script()),Failure));
    }
    internal static LinuxSnapshot Read(State selected,LinuxProfile profile){
        var client=Client();
        if(client==null)throw new InvalidOperationException("未找到系统 OpenSSH 或 Git for Windows 随附的 ssh.exe。");
        profile.Validate(selected);
        var current=ReadOnlyProbe.Read(selected.index);
        if(selected.guid!=current.guid||selected.index!=current.index||selected.ip!=current.ip||selected.prefix!=current.prefix)
            throw new InvalidOperationException("网卡状态已改变，请关闭此窗口并刷新配置。");
        return Exchange(new ProcessStartInfo(client,Arguments(current,profile)),10000);
    }
}
}
