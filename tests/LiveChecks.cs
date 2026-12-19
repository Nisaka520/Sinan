using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Text;
using System.Diagnostics;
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
    static void TestExitLookup(){
        const string domestic=SwitchTools.Domestic, other=SwitchTools.International;
        Check(SwitchTools.ParseExit(domestic,"当前 IP：8.8.8.8  来自于：测试 网络\n")=="8.8.8.8","IPv4 provider text ignores location");
        Check(SwitchTools.ParseExit(domestic,"当前 IP: 1.1.1.1 来自于: region")=="1.1.1.1","IPIP ASCII punctuation");
        Check(SwitchTools.ParseExit(SwitchTools.InternationalBackup,"1.1.1.1\n")=="1.1.1.1","AWS plain response");
        foreach(var body in new[]{"",null,"<html>8.8.8.8</html>","当前 IP：8.8.8.8  来自于：测试 1.2.3.4","当前 IP：10.1.2.3  来自于：示例",
                                  "当前 IP：8.8.8.8  来自于：测试\n1.2.3.4","当前 IP：8.8.8.8 来自于："+new String('x',512)}){
            Check(SwitchTools.ParseExit(domestic,body)==null,"reject malformed IPIP body");
            Check(SwitchTools.ParseExit(other,body)==null,"reject malformed plain IPv4");
        }
        foreach(bool abroad in new[]{false,true}){
            var first=abroad?other:domestic;
            var backup=abroad?SwitchTools.InternationalBackup:SwitchTools.DomesticBackup;
            var visited=new List<string>();
            Func<string,Task<SwitchTools.ExitResult>> success=host=>{
                visited.Add(host);return Task.FromResult(new SwitchTools.ExitResult(host,"1.1.1.1",null));
            };
            Func<string,Task<SwitchTools.ExitResult>> fail=host=>{
                visited.Add(host);return Task.FromResult(new SwitchTools.ExitResult(host,null,"超时"));
            };
            var answer=SwitchTools.Lookup(abroad,success,CancellationToken.None).GetAwaiter().GetResult();
            Check(answer.Ok&&answer.Host==first&&visited.Count==1,"primary success does not disclose to backup");
            visited.Clear();
            answer=SwitchTools.Lookup(abroad,h=>h==first?fail(h):success(h),CancellationToken.None).GetAwaiter().GetResult();
            Check(answer.Ok&&answer.Host==backup&&visited.SequenceEqual(new[]{first,backup})&&answer.Status.Contains("超时")&&
                !answer.Status.Contains("1.1.1.1")&&answer.Display.Contains("1.1.1.1"),"fallback success, log redaction, UI attribution");
            visited.Clear();
            answer=SwitchTools.Lookup(abroad,fail,CancellationToken.None).GetAwaiter().GetResult();
            Check(!answer.Ok&&answer.Status.Contains(first)&&answer.Status.Contains(backup)&&visited.Count==2,"both failures stay failures");
            visited.Clear();
            using(var stop=new CancellationTokenSource()){
                answer=SwitchTools.Lookup(abroad,h=>{stop.Cancel();return fail(h);},stop.Token).GetAwaiter().GetResult();
                Check(!answer.Ok&&visited.Count==1,"cancel prevents second outbound request");
            }
        }
        Check(!SwitchTools.Exit("invalid",true).GetAwaiter().GetResult().Ok,"reject invalid local binding");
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
        Check(SwitchTools.Shortcut(new[]{"--review-direct"})==0&&SwitchTools.Shortcut(new[]{"--review-split"})==1&&
              SwitchTools.Shortcut(new[]{"--review-direct","extra"})==-2&&SwitchTools.Shortcut(new[]{"--commit"})==-2,"fixed tray commands only");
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
            s=>s.v6Dns=new string[0],s=>s.splitDefault=true}){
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
    // Preserve the switcher's strict comparison. On mismatch log field names, never values.
    static void CheckObserved(State before,State next,string title){
        bool same=before.Same(next);
        if(!same){
            var serializer=new JavaScriptSerializer();
            var changed=typeof(State).GetFields().Where(field=>
                serializer.Serialize(field.GetValue(before))!=serializer.Serialize(field.GetValue(next)))
                .Select(field=>field.Name).ToArray();
            Console.WriteLine("Read check | fields={0} beforeEligible={1} afterEligible={2}",
                changed.Length==0?"unchanged":String.Join(",",changed),before.Problem()==null,next.Problem()==null);
        }
        Check(same,title);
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
            try{
                var watch=Stopwatch.StartNew();
                State a=ReadOnlyProbe.Read(0);
                  Check(ReadOnlyProbe.RecoveryIndex(a.guid)==a.index,"GUID resolves to current IPv4 interface");
                Console.WriteLine("Default adapter query {0} ms",watch.ElapsedMilliseconds);
                State b;
                using(var session=new ReadOnlyProbe(a.index)){
                    b=session.Next();
                    watch.Restart();
                    for(int i=0;i<4;i++)CheckObserved(b,session.Next(),"fresh sequential snapshot");
                    Console.WriteLine("Four consecutive reads {0} ms",watch.ElapsedMilliseconds);
                }
                Console.WriteLine("READ ONLY | active={0} saved={1} IPv4DNS={2} IPv6GW={3} eligible={4}",a.active.Length,a.saved.Length,a.dns.Length,a.v6Gateway.Length,a.Problem()==null);
                if(a.Problem()!=null)Console.WriteLine("Reason: "+a.Problem());
                CheckObserved(a,b,"repeatable read; scoped to one interface");
                var liveSample=Rates.Read(a.guid,1);
                Check(liveSample.Received>=0&&liveSample.Sent>=0,"read-only counters available; no values saved");
                var location=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp","app.cs");
                if(args.Contains("--verify-import")&&System.IO.File.Exists(location)){
                    var old=Vault.Import(a,System.IO.File.ReadAllText(location));
                    var matched=SwitchTools.Legacy(a,location);
                    Check(matched.direct.Same(old.direct)&&matched.split.Same(old.split),"switcher automatic detection compatible (not saved)");
                    Check(old.adapter==a.guid&&!old.direct.Same(old.split),"legacy import compatible (not saved)");
                    Check(a.Current().Same(old.split)||a.Current().Same(old.direct),"existing adapter matches a legacy profile");
                }
            }catch(Exception ex){Console.WriteLine(ex.GetType().Name+" / "+ex.Message);Environment.ExitCode=2;}
            return;
        }
        TestHost();
        TestSafety();
        TestSwitching();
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
            s=>s.v6Dns=new string[0],s=>s.dns=new[]{"192.0.2.3"}};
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
        foreach(var drift in new Action<State>[]{s=>s.v6Gateway=new string[0],s=>s.v6Dns=new string[0],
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
        var lateDrift=new Fake();
        tx=new SwitchTransaction(req,lateDrift);
        tx.Apply();
        writes=lateDrift.writes;
        lateDrift.afterWrite=_=>lateDrift.value.v6Dns=new string[0];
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
