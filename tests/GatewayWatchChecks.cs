using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestGatewayWatch(){
        TestSavedGatewayLogin();
        const string row="kernel=6.1\nuptime=1728\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45";
        var old=GatewayResult(row+"\naudit=empty",0,0);
        var newSample=GatewayResult(row+"|86\naudit=empty",0,0);
        var noCpu=GatewayResult(row+"|-\naudit=empty",0,0);
        RequireTest(old.cpu==null&&noCpu.cpu==null&&newSample.cpu==86&&old.stats.SequenceEqual(newSample.stats),
            "old and new gateway metric formats");
        Reject(()=>GatewayResult(row+"|101\naudit=empty",0,0));
        Reject(()=>GatewayResult(row+"|24|20\naudit=empty",0,0));
        var route=Fake.Fixture();
        var login=new LinuxProfile{address=route.active[0].gateway,user="mock",port=2222};
        foreach(int invalid in new[]{-1,0,119,121,301,601})RequireTest(!GatewayWatchSession.ValidInterval(invalid),"fixed intervals");
        foreach(int interval in new[]{120,300,600}){
            using(var session=new GatewayWatchSession(route,login,1,interval,new char[0],0)){
                RequireTest(!session.UsesPassword&&session.TryBegin(5)&&!session.TryBegin(6),"first authorized sample is immediate and exclusive");
                session.Complete(10,newSample);
                RequireTest(!session.TryBegin(interval*1000L+9)&&session.TryBegin(interval*1000L+10),"interval starts after previous sample");
                session.Dispose();
                RejectGatewayLaunch(session);
            }
        }
        foreach(string status in new[]{"auth","missing","unavailable","invalid","partial|0|0|0|2|1|2|0|2|0|0"}){
            using(var session=new GatewayWatchSession(route,login,1,120,new char[0],0)){
                var failed=GatewayResult(row+"\naudit="+status,3,0);
                bool stopped=false;
                try{session.Complete(10,failed);}
                catch(GatewayWatchError e){stopped=e.Reason=="audit";}
                RequireTest(stopped,"gateway audit failure retires authorization");
                RejectGatewayLaunch(session);
            }
        }
        var chars=new[]{'m','"', '\\', '\u4e2d', '\ud83d', '\ude00'};
        using(var session=new GatewayWatchSession(route,login,1,120,chars,chars.Length)){
            Array.Clear(chars,0,chars.Length);
            RequireTest(session.UsesPassword,"in-memory password mode");
            var input=session.Input(route.ip,login,"fixed-probe");
            try{
                var wire=Encoding.UTF8.GetString(input).Split('\n');
                var local=new JavaScriptSerializer().DeserializeObject(wire[0]) as System.Collections.Generic.Dictionary<string,object>;
                RequireTest(wire.Length==2&&wire[1]=="fixed-probe"&&
                    (string)local["password"]=="m\"\\\u4e2d\ud83d\ude00"&&(string)local["source"]==route.ip&&
                    (string)local["address"]==login.address&&(int)local["port"]==login.port,"password escaping and fixed destination");
            }finally{Array.Clear(input,0,input.Length);}
            session.Dispose();
            RejectGatewayLaunch(session);
            bool revoked=false;
            try{session.Input(route.ip,login,"fixed-probe");}
            catch(OperationCanceledException){revoked=true;}
            RequireTest(revoked,"disposed authorization cannot decrypt the password");
        }
        RequireTest(GatewayTransportReason(true,52,null)=="identity"&&GatewayTransportReason(true,53,null)=="auth"&&
            GatewayTransportReason(false,255,"Host key verification failed.")=="identity"&&
            GatewayTransportReason(false,255,"Permission denied (publickey).")=="auth"&&
            GatewayTransportReason(false,255,"Connection timed out")=="timeout"&&
            GatewayTransportReason(false,255,"Connection refused")=="connection","classified transport failures");
        using(var window=new GatewayWatchWindow(route,1,120)){
            var boxes=window.Controls.OfType<TextBox>().ToDictionary(x=>x.AccessibleName);
            var password=boxes["仅本次会话登录密码"];
            RequireTest(password.UseSystemPasswordChar&&password.TextLength==0&&boxes["普通账户"].TextLength==0&&
                boxes["SSH 端口"].Text=="22"&&window.TakeSession()==null,"native authorization defaults to no session");
            boxes["普通账户"].Text="mock";
            password.Text="mock-密码";
            typeof(GatewayWatchWindow).GetMethod("Authorize",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(window,null);
            using(var authorized=window.TakeSession()){
                RequireTest(window.DialogResult==DialogResult.OK&&authorized!=null&&authorized.UsesPassword&&
                    password.TextLength==0,"native authorization protects and clears typed password");
            }
        }
    }
    static void TestSavedGatewayLogin(){
        int count=0;
        Action<bool,string> check=(ok,name)=>{RequireTest(ok,name);count++;};
        var route=Fake.Fixture();
        string gateway=route.active[0].gateway;
        string prefix=Path.GetFullPath(Path.Combine("work","gateway-"+Guid.NewGuid().ToString("N")));
        string path=prefix+".db",key=prefix+".fixture";
        var profile=new LinuxProfile{address=gateway,user="operator",port=22347,identity=key};
        var device=new LinuxProfile{address=gateway,user="fixture_reader",port=22348,identity=""};
        Func<string,LinuxProfile> missing=k=>null;
        try{
            File.WriteAllText(key,"synthetic file, never used for a connection");
            string requested=null;
            var saved=SavedGatewayLogin(route,path,k=>{requested=k;return profile;});
            check(requested=="linux-"+Guid.Parse(route.guid).ToString("N"),"per-adapter lookup");
            check(saved!=null&&saved!=profile&&saved.user==profile.user&&saved.port==profile.port&&saved.identity==key,"native profile copy");
            check(SavedGatewayLogin(route,path,missing)==null&&!File.Exists(path),"missing catalog not created");
            var other=new LinuxProfile{address="192.0.2.99",user="operator",port=22};
            check(SavedGatewayLogin(route,path,k=>other)==null,"address mismatch ignored");
            var bad=Fake.Fixture();
            bad.active=new[]{route.active[0],route.active[0]};
            int reads=0;
            Func<string,LinuxProfile> track=k=>{reads++;return profile;};
            check(SavedGatewayLogin(bad,path,track)==null,"ambiguous routes");
            bad.active=null;
            check(SavedGatewayLogin(null,path,track)==null&&SavedGatewayLogin(bad,path,track)==null&&reads==0,"no reads without route");
            bad=Fake.Fixture();bad.connected=false;
            check(SavedGatewayLogin(bad,path,track)==null,"disconnected route rejected");
            string id;
            using(var db=new Catalog(path)){
                id=db.Put(0,Example(gateway));
                check(SavedGatewayLogin(route,path,missing)==null,"unbound device");
                db.Bind(1,id,device);
            }
            var before=File.ReadAllBytes(path);
            check(SavedGatewayLogin(route,path,k=>profile).user==profile.user,"vault wins over catalog");
            check(SavedGatewayLogin(route,path,missing).user==device.user,"unique matching device");
            check(SavedGatewayLogin(route,path,k=>other).port==device.port,"other address falls back");
            check(SavedGatewayLogin(route,path,k=>{throw new InvalidDataException();}).user==device.user,"unreadable vault falls back");
            check(SavedGatewayLogin(route,path,k=>new LinuxProfile{address=gateway,user="operator",port=0}).port==device.port,"invalid port falls back");
            check(SavedGatewayLogin(route,path,k=>new LinuxProfile{address=gateway,user="operator",port=22,identity=key+".missing"}).user==device.user,"unavailable key falls back");
            check(File.ReadAllBytes(path).SequenceEqual(before),"no catalog changes");
            using(var db=new Catalog(path)){
                check(db.Read().revision==2,"same revision");
                var duplicate=Example(gateway);duplicate.group="Other";
                string id2=db.Put(2,duplicate);
                check(SavedGatewayLogin(route,path,missing)==null,"duplicate even if one unbound");
                db.Bind(3,id2,profile);
                check(SavedGatewayLogin(route,path,missing)==null,"ambiguous credentials");
                db.Archive(4,id,true);
                check(SavedGatewayLogin(route,path,missing).identity==key,"only active binding used");
                db.Archive(5,id2,true);
                check(SavedGatewayLogin(route,path,missing)==null,"archived profile ignored");
            }
            File.WriteAllText(path,"corrupt");
            check(SavedGatewayLogin(route,path,missing)==null&&File.ReadAllText(path)=="corrupt","corruption leaves manual entry");
            using(var win=new GatewayWindow(route,"",other))
                check(win.Controls.OfType<TextBox>().Single(x=>x.AccessibleName=="普通账户").TextLength==0,"mismatched dialog stays blank");
            const string temporary="fixture-phrase";
            foreach(string change in new[]{"keep","user","port","password","clear"}){
                foreach(bool watch in new[]{false,true}){
                    using(Form form=watch?(Form)new GatewayWatchWindow(route,1,120,saved):new GatewayWindow(route,"",saved)){
                        var boxes=form.Controls.OfType<TextBox>().ToDictionary(x=>x.AccessibleName);
                        var user=boxes["普通账户"];var port=boxes["SSH 端口"];
                        var secret=boxes[watch?"仅本次会话登录密码":"仅本次登录密码"];
                        check(user.Text==profile.user&&port.Text=="22347"&&secret.TextLength==0&&form.ActiveControl is Button,"native prefill and action focus");
                        check(form.Controls.OfType<Label>().Any(x=>x.Text.Contains("已载入")),"native hint");
                        if(change=="user")user.Text="another";
                        if(change=="port")port.Text="22349";
                        if(change=="password"||change=="clear")secret.Text=temporary;
                        if(change=="clear")secret.Clear();
                        LinuxProfile actual=null;
                        bool passwordMode=false;
                        if(watch){
                            var dialog=(GatewayWatchWindow)form;
                            typeof(GatewayWatchWindow).GetMethod("Authorize",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(dialog,null);
                            using(var session=dialog.TakeSession()){
                                actual=session.Login;passwordMode=session.UsesPassword;
                                var wire=new JavaScriptSerializer().Serialize(WatchMessage("gateway","sample",1,120,false,0,null,actual));
                                check(wire.Contains("\"sample\":null")&&!wire.Contains("2234")&&!wire.Contains("fixture")&&
                                    !wire.Contains("operator")&&!wire.Contains("another"),"watch event refuses native login");
                            }
                        }else{
                            var dialog=(GatewayWindow)form;
                            dialog.MockQuery=(p,pw)=>{actual=p;passwordMode=pw==temporary;return new GatewayReadingData{status="empty"};};
                            dialog.Submit().GetAwaiter().GetResult();
                            var wire=new JavaScriptSerializer().Serialize(GatewayMessage(1,dialog.Result));
                            check(!wire.Contains("operator")&&!wire.Contains("another")&&!wire.Contains("2234")&&!wire.Contains("fixture")&&
                                !wire.Contains("identity")&&!wire.Contains("password")&&!wire.Contains("user")&&!wire.Contains("port"),"gateway event excludes login");
                        }
                        check(actual!=null&&actual.address==gateway&&actual.user==user.Text&&actual.port.ToString()==port.Text,"native submission follows form");
                        check(actual.identity==((change=="keep"||change=="clear")?key:null),"only original key with matching public-key login");
                        check(secret.TextLength==0&&passwordMode==(change=="password")&&form.DialogResult==DialogResult.OK,"password cleared and isolated");
                    }
                }
            }
            File.WriteAllText(Path.Combine("work","gateway-login.log"),"PASS "+count+" offline saved gateway login checks");
        }finally{File.Delete(path);File.Delete(key);}
    }
    static void RejectGatewayLaunch(GatewayWatchSession session){
        RequireTest(!session.TryBegin(Int64.MaxValue),"retired session cannot schedule");
        bool blocked=false;
        try{session.Launch(new ProcessStartInfo());}
        catch(OperationCanceledException){blocked=true;}
        RequireTest(blocked,"retired session cannot start a process");
    }
}
}
