using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestInsightReport(){
        const string states="ok,review,blocked,unknown,ok,review,blocked,unknown,ok,review,blocked,unknown";
        var ids="baseline,recovery,adapter,dns,tcp,ipv6,udp,egress,domain,service,resources,trend".Split(',');
        var parsed=new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(InsightFile(states)));
        var report=(System.Collections.Generic.Dictionary<string,object>)parsed;
        RequireTest(report.Count==4&&(string)report["schema"]=="RouteDeck.Insight/1"&&
            (string)report["source"]=="desktop"&&(bool)report["readOnly"],"insight report envelope");
        var checks=(object[])report["checks"];
        RequireTest(checks.Length==12,"insight check count");
        var statuses=states.Split(',');
        for(int i=0;i<checks.Length;i++){
            var row=(System.Collections.Generic.Dictionary<string,object>)checks[i];
            RequireTest(row.Count==2&&(string)row["id"]==ids[i]&&
                (string)row["status"]==statuses[i],"insight check order and status");
        }
        InsightFile(string.Join(",",Enumerable.Repeat("blocked",12)));
        Reject(()=>InsightFile(null));
        Reject(()=>InsightFile(states+",ok"));
        Reject(()=>InsightFile(states.Substring(3)));
        Reject(()=>InsightFile(states.Replace("ok","OK")));
        Reject(()=>InsightFile(states.Replace("ok"," ok")));
        Reject(()=>InsightFile(states.Replace("ok","")));
        Reject(()=>InsightFile(states+"|desktop"));
    }
}
}
