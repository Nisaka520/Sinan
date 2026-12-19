using System;
using System.Linq;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestAppRoutes(){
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
            ((System.Collections.Generic.Dictionary<string,object>)projected[0]).Count==12,"aggregate-only WebView projection");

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
