using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RouteDeckLive {
internal static class SwitchTools {
    internal static bool Trusted(Change job,Profiles saved,bool repair){
        if(repair||saved==null||saved.adapter!=job.before.guid)return false;
        try{
            job.before.Verify(saved.direct);job.before.Verify(saved.split);
            return !saved.direct.Same(saved.split)&&job.target.Same(job.direct?saved.direct:saved.split);
        }catch{return false;}
    }
    internal static bool IsTray(string[] args){return args.Length==1&&args[0]=="--tray";}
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
    internal const int InternationalBudgetMs=10800;
    internal const string GeoPrimary="api.ip.sb", GeoBackup="ipwho.is";
    internal const string Sources=Domestic+"（备用 "+DomesticBackup+"）及 "+GeoPrimary+"（依次备用 "+GeoBackup+"、"+International+"、"+InternationalBackup+"）";
    internal sealed class ExitResult {
        internal readonly string Host,Address,Failure,Previous,Location,Isp;
        internal ExitResult(string host,string address,string failure,string previous=null,string location=null,string isp=null){
            Host=host;Address=address;Failure=failure;Previous=previous;Location=location;Isp=isp;
        }
        internal bool Ok { get{return Address!=null;} }
        internal string Display { get{return Host+"   "+(Address??Failure);} }
        internal string Status { get{return (Previous??"")+Host+" "+(Ok?"成功":Failure);} }
    }
    // Strict JSON grammar, bounded depth. Never instantiate types from response metadata.
    sealed class GeoJson {
        readonly string text;
        int pos;
        static readonly Regex Token=new Regex(@"\G(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)");
        static readonly Regex Quoted=new Regex(@"\G""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""");
        readonly System.Web.Script.Serialization.JavaScriptSerializer json=new System.Web.Script.Serialization.JavaScriptSerializer();
        internal GeoJson(string raw){text=raw;}
        void Space(){while(pos<text.Length&&" \t\r\n".IndexOf(text[pos])>=0)pos++;}
        bool Eat(char c){Space();if(pos>=text.Length||text[pos]!=c)return false;pos++;return true;}
        string ReadString(){
            Space();var m=Quoted.Match(text,pos);
            if(!m.Success)throw new InvalidDataException();
            pos+=m.Length;return json.Deserialize<string>(m.Value);
        }
        object Value(int depth){
            if(depth>12)throw new InvalidDataException();
            if(Eat('{')){
                var obj=new Dictionary<string,object>(StringComparer.Ordinal);
                if(!Eat('}')){
                    do{
                        var key=ReadString();
                        if(!Eat(':')||obj.ContainsKey(key))throw new InvalidDataException();
                        obj.Add(key,Value(depth+1));
                    }while(Eat(','));
                    if(!Eat('}'))throw new InvalidDataException();
                }
                return obj;
            }
            if(Eat('[')){
                if(!Eat(']')){
                    do{Value(depth+1);}while(Eat(','));
                    if(!Eat(']'))throw new InvalidDataException();
                }
                return new object();
            }
            if(pos<text.Length&&text[pos]=='"')return ReadString();
            var m=Token.Match(text,pos);
            if(!m.Success)throw new InvalidDataException();
            pos+=m.Length;
            if(m.Value=="null")return null;
            return (object)(m.Value=="true");
        }
        internal Dictionary<string,object> Read(){
            var obj=Value(0) as Dictionary<string,object>;Space();
            if(obj==null||pos!=text.Length)throw new InvalidDataException();
            return obj;
        }
    }
    static string NormalizeField(string text){
        if(text==null)return null;
        if(Regex.IsMatch(text,@"[\p{C}\p{Zl}\p{Zp}<>""]|(?:[0-9]{1,3}\.){3}[0-9]{1,3}"))
            throw new InvalidDataException();
        return Regex.Replace(text.Trim()," +"," ");
    }
    static string SafeField(string text){
        // Validate the whole value before clipping. Invalid suffixes must not disappear.
        var clean=NormalizeField(text);
        return clean!=null&&clean.Length>64?clean.Substring(0,64).TrimEnd():clean;
    }
    static string Field(Dictionary<string,object> obj,string key){
        object raw;
        if(!obj.TryGetValue(key,out raw)||raw==null)return null;
        if(!(raw is string))throw new InvalidDataException();
        return SafeField((string)raw);
    }
    static bool Geo(string host){return host==GeoPrimary||host==GeoBackup;}
    internal static ExitResult ParseResponse(string host,string raw,string media){
        return ParseBody(host,raw,media,PublicAddress);
    }
    // The delegate lets offline checks use documentation addresses without changing PublicAddress.
    internal static ExitResult ParseBody(string host,string raw,string media,Func<string,string> validate){
        var bad=new ExitResult(host,null,"响应无效");
        try{
            int limit=Geo(host)?4096:512;
            if(String.IsNullOrEmpty(raw)||raw.Length>limit||new UTF8Encoding(false,true).GetByteCount(raw)>limit)return bad;
            string address=null,location=null,isp=null;
            if(Geo(host)){
                if(!String.Equals((media??"").Split(';')[0].Trim(),"application/json",StringComparison.OrdinalIgnoreCase))return bad;
                var obj=new GeoJson(raw).Read();
                object value;
                if((host==GeoBackup||obj.ContainsKey("success"))&&(!obj.TryGetValue("success",out value)||!Object.Equals(value,true)))return bad;
                address=obj["ip"] as string;
                var country=Field(obj,"country");var city=Field(obj,"city");
                if(String.IsNullOrEmpty(country))return bad;
                location=SafeField(country+(!String.IsNullOrEmpty(city)&&country!=city?" · "+city:""));
                if(host==GeoPrimary){
                    isp=Field(obj,"isp");
                    if(String.IsNullOrEmpty(isp))isp=Field(obj,"organization");
                }else if(obj.TryGetValue("connection",out value)&&value!=null){
                    var connection=value as Dictionary<string,object>;
                    if(connection==null)return bad;
                    isp=Field(connection,"isp");
                }
            }else if(host==Domestic){
                var match=Regex.Match(raw.TrimEnd('\r','\n'),@"\A当前[ \t]+IP[：:][ \t]*([0-9.]{7,15})[ \t]+来自于[：:](.*)\z");
                if(!match.Success)return bad;
                address=match.Groups[1].Value;
                var region=NormalizeField(match.Groups[2].Value);
                if(String.IsNullOrEmpty(region))return bad;
                int last=region.LastIndexOf(' ');
                if(last==region.IndexOf(' ')&&!Regex.IsMatch(region,@"(电信|移动|联通|宽带|网络|教育网|运营商|ISP)$"))last=-1;
                location=SafeField(last<0?region:region.Substring(0,last));
                if(last>=0)isp=SafeField(region.Substring(last+1));
            }else if(host==DomesticBackup||host==International||host==InternationalBackup)address=raw.TrimEnd('\r','\n');
            if(!Addr.Valid(address)||validate(address)!=address)return bad;
            return new ExitResult(host,address,null,null,location,isp);
        }catch{return bad;}
    }
    internal static string ParseExit(string host,string raw){return ParseResponse(host,raw,"application/json").Address;}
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
        var request=(HttpWebRequest)WebRequest.Create("https://"+host+(host==GeoPrimary?"/geoip":"/"));
        request.Proxy=null;
        if(Geo(host))request.Accept="application/json";
        request.KeepAlive=false;
        request.AllowAutoRedirect=false;
        request.UseDefaultCredentials=false;
        request.Timeout=request.ReadWriteTimeout=limit;
        request.ConnectionGroupName=Guid.NewGuid().ToString("N");
        request.UserAgent="Sinan/0.39.0";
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
                        int cap=Geo(host)?4096:512;
                        if(response.ContentLength>cap)return new ExitResult(host,null,"响应过长");
                        using(var stream=response.GetResponseStream()){
                            var buf=new byte[cap+1];
                            int n=0,count;
                            while(n<buf.Length&&(count=await stream.ReadAsync(buf,n,buf.Length-n,timeout.Token).ConfigureAwait(false))>0)n+=count;
                            if(n>cap)return new ExitResult(host,null,"响应过长");
                            return ParseResponse(host,new UTF8Encoding(false,true).GetString(buf,0,n),response.ContentType);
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
        var hosts=abroad?new[]{GeoPrimary,GeoBackup,International,InternationalBackup}:new[]{Domestic,DomesticBackup};
        var result=new ExitResult(hosts[0],null,"已取消");
        string previous=null;
        foreach(string host in hosts){
            if(stop.IsCancellationRequested)break;
            var next=await fetch(host).ConfigureAwait(false);
            result=new ExitResult(host,next.Address,next.Failure,previous,next.Location,next.Isp);
            if(result.Ok)break;
            previous=result.Status+"，备用 ";
        }
        return result;
    }
    internal static async Task<ExitResult[]> CheckedExits(State expected,System.Threading.CancellationToken stop,
        Func<bool,Task<ExitResult>> fetch,Func<State> read){
        if(stop.IsCancellationRequested)return null;
        var results=await Task.WhenAll(fetch(false),fetch(true)).ConfigureAwait(false);
        if(stop.IsCancellationRequested)return null;
        var actual=await Task.Run(read,stop).ConfigureAwait(false);
        return !stop.IsCancellationRequested&&expected.Same(actual)?results:null;
    }
    internal static async Task<ExitResult> Exit(string local,bool international,System.Threading.CancellationToken stop=default(System.Threading.CancellationToken)){
        string host=international?GeoPrimary:Domestic;
        if(!Addr.Valid(local))return new ExitResult(host,null,"接口不可用");
        if(stop.IsCancellationRequested)return new ExitResult(host,null,"已取消");
        try{
            using(var budget=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(stop)){
                var token=budget.Token;
                var query=Task.Run(()=>Lookup(international,h=>Fetch(local,h,token),token));
                if(await Task.WhenAny(query,Task.Delay(international?InternationalBudgetMs:5600,stop)).ConfigureAwait(false)==query)return await query.ConfigureAwait(false);
                budget.Cancel();
                Observe(query);
                return new ExitResult(host,null,"超时");
            }
        }catch{return new ExitResult(host,null,"查询失败");}
    }
    static async void Observe(Task work){try{await work.ConfigureAwait(false);}catch{}}
}
}
