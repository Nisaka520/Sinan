using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Globalization;
using System.Threading;
using System.Diagnostics;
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
    internal const string Domestic="myip4.ipip.net",DomesticGeo="ip.useragentinfo.com",DomesticBackup="4.ipw.cn";
    internal const string GeoPrimary="api-ipv4.ip.sb",GeoBackup="ipwho.is",GeoInfo="ipinfo.io";
    internal const string International="api4.ipify.org",InternationalBackup="checkip.amazonaws.com";
    internal const int SiteTimeoutMs=4000,DomesticBudgetMs=3*SiteTimeoutMs+500,InternationalBudgetMs=5*SiteTimeoutMs+500;
    static readonly string[] HomeSites={Domestic,DomesticGeo,DomesticBackup};
    static readonly string[] AwaySites={GeoPrimary,GeoBackup,GeoInfo,International,InternationalBackup};
    internal static readonly string Sources=String.Join("、",HomeSites)+" 及 "+String.Join("、",AwaySites);
    internal sealed class ExitResult {
        internal readonly string Host,Address,Failure,Previous,Location,Isp;
        internal readonly int Milliseconds;
        internal ExitResult(string host,string address,string failure,string previous=null,string location=null,string isp=null,int ms=0){
            Host=host;Address=address;Failure=failure;Previous=previous;Location=location;Isp=isp;Milliseconds=ms;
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
    static bool Geo(string host){return host==DomesticGeo||host==GeoPrimary||host==GeoBackup||host==GeoInfo;}
    internal static ExitResult ParseResponse(string host,string raw,string media){
        return ParseBody(host,raw,media,PublicAddress);
    }
    // The delegate lets offline checks use documentation addresses without changing PublicAddress.
    internal static ExitResult ParseBody(string host,string raw,string media,Func<string,string> validate){
        var bad=new ExitResult(host,null,"响应无效");
        try{
            int limit=BodyLimit(host);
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
                var province=host==DomesticGeo?Field(obj,"province"):null;
                location=SafeField(String.Join(" · ",new[]{country,province,city}.Where(s=>!String.IsNullOrEmpty(s)).Distinct()));
                if(host==GeoPrimary||host==DomesticGeo){
                    isp=Field(obj,"isp");
                    if(host==GeoPrimary&&String.IsNullOrEmpty(isp))isp=Field(obj,"organization");
                }else if(host==GeoInfo){
                    string org=obj.TryGetValue("org",out value)&&value!=null?(string)value:null;
                    if(org!=null)isp=SafeField(Regex.Replace(NormalizeField(org),@"\AAS[0-9]+ ",""));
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
    // Framing and body limits are independent. Read only one response on a fresh socket.
    const int HeaderLimit=8192,JsonLimit=8192,TextLimit=512;
    static int BodyLimit(string host){return Geo(host)?JsonLimit:TextLimit;}
    static string Line(Stream input,ref int left){
        var line=new StringBuilder();
        while(left>0){
            int ch=input.ReadByte();left--;
            if(ch=='\r'&&left>0&&input.ReadByte()=='\n'){left--;return line.ToString();}
            if(ch<32&&ch!='\t'||ch>126)throw new InvalidDataException();
            line.Append((char)ch);
        }
        throw new InvalidDataException();
    }
    static void Exact(Stream input,byte[] buffer,int offset,int size){
        while(size>0){
            int count=input.Read(buffer,offset,size);
            if(count==0)throw new InvalidDataException();
            offset+=count;size-=count;
        }
    }
    static string Header(string line,out string value){
        int pos=line.IndexOf(':');
        if(pos<=0||!Regex.IsMatch(line.Substring(0,pos),@"\A[!#$%&'*+\-.^_~|0-9a-zA-Z\x60]+\z"))
            throw new InvalidDataException();
        value=line.Substring(pos+1).Trim(' ','\t');
        return line.Substring(0,pos).ToLowerInvariant();
    }
    internal static ExitResult DecodeHttp(Stream input,string host,Func<string,string> validate){
        var bad=new ExitResult(host,null,"响应无效");
        var large=new ExitResult(host,null,"响应过长");
        try{
            int left=HeaderLimit,cap=BodyLimit(host),length=-1;
            string status=Line(input,ref left);
            var match=Regex.Match(status,@"\AHTTP/1\.1 ([1-5][0-9]{2}) [\x20-\x7e]*\z");
            if(!match.Success)return bad;
            if(match.Groups[1].Value!="200")return new ExitResult(host,null,"HTTP "+match.Groups[1].Value);
            string media=null,line,value;
            bool chunked=false,encoded=false;
            while((line=Line(input,ref left)).Length!=0){
                switch(Header(line,out value)){
                    case "content-length":
                        if(chunked||length>=0||!Regex.IsMatch(value,@"\A[0-9]+\z"))return bad;
                        if(!Int32.TryParse(value,out length)||length>cap)return large;
                        break;
                    case "transfer-encoding":
                        if(chunked||length>=0||!String.Equals(value,"chunked",StringComparison.OrdinalIgnoreCase))return bad;
                        chunked=true;break;
                    case "content-type":
                        if(media!=null)return bad;
                        media=value;break;
                    case "content-encoding":
                        if(encoded||!String.Equals(value,"identity",StringComparison.OrdinalIgnoreCase))return bad;
                        encoded=true;break;
                }
            }
            var bytes=new byte[cap+1];
            int count=0;
            if(chunked){
                // Also bound framing overhead, even for many tiny chunks.
                int framing=HeaderLimit;
                while(true){
                    string size=Line(input,ref framing);
                    int n;
                    if(!Regex.IsMatch(size,@"\A[0-9a-fA-F]{1,8}\z")||
                       !Int32.TryParse(size,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n)||n<0)return bad;
                    if(n==0){
                        while((line=Line(input,ref left)).Length!=0){
                            switch(Header(line,out value)){
                                case "content-length":case "transfer-encoding":case "content-type":case "content-encoding":return bad;
                            }
                        }
                        break;
                    }
                    if(n>cap-count)return large;
                    Exact(input,bytes,count,n);count+=n;
                    if(Line(input,ref framing).Length!=0)return bad;
                }
            }else if(length>=0){
                Exact(input,bytes,0,length);count=length;
            }else{
                int n;
                while((n=input.Read(bytes,count,bytes.Length-count))!=0){
                    count+=n;if(count>cap)return large;
                }
            }
            string text=new UTF8Encoding(false,true).GetString(bytes,0,count);
            return ParseBody(host,text,media,validate);
        }catch(InvalidDataException){return bad;}
        catch(DecoderFallbackException){return new ExitResult(host,null,"编码无效");}
    }
    internal static string RequestFor(string host){
        string path=host==GeoPrimary?"/geoip":host==GeoBackup?"/?lang=zh-CN":
            host==DomesticGeo||host==GeoInfo?"/json":"/";
        return "GET "+path+" HTTP/1.1\r\nHost: "+host+"\r\nConnection: close\r\n"+
            "Accept: application/json\r\nAccept-Encoding: identity\r\nUser-Agent: Sinan/1.0.1\r\n\r\n";
    }
    static ExitResult Exchange(Stream stream,string host,Func<string,string> validate){
        var request=Encoding.ASCII.GetBytes(RequestFor(host));
        stream.Write(request,0,request.Length);
        stream.Flush();
        using(var buffered=new BufferedStream(stream,2048))return DecodeHttp(buffered,host,validate);
    }
    internal static IPAddress[] IPv4Only(IPAddress[] records){
        return records.Where(x=>x.AddressFamily==AddressFamily.InterNetwork).Distinct().ToArray();
    }
    // One token covers resolution, connection, handshake and both directions of I/O.
    static async Task<ExitResult> Timed(string host,int ms,CancellationToken stop,Func<CancellationToken,Task<ExitResult>> start){
        using(var timer=CancellationTokenSource.CreateLinkedTokenSource(stop)){
            timer.CancelAfter(ms);
            var token=timer.Token;
            var expired=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(token.Register(()=>expired.TrySetResult(true))){
                if(!token.IsCancellationRequested){
                    Task<ExitResult> work=Task.Run(()=>start(token),token);
                    if(await Task.WhenAny(work,expired.Task).ConfigureAwait(false)==work&&!token.IsCancellationRequested){
                        try{return await work.ConfigureAwait(false);}
                        catch(Exception){if(!token.IsCancellationRequested)return new ExitResult(host,null,"连接失败");}
                    }
                    Observe(work);
                }
                return new ExitResult(host,null,stop.IsCancellationRequested?"已取消":"超时");
            }
        }
    }
    static ExitResult Connect(IPAddress local,IPAddress[] remote,string host,CancellationToken token,
                              Func<NetworkStream,ExitResult> exchange,int port){
        foreach(var address in remote){
            token.ThrowIfCancellationRequested();
            using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp))
            using(token.Register(socket.Dispose)){
                try{
                    socket.Bind(new IPEndPoint(local,0));
                    socket.Connect(new IPEndPoint(address,port));
                }catch(SocketException){continue;}
                using(var stream=new NetworkStream(socket,false))return exchange(stream);
            }
        }
        return new ExitResult(host,null,"连接失败");
    }
    static Task<ExitResult> Fetch(string local,string host,CancellationToken stop){
        return Timed(host,SiteTimeoutMs,stop,async token=>{
            IPAddress[] addresses;
            try{
                token.ThrowIfCancellationRequested();
                addresses=IPv4Only(await Dns.GetHostAddressesAsync(host).ConfigureAwait(false));
            }catch(SocketException){return new ExitResult(host,null,"域名解析失败");}
            // Framework DNS cannot be interrupted. A late result must never open a socket.
            token.ThrowIfCancellationRequested();
            if(addresses.Length==0)return new ExitResult(host,null,"域名解析失败");
            return Connect(IPAddress.Parse(local),addresses,host,token,stream=>{
                using(var tls=new SslStream(stream,false)){
                    try{tls.AuthenticateAsClient(host,null,SslProtocols.Tls12,true);}
                    catch(AuthenticationException){return new ExitResult(host,null,"TLS 失败");}
                    catch(IOException){return new ExitResult(host,null,"TLS 失败");}
                    token.ThrowIfCancellationRequested();
                    return Exchange(tls,host,PublicAddress);
                }
            },443);
        });
    }
#if EXIT_TEST
    // Only the offline test binaries can use a plaintext loopback fixture.
    internal static Task<ExitResult> Loopback(int port,int ms,CancellationToken stop){
        return Timed(International,ms,stop,token=>Task.FromResult(
            Connect(IPAddress.Loopback,new[]{IPAddress.Loopback},International,token,
                stream=>Exchange(stream,International,x=>x=="192.0.2.86"?x:null),port)));
    }
#endif
    internal static async Task<ExitResult> Lookup(bool abroad,Func<string,Task<ExitResult>> fetch,System.Threading.CancellationToken stop){
        var watch=Stopwatch.StartNew();
        var hosts=abroad?AwaySites:HomeSites;
        var result=new ExitResult(hosts[0],null,"已取消");
        string previous=null;
        foreach(string host in hosts){
            if(stop.IsCancellationRequested)break;
            var next=await fetch(host).ConfigureAwait(false);
            result=new ExitResult(host,next.Address,next.Failure,previous,next.Location,next.Isp,(int)watch.ElapsedMilliseconds);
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
    internal static async Task<ExitResult> Exit(string local,bool international,CancellationToken stop=default(CancellationToken)){
        string host=international?GeoPrimary:Domestic;
        if(!Addr.Valid(local))return new ExitResult(host,null,"接口不可用");
        int limit=international?InternationalBudgetMs:DomesticBudgetMs;
        var watch=Stopwatch.StartNew();
        using(var budget=CancellationTokenSource.CreateLinkedTokenSource(stop)){
            budget.CancelAfter(limit);
            var result=await Lookup(international,h=>Fetch(local,h,budget.Token),budget.Token).ConfigureAwait(false);
            if(!budget.IsCancellationRequested)return result;
            return new ExitResult(result.Host,null,stop.IsCancellationRequested?"已取消":"超时",result.Previous,null,null,(int)watch.ElapsedMilliseconds);
        }
    }
    static async void Observe(Task work){try{await work.ConfigureAwait(false);}catch{}}
}
}
