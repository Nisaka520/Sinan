using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestSlotProtocol(){
        int checks=0;
        Action<bool,string> verify=(ok,why)=>{RequireTest(ok,why);checks++;};
        Action<Action> deny=action=>{Reject(action);checks++;};
        var custom=WatchedApps.Parse(" chrome.ExE ,Code,code.exe,Telegram,editor,player,music,SlotMarker");
        verify(custom.SequenceEqual(new[]{"chrome","Code","Telegram","editor","player","music","SlotMarker"}),"trim, strip and fold");
        verify(WatchedApps.Names(null).Length==3&&WatchedApps.Parse("").Length==0,"fixed slots");
        verify(WatchedApps.Normalize(new string('X',48)+".exe").Length==48,"name boundary");
        foreach(string x in new[]{"ChatGPT.exe","codex","CODEX-APP-SERVER","a b","a;z","a|b","a\t","a\n","a\0","\"bad\"",
            "a\\b","a/b","a'b","a,,b",",a","a,","*",new string('a',49),"a,b,c,d,e,f,g,h",".exe","x.exe.exe","测试"})
            deny(()=>WatchedApps.Parse(x));
        deny(()=>WatchedApps.Names(new[]{"a,b"}));
        deny(()=>WatchedApps.Names(new[]{"a","A"}));
        string file=Path.Combine("work",Guid.NewGuid().ToString("N")+".app-test");
        try{
            bool damaged;
            var empty=WatchedApps.Load(file,out damaged);
            verify(!damaged&&empty.Length==0,"default");
            WatchedApps.Save(file,empty,custom);
            verify(WatchedApps.Load(file,out damaged).SequenceEqual(custom)&&!damaged&&
                !Encoding.ASCII.GetString(File.ReadAllBytes(file)).Contains("SlotMarker"),"encrypted list");
            deny(()=>WatchedApps.Save(file,empty,empty));
            WatchedApps.Save(file,custom,empty);
            verify(WatchedApps.Load(file,out damaged).Length==0&&!damaged,"clear");
            File.WriteAllText(file,"broken");
            verify(WatchedApps.Load(file,out damaged).Length==0&&damaged,"fallback");
            bool refused=false;
            try{WatchedApps.Save(file,empty,custom);}catch{refused=true;}
            verify(refused&&File.ReadAllText(file)=="broken","preserve damage");
        }finally{File.Delete(file);}
        var json=new JavaScriptSerializer();
        var scan=ParseActiveApps("Code|14\r\nTelegram|3");
        verify(json.Serialize(scan)=="[{\"name\":\"Code\",\"count\":14},{\"name\":\"Telegram\",\"count\":3}]","scan projection");
        foreach(string invalid in new[]{"Idle|1","System|9","|2","bad name|2","foo|2|3","Code|0","foo|1\nFoo|2",
            String.Join("\n",Enumerable.Range(0,13).Select(i=>"x"+i+"|2"))})deny(()=>ParseActiveApps(invalid));
        const string prefix="1|0|0|0|0|0|none|0|0|0|0|0|";
        const string header="kernel=6.1\nuptime=1728\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45\naudit=ok|1|0|0|0|0|0|0|1|0|0\nproxy=0,0||\napps=p";
        for(int n=3;n<=10;n++){
            string input=prefix+String.Join(";",Enumerable.Range(0,n).Select(i=>i+",1,0,0,0,0,0,0,0"));
            var summary=ParseSummary(input);
            summary.AppNames=WatchedApps.Names(custom.Take(n-3).ToArray());
            verify(summary.apps.Length==n&&summary.apps[n-1].app==n-1,"N local slots");
            deny(()=>ParseSummary(input.Replace("0,1,0,","1,1,0,")));
            deny(()=>ParseSummary(input.Replace("1|0|0|0|0|0|none","1|1|0|0|0|0|none")));
            var owners=String.Concat(Enumerable.Range(0,n).Select(i=>i.ToString()));
            var counts=new[]{n,0,0,0,0,0,0,0,0,0};
            var flags="apps="+new string('p',n);
            var bytes="bytes="+String.Join(";",Enumerable.Repeat("100,200",n));
            var routes=ParseAppRoutes(owners,flags,counts,bytes,-1,n);
            verify(routes.Length==n&&routes.All(a=>a.measured==1&&a.upload==100&&a.download==200&&a.proxy==1),"N owner bytes");
            deny(()=>ValidateAppRouteOwners(((char)('0'+n)).ToString(),1,n));
            deny(()=>ParseAppRoutes(owners,flags,new int[10],bytes,-1,n));
            deny(()=>ParseAppRoutes(owners,flags,counts,bytes+";1,2",-1,n));
            var gateway=GatewayResult(header,1,0,(n-1).ToString(),false,n);
            gateway.AppNames=summary.AppNames;
            verify(gateway.apps.Length==n&&gateway.apps[n-1].proxy==1,"gateway alignment");
            if(n==10){
                verify(!json.Serialize(summary).Contains("SlotMarker")&&!json.Serialize(gateway).Contains("SlotMarker")&&
                    json.Serialize(GatewayMessage(1,gateway)).Contains("SlotMarker")&&
                    json.Serialize(WatchMessage("local","sample",1,60,false,0,null,summary)).Contains("SlotMarker"),"display-only names");
            }
        }
        deny(()=>ParseSummary(prefix+"0,1,0,0,0,0,0,0,0;1,1,0,0,0,0,0,0,0"));
        deny(()=>ParseSummary(prefix+String.Join(";",Enumerable.Range(0,11).Select(i=>i+",1,0,0,0,0,0,0,0"))));
        foreach(int bad in new[]{2,11})deny(()=>ValidateAppRouteOwners("0",1,bad));
        int size;
        var script=GatewayScript("1200:443",out size);
        verify(!script.Contains("SlotMarker")&&!script.Contains("appNames")&&script.Contains("PAIRS = '1200:443'"),"local attribution only");
        File.WriteAllText(Path.Combine("work","app-slots.log"),"PASS "+checks+" app list, scan projection, route and gateway slot checks");
    }
    static void TestAppRoutes(){
        TestSlotProtocol();
        const string owners="012012012";
        const string line="apps=PDrUmpRud";
        var totals=new[]{2,2,2,2,1,4,2,8,1,1};
        var apps=ParseAppRoutes(owners,line,totals);
        RequireTest(apps.Select(a=>a.app).SequenceEqual(new[]{0,1,2}),"fixed application order");
        RequireTest(apps[0].proxy==1&&apps[0].reject==1&&apps[0].unknown==1&&apps[0].related==3&&
            apps[0].relatedProxy==1&&apps[0].relatedDirect==0,"application proxy and related classifications");
        RequireTest(apps[1].direct==1&&apps[1].unknown==1&&apps[1].missing==1&&apps[1].related==1&&
            apps[1].relatedDirect==1&&apps[1].relatedProxy==0,"application direct and missing classifications");
        RequireTest(apps[2].proxy==1&&apps[2].direct==1&&apps[2].reject==1&&apps[2].related==0,
            "application ordinary classifications");
        var serializer=new JavaScriptSerializer();
        var projected=serializer.DeserializeObject(serializer.Serialize(apps)) as object[];
        RequireTest(projected!=null&&projected.Length==3&&
            ((System.Collections.Generic.Dictionary<string,object>)projected[0]).Count==14,"aggregate-only WebView projection");

        var one=ParseAppRoutes("1","apps=m",new[]{0,0,0,0,1,0,0,0,0,0});
        RequireTest(one.Length==3&&one[0].missing==0&&one[1].missing==1&&one[2].missing==0,"zero counts for absent applications");
        RequireTest(ParseAppRoutes(owners,null,totals)==null&&ParseAppRoutes(owners,"apps=",null)==null&&
            ParseAppRoutes("","apps=",null)==null&&ParseAppRoutes("","apps=",new int[10])==null,
            "no application data for missing audit or empty sample");
        ValidateAppRouteOwners(new string('2',64),64);
        Reject(()=>ValidateAppRouteOwners(new string('0',65),65));
        Reject(()=>ValidateAppRouteOwners(owners,8));
        Reject(()=>ValidateAppRouteOwners(null,0));
        Reject(()=>ValidateAppRouteOwners("0123",4));
        Reject(()=>ValidateAppRouteOwners("０",1));
        Reject(()=>ParseAppRoutes(owners,line,null));
        Reject(()=>ParseAppRoutes(owners,line,new int[8]));
        Reject(()=>ParseAppRoutes(owners,"apps=PDrUmpRu",totals));
        Reject(()=>ParseAppRoutes(owners,"apps=PDrUMpRud",totals));
        Reject(()=>ParseAppRoutes(owners,"apps=PDrUmpRud\n",totals));
        Reject(()=>ParseAppRoutes(owners,"owners=PDrUmpRud",totals));
        foreach(int bucket in new[]{0,1,2,3,4,5,8,9}){
            var wrong=(int[])totals.Clone();
            wrong[bucket]++;
            Reject(()=>ParseAppRoutes(owners,line,wrong));
        }
    }
}
}
