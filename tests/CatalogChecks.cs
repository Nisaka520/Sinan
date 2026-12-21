using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void RequireTest(bool ok,string what){if(!ok)throw new Exception("catalog: "+what);}
    static void Reject(Action action){
        try{action();}catch(InventoryIssue){return;}
        throw new Exception("catalog accepted invalid input");
    }
    static Asset Example(string host,string parent="",params string[] links){
        return new Asset{id="",kind="linux",name="临时 · 检查",group="Lab",tags=new[]{"测试","NAS","nas"},
            note="synthetic-note-6128\n' | <example>",host=host,parent=parent,links=links};
    }
    static void TestCatalog(){
        TestTransfer();
        string file=Path.GetFullPath(Path.Combine("work","检查-"+Guid.NewGuid().ToString("N")+".db"));
        try{
            string one,two,three;
            foreach(var invalid in new[]{"192.0.2.999","127.0.0.1","ssh://test","[2001:db8::1]:22","user@host","host:22","a/b","::1","0","::","1.2.3"})
                try{Reject(()=>Catalog.Address(invalid));}catch{throw new Exception("address "+invalid);}
            RequireTest(Catalog.Address("SAMPLE.EXAMPLE")=="sample.example"&&Catalog.Address("2001:db8:0::8")=="2001:db8::8","canonical");
            Reject(()=>ReadDraft("{\"user\":\"unexpected\"}"));
            using(var c=new Catalog(file)){
                one=c.Put(0,Example("192.0.2.1"));
                two=c.Put(1,Example("192.0.2.2",one));
                three=c.Put(2,Example("192.0.2.3","",two));
                var b=c.Read();
                RequireTest(b.Require(two).links.Single()==three&&b.Require(one).tags.Length==2,"peers");
                var loop=b.Require(one);loop.parent=two;loop.links=new[]{three};
                Reject(()=>c.Put(3,loop));
                RequireTest(c.Read().Require(three).links.Single()==two,"rollback");
                Reject(()=>c.Archive(3,one,true));
                Reject(()=>c.Put(3,Example("192.0.2.4",one,one)));
                Reject(()=>c.Put(3,Example("192.0.2.3")));
                var secret=Example("192.0.2.5");secret.note="密码：不应留存";
                Reject(()=>c.Put(3,secret));
                var profile=new LinuxProfile{address="192.0.2.2",user="fake_user_71482",port=50231,identity=""};
                Reject(()=>c.Bind(3,one,profile));
                using(var editor=new IdentityEditor(b.Require(two),profile))RequireTest(editor.Result==null,"editor default");
                using(var window=new LinuxStatus(Fake.Fixture(),profile.address,true,profile)){
                    var boxes=window.Controls.OfType<TextBox>().ToDictionary(x=>x.AccessibleName);
                    RequireTest(boxes["小主机地址"].ReadOnly&&boxes["小主机地址"].Text==profile.address,"locked target");
                    RequireTest(boxes["SSH 用户名"].Text==profile.user&&boxes["SSH 端口"].Text=="50231","bound identity");
                    RequireTest(!window.Controls.OfType<Button>().Any(x=>x.Enabled&&
                        (x.Text=="加密保存连接"||x.Text=="清除记录"||x.Text=="查询一次")),"no global write or sample SSH");
                }
                c.Bind(3,two,profile);
                using(var other=new Catalog(file))Reject(()=>other.Put(3,Example("192.0.2.4")));
            }
            var bytes=File.ReadAllBytes(file);
            foreach(string s in new[]{"synthetic-note-6128","fake_user_71482","192.0.2.2","临时 · 检查"})
                RequireTest(!Encoding.UTF8.GetString(bytes).Contains(s)&&!Encoding.Unicode.GetString(bytes).Contains(s),"at rest");
            using(var c=new Catalog(file)){
                var b=c.Read();
                var payload=new JavaScriptSerializer().Serialize(View(b,"",""));
                RequireTest(b.revision==4&&b.credentials.Contains(two)&&c.Identity(b.Require(two)).user=="fake_user_71482","reopen");
                RequireTest(!payload.Contains("fake_user")&&!payload.Contains("\"port\"")&&!payload.Contains("\"identity\""),"boundary");
                var a=b.Require(two);a.host="192.0.2.5";Reject(()=>c.Put(4,a));
                a.host="192.0.2.2";a.group="Office";Reject(()=>c.Put(4,a));
                c.Archive(4,two,true);Reject(()=>c.Remove(5,two));
                RequireTest(c.Read().Require(three).links.Length==0,"detach");
                c.Bind(5,two,null);c.Archive(6,two,false);
                RequireTest(c.Read().Require(two).parent==""&&c.Identity(a)==null,"restore");
                Reject(()=>c.Remove(7,two));c.Archive(7,two,true);c.Remove(8,two);
                RequireTest(c.Read().records.Count==2,"purge");
            }
            using(var db=new LocalDb(file))db.Run("UPDATE asset SET body=(SELECT body FROM asset WHERE id=?) WHERE id=?",one,three);
            using(var c=new Catalog(file)){
                bool blocked=false;
                try{c.Read();}catch(CryptographicException){blocked=true;}
                RequireTest(blocked,"ciphertext binding");
            }
        }finally{if(File.Exists(file))File.Delete(file);}
    }
    static void TestJournal(string file,string large){
        var rows=RuleJournal.Read(file);
        RequireTest(rows.Length==0,"empty history");
        for(int i=0;i<12;i++)
            rows=RuleJournal.Update(file,rows,i+large.Substring(2),false);
        var stale=RuleJournal.Read(file);
        RequireTest(stale.Length==10&&stale[0].wire==large&&stale.Last().wire.StartsWith("2\n"),"history retention");
        RequireTest(!Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("worker1.exe"),"history encryption");
        rows=RuleJournal.Update(file,rows,large,false);
        RequireTest(rows[1].id==stale[1].id,"duplicate head");
        Reject(()=>RuleJournal.Update(file,stale,large,true));
        Reject(()=>RuleJournal.Update(file,stale,"0\n旧\tDIRECT",false));
        Reject(()=>RuleJournal.Update(file,rows,"0\n旧\tDIRECT",true));
        var compact=RuleJournal.Update(file,rows,large,true);
        RequireTest(RuleJournal.Read(file).Single().wire==large,"prune retains only latest");
        Reject(()=>RuleJournal.Update(file,rows,large,false));
        Reject(()=>RuleJournal.Update(file,compact,large,true));
        byte[] bad=File.ReadAllBytes(file);
        bad[bad.Length-1]^=1;
        File.WriteAllBytes(file,bad);
        bool stopped=false;
        try{RuleJournal.Update(file,compact,large,false);}catch(CryptographicException){stopped=true;}
        RequireTest(stopped&&File.ReadAllBytes(file).SequenceEqual(bad),"corrupt history preserved");
        string ext;bool named;
        var csv=TrialFile("csv|0|1,PROXY,DIRECT,0,;2;4,DIRECT,REJECT,1,",out ext,out named);
        RequireTest(ext=="csv"&&!named&&Encoding.UTF8.GetString(csv)=="\uFEFFline,from,to,rule,name\r\n1,PROXY,DIRECT,0,\r\n2,,,,\r\n4,DIRECT,REJECT,1,\r\n","exact CSV");
        foreach(string input in new[]{"sql|0|1","csv|0|","csv|1|0","json|1|1;1","csv|0|3;1","csv|0|1,PROXY,DIRECT,0,a.exe",
            "csv|1|1,DIRECT,PROXY,32,=bad.exe","json|1|1,DIRECT,PROXY,32,../a.exe","csv|0|1,DIRECT,REJECT,0,",
            "csv|0|2,PROXY,DIRECT,33,","json|1|3,PROXY,bad,1,a.exe","json|0|"+String.Join(";",Enumerable.Range(1,129))})
            Reject(()=>TrialFile(input,out ext,out named));
        Reject(()=>CaseFile("REJECT"));Reject(()=>CaseFile("DIRECT,PROXY,x.exe"));
        Reject(()=>CaseFile("DIRECT"+String.Concat(Enumerable.Repeat(",PROXY",33))));
        RequireTest(Encoding.UTF8.GetString(CaseFile("PROXY")).Contains("\"targets\":[]"),"no enabled rules");
    }
    static void TestLocalPackage(string folder){
        Directory.CreateDirectory(folder);
        const string name="RouteDeck-Console-0.10.0-x64.zip";
        string file=Path.Combine(folder,name);
        string sums=Path.Combine(folder,"SHA256SUMS.txt");
        try{
            File.WriteAllBytes(file,Encoding.ASCII.GetBytes("abc"));
            const string line="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  "+name;
            Reject(()=>ConsoleArchive.Verify(file));
            File.WriteAllText(sums,line+"\n");
            RequireTest(ConsoleArchive.Verify(file).CompareTo(new Version(0,9,9))>0,"numeric version order");
            RequireTest(File.ReadAllText(file)=="abc","verification leaves input untouched");
            foreach(string text in new[]{"",line+"\n"+line,line.Replace(name,"Other.zip"),line.Replace(name,"../"+name),
                line.Substring(1),new string('x',32769),line.Replace("ba78","0000")}){
                File.WriteAllText(sums,text);Reject(()=>ConsoleArchive.Verify(file));
            }
            File.WriteAllText(sums,line);
            foreach(string alt in new[]{"RouteDeck-Console-0.010.0-x64.zip","RouteDeck-Console-1.0.0.zip","invalid.exe"})
                Reject(()=>ConsoleArchive.Verify(Path.Combine(folder,alt)));
            File.AppendAllText(file,"x");Reject(()=>ConsoleArchive.Verify(file));
            File.WriteAllText(file,"");Reject(()=>ConsoleArchive.Verify(file));
        }finally{File.Delete(file);File.Delete(sums);Directory.Delete(folder);}
    }
    async Task TestSettings(){
        var core=view.CoreWebView2;
        TestLocalPackage(PreferenceFile+".test");
        RequireTest(DeckPreferences.Read(PreferenceFile)==null,"preferences not written until confirmed");
        await core.ExecuteScriptAsync("act('page6');act('pref:about')");
        await Expect("document.title==='司南 Sinan' && document.querySelector('.brand').innerText.includes('Sinan') && document.querySelector('.prefBrand').innerText.includes('司南 Sinan')");
        await Expect("$('license').textContent.includes('Copyright') && $('notice').textContent.includes('NOTICES AND INFORMATION')");
        await core.ExecuteScriptAsync("act('dismiss');act('hide');act('period1');act('tray')");
        await Expect("prefsWire()==='1|1|30' && tray");
        await core.ExecuteScriptAsync("act('pref:save')");
        await Expect("pref.saved==='1|1|30' && pref.saved===prefsWire()");
        RequireTest(DeckPreferences.Read(PreferenceFile)=="1|1|30","remembered choices");
        await core.ExecuteScriptAsync("act('hide');act('period2');act('tray')");
        await Expect("!hide && !tray && period===60");
        LoadPreferences();
        await Expect("hide && tray && period===30");
        RequireTest(tray.Visible&&minimize,"tray restored");
        await core.ExecuteScriptAsync("act('page0')");
        await Expect("!$('main').innerText.includes(state.ip)");
        await core.ExecuteScriptAsync("act('page6');act('tray');act('period2');act('hide')");
        await Expect("prefsWire()==='0|0|60'");
        await core.ExecuteScriptAsync("act('pref:save')");
        await Expect("pref.saved==='0|0|60'");
        Reject(()=>DeckPreferences.Write(PreferenceFile,"1|1|30","1|0|15"));
        foreach(string item in new[]{"1|0|60\n","2|1|15","1|1|99","0|0|15|0","0|0|ab"})
            Reject(()=>DeckPreferences.Write(PreferenceFile,"0|0|60",item));
        File.WriteAllText(PreferenceFile,"bad");
        LoadPreferences();
        await Expect("pref.locked && hide && !tray && period===60");
        SavePreferences("1|0|30");
        RequireTest(File.ReadAllText(PreferenceFile)=="bad","corrupt settings retained");
        await core.ExecuteScriptAsync("act('hide');act('page0')");
    }
    static void TestTransfer(){
        string path=Path.GetFullPath(Path.Combine("work","transfer-"+Guid.NewGuid().ToString("N")));
        try{
            var ruleFile=path+".draft";
            Reject(()=>RuleDraft.Validate("DIRECT|1,test.exe,PROXY|0,TEST.exe,DIRECT"));
            Reject(()=>RuleDraft.Validate("DIRECT|1,../run.exe,PROXY"));
            Reject(()=>RuleDraft.Validate("DIRECT|1,helper.exe,OTHER"));
            RuleDraft.Save(ruleFile,"DIRECT|1,sample.exe,REJECT");
            const string second="PROXY|0,test.exe,DIRECT";
            RuleDraft.Save(ruleFile,second);
            RequireTest(RuleDraft.Read(ruleFile)==second&&!Encoding.UTF8.GetString(File.ReadAllBytes(ruleFile)).Contains("test.exe"),"draft storage");
            var target=path+".sets";
            const string sets="1\n办公\tDIRECT\n演练\tPROXY|0,test.exe,DIRECT";
            Reject(()=>RuleCollection.Validate("0\nLab\tDIRECT\nlab\tPROXY"));
            Reject(()=>RuleCollection.Validate("0\nbad\tDIRECT\nbad/name\tDIRECT"));
            Reject(()=>RuleCollection.Validate("1\nLab\tDIRECT"));
            Reject(()=>RuleCollection.Validate("0\nLab\tDIRECT\n第二套\tPROXY|1,../bad.exe,PROXY"));
            string many=String.Join("",Enumerable.Range(1,32).Select(i=>"|1,worker"+i+".exe,DIRECT"));
            string max="11"+String.Join("",Enumerable.Range(1,12).Select(i=>"\n计划"+i+"\tPROXY"+many));
            RequireTest(max.Length>8192&&RuleCollection.Validate(max)==12,"collection limit");
            TestJournal(path+".history",max);
            Reject(()=>RuleCollection.Validate(max+"\n计划13\tDIRECT"));
            RuleCollection.Save(target,null,sets);
            Reject(()=>RuleCollection.Save(target,null,max));
            RequireTest(RuleCollection.Read(target)==sets&&!Encoding.UTF8.GetString(File.ReadAllBytes(target)).Contains("test.exe"),"encrypted collection");
            RuleCollection.Save(target,sets,max);
            Reject(()=>RuleCollection.Save(target,sets,sets));
            RequireTest(RuleCollection.Read(target)==max&&RuleDraft.Read(ruleFile)==second,"stale write rejected");
            var corrupt=File.ReadAllBytes(target);
            corrupt[corrupt.Length-1]^=1;
            File.WriteAllBytes(target,corrupt);
            bool failClosed=false;
            try{RuleCollection.Save(target,max,sets);}catch(CryptographicException){failClosed=true;}
            RequireTest(failClosed&&File.ReadAllBytes(target).SequenceEqual(corrupt),"tampered profiles retained");
            using(var src=new Catalog(path+".db"))
            using(var dst=new Catalog(path+"-copy.db")){
                string root=src.Put(0,Example("192.0.2.1"));
                string desk=src.Put(1,Example("192.0.2.10",root));
                string nas=src.Put(2,Example("192.0.2.11",root,desk));
                string old=src.Put(3,Example("192.0.2.12"));
                src.Archive(4,old,true);
                src.Bind(5,nas,new LinuxProfile{address="192.0.2.11",user="synthetic_only",port=22,identity=""});
                Reject(()=>src.Backup(5));
                byte[] raw=src.Backup(6);
                RequireTest(!Encoding.UTF8.GetString(raw).Contains("synthetic-note-6128"),"backup encryption");
                NewLocalFile(path+".rdassets",raw);
                bool refused=false;
                try{NewLocalFile(path+".rdassets",new byte[0]);}catch(IOException){refused=true;}
                RequireTest(refused,"backup must not replace existing file");
                raw=Catalog.ReadBackup(path+".rdassets");
                var all=dst.Preview(0,raw);
                RequireTest(all.add.Length==4&&all.skipped==0&&all.detached==0&&dst.Read().records.Count==0,"preview only");
                dst.Put(0,Example("192.0.2.1"));Reject(()=>dst.Merge(all));
                var plan=dst.Preview(1,raw);
                RequireTest(plan.skipped==1&&plan.detached==2&&plan.add.Length==3,"conflicts");
                dst.Merge(plan);
                var restored=dst.Read();
                RequireTest(restored.revision==2&&restored.records.Count==4&&restored.credentials.Count==0&&restored.Require(old).archived,"atomic import without SSH");
                RequireTest(restored.Require(desk).parent==""&&restored.Require(nas).links.Single()==desk,"relations");
                RequireTest(dst.Preview(2,raw).add.Length==0,"duplicate import");
                raw[raw.Length-1]^=1;
                Reject(()=>dst.Preview(2,raw));Reject(()=>dst.Preview(2,new byte[2097153]));
                RequireTest(dst.Read().revision==2,"tamper");
            }
            const string checks="ok,review,ok,unknown,blocked,ok,ok,review";
            string report=Harness("8,1,9,0|"+checks);
            RequireTest(report.Contains("RouteDeck.Harness/1")&&report.Contains("\"connections\":9")&&!report.Contains("192.0.2."),"report");
            Reject(()=>Harness("257,0,0,0|"+checks));Reject(()=>Harness("8,1,9,0|"+checks+",token"));
            Reject(()=>Harness("8,1,9,0|"+checks.Replace("blocked","user@example")));
        }finally{
            foreach(string suffix in new[]{".db","-copy.db",".rdassets",".draft",".sets",".history"})if(File.Exists(path+suffix))File.Delete(path+suffix);
        }
    }
    async Task TestSafetyFeatures(){
        var core=view.CoreWebView2;
        string[] cases={"exercise|0|loss|2200|500,2000","exercise|1|confirmed|4022|550,2000,3500",
            "exercise|2|final_failure|2300|500,2000","exercise|3|parent_exit|2210|500,2000",
            "exercise|4|timeout|20100|510,2000","exercise|1|closed|18|","exercise|2|cancelled|610|600"};
        foreach(var wire in cases){
            var text=Encoding.UTF8.GetString(ExerciseFile(wire));
            RequireTest(text.Contains("\"simulated\":true")&&text.Contains("RouteDeck.Drill/1")&&
                !text.Contains(".exe")&&!text.Contains("192.0.2."),"simulated report schema");
        }
        foreach(var wire in new[]{"exercise|0|loss|1800|500","exercise|1|confirmed|2200|500,2000",
            "exercise|3|confirmed|2120|500,2000","exercise|4|timeout|19999|","exercise|2|confirmed|2200|500,2000",
            "exercise|0|confirmed|2300|500,2000","exercise|4|closed|110|500","exercise|4|closed|900|450",
            "exercise|4|timeout|20100|20000","exercise|4|closed|8000|500,5000,4000","exercise|4|name|0|",
            "exercise|4|closed|0||anything","exercise|0|cancelled|3000|500,2000"})Reject(()=>ExerciseFile(wire));
        await core.ExecuteScriptAsync("act('page5');act('drill');$('scenario').value='2';act('startDrill');exerciseState.t-=550;tickDrill();exerciseState.t-=1600;tickDrill();act('keepDrill');act('drillReport')");
        await Expect("drillHistory[0].reason==='final_failure' && $('drillJSON').textContent.includes('restored')");
        string bridge=json.Deserialize<string>(await core.ExecuteScriptAsync("drillWire(drillHistory[0])"));
        RequireTest(Encoding.UTF8.GetString(ExerciseFile(bridge))==json.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify(drillHistory[0])")),"exercise preview parity");
        await core.ExecuteScriptAsync("act('dismiss');act('page0');act('risk:open');act('risk:pin')");
        await Expect("reference[0]==='match' && reference[1]==='match' && reference[2]==='gateway' && noDirect() && !$('modal').open");
        await core.ExecuteScriptAsync("act('page5');act('risk:observe')");
        await Expect("!observing && observation && observation.counts.join(',')==='3,1,1,0,0' && $('connectionSummary').innerText.includes('不同')");
        await Expect("observation.ipv6[4]===2 && !!$('ipv6Evidence')");
        Reject(()=>ParseSummary("9|10|20|0|0|0|same|1|0|0|0|20"));
        Reject(()=>ParseSummary("0|0|1|0|0|0|untrusted|1|0|0|0|1"));
        Reject(()=>ParseSummary("10|1|0|0|0|5|same|1|0|0|0|0"));
        Reject(()=>ParseSummary("10|1|0|0|0|0|same|1|0|0|0|0|other"));
        Reject(()=>ParseSummary("10|1|0|0|0|-1|unknown|-|-|-|-|-"));
        Reject(()=>ParseSummary("10|1|0|0|0|0|same|1|2|0|1|0"));
        Reject(()=>ParseSummary("10|1|2|0|0|0|same|1|0|0|1|0"));
        RequireTest(ParseSummary("0|0|0|0|0|0|unknown|-|-|-|-|-")!=null,"missing IPv6");
        await core.ExecuteScriptAsync("if(hide)act('hide');act('page4');act('gateway')");
        await Expect("!gatewayBusy && gatewaySample && gatewaySample.size===3 && gatewaySample.counts[0]===2 && $('gatewayAudit').innerText.includes('未匹配')");
        await core.ExecuteScriptAsync("act('page5')");
        int count;
        TestGatewayWatch();
        await TestQuickGateway();
        var script=GatewayScript("123:443,22:80",out count);
        RequireTest(count==2&&script.Contains("PAIRS = '123:443,22:80'")&&!script.Contains("__RD_PAIRS__")&&
            !script.Contains("\r")&&script.Length<32768,"fixed gateway template");
        foreach(var pair in new[]{"0:443","12:0","1:2:3","2:80,2:80","65536:80","2:4,","1:2\n","3:2'","03:1","1:2|3:4",
            String.Join(",",Enumerable.Range(1,65).Select(x=>x+":443"))})Reject(()=>GatewayScript(pair,out count));
        const string baseRow="kernel=6.1\nuptime=1728\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45\naudit=";
        foreach(var invalid in new[]{"ok|3|0|0|0|1|1|2|2|1|0","ok|1|0|0|0|2|1|2|1|1|0","ok|1|0|0|0|2|2|1|1|1|0",
            "partial|1|0|0|0|2|0|1|1|0|0","ok|2|0|0|0|1|1|2|2|1|0\nsecret=yes","untrusted","auth|0","empty",
            "ok|2|0|0|0|1|1|2|2|0|1","ok|2|0|0|0|1|1|2|2|0|0","ok|2|0|0|0|1|1|2|2|2|0"})
            Reject(()=>GatewayResult(baseRow+invalid,3,0));
        Reject(()=>GatewayResult(baseRow.Replace("|32|","|101|")+"auth",1,0));
        foreach(var status in new[]{"auth","missing","unavailable","invalid","empty","partial|0|0|0|2|1|2|0|2|0|0"})
            RequireTest(GatewayResult(baseRow+status,status=="empty"?0:3,1)!=null,"gateway status "+status);
        using(var window=new GatewayWindow(Fake.Fixture(),"")){
            var boxes=window.Controls.OfType<TextBox>().ToDictionary(x=>x.AccessibleName);
            RequireTest(boxes.Count==5&&boxes["控制口端口"].Text=="9090"&&boxes["控制口密钥"].UseSystemPasswordChar&&boxes["仅本次登录密码"].UseSystemPasswordChar&&boxes["仅本次登录密码"].Text==""&&
                boxes["普通账户"].Text==""&&boxes["SSH 端口"].Text=="22","blank native login, locked destination");
        }
        RequireTest(!Encoding.UTF8.GetString(File.ReadAllBytes(ReferenceFile)).Contains("192.0.2."),"protected path encryption");
        var alt=Fake.Fixture();
        alt.dns=new[]{"192.0.2.50"};
        RequireTest(PathReference.Inspect(ReferenceFile,alt,plans)[0]=="dns","DNS drift");
        alt.guid=Guid.NewGuid().ToString("D");
        RequireTest(PathReference.Inspect(ReferenceFile,alt,plans)[0]=="adapter","adapter drift");
        alt.active=new Route[0];
        RequireTest(PathReference.Inspect(ReferenceFile,alt,plans)[0]=="unknown","absent route");
        var broken=File.ReadAllBytes(ReferenceFile);broken[broken.Length-1]^=1;
        File.WriteAllBytes(ReferenceFile,broken);
        RequireTest(PathReference.Inspect(ReferenceFile,state,plans).All(x=>x=="unreadable"),"corrupt baseline");
        bool stopped=false;
        try{PathReference.Capture(ReferenceFile,state);}catch(IOException){stopped=true;}
        RequireTest(stopped&&File.ReadAllBytes(ReferenceFile).SequenceEqual(broken),"baseline never overwritten");
        var old=new[]{RuleRevision.Make("0\n基准\tDIRECT",600),RuleRevision.Make("0\n历史\tPROXY",500)};
        var legacy=ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(old)),Encoding.UTF8.GetBytes("RouteDeck/ProcessDraft/3"),DataProtectionScope.CurrentUser);
        File.WriteAllBytes(OldJournalFile,legacy);
        File.Delete(JournalFile); // All paths in this test host are temporary fixtures.
        ReadRules();
        await Expect("ruleUI.legacy && journal.versions.length===2 && currentProfile().name==='基准'");
        string token=new string('a',32)+"@123";
        Reject(()=>RuleCollection.Validate("0\n基准\tDIRECT\t"+token));
        Reject(()=>RuleCollection.Validate("0\n基准\tDIRECT\t"+token+"\n新\tDIRECT\t"+token,true));
        Reject(()=>RuleCollection.Validate("0\n基准\tDIRECT\tbad",true));
        Reject(()=>CheckNewMembers("0\n基准\tDIRECT\t"+token));
        var ids=Enumerable.Range(1,257).Select(i=>i.ToString("x32")+"@123").ToArray();
        RequireTest(RuleCollection.Validate("0\n基准\tDIRECT\t"+String.Join(",",ids.Take(256)),true)==1,"full reference list");
        Reject(()=>RuleCollection.Validate("0\n基准\tDIRECT\t"+String.Join(",",ids),true));
        await core.ExecuteScriptAsync("act('page7');act('link:edit:'+book.devices[0].id);act('link:confirm');act('rule:save')");
        await Expect("page===10 && !ruleUI.legacy && journal.versions.length===3 && profilesWire()===ruleUI.saved && currentProfile().members.length===1");
        RequireTest(File.ReadAllBytes(OldJournalFile).SequenceEqual(legacy)&&RuleJournal.Read(JournalFile).Last().id==old.Last().id,"old history retained");
        await core.ExecuteScriptAsync("installProfiles(0,[['空',blankRules()]])");
        ReadRules();
        await Expect("memberOwner(book.devices[0].id)===0 && !membership(currentProfile().members[0]).status");
        await core.ExecuteScriptAsync("act('page0')");
    }
    async Task TestAssetPage(){
        var core=view.CoreWebView2;
        await Expect("book.version===0 && book.devices.length===0");
        await core.ExecuteScriptAsync("act('page7');act('asset:new');$('aName').value='测试库';$('aHost').value='192.0.2.17';$('aNote').value='one|two';act('asset:save')");
        await Expect("!$('modal').open && book.version===1 && book.devices[0].note==='one|two'");
        await core.ExecuteScriptAsync("act('asset:new');$('aName').value='重复';$('aHost').value='192.0.2.17';act('asset:save')");
        await Expect("$('modal').open&&$('feedback').innerText.includes('相同地址')");
        await core.ExecuteScriptAsync("act('dismiss');act('asset:edit');$('aTags').value='主机 备用';act('asset:save')");
        await Expect("book.version===2 && book.devices[0].tags.length===2");
        await core.ExecuteScriptAsync("act('asset:archive');act('asset:confirmArchive')");
        await Expect("book.version===3 && book.devices[0].archived");
        await core.ExecuteScriptAsync("act('asset:bin');act('asset:restore')");
        await Expect("book.version===4 && !book.devices[0].archived");
        await core.ExecuteScriptAsync("act('asset:new');$('aName').value='书房交换机';$('aName').oninput();act('ops:accept')");
        await Expect("$('aKind').value==='switch'");
        await core.ExecuteScriptAsync("act('dismiss');act('page9');act('ops:report')");
        await Expect("reportCopy.source==='desktop' && reportCopy.counts.active===1 && reportCopy.counts.isolated===1 && reportCopy.checks.length===8 && !$('reportJSON').innerText.includes('192.0.2.')");
        string wire=await core.ExecuteScriptAsync("Object.values(reportCopy.counts).join(',')+'|'+reportCopy.checks.map(x=>x.status).join(',')");
        string expected=await core.ExecuteScriptAsync("JSON.stringify(reportCopy)");
        RequireTest(Harness(json.Deserialize<string>(wire))==json.Deserialize<string>(expected),"Harness wire round trip");
        await core.ExecuteScriptAsync("act('dismiss');act('page10')");
        await Expect("ruleUI.model.rules.length===0 && !$('rulePreview').innerText.includes('browser.exe')");
        RuleDraft.Save(DraftFile,"DIRECT|1,legacy.exe,DIRECT");
        ReadRules();
        await Expect("ruleUI.legacy && ruleUI.model.rules[0].name==='legacy.exe'");
        const string prior="0\n旧方案\tDIRECT|1,legacy.exe,DIRECT";
        RuleCollection.Save(RuleFile,null,prior);
        ReadRules();
        await Expect("ruleUI.legacy && currentProfile().name==='旧方案' && journal.versions.length===1");
        await core.ExecuteScriptAsync("act('profile:manage');act('profile:new');$('profileName').value='测试二';act('profile:commit:new')");
        await Expect("profiles.list.length===2 && profiles.index===1 && !ruleUI.model.rules.length");
        await core.ExecuteScriptAsync("act('rule:new');$('procInput').value='test.exe';act('rule:store:-1');act('rule:format:1')");
        await Expect("$('ruleHit').innerText.includes('命中') && $('rulePreview').innerText.includes('process_name')");
        await core.ExecuteScriptAsync("act('rule:toggle:0');act('rule:save')");
        await Expect("!ruleUI.legacy && ruleUI.saved===profilesWire() && ruleWire()==='DIRECT|0,test.exe,PROXY'");
        RequireTest(RuleDraft.Read(DraftFile)=="DIRECT|1,legacy.exe,DIRECT","read-only migration");
        RequireTest(RuleCollection.Read(RuleFile)==prior&&RuleJournal.Read(JournalFile).Last().wire==prior,"sets migration");
        await core.ExecuteScriptAsync("installProfiles(0,[['空',blankRules()]]);ruleUI.saved=null");
        ReadRules();
        await Expect("profiles.list.length===2 && profiles.index===1 && !ruleUI.model.rules[0].enabled && profilesWire()===ruleUI.saved");
        await core.ExecuteScriptAsync("act('profile:view:2');$('batchNames').value='test.exe';$('batchNames').dispatchEvent(new Event('input'))");
        await Expect("$('batchReport').innerText.includes('默认路径')");
        await core.ExecuteScriptAsync("profiles.batch='test.exe\\n\\n=x.exe\\nlegacy.exe';act('archive:batch')");
        string ext;bool named;
        foreach(string format in new[]{"csv","json"})foreach(bool names in new[]{true,false}){
            await core.ExecuteScriptAsync("$('batchType').value='"+format+"';$('batchNamesOpt').checked="+(names?"true":"false")+";$('batchType').onchange()");
            string input=json.Deserialize<string>(await core.ExecuteScriptAsync("journal.exported.wire.slice(6)"));
            string result=Encoding.UTF8.GetString(TrialFile(input,out ext,out named));
            RequireTest(ext==format&&named==names&&!result.Contains("=x.exe"),"report options");
            if(format=="csv")RequireTest(result=="\uFEFF"+json.Deserialize<string>(await core.ExecuteScriptAsync("journal.exported.text")),"CSV preview");
            else await Expect("(()=>{let a="+result+",b=JSON.parse(journal.exported.text);return a.schema===b.schema && a.source===b.source && a.includesNames===b.includesNames && a.rows.length===3 && a.rows.every((r,i)=>Object.keys(r).every(k=>r[k]===b.rows[i][k]))})()");
        }
        await core.ExecuteScriptAsync("act('dismiss')");
        await core.ExecuteScriptAsync("act('profile:view:3')");
        await Expect("document.querySelector('[data-id=engine]').dataset.status==='unknown'");
        await core.ExecuteScriptAsync("act('archive:case')");
        var sample=CaseFile(json.Deserialize<string>(await core.ExecuteScriptAsync("journal.exported.wire.slice(5)")));
        await Expect("JSON.stringify(JSON.parse(journal.exported.text))===JSON.stringify("+Encoding.UTF8.GetString(sample)+")");
        await core.ExecuteScriptAsync("act('dismiss')");
        await core.ExecuteScriptAsync("act('profile:view:0');installProfiles(11,Array.from({length:12},(_,i)=>['方案'+i,{fallback:'DIRECT',rules:Array.from({length:32},(_,j)=>({name:'sample-process-'+j+'.exe',target:'PROXY',enabled:true}))}]));act('rule:save')");
        await Expect("profilesWire().length>8192 && ruleUI.saved===profilesWire()");
        await core.ExecuteScriptAsync("installProfiles(0,[['空',blankRules()]]);ruleUI.saved=null");
        ReadRules();
        await Expect("profiles.list.length===12 && profiles.index===11 && profiles.list.every(p=>p.model.rules.length===32) && ruleUI.saved===profilesWire()");
        await Expect("journal.versions.length===3 && journal.versions[2].when===0");
        await core.ExecuteScriptAsync("act('archive:list')");
        await Expect("journal.wire && $('revPreview').innerText.includes('测试二')");
        await core.ExecuteScriptAsync("act('archive:restore')");
        await Expect("profiles.list.length===2 && profiles.index===1 && ruleUI.saved!==profilesWire()");
        RequireTest(RuleJournal.Read(JournalFile).Length==3,"restore changes editor only");
        await core.ExecuteScriptAsync("act('archive:undo');act('archive:list');act('archive:prune');act('archive:confirmPrune')");
        await Expect("journal.versions.length===1 && profiles.list.length===12 && ruleUI.saved===profilesWire() && !$('modal').open");
        RequireTest(RuleJournal.Read(JournalFile).Length==1&&RuleCollection.Read(RuleFile)==prior,"old file untouched");
        await core.ExecuteScriptAsync("act('page0')");
    }
}
}
