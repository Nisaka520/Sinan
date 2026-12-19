using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal static class SwitchTools {
    internal static int Shortcut(string[] args){
        if(args.Length==0)return -1;
        if(args.Length==1&&args[0]=="--review-direct")return 0;
        if(args.Length==1&&args[0]=="--review-split")return 1;
        return -2;
    }
    internal static Profiles Legacy(State state,string file){
        var info=new FileInfo(file);
        if(!info.Exists||info.Length>256000||(info.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("未找到可读取的旧版方案，请手动导入。");
        return LegacyText(state,File.ReadAllText(file));
    }
    internal static Profiles LegacyText(State state,string source){
        if(state==null||state.Problem()!=null||source.Length>256000)
            throw new InvalidDataException("当前网卡不支持自动识别。");
        foreach(string key in new[]{"STATIC_IP","GW_DIRECT","GW_PROXY"}){
            if(System.Text.RegularExpressions.Regex.Matches(source,@"(?m)^\s*const\s+string\s+"+key+@"\s*=").Count!=1)
                throw new InvalidDataException("旧版地址常量缺失或重复，请手动核对。");
        }
        var profiles=Vault.Import(state,source);
        if(profiles.direct.Same(profiles.split)||(!state.Current().Same(profiles.direct)&&!state.Current().Same(profiles.split)))
            throw new InvalidDataException("旧版方案与当前路径不匹配，请手动核对。");
        return profiles;
    }
    internal static bool DirectTarget(Plan target,Plan direct){
        return direct!=null&&target.Same(direct);
    }
    internal static Signal Guard(bool before,bool direct,Func<Signal> domestic,Func<Signal> service){
        var local=domestic();
        if(local!=Signal.Reachable||before||direct)return local;
        return service();
    }
    internal static string PublicAddress(string raw){
        if(String.IsNullOrWhiteSpace(raw))return null;
        var text=raw.Trim();
        if(!Addr.Valid(text))return null;
        var b=IPAddress.Parse(text).GetAddressBytes();
        if(b[0]==10||b[0]==100&&b[1]>=64&&b[1]<=127||b[0]==169&&b[1]==254||
            b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&(b[1]==168||b[1]==0&&b[2]<=2)||
            b[0]==198&&(b[1]==18||b[1]==19||b[1]==51&&b[2]==100)||b[0]==203&&b[1]==0&&b[2]==113)return null;
        return text;
    }
    internal const string Domestic="myip4.ipip.net", DomesticBackup="4.ipw.cn";
    internal const string International="api.ipify.org", InternationalBackup="checkip.amazonaws.com";
    internal const string Sources=Domestic+"、"+International+"（失败时分别尝试 "+DomesticBackup+"、"+InternationalBackup+"）";
    internal sealed class ExitResult {
        internal readonly string Host,Address,Failure,Previous;
        internal ExitResult(string host,string address,string failure,string previous=null){
            Host=host;Address=address;Failure=failure;Previous=previous;
        }
        internal bool Ok { get{return Address!=null;} }
        internal string Display { get{return Host+"   "+(Address??Failure);} }
        internal string Status { get{return (Previous??"")+Host+" "+(Ok?"成功":Failure);} }
    }
    internal static string ParseExit(string host,string raw){
        if(String.IsNullOrEmpty(raw)||raw.Length>512)return null;
        if(host==Domestic){
            // The IPv4 endpoint appends a location. Accept only its fixed first field.
            var match=System.Text.RegularExpressions.Regex.Match(raw.Trim(),
                @"\A当前[ \t]+IP[：:][ \t]*([0-9.]{7,15})[ \t]+来自于[：:][^<>\r\n\x00]*\z");
            if(!match.Success||System.Text.RegularExpressions.Regex.IsMatch(raw.Trim().Substring(match.Groups[1].Index+match.Groups[1].Length),@"\d+\.\d+\.\d+\.\d+"))return null;
            return PublicAddress(match.Groups[1].Value);
        }
        return host==DomesticBackup||host==International||host==InternationalBackup?PublicAddress(raw):null;
    }
    static string Failure(WebException e){
        switch(e.Status){
            case WebExceptionStatus.Timeout:case WebExceptionStatus.RequestCanceled:return "超时";
            case WebExceptionStatus.NameResolutionFailure:return "域名解析失败";
            case WebExceptionStatus.TrustFailure:case WebExceptionStatus.SecureChannelFailure:return "TLS 失败";
            default:return "连接失败";
        }
    }
    static async Task<ExitResult> Fetch(string local,string host,System.Threading.CancellationToken stop){
        const int limit=2600;
        var request=(HttpWebRequest)WebRequest.Create("https://"+host+"/");
        request.Proxy=null;
        request.KeepAlive=false;
        request.AllowAutoRedirect=false;
        request.UseDefaultCredentials=false;
        request.Timeout=request.ReadWriteTimeout=limit;
        request.ConnectionGroupName=Guid.NewGuid().ToString("N");
        request.UserAgent="Sinan/0.36.1";
        var point=request.ServicePoint;
        var prior=point.BindIPEndPointDelegate;
        point.BindIPEndPointDelegate=delegate(ServicePoint _,IPEndPoint remote,int retry){
            if(remote.AddressFamily!=AddressFamily.InterNetwork||retry>0)throw new InvalidOperationException();
            return new IPEndPoint(IPAddress.Parse(local),0);
        };
        try{
            using(var timeout=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(stop)){
                timeout.CancelAfter(limit);
                using(timeout.Token.Register(request.Abort)){
                    using(var response=(HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false)){
                        if(response.StatusCode!=HttpStatusCode.OK)return new ExitResult(host,null,"HTTP "+(int)response.StatusCode);
                        if(response.ContentLength>512)return new ExitResult(host,null,"响应过长");
                        using(var stream=response.GetResponseStream()){
                            var buf=new byte[513];
                            int n=0,count;
                            while(n<buf.Length&&(count=await stream.ReadAsync(buf,n,buf.Length-n,timeout.Token).ConfigureAwait(false))>0)n+=count;
                            if(n>512)return new ExitResult(host,null,"响应过长");
                            var address=ParseExit(host,new UTF8Encoding(false,true).GetString(buf,0,n));
                            return new ExitResult(host,address,address==null?"响应无效":null);
                        }
                    }
                }
            }
        }catch(WebException e){
            using(var r=e.Response as HttpWebResponse)
                return new ExitResult(host,null,r==null?Failure(e):"HTTP "+(int)r.StatusCode);
        }catch(OperationCanceledException){return new ExitResult(host,null,"超时");}
        catch(DecoderFallbackException){return new ExitResult(host,null,"编码无效");}
        catch{return new ExitResult(host,null,"查询失败");}
        finally{point.BindIPEndPointDelegate=prior;point.CloseConnectionGroup(request.ConnectionGroupName);}
    }
    internal static async Task<ExitResult> Lookup(bool abroad,Func<string,Task<ExitResult>> fetch,System.Threading.CancellationToken stop){
        string primary=abroad?International:Domestic;
        if(stop.IsCancellationRequested)return new ExitResult(primary,null,"已取消");
        var first=await fetch(primary).ConfigureAwait(false);
        if(first.Ok||stop.IsCancellationRequested)return first;
        var second=await fetch(abroad?InternationalBackup:DomesticBackup).ConfigureAwait(false);
        return new ExitResult(second.Host,second.Address,second.Failure,first.Status+"，备用 ");
    }
    internal static async Task<ExitResult> Exit(string local,bool international,System.Threading.CancellationToken stop=default(System.Threading.CancellationToken)){
        string host=international?International:Domestic;
        if(!Addr.Valid(local))return new ExitResult(host,null,"接口不可用");
        if(stop.IsCancellationRequested)return new ExitResult(host,null,"已取消");
        try{
            using(var budget=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(stop)){
                var token=budget.Token;
                var query=Task.Run(()=>Lookup(international,h=>Fetch(local,h,token),token));
                if(await Task.WhenAny(query,Task.Delay(5600,stop)).ConfigureAwait(false)==query)return await query.ConfigureAwait(false);
                budget.Cancel();
                Observe(query);
                return new ExitResult(host,null,"超时");
            }
        }catch{return new ExitResult(host,null,"查询失败");}
    }
    static async void Observe(Task work){try{await work.ConfigureAwait(false);}catch{}}
}
}
