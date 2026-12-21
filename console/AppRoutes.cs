using System;
using System.Globalization;
using System.Linq;

namespace RouteDeckLive {
internal class RouteCounts {
    public int proxy,direct,reject,unknown;
    internal void Count(char result){
        switch(result){
            case 'P':case 'p':proxy++;break;
            case 'D':case 'd':direct++;break;
            case 'R':case 'r':reject++;break;
            case 'U':case 'u':unknown++;break;
            default:throw new InventoryIssue(ConsoleHost.AppRouteError);
        }
    }
}
internal sealed class AppRoute : RouteCounts {
    public int app,missing,related,relatedProxy,relatedDirect;
    public long upload,download;
    public int measured;
    public RouteCounts[] groupRoutes;
    public int linked;
}

internal sealed partial class ConsoleHost {
    internal const string AppRouteError="应用分流数据格式无效，未保留结果。";
    const long MaxSafeBytes=9007199254740991L;

    static long ByteCount(string value){
        long count=0;
        Catalog.Check(value.Length>0&&value.Length<=16&&(value.Length==1||value[0]!='0')&&
            value.All(c=>c>='0'&&c<='9')&&
            Int64.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out count)&&count<=MaxSafeBytes,AppRouteError);
        return count;
    }

    internal static void ValidateAppRouteOwners(string owners,int size,int appCount=3){
        Catalog.Check(appCount>=3&&appCount<=10&&owners!=null&&size>=0&&size<=64&&owners.Length==size&&
            owners.All(c=>c>='0'&&c<'0'+appCount),AppRouteError);
    }

    internal static AppRoute[] ParseAppRoutes(string owners,string line,int[] totals,string traffic=null,int groupCount=-1,int appCount=3){
        ValidateAppRouteOwners(owners,owners==null?-1:owners.Length,appCount);
        if(line==null)return null;
        const string prefix="apps=";
        Catalog.Check(line.StartsWith(prefix,StringComparison.Ordinal),AppRouteError);
        const string bytesPrefix="bytes=";
        Catalog.Check(traffic==null||traffic.StartsWith(bytesPrefix,StringComparison.Ordinal),AppRouteError);
        if(totals==null){
            Catalog.Check(line.Length==prefix.Length&&(traffic==null||traffic.Length==bytesPrefix.Length),AppRouteError);
            return null;
        }
        var parts=line.Split('|');
        Catalog.Check(parts.Length<=2,AppRouteError);
        line=parts[0];
        var masks=parts.Length==2?parts[1].Split(','):null;
        Catalog.Check(masks==null||(groupCount>=0&&groupCount<=12&&masks.Length==owners.Length),AppRouteError);
        Catalog.Check(totals.Length==10&&line.Length==prefix.Length+owners.Length,AppRouteError);
        var counters=traffic==null?null:traffic.Substring(bytesPrefix.Length).Split(';');
        Catalog.Check(counters==null||counters.Length==owners.Length,AppRouteError);
        var apps=Enumerable.Range(0,appCount).Select(i=>new AppRoute{app=i}).ToArray();
        if(masks!=null)foreach(var item in apps)
            item.groupRoutes=Enumerable.Range(0,groupCount).Select(j=>new RouteCounts()).ToArray();
        for(int i=0;i<owners.Length;i++){
            AppRoute app=apps[owners[i]-'0'];
            char result=line[prefix.Length+i];
            if(masks!=null){
                int mask=NumberField(masks[i],(1<<groupCount)-1);
                Catalog.Check(mask>=0&&(mask==0||result!='m'),AppRouteError);
                if(mask!=0)app.linked++;
                // One matched connection may traverse multiple nested groups.
                for(int j=0;j<groupCount;j++)if((mask&(1<<j))!=0)app.groupRoutes[j].Count(result);
            }
            if(result=='m')app.missing++;
            else{
                app.Count(result);
                if(Char.IsUpper(result))app.related++;
                if(result=='P')app.relatedProxy++;
                if(result=='D')app.relatedDirect++;
            }
            if(counters==null||counters[i]=="-")continue;
            var pair=counters[i].Split(',');
            Catalog.Check(result!='m'&&pair.Length==2,AppRouteError);
            long upload=ByteCount(pair[0]),download=ByteCount(pair[1]);
            Catalog.Check(upload<=MaxSafeBytes-app.upload&&download<=MaxSafeBytes-app.download,AppRouteError);
            app.upload+=upload;
            app.download+=download;
            app.measured++;
        }
        // The independent gateway totals also contain two metrics that are not encoded per port.
        Catalog.Check(apps.Sum(a=>a.proxy)==totals[0]&&apps.Sum(a=>a.direct)==totals[1]&&
            apps.Sum(a=>a.reject)==totals[2]&&apps.Sum(a=>a.unknown)==totals[3]&&apps.Sum(a=>a.missing)==totals[4]&&
            apps.Sum(a=>a.related)==totals[5]&&apps.Sum(a=>a.relatedProxy)==totals[8]&&apps.Sum(a=>a.relatedDirect)==totals[9],AppRouteError);
        return owners.Length==0?null:apps;
    }
}
}
