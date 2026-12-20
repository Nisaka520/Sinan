using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RouteDeckLive {
internal static class BuildPolicy {
    internal static bool CanChange {
        get {
#if ALLOW_CHANGE && !RESCUE
            return true;
#else
            return false;
#endif
        }
    }
    internal static bool CanRescue {
        get {
#if RESCUE && ALLOW_RESCUE
            return true;
#else
            return false;
#endif
        }
    }
}
internal enum Signal { Reachable, NoAddress, NoConnection, TlsError, NoReply, Blocked, Slow, Error }
internal static class Health {
    internal const int Limit=4000;
    internal static string Host(bool api){return api?"api.openai.com":"chatgpt.com";}
#if !RESCUE
    internal static string Describe(Signal s){
        switch(s){
            case Signal.Reachable:return "HTTPS 入口可达";
            case Signal.NoAddress:return "未解析到 IPv4 地址";
            case Signal.NoConnection:return "IPv4 连接失败";
            case Signal.TlsError:return "TLS 握手或证书校验失败";
            case Signal.NoReply:return "未收到有效 HTTP 响应";
            case Signal.Blocked:return "服务拒绝访问、重定向或暂不可用";
            case Signal.Slow:return "连接检测超时";
            default:return "无法确认连接";
        }
    }
    internal static Signal Response(string line,bool api){
        if(line==null||line.Length<12||!(line.StartsWith("HTTP/1.1 ")||line.StartsWith("HTTP/1.0 "))||
            (line.Length>12&&line[12]!=' '))return Signal.NoReply;
        int code;
        if(!int.TryParse(line.Substring(9,3),out code))return Signal.NoReply;
        return (api?code==401:code==200)?Signal.Reachable:Signal.Blocked;
    }
    internal static string Request(bool api){
        return "HEAD "+(api?"/v1/models":"/robots.txt")+" HTTP/1.1\r\nHost: "+Host(api)+
            "\r\nUser-Agent: RouteDeck/0.4\r\nConnection: close\r\n\r\n";
    }
    // A fixed HTTPS request with no cookies, credentials, redirect, or proxy discovery.
    // The guard imposes a separate deadline even when OS name resolution blocks.
    internal static Signal Probe(string local,bool api,bool domestic=false){
        if(!Addr.Valid(local))return Signal.NoAddress;
        var host=domestic?"www.baidu.com":Host(api);
        var clock=Stopwatch.StartNew();
        IPAddress ip;
        try{ip=Dns.GetHostAddresses(host).FirstOrDefault(a=>a.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(a));}
        catch{return Signal.NoAddress;}
        if(ip==null)return Signal.NoAddress;
        if(clock.ElapsedMilliseconds>=Limit)return Signal.Slow;
        using(var client=new TcpClient(AddressFamily.InterNetwork))
        using(var cancel=new System.Threading.Timer(o=>client.Close(),null,Math.Max(1,Limit-clock.ElapsedMilliseconds),Timeout.Infinite)){
            var stage=Signal.NoConnection;
            try{
                client.Client.Bind(new IPEndPoint(IPAddress.Parse(local),0));
                client.Connect(ip,443);
                stage=Signal.TlsError;
                using(var stream=new SslStream(client.GetStream(),false)){
                    stream.AuthenticateAsClient(host,null,SslProtocols.None,true);
                    stage=Signal.NoReply;
                    var bytes=Encoding.ASCII.GetBytes(domestic?"HEAD / HTTP/1.1\r\nHost: www.baidu.com\r\nConnection: close\r\n\r\n":Request(api));
                    stream.Write(bytes,0,bytes.Length);
                    var line=new StringBuilder();
                    while(line.Length<256){
                        int c=stream.ReadByte();
                        if(c<0)return Signal.NoReply;
                        if(c==10)return Response(line.ToString().TrimEnd('\r'),!domestic&&api);
                        if(c!=13&&(c<32||c>126))return Signal.NoReply;
                        line.Append((char)c);
                    }
                    return Signal.NoReply;
                }
            }catch{return clock.ElapsedMilliseconds>=Limit-10?Signal.Slow:stage;}
        }
    }
    internal static Signal Bounded(Func<Signal> test,Func<bool> stop,int limit){
        var watch=Stopwatch.StartNew();
        var work=Task.Run(()=>{try{return test();}catch{return Signal.Error;}});
        while(!work.Wait(40))if(stop()||watch.ElapsedMilliseconds>=limit)return Signal.Slow;
        return watch.ElapsedMilliseconds>=limit||stop()?Signal.Slow:work.Result;
    }
#endif
}
#if !RESCUE
internal sealed class SignalHistory {
    internal int passes,failures;
    internal bool Eligible {get{return passes>=2&&failures==0;}}
    internal bool Lost {get{return failures>=2;}}
    internal void Record(Signal signal){
        if(signal==Signal.Reachable){passes++;failures=0;}
        else{passes=0;failures++;}
    }
}
internal sealed class SafetyInfo:ScreenBase {
    internal bool Api {get{return target.SelectedIndex==1;}}
    readonly ComboBox target;
    readonly Label result;
    readonly Button probe;
    internal SafetyInfo(State link,bool api,bool sample):base("司南    /    断网保护",710,514){
        StartPosition=FormStartPosition.CenterParent;
        LabelAt("断网保护",25,17,336,36,16,White,true);
        LabelAt(BuildPolicy.CanChange?"受保护的实机切换":"开发保护已锁定  /  禁止网络写入",362,19,321,32,10,Amber,true);
        LabelAt("01    切换前",25,76,150,31,11,White,true);
        LabelAt("核对快照，默认检测国内 HTTPS。应急直连可跳过切前外网检测。",170,76,514,31,10,Dim);
        LabelAt("02    切换后",25,119,150,31,11,White,true);
        LabelAt("回读后保护 20 秒。连续两次通过才可保留，连续两次失败即回退。",170,119,515,31,10,Dim);
        LabelAt("03    失去连接",25,162,150,31,11,White,true);
        LabelAt("超时或退出时回退。意外重启会由临时系统任务核对未确认的变更。",170,162,515,31,10,Dim);
        LabelAt("分流后额外检查的入口",25,222,355,27,10,White,true);
        target=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="入口选择",FlatStyle=FlatStyle.Flat,BackColor=PanelColor,ForeColor=White};
        target.Items.AddRange(new[]{"ChatGPT   ·   chatgpt.com","OpenAI API   ·   api.openai.com"});
        Place(target,25,261,406,34);
        target.SelectedIndex=api?1:0;
        probe=ActionAt("手动检测 HTTPS",453,255,228,39,Amber);
        probe.Enabled=!sample&&link!=null&&Addr.Valid(link.ip);
        result=LabelAt("尚未检测。仅手动检测或实机切换会发出请求。",25,302,660,42,10,Dim);
        LabelAt("检测从当前网卡直接建立 IPv4 连接，不附带凭据。它不能验证代理路径、账号状态、WebSocket 或模型回复。若应用依赖代理，检测结果可能不同。",25,346,660,65,10,Dim);
        LabelAt("离线救援请使用独立的 RouteDeck.Rescue.exe。",25,448,494,36,10,White);
        var close=ActionAt("完成",535,445,146,39,PanelColor);
        close.DialogResult=DialogResult.OK;CancelButton=close;
        target.SelectedIndexChanged+=delegate{result.Text="目标已更改，本次运行有效。";result.ForeColor=Dim;};
        probe.Click+=async delegate{
            if(sample||link==null||!probe.Enabled)return;
            bool choice=Api;
            probe.Enabled=target.Enabled=false;result.ForeColor=Amber;result.Text="正在检查域名、IPv4、TLS 与 HTTP 响应…";
            var value=await Task.Run(()=>Health.Bounded(()=>Health.Probe(link.ip,choice),()=>false,Health.Limit));
            if(IsDisposed)return;
            result.Text=Health.Host(choice)+"    /    "+Health.Describe(value);
            result.ForeColor=value==Signal.Reachable?Green:Red;
            target.Enabled=probe.Enabled=true;
        };
    }
}
#endif
}
