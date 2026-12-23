using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
namespace RouteDeckLive {
class Fake : IAdapter,IDnsCache {
    public int flushes;
    public bool flushError;
    public void Flush(){
        flushes++;
        if(flushError)throw new InvalidOperationException("simulated cache fault");
    }
    public State value=Fixture();
    public int writes,inject=0;
    public bool separate;
    public Action<string> afterWrite=null;
    public List<string> log=new List<string>();
    // Exercise the same independent mutations in normal, manual and cold recovery.
    // Change v6Dns at the same time so an overly broad exemption cannot hide a conflict.
    internal static Dictionary<string,Action<State>> Conflicts(){
        return new Dictionary<string,Action<State>>{
            {"guid",s=>s.guid=Guid.NewGuid().ToString()}, {"ip",s=>s.ip="192.0.2.58"},
            {"prefix",s=>s.prefix=25}, {"extra address",s=>s.addressCount++},
            {"DHCP",s=>s.manual=false}, {"virtual",s=>s.hardware=false},
            {"active gateway",s=>s.active[0].gateway="192.0.2.222"},
            {"persistent gateway",s=>s.saved[0].gateway="192.0.2.222"},
            {"active metric",s=>s.active[0].metric++}, {"persistent metric",s=>s.saved[0].metric++},
            {"published",s=>s.saved[0].published=true}, {"other route",s=>s.otherRoutes++},
            {"split route",s=>s.splitDefault=true}, {"lifetime",s=>s.unmanagedLifetime=true},
            {"dynamic DNS",s=>s.staticDns=false}, {"registration",s=>s.registration="none"},
            {"foreign DNS",s=>s.dns=new[]{"192.0.2.222"}},
            {"extra DNS",s=>s.dns=s.dns.Concat(new[]{"192.0.2.222"}).ToArray()},
            {"IPv6 gateway",s=>s.v6Gateway=new[]{"fe80::abc"}}
        };
    }
    public static State Fixture(){
        var route=new Route{gateway="192.0.2.1",metric=1};
        return new State{guid="8a4c2b10-9f11-4e2a-9b01-000000008f3a",index=8,ip="192.0.2.57",prefix=24,addressCount=1,manual=true,hardware=true,
          staticDns=true,connected=true,registration="primary",active=new[]{route},saved=new[]{route},dns=new[]{"192.0.2.1","192.0.2.2"},
          v6Dns=new[]{"2001:db8::1"},v6Gateway=new[]{"fe80::1"}};
    }
    public State Read(int index){
        var js=new JavaScriptSerializer();
        return js.Deserialize<State>(js.Serialize(value));
    }
    void RequireIndex(int index){
        if(index!=value.index)throw new InvalidOperationException("Write targeted a different interface");
    }
    void Change(string action){
        log.Add(action);
        if(afterWrite!=null)afterWrite(action);
        if(++writes==inject)throw new InvalidOperationException("Simulated partial write");
    }
    public void Add(int i,string gw,int metric,bool activeOnly){
        RequireIndex(i);
        var next=new Route{gateway=gw,metric=metric};
        if(!activeOnly)value.saved=value.saved.Concat(new[]{next}).ToArray();
        if((activeOnly||!separate)&&!value.active.Any(r=>r.gateway==gw))value.active=value.active.Concat(new[]{next}).ToArray();
        Change(activeOnly?"activate":"add");
    }
    public void Remove(int i,string gw){
        RequireIndex(i);
        value.active=value.active.Where(r=>r.gateway!=gw).ToArray();
        value.saved=value.saved.Where(r=>r.gateway!=gw).ToArray();
        if(!value.active.Any())throw new Exception("removed last route");
        Change("remove");
    }
    public void SetDns(int i,string dns,string reg){RequireIndex(i);value.dns=new[]{dns};Change("dns");}
    public void AppendDns(int i,string dns,int pos){RequireIndex(i);value.dns=value.dns.Concat(new[]{dns}).ToArray();Change("append");}
}
class Checks{
    internal const string StatusFixture="kernel=6.1.0-28-amd64\nuptime=1128800\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\n";
    static LinuxSnapshot SimulatedQuery(string mode,int ms){
        return HostProbe.Exchange(new ProcessStartInfo(Application.ExecutablePath,"--linux-fixture "+mode),ms);
    }
#if EXIT_TEST
    static void ExitLoopback(int status,bool slow,bool cancel){
        var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        listener.Start();
        try{
            using(var stop=new CancellationTokenSource()){
                var server=Task.Run(async ()=>{
                    using(var peer=await listener.AcceptTcpClientAsync())
                    using(var stream=peer.GetStream())
                    using(var input=new StreamReader(stream,Encoding.ASCII)){
                        string line,headers="";
                        while(!String.IsNullOrEmpty(line=await input.ReadLineAsync()))headers+=line+"\r\n";
                        var reply=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" Test\r\nContent-Length: 10\r\n"+
                            (status==302?"Location: /next\r\n":"")+"\r\n");
                        await stream.WriteAsync(reply,0,reply.Length);
                        if(cancel)stop.Cancel();
                        await Task.Delay(slow?450:45);
                        try{var data=Encoding.ASCII.GetBytes("192.0.2.86");await stream.WriteAsync(data,0,data.Length);}
                        catch(IOException){}
                        return headers+"\r\n"==SwitchTools.RequestFor(SwitchTools.International);
                    }
                });
                int port=((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                var watch=Stopwatch.StartNew();
                var result=SwitchTools.Lookup(true,async h=>{
                    var response=await SwitchTools.Loopback(port,slow?200:2500,stop.Token);
                    stop.Cancel(); // End the fixture chain after this one attempt.
                    return response;
                },stop.Token).GetAwaiter().GetResult();
                watch.Stop();
                Check(server.Wait(3000)&&server.Result&&!listener.Pending(),"IPv4 loopback request and no redirects");
                if(cancel)Check(result.Failure=="已取消"&&watch.ElapsedMilliseconds<2000,"external cancellation interrupts body");
                else if(slow)Check(result.Failure=="超时"&&result.Milliseconds>=120&&result.Milliseconds<1500,"deadline interrupts body");
                else if(status==302)Check(result.Failure=="HTTP 302","loopback redirect refusal");
                else Check(result.Ok&&result.Address=="192.0.2.86"&&result.Milliseconds>=25,"exit elapsed milliseconds");
            }
        }finally{listener.Stop();}
    }
#endif
    static void TestExitHttp(){
        const string ip="192.0.2.86",ok="HTTP/1.1 200 OK\r\n";
        Func<string,SwitchTools.ExitResult> parse=wire=>{
            using(var input=new MemoryStream(Encoding.UTF8.GetBytes(wire)))
                return SwitchTools.DecodeHttp(input,SwitchTools.International,x=>x==ip?x:null);
        };
        var both=SwitchTools.IPv4Only(new[]{System.Net.IPAddress.IPv6Loopback,System.Net.IPAddress.Loopback,System.Net.IPAddress.Loopback});
        Check(both.Length==1&&both[0].Equals(System.Net.IPAddress.Loopback)&&
            SwitchTools.IPv4Only(new[]{System.Net.IPAddress.IPv6Loopback}).Length==0,"AAAA excluded, duplicate A removed");
        Check(SwitchTools.RequestFor(SwitchTools.GeoBackup).StartsWith("GET /?lang=zh-CN HTTP/1.1\r\nHost: ipwho.is\r\n")&&
            SwitchTools.RequestFor(SwitchTools.GeoPrimary).StartsWith("GET /geoip ")&&
            SwitchTools.RequestFor(SwitchTools.GeoInfo).StartsWith("GET /json ")&&
            SwitchTools.RequestFor(SwitchTools.DomesticGeo).StartsWith("GET /json "),"fixed geo endpoints");
        var request=SwitchTools.RequestFor(SwitchTools.International);
        Check(request=="GET / HTTP/1.1\r\nHost: api4.ipify.org\r\nConnection: close\r\nAccept: application/json\r\nAccept-Encoding: identity\r\nUser-Agent: Sinan/1.0.1\r\n\r\n","exact request headers");
        Check(parse(ok+"Content-Length: 10\r\n\r\n"+ip).Ok&&parse(ok+"\r\n"+ip).Ok,"fixed length and connection close");
        string limit=ok+"X-Fill: ";
        limit+=new string('z',8192-limit.Length-4);
        Check(parse(limit+"\r\n\r\n"+ip).Ok&&!parse(limit+"Z\r\n\r\n"+ip).Ok,"8192 byte header boundary");
        const string chunks="Transfer-Encoding: chunked\r\n\r\n";
        Check(parse(ok+chunks+"4\r\n192.\r\n6\r\n0.2.86\r\n0\r\n\r\n").Ok,"multi-chunk body");
        Check(parse(ok+chunks+"A\r\n"+ip+"\r\n0\r\nX-End: yes\r\n\r\n").Ok,"hex size and safe trailer");
        foreach(var malformed in new[]{"Z","-1","FFFFFFFF","A\r\n"+ip,"A\r\n"+ip+"\r\n0\r\n","a\r\n"+ip+"\r\n0\r\nContent-Length: 0\r\n\r\n",
            "B\r\n"+ip+"\r\n0\r\n\r\n","a\r\n"+ip+"!\r\n0\r\n\r\n","201\r\n","5\r\n192.0\r\n1fc\r\n"})
            Check(!parse(ok+chunks+malformed).Ok,"bad chunk rejected");
        foreach(string header in new[]{"Content-Length: 11","Content-Length: +10","Content-Length: 10\r\nContent-Length: 10",
            "Content-Length: 10\r\nTransfer-Encoding: chunked","Transfer-Encoding: gzip","Content-Encoding: br"," Content-Length: 10",
            "X: "+new string('A',8192),"Content-Length : 10","X: a\0b","X: y\nY: x"})
            Check(!parse(ok+header+"\r\n\r\n"+ip).Ok,"bad HTTP framing");
        Check(!parse(ok+"Content-Length: 0\r\n\r\n").Ok,"empty fixed-length body");
        Check(parse(ok+"Content-Length: 513\r\n\r\n").Failure=="响应过长","text length refused before body");
        Check(parse("HTTP/1.1 403 Forbidden\r\n\r\n").Failure=="HTTP 403","explicit status");
        Check(!parse("HTTP/1.1 2000 OK\r\n\r\n"+ip).Ok,"invalid status");
#if EXIT_TEST
        ExitLoopback(200,false,false);ExitLoopback(302,false,false);
        ExitLoopback(200,true,false);ExitLoopback(200,false,true);
#endif
    }
    static void TestExitLookup(){
        int initial=count;
        TestExitHttp();
        const string local=SwitchTools.Domestic,primary=SwitchTools.GeoPrimary,backup=SwitchTools.GeoBackup;
        const string ip="192.0.2.86", json="application/json; charset=utf-8";
        const string sample=@"{""ip"":""192.0.2.86"",""country"":""日本"",""city"":""东京"",""organization"":""Example Transit""}";
        Func<string,string> mock=x=>x==ip?x:null;
        Func<string,string,SwitchTools.ExitResult> parse=(h,b)=>SwitchTools.ParseBody(h,b,json,mock);
        var home=parse(local,"当前 IP："+ip+"  来自于：中国 上海 示例宽带\n");
        Check(home.Address==ip&&home.Location=="中国 上海"&&home.Isp=="示例宽带","domestic region and provider");
        Check(parse(local,"当前 IP："+ip+" 来自于：中国 上海").Location=="中国 上海","no inferred carrier for region only");
        Check(parse(local,"当前 IP: "+ip+" 来自于: region").Location=="region","ASCII punctuation");
        foreach(var host in new[]{SwitchTools.DomesticBackup,SwitchTools.International,SwitchTools.InternationalBackup})
            Check(parse(host,ip+"\n").Address==ip&&parse(host,ip).Isp==null,"plain IP only");
        var geo=parse(primary,sample);
        Check(geo.Address==ip&&geo.Location=="日本 · 东京"&&geo.Isp=="Example Transit","geo organization");
        Check(parse(primary,sample.Replace("organization","isp")).Isp==geo.Isp,"geo ISP");
        var alternate=parse(backup,@"{""success"":true,""ip"":""192.0.2.86"",""country"":""日本"",""connection"":{""isp"":""Example""}}");
        Check(alternate.Isp=="Example"&&alternate.Location=="日本","nested ISP");
        Check(!SwitchTools.ParseResponse(primary,sample,json).Ok&&SwitchTools.ParseExit(local,"当前 IP："+ip+" 来自于：测试")==null,"production rejects documentation addresses");
        Check(!SwitchTools.ParseBody(primary,sample,"text/html",mock).Ok&&!parse(backup,sample).Ok,"JSON MIME and success required");
        var named=parse(primary,sample.Replace("日本","Cote d'Ivoire").Replace("东京","Xi'an").Replace("Example Transit","AT&T"));
        Check(named.Ok&&named.Location=="Cote d'Ivoire · Xi'an"&&named.Isp=="AT&T","punctuation in city, country and ISP");
        var wide="AT&T "+new String('x',90);
        var clipped=parse(primary,sample.Replace("东京",new String('城',90)).Replace("Example Transit",wide));
        Check(clipped.Address==ip&&clipped.Location=="日本 · "+new String('城',59)&&clipped.Isp==wide.Substring(0,64),"clip combined location and organization independently");
        var exact=new String('x',64);
        Check(parse(primary,sample.Replace("Example Transit",exact)).Isp==exact,"exactly 64 retained");
        var fallback=parse(backup,@"{""success"":true,""ip"":""192.0.2.86"",""country"":""Cote d'Ivoire"",""connection"":{""isp"":""ABC""}}".Replace("ABC",wide));
        Check(fallback.Address==ip&&fallback.Isp==wide.Substring(0,64),"clip nested ISP without fallback");
        var domestic=parse(local,"当前 IP："+ip+" 来自于：中国 Xi'an AT&T"+exact);
        Check(domestic.Ok&&domestic.Location=="中国 Xi'an"&&domestic.Isp=="AT&T"+new String('x',60),"split before clipping domestic carrier");
        Check(SwitchTools.InternationalBudgetMs>=5*4000&&SwitchTools.DomesticBudgetMs>=3*4000&&SwitchTools.SiteTimeoutMs==4000,"budgets cover full chains");
        var province=parse(SwitchTools.DomesticGeo,sample.Replace("日本","中国").Replace("东京","杭州").Replace("\"city\"","\"province\":\"浙江\",\"city\"").Replace("organization","isp"));
        Check(province.Location=="中国 · 浙江 · 杭州"&&province.Isp=="Example Transit","domestic JSON province city ISP");
        var org=sample.Replace("organization","org").Replace("Example Transit","AS13335 Cloudflare");
        Check(parse(SwitchTools.GeoInfo,org).Isp=="Cloudflare"&&parse(SwitchTools.GeoInfo,org.Replace("AS13335 ","")).Isp=="Cloudflare","ipinfo AS prefix");
        Check(!parse(SwitchTools.GeoInfo,org.Replace("Cloudflare","<tag>")).Ok,"invalid org");
        string chinese=sample.Insert(1,"\"success\":true,\"note\":\""+new String('测',1850)+"\",");
        Check(Encoding.UTF8.GetByteCount(chinese)>4096&&parse(backup,chinese).Location=="日本 · 东京"&&!parse(backup,chinese.Replace("true","false")).Ok,"4-8 KiB UTF8 and success required");
        string full=chinese.PadRight(chinese.Length+8192-Encoding.UTF8.GetByteCount(chinese));
        Check(parse(backup,full).Ok&&!parse(backup,full+" ").Ok,"8192 byte JSON boundary");
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nTransfer-Encoding: chunked\r\n\r\n2000\r\n"+full+"\r\n0\r\n\r\n")))
            Check(SwitchTools.DecodeHttp(stream,backup,mock).Ok,"8 KiB chunked UTF8 body");
        using(var stream=new MemoryStream(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 8193\r\n\r\n")))
            Check(SwitchTools.DecodeHttp(stream,backup,mock).Failure=="响应过长","JSON length refused before body");
        foreach(var value in new[]{"<script>",@"\u0022",@"abc\u0000",@"\u003Cscript\u003E",@"\u202e","192.0.2.86",wide+"<",wide+">",wide+@"\n",wide+"192.0.2.86",wide+@"\u2028",wide+@"\u0022"}){
            Check(!parse(primary,sample.Replace("东京",value)).Ok,"unsafe city");
            Check(!parse(primary,sample.Replace("Example Transit",value)).Ok,"unsafe provider");
        }
        foreach(var body in new[]{"",null,"<html>"+ip+"</html>",sample+sample,sample+"x",sample.Replace(ip,"192.0.2.87"),
            sample.Replace("日本",""),sample.Replace("city","country"),sample.Replace("日本",new String('x',8192)),
            sample.Replace("日本","日\n本"),sample.Replace("\"日本\"","[]"),sample.Replace("}",",}"),sample.Replace("}",",\"success\":false}")})
            Check(!parse(primary,body).Ok,"invalid JSON or geo payload");
        foreach(var body in new[]{"",null,"<html>"+ip+"</html>","当前 IP："+ip+"  来自于：测试 "+ip,"当前 IP："+ip+" 来自于：<b>",
                                  "当前 IP："+ip+" 来自于：测试\n"+ip,"当前 IP："+ip+" 来自于："+new String('x',512)}){
            Check(!parse(local,body).Ok,"reject malformed IPIP body");
            Check(!parse(SwitchTools.International,body).Ok,"reject malformed plain IPv4");
        }
        foreach(bool abroad in new[]{false,true}){
            var order=abroad?new[]{primary,backup,SwitchTools.GeoInfo,SwitchTools.International,SwitchTools.InternationalBackup}:new[]{local,SwitchTools.DomesticGeo,SwitchTools.DomesticBackup};
            for(int win=0;win<=order.Length;win++){
                var visited=new List<string>();
                var answer=SwitchTools.Lookup(abroad,h=>{
                    visited.Add(h);
                    return Task.FromResult(visited.Count==win+1?new SwitchTools.ExitResult(h,ip,null,null,"region","provider"):new SwitchTools.ExitResult(h,null,"超时"));
                },CancellationToken.None).GetAwaiter().GetResult();
                Check(visited.SequenceEqual(order.Take(win+1))&&answer.Ok==(win<order.Length),"fixed fallback order");
                Check(!answer.Status.Contains(ip)&&!answer.Status.Contains("region")&&answer.Status.Contains(order[0])&&
                    (!answer.Ok||answer.Location=="region"&&answer.Isp=="provider"&&answer.Display.Contains(ip)),"redacted status and location preserved");
            }
            using(var stop=new CancellationTokenSource()){
                int visits=0;
                var answer=SwitchTools.Lookup(abroad,h=>{visits++;stop.Cancel();return Task.FromResult(new SwitchTools.ExitResult(h,null,"超时"));},stop.Token).GetAwaiter().GetResult();
                Check(!answer.Ok&&visits==1,"cancel prevents second outbound request");
            }
        }
        int calls=0;
        var elapsed=SwitchTools.Lookup(false,async h=>{
            calls++;
            if(calls==1){await Task.Delay(60);return new SwitchTools.ExitResult(h,null,"超时");}
            return new SwitchTools.ExitResult(h,ip,null);
        },CancellationToken.None).GetAwaiter().GetResult();
        Check(calls==2&&elapsed.Host==SwitchTools.DomesticGeo&&elapsed.Milliseconds>=35,"cumulative timing includes failed site");
        Check(!SwitchTools.Exit("invalid",true).GetAwaiter().GetResult().Ok,"reject invalid local binding");
        Console.WriteLine("PASS "+(count-initial)+" exit checks");
    }
    sealed class MemoryStartup:IStartupStore {
        internal string value;
        internal bool ignoreWrites;
        public string Read(){return value;}
        public void Set(string command){if(!ignoreWrites)value=command;}
    }
    sealed class SessionFixture:ISwitchSession {
        internal Fake link=new Fake();
        internal Profiles profiles;
        internal Change pending,last;
        internal int response=ElevatedWorker.AutoKept,confirmations;
        internal bool skew;
        internal SwitchOutcome result;
        internal SwitchAction action;
        public SessionFixture(){
            profiles=new Profiles{adapter=link.value.guid,direct=link.value.Current(),split=Plan.Parse("192.0.2.50","192.0.2.50")};
        }
        public State Read(int index){return link.Read(index);}
        public int Resolve(string id){return id==link.value.guid?link.value.index:0;}
        public Profiles Saved(){return profiles;}
        public bool Pending {get{return pending!=null;}}
        public Change Snapshot(bool p){return p?pending:last;}
        public void Save(Change c,bool p){if(p)pending=c;else last=c;}
        public void Clear(bool p){if(p)pending=null;else last=null;}
        public int Confirm(Change job,bool repair){
            if(!Pending||!Vault.Matches(job,pending))throw new Exception("missing pending");
            confirmations++;
            var tx=new SwitchTransaction(job,link);
            if(repair)tx.Revert();
            else if(response==ElevatedWorker.AutoKept||response==ElevatedWorker.Kept)tx.Apply();
            if(skew)link.value.dns=new[]{"192.0.2.222"};
            return response;
        }
        public void Record(SwitchAction a,SwitchOutcome o,long elapsed){result=o;action=a;}
    }
    static void TestHeadless(){
        foreach(int i in new[]{0,1,2})
            Check(SwitchCode.Parse(new[]{SwitchCode.Argument(i)})==i,"closed switch action "+i);
        foreach(var args in new[]{new string[0],new[]{"--switch-direct","192.0.2.1"},new[]{"--switch-split "},
            new[]{"--tray"},new[]{"--review-direct"},new[]{"--switch-restore","extra"}})
            Check(SwitchCode.Parse(args)<0,"reject non-canonical switch command");
        var f=new SessionFixture();
        Check(DirectSwitch.Run(0,f)==SwitchCode.Already&&f.confirmations==0&&!f.Pending,"headless already applied");
        Check(DirectSwitch.Run(1,f)==SwitchCode.AutoKept&&f.last!=null&&!f.Pending&&f.result==SwitchOutcome.AutoKept,"headless saved split with history");
        f.response=ElevatedWorker.Kept;
        Check(DirectSwitch.Run(2,f)==SwitchCode.Kept&&f.last==null&&!f.Pending&&f.profiles.direct.Same(f.link.value.Current()),"headless last restore");
        DirectSwitch.Run(1,f);
        Check(DirectSwitch.Run(0,f)==SwitchCode.Kept&&f.action==SwitchAction.Direct,"headless saved direct");
        f=new SessionFixture();
        f.profiles=null;
        Check(DirectSwitch.Run(1,f)==SwitchCode.MissingProfiles&&f.confirmations==0&&!f.Pending,"headless missing profiles never elevates");
        Check(DirectSwitch.Run(2,f)==SwitchCode.NoSnapshot&&f.confirmations==0,"headless no snapshot");
        f=new SessionFixture();
        f.link.value.manual=false;
        Check(DirectSwitch.Run(1,f)==SwitchCode.Adapter&&f.confirmations==0&&!f.Pending,"headless refuses DHCP");
        foreach(var code in new[]{SwitchCode.Cancelled,SwitchCode.Offline,SwitchCode.Undone,SwitchCode.RolledBack,SwitchCode.Busy}){
            f=new SessionFixture{response=code};
            Check(DirectSwitch.Run(1,f)==code&&!f.Pending&&f.last==null&&f.confirmations==1,"headless explicit safe result "+code);
        }
        f=new SessionFixture{skew=true};
        Check(DirectSwitch.Run(1,f)==SwitchCode.Rescue&&f.Pending&&f.result==SwitchOutcome.Rescue,"headless mismatch preserves pending");
        Check(DirectSwitch.Run(0,f)==SwitchCode.Pending&&f.confirmations==1,"headless unresolved snapshot blocks switch");
        Check(DirectSwitch.Run(2,f)==SwitchCode.Rescue&&f.confirmations==1&&f.Pending,"headless conflict cannot overwrite");
        f.link.value.dns=f.profiles.split.dns;
        f.skew=false;f.response=ElevatedWorker.Kept;
        Check(DirectSwitch.Run(2,f)==SwitchCode.Kept&&!f.Pending&&f.confirmations==2,"headless confirmed pending repair");
        f=new SessionFixture{response=999};
        Check(DirectSwitch.Run(1,f)==SwitchCode.Rescue&&f.Pending,"headless unknown result keeps evidence");
        Check(DirectSwitch.Run(2,f)==SwitchCode.Reconciled&&!f.Pending&&f.confirmations==1,"headless reconcile only after exact match");
    }
    static void TestDaily(){
        var snapshot=Fake.Fixture();
        var actual=Fake.Fixture();
        var held=new TaskCompletionSource<SwitchTools.ExitResult>();
        var query=SwitchTools.CheckedExits(snapshot,CancellationToken.None,side=>held.Task,()=>actual);
        Check(!query.IsCompleted,"exit probes can finish after UI returns");
        actual.active[0].metric++;
        held.SetResult(new SwitchTools.ExitResult("fixture",null,"offline"));
        Check(query.GetAwaiter().GetResult()==null,"exit results dropped after network drift");
        using(var stop=new CancellationTokenSource()){
            held=new TaskCompletionSource<SwitchTools.ExitResult>();
            query=SwitchTools.CheckedExits(snapshot,stop.Token,side=>held.Task,()=>{throw new Exception("stale read");});
            stop.Cancel();
            held.SetResult(new SwitchTools.ExitResult("fixture",null,"offline"));
            Check(query.GetAwaiter().GetResult()==null,"cancelled exit probes discarded before read");
            Check(SwitchTools.CheckedExits(snapshot,CancellationToken.None,side=>held.Task,Fake.Fixture).GetAwaiter().GetResult().Length==2,
                "exit pair accepted only on unchanged adapter");
        }
        var store=new MemoryStartup();
        const string exe=@"C:\Demo Folder\Sinan.Switch.exe";
        Check(SwitchTools.IsTray(new[]{"--tray"})&&!SwitchTools.IsTray(new[]{"--tray","extra"}),"tray exact arguments");
        Startup.Set(store,exe,true);
        Check(store.value=="\""+exe+"\" --tray"&&Startup.Enabled(store,exe),"startup quoted path in memory");
        Check(!Startup.Enabled(store,@"C:\Moved\Sinan.Switch.exe"),"startup detects path change");
        Startup.Set(store,exe,false);
        Check(store.value==null,"startup disable");
        foreach(var value in new[]{exe,"\""+exe+"\" --tray extra","other",""}){
            store.value=value;
            Check(!Startup.Enabled(store,exe)&&Reject(()=>Startup.Set(store,exe,false))&&store.value==value,"startup rejects foreign command");
        }
        bool refused=false;
        try{Startup.Set(store,"bad.exe",true);}catch(ArgumentException){refused=true;}
        Check(refused,"startup rejects invalid target");
        store.ignoreWrites=true;
        bool mismatch=false;
        try{Startup.Set(store,exe,true);}catch(IOException){mismatch=true;}
        Check(mismatch&&!Startup.Enabled(store,exe),"startup must reflect readback on write failure");
        string folder=Path.GetFullPath(Path.Combine("work","prefs-"+Guid.NewGuid().ToString("N")));
        var history=new SwitchHistory(folder);
        var path=Path.Combine(folder,"prefs.v1");
        var file=Path.Combine(folder,"history.bin");
        try{
            var p=SwitchPrefs.Load(folder);
            Check(!p.CloseToTray&&p.AutoKeepSaved&&!p.AutoCheckExit,"prefs defaults");
            p.Save(folder);
            p.CloseToTray=p.AutoCheckExit=true;p.AutoKeepSaved=false;p.Save(folder);
            var loaded=SwitchPrefs.Load(folder);
            Check(loaded.CloseToTray&&loaded.AutoCheckExit&&!loaded.AutoKeepSaved,"prefs atomic replacement");
            Check(File.ReadAllText(path)=="1|1|0|1"&&!Directory.GetFiles(folder,"*.tmp").Any(),
                "prefs contain no startup state or temporary residue");
            Check(!loaded.CompactWindow,"legacy prefs use full panel");
            loaded.CompactWindow=true;loaded.Save(folder);
            loaded=SwitchPrefs.Load(folder);
            Check(loaded.CompactWindow&&loaded.CloseToTray&&!loaded.AutoKeepSaved&&loaded.AutoCheckExit&&
                File.ReadAllText(path)=="2|1|0|1|1","compact round trip retains legacy switches");
            loaded.CompactWindow=false;loaded.Save(folder);
            Check(File.ReadAllText(path)=="1|1|0|1"&&!SwitchPrefs.Load(folder).CompactWindow,"expand restores compatible wire");
            foreach(string invalid in new[]{"1|1|1|1\n","0|0|1|0","1|1|2|1","","1|1|1|1|1","2|0|1|0","2|1|1|1|2","2|0|1|0|1\n"}){
                File.WriteAllText(path,invalid);
                loaded=SwitchPrefs.Load(folder);
                Check(!loaded.CloseToTray&&!loaded.AutoCheckExit&&!loaded.AutoKeepSaved&&!loaded.CompactWindow,"prefs malformed fail closed");
            }
            for(int n=0;n<53;n++)if(!history.Add(SwitchAction.Emergency,SwitchOutcome.AutoKept,n))throw new Exception("history add");
            var rows=history.Read();
            Check(rows.Count==50&&rows.First().Milliseconds==52&&rows.Last().Milliseconds==3&&
                rows.All(x=>x.Action==SwitchAction.Emergency&&x.Outcome==SwitchOutcome.AutoKept),"history bounded newest first");
            var bytes=File.ReadAllBytes(file);
            var payload=System.Security.Cryptography.ProtectedData.Unprotect(bytes,
                Encoding.ASCII.GetBytes("Sinan/History/1"),System.Security.Cryptography.DataProtectionScope.CurrentUser);
            Check(payload.Length==2+50*14&&payload[0]==1&&payload[1]==50&&
                !history.Add(SwitchAction.Direct,(SwitchOutcome)7,1)&&!history.Add(SwitchAction.Direct,SwitchOutcome.Kept,-1),
                "history fixed-width schema, closed outcomes and nonnegative duration");
            Check(bytes.Length<8192&&!Encoding.UTF8.GetString(bytes).Contains(rows[0].Summary)&&
                !history.Add((SwitchAction)255,SwitchOutcome.Kept,0),"history constrained records");
            bytes[bytes.Length/2]^=1;
            File.WriteAllBytes(file,bytes);
            Check(history.Read().Count==0&&history.Damaged&&!history.Add(SwitchAction.Split,SwitchOutcome.Kept,2)
                &&File.ReadAllBytes(file).SequenceEqual(bytes),"history damaged DPAPI preserved");
            File.WriteAllBytes(file,new byte[8193]);
            Check(history.Read().Count==0&&history.Damaged,"history size limit");
            history.Clear();
            Check(!File.Exists(file)&&history.Read().Count==0&&!history.Damaged,"history clear");
        }finally{
            if(Directory.Exists(folder)){File.Delete(path);File.Delete(file);Directory.Delete(folder);}
        }
    }
    static void TestSwitching(){
        TestExitLookup();
        var s=Fake.Fixture();
        s.dns=new[]{"192.0.2.1"};
        const string legacy="const string STATIC_IP = \"192.0.2.57\";\nconst string GW_PROXY = \"192.0.2.50\";\nconst string GW_DIRECT = \"192.0.2.1\";";
        var p=SwitchTools.LegacyText(s,legacy);
        Check(SwitchTools.DirectTarget(s.Current(),p.direct)&&!SwitchTools.DirectTarget(p.split,p.direct),"legacy direct and split order");
        var other=legacy.Replace("192.0.2.1","192.0.2.2");
        foreach(var invalid in new[]{other,legacy+"\n"+legacy,legacy.Replace("192.0.2.50","192.0.2.1"),legacy.Replace("192.0.2.57","192.0.2.21"),""}){
            bool denied=false;
            try{SwitchTools.LegacyText(s,invalid);}catch{denied=true;}
            Check(denied,"reject unrelated or incomplete legacy configuration");
        }
        TestHeadless();
        foreach(string invalid in new[]{"not an ip","<html>","192.0.2.1","127.0.0.1","10.0.0.1","100.64.0.1","::1","1.2.3.4\n2.3.4.5"})
            Check(SwitchTools.PublicAddress(invalid)==null,"reject nonpublic or malformed exit");
        Check(SwitchTools.PublicAddress(" 8.8.8.8\r\n")=="8.8.8.8","parse one public IPv4 result");
        int calls=0;
        Func<Signal> blocked=delegate{calls++;return Signal.Blocked;};
        Check(SwitchTools.Guard(true,false,()=>Signal.Reachable,blocked)==Signal.Reachable&&calls==0,"split preflight while direct");
        Check(SwitchTools.Guard(false,true,()=>Signal.Reachable,blocked)==Signal.Reachable&&calls==0,"direct not blocked by international service");
        Check(SwitchTools.Guard(false,false,()=>Signal.NoConnection,blocked)==Signal.NoConnection&&calls==0,"domestic failure stops check");
        Check(SwitchTools.Guard(false,false,()=>Signal.Reachable,blocked)==Signal.Blocked&&calls==1,"split must check service");
        var sim=new Fake{value=s,flushError=true};
        var job=new Change{before=sim.Read(s.index),target=p.split};
        Check(SwitchTools.Trusted(job,p,false)&&!SwitchTools.Trusted(job,p,true)&&!SwitchTools.Trusted(job,null,false),"saved split only and never repair");
        var directJob=new Change{before=s,target=p.direct,direct=true};
        Check(SwitchTools.Trusted(directJob,p,false),"saved direct recognized");
        directJob.direct=false;
        Check(!SwitchTools.Trusted(directJob,p,false),"saved direction mismatch");
        var altered=new Profiles{adapter="other",direct=p.direct,split=p.split};
        Check(!SwitchTools.Trusted(job,altered,false),"saved adapter mismatch");
        altered.adapter=s.guid;
        altered.split=Plan.Parse(p.split.gateway,"192.0.2.1 192.0.2.50");
        var changed=new Change{before=s,target=Plan.Parse(p.split.gateway,"192.0.2.50 192.0.2.1")};
        Check(!SwitchTools.Trusted(changed,altered,false),"saved ordered DNS mismatch");
        altered.split=Plan.Parse("192.0.2.51",p.split.dns[0]);
        Check(!SwitchTools.Trusted(job,altered,false),"saved gateway mismatch");
        altered.split=p.direct;
        Check(!SwitchTools.Trusted(directJob,altered,false),"ambiguous saved directions");
        var tx=new SwitchTransaction(job,sim);
        bool failed=false;
        try{tx.Apply();}catch(InvalidOperationException){failed=true;}
        Check(failed&&tx.Started&&sim.flushes==1,"cache failure after readback");
        sim.flushError=false;
        tx.Revert();
        Check(sim.flushes==2&&job.before.Same(sim.value),"reverted DNS cache and path");
        var copy=Data.Decode<Change>(Data.Encode(job));
        copy.direct=true;
        Check(!Vault.Matches(job,copy),"reject altered switch guard mode");
        Check(copy.NeedsPreflight,"direct defaults to preflight");
        copy.allowOfflineDirect=true;
        Check(!copy.NeedsPreflight,"explicit direct emergency");
        Check(Data.Decode<Change>(Data.Encode(copy)).NeedsPreflight,"do not persist emergency consent");
        copy.direct=false;
        Check(copy.NeedsPreflight,"split cannot bypass preflight");
    }
    static void TestSafety(){
        Check(!BuildPolicy.CanChange&&!BuildPolicy.CanRescue,"developer build denies writes");
        Check(ElevatedWorker.Execute("invalid",false)==ElevatedWorker.Rejected&&
              ElevatedWorker.Execute("invalid",true)==ElevatedWorker.Rejected,"worker lock before decoding");
        Check(Recovery.RunAdmin("invalid")==ElevatedWorker.Rejected,"development rescue path denied");
        Check(Health.Response("HTTP/1.1 200 OK",false)==Signal.Reachable,"fixed ChatGPT HTTPS response");
        Check(Health.Response("HTTP/1.1 401 Unauthorized",true)==Signal.Reachable,"unauthenticated API edge only");
        foreach(var line in new[]{null,"","HTTP/1.1 302 Found","HTTP/1.1 403 Forbidden","HTTP/1.1 429 Limited","HTTP/1.1 503 Busy","HTTP/1.1 2000","nonsense"})
            Check(Health.Response(line,false)!=Signal.Reachable&&Health.Response(line,true)!=Signal.Reachable,"block ambiguous HTTP status");
        Check(Health.Response("HTTP/1.1 200 OK",true)!=Signal.Reachable&&Health.Response("HTTP/1.1 401 Unauthorized",false)!=Signal.Reachable,"no cross-target acceptance");
        foreach(bool api in new[]{true,false}){
            string request=Health.Request(api);
            Check(request.StartsWith("HEAD ")&&request.Contains("Host: "+Health.Host(api)+"\r\n")&&request.EndsWith("\r\n\r\n")
                &&!request.Contains("Authorization")&&!request.Contains("Cookie")&&!request.Contains("?"),"no credentials or query string");
        }
        Check(Health.Bounded(()=>{throw new Exception();},()=>false,120)==Signal.Error,"fail closed on probe crash");
        Check(Health.Bounded(()=>{System.Threading.Thread.Sleep(600);return Signal.Reachable;},()=>false,100)==Signal.Slow,"probe deadline wins against late positive");
        var signals=new SignalHistory();
        signals.Record(Signal.Reachable);Check(!signals.Eligible,"single success cannot keep");
        signals.Record(Signal.Reachable);Check(signals.Eligible,"second success unlocks review");
        signals.Record(Signal.TlsError);Check(!signals.Eligible&&!signals.Lost,"TLS error disables acceptance");
        signals.Record(Signal.NoConnection);Check(signals.Lost,"two connection failures trigger rescue");
        var job=new Change{before=Fake.Fixture(),target=Plan.Parse("192.0.2.50","192.0.2.50 192.0.2.1")};
        var copy=Data.Decode<Change>(Data.Encode(job));
        Check(Vault.Matches(job,copy)&&Recovery.Stamp(job)==Recovery.Stamp(copy),"recovery snapshot matches encrypted ticket");
        copy.api=true;
        Check(!Vault.Matches(job,copy)&&Recovery.Stamp(job)!=Recovery.Stamp(copy),"detection target and snapshot fingerprint bound");
        Check(!Vault.Matches(job,null),"missing stored snapshot blocks change");
        var reviewAdapter=new Fake();
        Check(Recovery.Assess(job,null,true)==RecoveryState.Unread,"missing current reading remains unavailable");
        Check(Recovery.Assess(job,reviewAdapter.value,true)==RecoveryState.Restored,"original configuration needs no writes");
        new SwitchTransaction(job,reviewAdapter).Apply();
        Check(Recovery.Assess(job,reviewAdapter.value,true)==RecoveryState.Ready,"pending target can be restored");
        reviewAdapter.value.dns=job.target.dns.Take(1).ToArray();
        Check(Recovery.Assess(job,reviewAdapter.value,true)==RecoveryState.DnsConflict,"DNS prefix has a distinct recovery status");
        reviewAdapter.value.guid=Guid.NewGuid().ToString();
        Check(Recovery.Assess(job,reviewAdapter.value,true)==RecoveryState.AdapterMismatch,"identify mismatched adapter before DNS");
        for(int at=1;at<=4;at++){
            var f=new Fake{inject=at};
            Reject(new SwitchTransaction(job,f).Apply);
            Check(Recovery.Allowed(job,f.value,false)==(at==4),"historical rescue requires exact target "+at);
            if(at==3){
                Check(!Recovery.Allowed(job,f.value)&&!Recovery.Repair(job,f)&&f.writes==at,
                    "offline rescue retains partial DNS with no write evidence");
                continue;
            }
            Check(Recovery.Allowed(job,f.value)&&Recovery.Repair(job,f)&&job.before.Same(f.value),"offline rescue at mutation "+at);
            int writes=f.writes;
            Check(Recovery.Repair(job,f)&&writes==f.writes,"idempotent rescue "+at);
        }
        foreach(var conflict in new Action<State>[]{
            s=>s.guid=Guid.NewGuid().ToString(),s=>s.otherRoutes=1,s=>s.manual=false,
            s=>s.dns=new[]{"192.0.2.35"},s=>s.active[0].gateway="192.0.2.87",
            s=>s.v6Gateway=new string[0],s=>s.splitDefault=true}){
            var f=new Fake();
            new SwitchTransaction(job,f).Apply();
            conflict(f.value);
            int writes=f.writes;
            Check(!Recovery.Repair(job,f)&&f.writes==writes,"do not override unrelated adapter changes");
        }
        foreach(int failedWrite in new[]{1,3}){
            var retry=new Fake();
            new SwitchTransaction(job,retry).Apply();
            retry.inject=retry.writes+failedWrite;
            Check(Recovery.Repair(job,retry)&&job.before.Same(retry.value),"rescue retries its own partial recovery "+failedWrite);
        }
    }
    static void TestHost(){
        var s=Fake.Fixture();
        var p=new LinuxProfile{address="192.0.2.50",port=22,user="operator"};
        var args=HostProbe.Arguments(s,p);
        Check(args.StartsWith("-F none ")&&args.Contains("BatchMode=yes")&&args.Contains("StrictHostKeyChecking=yes")&&
            args.Contains("ClearAllForwardings=yes")&&args.Contains("UpdateHostKeys=no")&&args.Contains("PreferredAuthentications=publickey")&&
            args.EndsWith("-4 -b 192.0.2.57 -p 22 -l operator 192.0.2.50 sh -s"),"fixed SSH options and explicit bind");
        Check(Data.Decode<LinuxProfile>(Data.Encode(p)).address==p.address,"encrypted single host profile round trip");
        foreach(var bad in new[]{s.ip,"203.0.113.1","192.0.2.255","192.0.2.0","192.0.2.9 -v","name.local"}){
            p.address=bad;
            Check(Reject(()=>HostProbe.Arguments(s,p)),"exclude non-LAN, malformed or self address");
        }
        p.address="192.0.2.50";
        foreach(var bad in new[]{"--config","a\n","a b","a@b","x;id",""}){
            p.user=bad;
            Check(Reject(()=>HostProbe.Arguments(s,p)),"reject invalid SSH user");
        }
        p.user="operator";p.port=65536;
        Check(Reject(()=>HostProbe.Arguments(s,p)),"SSH port limit");
        p.port=2222;p.identity=@"\\server\share\key";
        Check(Reject(()=>HostProbe.Arguments(s,p)),"exclude network key path");
        p.identity="C:\\file\" -o test";
        Check(Reject(()=>HostProbe.Arguments(s,p)),"exclude malformed key path");
        p.identity=Path.GetFullPath("tests/LiveChecks.cs");
        Check(HostProbe.Arguments(s,p).Contains("IdentitiesOnly=yes -i \"")&&HostProbe.Arguments(s,p).Contains("-p 2222"),"explicit local file path and alternate port");
        p.identity=null;s.hardware=false;
        Check(Reject(()=>HostProbe.Arguments(s,p)),"no virtual LAN probe");
        var script=HostProbe.Script();
        Check(!script.Contains("\r")&&script.Length<2048&&script.Contains("/proc/uptime")&&script.Contains("is-active")&&!script.Contains("sudo"),"bounded POSIX status script");
        var result=SimulatedQuery("ok",3000);
        Check(result.states[0]=="active"&&result.states[1]=="missing"&&result.seconds==1128800,"parse fixed output over redirected pipes");
        foreach(var bad in new[]{StatusFixture.Replace("1128800","-1"),StatusFixture.Replace("active\n","garbage\n"),
            StatusFixture.Replace("hostapd","mihomo"),StatusFixture.Replace("6.1","6\n.1"),StatusFixture+"extra=1\n",""}){
            Check(Reject(()=>LinuxSnapshot.Parse(bad)),"discard unexpected remote fields and states");
        }
        Check(Reject(()=>SimulatedQuery("long",3000)),"oversized response rejected");
        foreach(var mode in new[]{"unknown","changed","auth","refused","timeout","other"}){
            var expected=mode=="auth"?"公钥":mode=="refused"?"拒绝":mode=="timeout"?"超时":mode=="other"?"没有取得":"主机身份";
            try{SimulatedQuery(mode,3000);throw new Exception("accepted failed command");}
            catch(InvalidOperationException ex){Check(ex.Message.Contains(expected)&&!ex.Message.Contains("SECRET"),"private SSH error "+mode);}
        }
        var watch=Stopwatch.StartNew();
        try{SimulatedQuery("wait",250);throw new Exception("timeout failed");}
        catch(TimeoutException){Check(watch.ElapsedMilliseconds<3500,"hung child terminated without network access");}
    }
    static int count;
    static void Check(bool ok,string title){
        if(!ok)throw new Exception(title);
        Console.WriteLine("PASS "+title);++count;
    }
    static bool Reject(Action action){
        try{action();return false;}catch(InvalidOperationException){return true;}
    }
    // Fixed order matches Inspect.ps1. Never include field values in diagnostics.
    static readonly string[] ComparisonOrder={
        "index","guid","name","hardware","connected","manual","addressCount","ip","prefix","dns",
        "staticDns","registration","active","saved","otherRoutes","splitDefault","unmanagedLifetime","v6Gateway","v6Dns"
    };
    static bool EqualFields(State a,State b,bool report=false){
        var json=new JavaScriptSerializer();
        bool equal=typeof(State).GetFields().Length==19 && ComparisonOrder.Distinct().Count()==19;
        foreach(string name in ComparisonOrder){
            var field=typeof(State).GetField(name);
            bool match=field!=null&&json.Serialize(field.GetValue(a))==json.Serialize(field.GetValue(b));
            if(report)Console.WriteLine(match?"PASS":"FAIL");
            equal&=match;
        }
        return equal;
    }
    static void CompareReadOnly(){
        State a=null,b=null;
        var watch=Stopwatch.StartNew();
        try{a=NativeProbe.Read(0);}catch(Exception){}
        long native=watch.ElapsedMilliseconds;
        watch.Restart();
        try{using(var session=new PowerShellProbe(0))b=session.Next();}catch(Exception){}
        long legacy=watch.ElapsedMilliseconds;
        bool ok=a!=null && b!=null && EqualFields(a,b,true);
        Console.WriteLine("Native {0} ms {1} | PowerShell {2} ms {3} | 19 fields {4}",native,a==null?"FAIL":"PASS",
            legacy,b==null?"FAIL":"PASS",ok?"PASS":"FAIL");
        if(!ok)Environment.ExitCode=2;
    }
    static void TestNativeProbe(){
        int start=count;
        var state=new State{index=7};
        var first=new NativeProbe.PathRow{index=7,prefix="0.0.0.0/0",hop="192.0.2.1",metric=10,cost=2,
            protocol=3,valid=UInt32.MaxValue,preferred=UInt32.MaxValue};
        var other=new NativeProbe.PathRow{index=9,prefix=first.prefix,hop="192.0.2.2",metric=1,cost=23};
        var segment=new NativeProbe.PathRow{index=9,prefix="128.0.0.0/1"};
        var saved=new NativeProbe.PathRow{index=7,prefix=first.prefix,hop="192.0.2.3",metric=3,published=true};
        var v6=new NativeProbe.PathRow{index=7,prefix="::/0",hop="2001:db8::2"};
        var v6b=new NativeProbe.PathRow{index=7,prefix="::/0",hop="2001:db8::1"};
        var rows=new[]{other,segment,first,v6,v6b,v6};
        var empty=new NativeProbe.PathRow[0];
        Check(NativeProbe.SelectIndex(0,rows)==7,"combined route metric");
        Check(NativeProbe.SelectIndex(9,empty)==9,"bound index between writes");
        Check(Reject(()=>NativeProbe.SelectIndex(0,empty)),"no default");
        other.cost=11;
        Check(NativeProbe.SelectIndex(0,rows)==9&&NativeProbe.SelectIndex(0,NativeProbe.InProviderOrder(rows,new[]{first,other}))==7,"tie and provider order");
        Check(Reject(()=>NativeProbe.InProviderOrder(rows,new[]{saved})),"inconsistent route source");
        NativeProbe.Routes(state,rows,new[]{saved,other,segment});
        Check(state.active.Single().gateway==first.hop&&!state.active[0].published&&state.active[0].metric==10&&state.saved.Single().published&&state.saved[0].gateway==saved.hop,"store separation");
        Check(state.splitDefault&&state.otherRoutes==1&&!state.unmanagedLifetime,"other interface and upper split");
        Check(state.v6Gateway.SequenceEqual(new[]{v6b.hop,v6.hop,v6.hop}),"sort v6 hops without losing repeats");
        segment.prefix="0.0.0.0/1";first.protocol=4;
        NativeProbe.Routes(state,rows,empty);
        Check(state.splitDefault&&state.unmanagedLifetime,"lower split and foreign protocol");
        first.protocol=3; first.valid=60;NativeProbe.Routes(state,rows,empty);
        Check(state.unmanagedLifetime,"finite valid");
        first.valid=UInt32.MaxValue;first.preferred=1;NativeProbe.Routes(state,rows,empty);
        Check(state.unmanagedLifetime,"finite preferred");
        NativeProbe.Routes(state,empty,empty);
        Check(!state.splitDefault&&!state.unmanagedLifetime&&state.active.Length+state.saved.Length+state.otherRoutes==0,"empty transition");
        var v4=new[]{first.hop,other.hop};
        var six=new[]{v6.hop,v6b.hop,v6.hop,""};
        NativeProbe.Dns(state," "+first.hop+" ;, "+other.hop,v4,six,true,true);
        Check(state.staticDns&&state.registration=="both"&&state.dns.SequenceEqual(v4)&&state.v6Dns.SequenceEqual(new[]{six[1],six[0]}),"DNS order, both, unique v6");
        NativeProbe.Dns(state,other.hop+","+first.hop,v4,six,true,false);
        Check(!state.staticDns&&state.registration=="primary","reversed DNS");
        NativeProbe.Dns(state,null,new string[0],new string[0],false,true);
        Check(!state.staticDns&&state.registration=="none"&&state.v6Dns.Length==0,"empty DNS and no registration");
        Guid id=Guid.NewGuid();
        NativeProbe.Adapter(state,id,"fixture",true,false,true,false,1,first.hop,24,true);
        Check(state.guid==id.ToString("D")&&state.hardware&&state.connected&&state.manual&&state.addressCount==1&&state.prefix==24&&state.ip==first.hop&&state.name=="fixture","physical static");
        NativeProbe.Adapter(state,id,"fixture",true,true,false,true,2,other.hop,20,true);
        Check(!state.hardware&&!state.connected&&!state.manual&&state.addressCount==2,"virtual DHCP");
        NativeProbe.Adapter(state,id,"fixture",false,false,true,false,1,first.hop,24,false);
        Check(!state.hardware&&!state.manual,"non-manual origin");
        // Decode a raw Windows row, independent of the managed field layout.
        var wire=new byte[104];
        wire[8]=7;wire[12]=wire[44]=2;wire[48]=192;wire[50]=2;wire[51]=1;
        var pin=GCHandle.Alloc(wire,GCHandleType.Pinned);
        try{
            Type layout=typeof(NativeProbe.ForwardRow);
            Check(Marshal.SizeOf(layout)==wire.Length,"x64 forward row stride");
            foreach(byte flag in new byte[]{0,1}){
                wire[93]=(byte)(1-flag);wire[94]=flag;
                var row=(NativeProbe.ForwardRow)Marshal.PtrToStructure(pin.AddrOfPinnedObject(),layout);
                Check(NativeProbe.Decode(row).published==(flag==1),"publish byte 94, independent of 93: "+flag);
            }
        }finally{pin.Free();}
        var raw=new NativeProbe.ForwardRow{family=2,hopFamily=2,index=7,gateway=0x010200c0,publish=1,metric=7};
        Check(NativeProbe.Decode(raw).hop==first.hop&&NativeProbe.Decode(raw).published,"native socket offsets");
        raw.length=24;Check(NativeProbe.Decode(raw)==null,"ignore unrelated prefix");
        raw.family=raw.hopFamily=23;raw.length=0;raw.high=0xb80d0120;raw.low=0x0100000000000000;
        Check(NativeProbe.Decode(raw).hop==v6b.hop,"native v6 socket");
        bool called=false;
        Func<State> legacy=()=>{called=true;return state;};
        Check(ReadOnlyProbe.PreferNative(()=>state,legacy)==state&&!called,"native first");
        Check(Reject(()=>ReadOnlyProbe.PreferNative(()=>{throw new NativeProbe.NoRoute();},legacy))&&!called,"business error no retry");
        Check(ReadOnlyProbe.PreferNative(()=>{throw new IOException();},legacy)==state&&called,"API failure fallback");
        Check(Reject(()=>ReadOnlyProbe.PreferNative(()=>{throw new IOException();},()=>{throw new InvalidOperationException();})),"legacy error preserved");
        var copy=new JavaScriptSerializer().Deserialize<State>(new JavaScriptSerializer().Serialize(state));
        Check(EqualFields(state,copy),"19 fields match");
        copy.v6Dns=six;Check(!EqualFields(state,copy),"strict read comparison includes diagnostics");
        Console.WriteLine("PASS "+(count-start)+" native probe checks");
    }
    static void Main(string[] args){
        Console.OutputEncoding=Encoding.UTF8;
        if(args.Length==1&&args[0]=="--fixture-options"){
            Console.Write(HostProbe.Arguments(Fake.Fixture(),new LinuxProfile{address="192.0.2.50",port=2222,user="operator"}));
            return;
        }
        if(args.Length==2&&args[0]=="--linux-fixture"){
            if(Console.In.ReadToEnd()!=HostProbe.Script()){Environment.ExitCode=5;return;}
            string mode=args[1];
            if(mode=="wait"){System.Threading.Thread.Sleep(8000);return;}
            if(mode=="ok"){Console.Write(StatusFixture);return;}
            if(mode=="long"){Console.Write(new string('x',64000));return;}
            Console.Error.Write("SECRET "+(mode=="unknown"?"Host key verification failed":mode=="changed"?"REMOTE HOST IDENTIFICATION HAS CHANGED":
              mode=="auth"?"Permission denied":mode=="refused"?"Connection refused":mode=="timeout"?"Connection timed out":"unexpected"));
            Environment.ExitCode=255;
            return;
        }
        if(args.Contains("--read-only")){
            if(args.Length!=1){Environment.ExitCode=2;return;}
            CompareReadOnly();
            return;
        }
        TestNativeProbe();
        TestHost();
        TestSafety();
        TestSwitching();
        TestDaily();
        const string target="192.0.2.50";
        Check(NetworkArgument.Add(8,target,7,false)=="add route prefix=0.0.0.0/0 interface=8 nexthop=192.0.2.50 metric=7 store=persistent","scope persistent route and metric");
        Check(NetworkArgument.Add(8,target,7,true).EndsWith(" metric=7 store=active"),"scope active route");
        Check(NetworkArgument.Remove(8,target)=="delete route prefix=0.0.0.0/0 interface=8 nexthop=192.0.2.50","never remove unrelated routes");
        foreach(string reg in new[]{"both","primary","none"})
            Check(NetworkArgument.SetDns(8,target,reg)=="set dnsservers name=8 source=static address=192.0.2.50 register="+reg+" validate=no","preserve registration "+reg);
        Check(NetworkArgument.AppendDns(8,target,4)=="add dnsservers name=8 address=192.0.2.50 index=4 validate=no","DNS position argument");
        foreach(var bad in new Action[]{
            ()=>NetworkArgument.Add(0,target,5,true),()=>NetworkArgument.Add(8,target,0,false),
            ()=>NetworkArgument.Add(8,target,10000,false),()=>NetworkArgument.Remove(8,""),
            ()=>NetworkArgument.Remove(8,target+" extra"),()=>NetworkArgument.SetDns(0,target,"none"),
            ()=>NetworkArgument.SetDns(8,target,"custom"),()=>NetworkArgument.AppendDns(8,target,5),
            ()=>NetworkArgument.AppendDns(8,target,1),()=>NetworkArgument.AppendDns(8,"bad",2)})
            Check(Reject(bad),"refuse invalid OS arguments without process launch");
        var plan=Plan.Parse("192.0.2.50","192.0.2.50, 192.0.2.1");
        var meter=new Rates();
        meter.Accept(new Reading{Seconds=2,Received=100,Sent=150});
        meter.Accept(new Reading{Seconds=4,Received=2100,Sent=450});
        Check(meter.Down.Last()==1000&&meter.Up.Last()==150,"time-normalized rates");
        meter.Accept(new Reading{Seconds=5,Received=2,Sent=0});
        Check(!meter.Down.Any(),"no negative rates on reset");
        for(int i=0;i<90;i++)meter.Accept(new Reading{Seconds=6+i,Received=1000+i*5,Sent=200+i*4});
        Check(meter.Down.Count==60&&meter.Up.Count==60,"bounded graph sample buffer");
        var baseline=Fake.Fixture();
        var req=new Change{before=baseline,target=plan};
        foreach(var stores in new[]{true,false}){
            foreach(var dest in new[]{plan,Plan.Parse("192.0.2.20","192.0.2.1,192.0.2.2"),
                Plan.Parse("192.0.2.1","192.0.2.2"),Plan.Parse("192.0.2.90","192.0.2.2,192.0.2.3,192.0.2.4,192.0.2.5")}){
                var full=new Rehearsal(baseline,dest,0,stores);
                Check(full.restored&&!full.interrupted&&full.back.Count>0&&baseline.Same(Fake.Fixture()),"preview restores a copy only");
                for(int at=1;at<=full.forward.Count;at++){
                    var partial=new Rehearsal(baseline,dest,at,stores);
                    Check(partial.restored&&partial.interrupted&&partial.forward.Count==at&&baseline.Same(Fake.Fixture()),"restore after each selected preview step");
                }
            }
        }
        Check(Reject(()=>new Rehearsal(baseline,baseline.Current(),0,false)),"unchanged preview target rejected by engine");
        Check(baseline.Problem()==null,"single static fixture");
        Check(Data.Decode<Change>(Data.Encode(req)).before.Same(baseline),"current user profile encryption round trip");
        var fake=new Fake();
        var tx=new SwitchTransaction(req,fake);
        tx.Apply();
        Check(String.Join(",",fake.log)=="add,remove,dns,append"&&fake.value.Current().Same(plan),"add before removal, ordered DNS");
        tx.Revert();
        Check(fake.value.Same(baseline),"full rollback");
        var separate=new Fake{separate=true};
        tx=new SwitchTransaction(req,separate);
        tx.Apply();
        Check(String.Join(",",separate.log)=="add,activate,remove,dns,append","activate a persistent-only route before removing old one");
        tx.Revert();
        Check(baseline.Same(separate.value),"dual-store rollback");
        var half=new Fake{separate=true,inject=1};
        tx=new SwitchTransaction(req,half);
        Check(Reject(tx.Apply)&&SwitchTransaction.CanRepair(req,half.value),"failure after adding pending route to persistent store");
        tx.Revert();
        Check(half.value.Same(baseline),"undo persistent-only pending route");
        var closed=new Fake();
        tx=new SwitchTransaction(req,closed);
        tx.OwnerPresent=()=>closed.writes==0;
        Check(Reject(tx.Apply)&&closed.writes==1&&closed.value.active.Length==2,"stop before removing a route when main process closes");
        tx.Revert();
        Check(closed.value.Same(baseline),"recovery remains available after main window loss");
        for(int i=1;i<=4;i++){
            var f=new Fake{inject=i};
            tx=new SwitchTransaction(req,f);
            Check(Reject(tx.Apply)&&tx.Started,"partial failure "+i);
            Check(SwitchTransaction.CanRepair(req,f.value)==(i!=3),"cold recovery requires complete DNS "+i);
            tx.Revert();
            Check(f.value.Same(baseline),"compensation "+i);
        }
        var invalid=new Action<State>[]{
            s=>s.hardware=false,s=>s.manual=false,s=>s.otherRoutes=1,s=>s.addressCount=2,
            s=>s.saved=new Route[0],s=>s.staticDns=false,s=>s.connected=false,s=>s.prefix=31,
            s=>s.dns=new[]{"192.0.2.1","192.0.2.1"},s=>s.guid=Guid.NewGuid().ToString(),
            s=>s.splitDefault=true,s=>s.unmanagedLifetime=true,
            s=>s.v6Gateway=new string[0],s=>s.dns=new[]{"192.0.2.3"}};
        foreach(var change in invalid){
            var f=new Fake();change(f.value);var t=new SwitchTransaction(req,f);
            Check(Reject(t.Apply)&&f.writes==0,"reject before write "+count);
        }
        foreach(var invalidDns in new[]{"192.0.2.255","192.0.2.0","192.0.2.57","0.0.0.0","127.0.0.1","192.0.2.1,192.0.2.1"}){
            Check(Reject(()=>baseline.Verify(Plan.Parse("192.0.2.50",invalidDns))),"reject invalid DNS "+count);
        }
        foreach(var addr in new[]{"0.0.0.0","192.0.2.0","192.0.2.255","192.0.2.57","198.51.100.8","192.0.2.050","invalid","::1"}){
            Check(Reject(()=>baseline.Verify(Plan.Parse(addr,"192.0.2.1"))),"reject invalid gateway "+count);
        }
        fake=new Fake();tx=new SwitchTransaction(req,fake);
        tx.Apply();
        var writes=fake.writes;
        fake.value.dns=new[]{"192.0.2.33"};
        Check(Reject(tx.Revert)&&writes==fake.writes,"preserve concurrent admin edits");
        Check(!SwitchTransaction.CanRepair(req,fake.value),"block emergency overwrite on foreign DNS");
        Check(!SwitchTransaction.CanRepair(req,baseline),"unchanged state does not need repair");
        foreach(var prefix in new[]{baseline.dns.Take(1).ToArray(),plan.dns.Take(1).ToArray()}){
            var foreign=new Fake();
            tx=new SwitchTransaction(req,foreign);
            tx.Apply();
            foreign.value.dns=prefix;
            int applied=foreign.writes;
            Check(!SwitchTransaction.CanRepair(req,foreign.value),"cold recovery rejects unattributed DNS prefix");
            Check(Reject(tx.Revert)&&foreign.writes==applied,"completed worker rejects external DNS prefix before writing");
        }
        var partialDns=new Fake{inject=3};
        tx=new SwitchTransaction(req,partialDns);
        Check(Reject(tx.Apply),"interruption after DNS replacement");
        var coldDns=new SwitchTransaction(Data.Decode<Change>(Data.Encode(req)),partialDns);
        Check(Reject(coldDns.Revert)&&partialDns.writes==3,"cold recovery refuses partial DNS with no write evidence");
        tx.Revert();
        Check(partialDns.value.Same(baseline),"active worker restores its own partial DNS write");
        var retryDns=new Fake();
        tx=new SwitchTransaction(req,retryDns);
        tx.Apply();
        retryDns.inject=retryDns.writes+3;
        Check(Reject(tx.Revert),"interruption during DNS rollback");
        tx.Revert();
        Check(retryDns.value.Same(baseline),"active worker can retry interrupted DNS rollback");
        var orphan=new Fake{inject=2};
        var interrupted=new SwitchTransaction(req,orphan);
        Reject(interrupted.Apply);
        var recovered=new SwitchTransaction(Data.Decode<Change>(Data.Encode(req)),orphan);
        recovered.Revert();
        Check(orphan.value.Same(baseline),"cold recovery from encrypted pending record");
        var multi=new Fake();
        tx=new SwitchTransaction(req,multi);
        tx.Apply();multi.value.otherRoutes=1;
        Check(!SwitchTransaction.CanRepair(req,multi.value),"user rescue requires single default route");
        var stale=new Fake();
        tx=new SwitchTransaction(req,stale);
        tx.Apply();stale.value.index++;
        Check(Reject(tx.Revert)&&stale.writes==4,"block rollback to a recycled interface");
        foreach(var drift in new Action<State>[]{s=>s.v6Gateway=new string[0],s=>s.registration="none",
                s=>s.otherRoutes=1,s=>s.splitDefault=true,s=>s.unmanagedLifetime=true,
                s=>s.active=new[]{s.active[0],s.active[0]},s=>s.saved=new[]{s.saved[0],s.saved[0]}}){
            var fragile=new Fake();
            tx=new SwitchTransaction(req,fragile);
            tx.Apply();drift(fragile.value);
            int applied=fragile.writes;
            Check(Reject(()=>tx.Verify(plan)),"unrelated route drift fails final verification");
            Check(!SwitchTransaction.CanRepair(req,fragile.value),"manual recovery rejects unrelated route drift");
            Check(Reject(tx.Revert)&&fragile.writes==applied,"automatic recovery rejects unrelated route drift before writing");
        }
        var mutations=Fake.Conflicts();
        mutations.Add("reordered DNS",s=>s.dns=s.dns.Reverse().ToArray());
        mutations.Add("partial DNS",s=>s.dns=s.dns.Take(1).ToArray());
        foreach(var mutation in mutations){
            var test=new Fake();
            var guarded=new SwitchTransaction(req,test);
            guarded.Apply();
            test.value=test.Read(req.before.index); // Independent active/persistent rows.
            test.value.v6Dns=new string[0];
            mutation.Value(test.value);
            int before=test.writes;
            Check(Reject(()=>guarded.Verify(plan))&&!SwitchTransaction.CanRepair(req,test.value)&&
                Reject(guarded.Revert)&&test.writes==before,"v6Dns drift cannot mask "+mutation.Key);
        }
        var dynamicDns=new Fake();
        dynamicDns.value.v6Dns=new string[0];
        Check(req.before.Same(dynamicDns.value),"v6Dns only drift accepted");
        tx=new SwitchTransaction(req,dynamicDns);
        tx.Apply();
        dynamicDns.value.v6Dns=new[]{"2001:db8::42"};
        tx.Verify(plan);
        Check(SwitchTransaction.CanRepair(req,dynamicDns.value),"v6Dns does not block recovery");
        dynamicDns.afterWrite=_=>dynamicDns.value.v6Dns=new string[0];
        tx.Revert();
        Check(req.before.Same(dynamicDns.value),"v6Dns may change during rollback");
        var lateDrift=new Fake();
        tx=new SwitchTransaction(req,lateDrift);
        tx.Apply();
        writes=lateDrift.writes;
        lateDrift.afterWrite=_=>lateDrift.value.v6Gateway=new string[0];
        Check(Reject(tx.Revert)&&lateDrift.writes==writes+1,"rollback stops after detecting drift between writes");
        var legacy=Vault.Import(baseline,"const string STATIC_IP = \"192.0.2.57\";\nconst string GW_DIRECT = \"192.0.2.1\";\nconst string GW_PROXY = \"192.0.2.50\";");
        Check(legacy.split.dns.Length==1&&legacy.direct.gateway=="192.0.2.1","legacy source imports fixed keys only");
        var onlyDns=new Change{before=baseline,target=Plan.Parse("192.0.2.1","192.0.2.2")};
        fake=new Fake();tx=new SwitchTransaction(onlyDns,fake);tx.Apply();tx.Revert();
        Check(!fake.log.Contains("remove")&&fake.value.Same(baseline),"DNS-only restore");
        Console.WriteLine("PASS "+count+" checks. No physical writes.");
    }
}
}
