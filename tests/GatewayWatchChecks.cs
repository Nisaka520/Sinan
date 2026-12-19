using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestGatewayWatch(){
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
    static void RejectGatewayLaunch(GatewayWatchSession session){
        RequireTest(!session.TryBegin(Int64.MaxValue),"retired session cannot schedule");
        bool blocked=false;
        try{session.Launch(new ProcessStartInfo());}
        catch(OperationCanceledException){blocked=true;}
        RequireTest(blocked,"retired session cannot start a process");
    }
}
}
