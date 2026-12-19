using System;
using System.Linq;

namespace RouteDeckLive {
internal sealed class AppRoute {
    public int app,proxy,direct,reject,unknown,missing,related,relatedProxy,relatedDirect;
}

internal sealed partial class ConsoleHost {
    const string AppRouteError="应用分流数据格式无效，未保留结果。";

    internal static void ValidateAppRouteOwners(string owners,int size){
        Catalog.Check(owners!=null&&size>=0&&size<=64&&owners.Length==size&&
            owners.All(c=>c>='0'&&c<='2'),AppRouteError);
    }

    internal static AppRoute[] ParseAppRoutes(string owners,string line,int[] totals){
        ValidateAppRouteOwners(owners,owners==null?-1:owners.Length);
        if(line==null)return null;
        const string prefix="apps=";
        Catalog.Check(line.StartsWith(prefix,StringComparison.Ordinal),AppRouteError);
        if(totals==null){
            Catalog.Check(line.Length==prefix.Length,AppRouteError);
            return null;
        }
        Catalog.Check(totals.Length==10&&line.Length==prefix.Length+owners.Length,AppRouteError);
        var apps=new[]{new AppRoute{app=0},new AppRoute{app=1},new AppRoute{app=2}};
        for(int i=0;i<owners.Length;i++){
            AppRoute app=apps[owners[i]-'0'];
            char result=line[prefix.Length+i];
            switch(result){
                case 'P':app.related++;app.relatedProxy++;app.proxy++;break;
                case 'D':app.related++;app.relatedDirect++;app.direct++;break;
                case 'R':app.related++;app.reject++;break;
                case 'U':app.related++;app.unknown++;break;
                case 'p':app.proxy++;break;
                case 'd':app.direct++;break;
                case 'r':app.reject++;break;
                case 'u':app.unknown++;break;
                case 'm':app.missing++;break;
                default:throw new InventoryIssue(AppRouteError);
            }
        }
        // The independent gateway totals also contain two metrics that are not encoded per port.
        Catalog.Check(apps.Sum(a=>a.proxy)==totals[0]&&apps.Sum(a=>a.direct)==totals[1]&&
            apps.Sum(a=>a.reject)==totals[2]&&apps.Sum(a=>a.unknown)==totals[3]&&apps.Sum(a=>a.missing)==totals[4]&&
            apps.Sum(a=>a.related)==totals[5]&&apps.Sum(a=>a.relatedProxy)==totals[8]&&apps.Sum(a=>a.relatedDirect)==totals[9],AppRouteError);
        return owners.Length==0?null:apps;
    }
}
}
