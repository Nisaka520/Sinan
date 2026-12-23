using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Security.Cryptography;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    int backupAssertions,releaseAssertions;
    void B(bool pass,string what){RequireTest(pass,"backup "+what);backupAssertions++;}
    void U(bool pass,string what){RequireTest(pass,"update "+what);releaseAssertions++;}
    static bool Refused(Action operation){
        try{operation();return false;}
        catch(Exception){return true;}
    }
    static ConfigStore StoreAt(string dir){
        return new ConfigStore(Path.Combine(dir,"preferences.v1"),Path.Combine(dir,"watched-apps.v1"),
            dir,Path.Combine(dir,"assets.db"));
    }
    void TestConfigFiles(string dir){
        string from=Path.Combine(dir,"source"),to=Path.Combine(dir,"target");
        Directory.CreateDirectory(from);Directory.CreateDirectory(to);
        var s=Fake.Fixture();
        var profiles=new Profiles{adapter=s.guid,direct=Plan.Parse("192.0.2.1","192.0.2.3 192.0.2.4"),
            split=Plan.Parse("192.0.2.50","192.0.2.50")};
        string profilePath=Path.Combine(to,"profiles.bin"),pref=Path.Combine(to,"preferences.v1");
        File.WriteAllText(Path.Combine(from,"profiles.bin"),Data.Encode(profiles));
        DeckPreferences.Write(Path.Combine(from,"preferences.v1"),null,"1|0|30");
        WatchedApps.Save(Path.Combine(from,"watched-apps.v1"),new string[0],new[]{"editor","music"});
        string device;
        string fakeKey=Path.Combine(from,"id_private");
        File.WriteAllText(fakeKey,"SENSITIVE_FIXTURE");
        using(var c=new Catalog(Path.Combine(from,"assets.db"))){
            device=c.Put(0,Example("192.0.2.9"));
            c.Bind(1,device,new LinuxProfile{address="192.0.2.9",user="fixture_user_214",port=22447,identity=fakeKey});
        }
        var denied=new[]{"pending.bin","armed.bin","last.bin","history.bin","watch.bin","gateway-api.bin","linux-test.bin","startup.txt"};
        foreach(var file in denied){
            File.WriteAllText(Path.Combine(from,file),"SENSITIVE_FIXTURE "+file+" fixture_password fixture_bearer C:\\fixture\\id_private");
            File.WriteAllText(Path.Combine(to,file),"KEEP");
        }
#if SWITCH
        new SwitchPrefs{AutoKeepSaved=false,AutoCheckExit=true,CompactWindow=true}.Save(from);
        WriteFlag(Path.Combine(from,"path-alert.v1"),true,false);
        WriteFlag(Path.Combine(from,"advanced-nav.v1"),false,true);
#endif
        var data=StoreAt(from).Capture();
        B(data.assets.Length==1&&data.assets[0].id==device,"device");
        B(data.profiles.direct.Same(profiles.direct)&&data.profiles.split.Same(profiles.split),"profiles");
        B(data.apps.Length==2&&data.display=="1|0|30","app and display");
#if SWITCH
        B(data.options.compact&&!data.options.keep&&data.options.exit&&!data.options.quiet&&data.options.advanced,"switch settings");
#else
        B(data.options==null,"readonly capture");
        data.options=new ConfigBackup.Options{compact=true,advanced=true};
#endif
        var blob=data.Encode();
        var path=Path.Combine(dir,"demo.sinan-backup");
        NewLocalFile(path,blob);
        blob=ConfigStore.ReadFile(path);
        var plain=Encoding.UTF8.GetString(ConfigBackup.Unprotect(blob));
        B(!Encoding.UTF8.GetString(blob).Contains("synthetic-note"),"encrypted");
        foreach(var field in denied.Concat(new[]{"access_ref","fixture_user_214","22447","fixture_password","fixture_bearer",
             "id_private","SENSITIVE_FIXTURE","identity","startup","password","secret","history"}))
            B(!plain.Contains(field),"excluded "+field);
        B(Refused(()=>ProtectedData.Unprotect(blob.Skip(32).ToArray(),null,DataProtectionScope.CurrentUser)),"independent purpose");
        B(plain.Contains("synthetic-note")&&plain.Contains("editor"),"allowlisted data");
        var target=StoreAt(to);
        var p=target.Prepare(blob,()=>s);
        B(!File.Exists(profilePath)&&!File.Exists(pref)&&!File.Exists(Path.Combine(to,"assets.db")),"preview read only");
        B(p.includeProfiles&&p.merge.add.Length==1&&p.notice.Contains("新增 1 台"),"preview");
        var foreign=Fake.Fixture();foreign.guid=Guid.NewGuid().ToString("D");
        B(Refused(()=>target.Restore(p,foreign))&&!File.Exists(pref),"adapter changed during preview");
        target.Restore(p,s);
        B(DeckPreferences.Read(pref)=="1|0|30"&&new FileInfo(pref).Length==6,"display round trip");
        B(target.Capture().apps.SequenceEqual(data.apps),"app round trip");
        B(Data.Decode<Profiles>(File.ReadAllText(profilePath)).direct.Same(profiles.direct),"profiles round trip");
        var devices=Catalog.ReadDevices(Path.Combine(to,"assets.db"));
        B(devices.records.Count==1&&devices.credentials.Count==0,"no identity restored");
        B(target.Prepare(blob,()=>s).merge.add.Length==0,"skip duplicate assets");
#if SWITCH
        var opt=target.Capture().options;
        B(opt.compact&&!opt.keep&&opt.exit&&opt.advanced&&!opt.quiet,"full restore");
#else
        B(!File.Exists(Path.Combine(to,"prefs.v1"))&&!File.Exists(Path.Combine(to,"advanced-nav.v1")),"readonly skips full options");
#endif
        var saved=File.ReadAllBytes(profilePath);
        data.display="0|1|15";data.options=null;
        B(!target.Prepare(blob,()=>null).includeProfiles,"unavailable adapter");
        var moved=target.Prepare(data.Encode(),()=>foreign);
        B(!moved.includeProfiles&&moved.notice.Contains("方案属于其他网卡"),"foreign preview");
        target.Restore(moved,foreign);
        B(saved.SequenceEqual(File.ReadAllBytes(profilePath))&&DeckPreferences.Read(pref)=="0|1|15","foreign skip, display restored");
        foreach(string file in denied)B(File.ReadAllText(Path.Combine(to,file))=="KEEP","untouched "+file);
        var stale=target.Prepare(blob,()=>s);
        DeckPreferences.Write(pref,"0|1|15","0|1|60");
        B(Refused(()=>target.Restore(stale,s))&&DeckPreferences.Read(pref)=="0|1|60","stale preview");
        // Hold the app file without delete sharing, forcing failure after display replacement.
        var interrupted=target.Prepare(blob,()=>s);
        using(File.Open(Path.Combine(to,"watched-apps.v1"),FileMode.Open,FileAccess.Read,FileShare.Read))
            B(Refused(()=>target.Restore(interrupted,s))&&DeckPreferences.Read(pref)=="0|1|60","rollback on file failure");
        var bad=(byte[])blob.Clone();bad[bad.Length-1]^=1;
        bool touched=false;
        B(Refused(()=>target.Prepare(bad,()=>{touched=true;return s;}))&&!touched,"corrupt before adapter lookup");
        using(var sha=SHA256.Create())sha.ComputeHash(bad,32,bad.Length-32).CopyTo(bad,0);
        B(Refused(()=>target.Prepare(bad,()=>s)),"tampered DPAPI");
        B(Refused(()=>target.Prepare(new byte[ConfigBackup.Limit+1],()=>s)),"oversize");
        using(var f=File.Create(path))f.SetLength(ConfigBackup.Limit+1);
        B(Refused(()=>ConfigStore.ReadFile(path)),"disk limit");
        foreach(string invalid in new[]{"{}",plain.Replace("\"schema\":1","\"schema\":2"),plain.Replace("\"schema\":1","\"schema\":1,\"extra\":0"),
            plain.Replace("\"gateway\":","\"credential\":0,\"gateway\":"),plain.Replace("editor","bad|app"),plain.Replace("1|0|30","2|0|30"),
            plain.Replace(s.guid,"bad"),plain.Replace("192.0.2.3","192.0.2.4"),plain.Replace("\"archived\":false","\"archived\":false,\"access_ref\":true")}){
            B(invalid!=plain&&Refused(()=>target.Prepare(ConfigBackup.Protect(Encoding.UTF8.GetBytes(invalid)),()=>s)),"strict schema");
        }
        B(DeckPreferences.Read(pref)=="0|1|60"&&File.ReadAllBytes(profilePath).SequenceEqual(saved),"rejects preserve files");
        data.profiles=null;
        B(!target.Prepare(data.Encode(),()=>{throw new Exception("unexpected lookup");}).includeProfiles,"no profile lookup");
    }

    static string SampleRelease(string tag,string url=null,string date="2026-12-20T03:04:05Z"){
        return "{\"tag_name\":\""+tag+"\",\"html_url\":\""+(url??"https://github.com/Nisaka520/Sinan/releases/tag/"+tag)+
            "\",\"assets\":[{\"ignored\":123}]"+(date==null?"":",\"published_at\":\""+date+"\"")+"}";
    }
    async Task LoopbackRelease(int status,string response,bool slow=false,bool sized=true){
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try{
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            var server=Task.Run(async ()=>{
                using(var peer=await listener.AcceptTcpClientAsync())
                using(var stream=peer.GetStream())
                using(var reader=new StreamReader(stream,Encoding.ASCII)){
                    string header="",line;
                    while(!String.IsNullOrEmpty(line=await reader.ReadLineAsync()))header+=line+"\n";
                    bool valid=header.StartsWith("GET / HTTP/")&&header.Contains("Sinan/1.0.0")&&header.Contains("application/vnd.github+json");
                    var body=Encoding.UTF8.GetBytes(response);
                    var head=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" Local\r\nContent-Type: application/json\r\nConnection: close\r\n"+
                        (status==302?"Location: /redirect\r\n":"")+(sized?"Content-Length: "+body.Length+"\r\n":"")+"\r\n");
                    try{
                        await stream.WriteAsync(head,0,head.Length);
                        if(slow)await Task.Delay(550);
                        await stream.WriteAsync(body,0,body.Length);
                    }catch(IOException){}
                    return valid;
                }
            });
            ReleaseCheck result=null;
            Exception failure=null;
            try{result=await ReleaseCheck.LocalTest(port,slow?250:2500);}catch(Exception e){failure=e;}
            U(await Task.WhenAny(server,Task.Delay(3000))==server&&await server&&!listener.Pending(),"one local GET with required headers");
            if(slow)U(failure is TimeoutException,"timeout");
            else if(status==200&&response.Length<=65536)U(result!=null&&result.newer,"local success");
            else U(result==null&&failure!=null,"HTTP refusal "+status);
        }finally{listener.Stop();}
    }
    async Task TestBackupAndUpdate(string edition){
        string dir=Path.GetFullPath(Path.Combine("work","config-fixture-"+Guid.NewGuid().ToString("N")));
        try{TestConfigFiles(dir);}
        finally{
            if(Directory.GetParent(dir).FullName==Path.GetFullPath("work")&&Directory.Exists(dir)){
                ConfigStore.Ordinary(dir);Directory.Delete(dir,true);
            }
        }
        var current=new Version(1,0,0,0);
        var json=SampleRelease("v1.10.0");
        var next=ReleaseCheck.Parse(json,current);
        U(next.newer&&next.date=="2026-12-20"&&next.ReleasePage().EndsWith("/tag/v1.10.0"),"newer");
        U(ReleaseCheck.Parse(json,new Version(1,9,9)).newer,"numeric");
        foreach(string tag in new[]{"v1.0.0","v0.39.0"}){
            var prior=ReleaseCheck.Parse(SampleRelease(tag,null,null),current);
            U(!prior.newer&&prior.ReleasePage()==null&&prior.date=="","previous or equal");
        }
        foreach(string tag in new[]{"","v01.0.0","v1.0.00","v10000.0.0","v1.1.0-beta","1.0.0","v1.0.0.0","v1.2.3\\n","v1.2.３"})
            U(Refused(()=>ReleaseCheck.Parse(SampleRelease(tag),current)),"bad tag");
        foreach(string address in new[]{"javascript:alert(1)","https://example.invalid/releases/tag/v1.0.1",
            "https://github.com/Nisaka520/Sinan/issues","https://github.com/Nisaka520/Sinan/releases/tag/v1.0.2",
            "https://github.com/Nisaka520/Sinan/releases/tag/v1.0.1/..","https://github.com/Nisaka520/Sinan/releases/tag/v1.0.1?q"})
            U(Refused(()=>ReleaseCheck.Parse(SampleRelease("v1.0.1",address),current)),"bad page");
        foreach(string data in new[]{"{}","{",json.Replace("2026-12-20","2026-02-29"),json.Replace("03:04:05Z","bad"),
            json.Insert(1,"\"tag_name\":\"v0.9.9\","),json+new string(' ',65537),json+new string('字',22000)})
            U(Refused(()=>ReleaseCheck.Parse(data,current)),"bad response");
        foreach(int status in new[]{200,302,403,404,429})await LoopbackRelease(status,json);
        await LoopbackRelease(200,json,true);
        await LoopbackRelease(200,json+new string(' ',65536),false,false);
        await LoopbackRelease(200,json+new string(' ',65536));
        File.WriteAllText(Path.Combine("work","backup-update-"+edition+".log"),
            "PASS "+backupAssertions+" config backup checks; "+releaseAssertions+" release checks; 8 loopback responses");
    }
}
}
