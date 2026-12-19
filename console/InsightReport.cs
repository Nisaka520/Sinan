using System;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static readonly string[] InsightIds={
        "baseline","recovery","adapter","dns","tcp","ipv6","udp","egress","domain","service","resources","trend"
    };

    static readonly string[] DiagnosticTips={"核对网卡和保护基准","核对待处理快照与离线救援说明","检查默认接口连接状态","对照已保存的 DNS 顺序","复查应用 IPv4 下一跳","核对 IPv6 网卡与路由","分开核对本机绑定和网关 UDP 出口","复查 TCP 代理与直连计数","核对相关域名的直连样本","复查服务状态和 IPv4 转发","检查 CPU、内存和根分区","在相同路径下重新采样并对照趋势"};
    static long DiagnosticTime(string text){
        long value;
        Catalog.Check(long.TryParse(text,out value)&&value>=0&&value<=253402300799999L&&value.ToString()==text,"报告时间无效。");
        return value;
    }
    internal static byte[] InsightFile(string states){
        if(states!=null&&states.Contains("|")){
            var parts=states.Split('|');
            Catalog.Check(parts.Length==4,"报告字段无效。");
            InsightFile(parts[0]);
            var values=parts[0].Split(',');
            long at=DiagnosticTime(parts[1]),local=DiagnosticTime(parts[2]),gateway=DiagnosticTime(parts[3]);
            Catalog.Check(at>0&&local<=at&&gateway<=at,"报告采样时间无效。");
            var record2=new{schema="RouteDeck.Insight/2",source="desktop",readOnly=true,
                checks=InsightIds.Select((id,i)=>new{id,status=values[i]}).ToArray(),
                capturedAt=at,localAt=local,gatewayAt=gateway,
                summary=new{blocked=values.Count(s=>s=="blocked"),review=values.Count(s=>s=="review"),
                    unknown=values.Count(s=>s=="unknown"),ok=values.Count(s=>s=="ok")},
                actions=InsightIds.Select((id,i)=>new{id,step=DiagnosticTips[i]}).Where((r,i)=>values[i]!="ok").ToArray()};
            return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record2));
        }
        Catalog.Check(states!=null&&states.Length<=InsightIds.Length*8-1,"智能运维报告格式无效。");
        var statuses=states.Split(',');
        Catalog.Check(statuses.Length==InsightIds.Length&&
            statuses.All(s=>s=="ok"||s=="review"||s=="blocked"||s=="unknown"),"智能运维报告状态无效。");
        var record=new{schema="RouteDeck.Insight/1",source="desktop",readOnly=true,
            checks=InsightIds.Select((id,i)=>new{id,status=statuses[i]}).ToArray()};
        return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record));
    }

#if !DECKTEST
    void ExportInsightReport(string states){
        inDialog=true;
        try{
            if(SaveLocal("RouteDeck-Insight","json","导出智能运维报告",InsightFile(states)))
                Emit(new{kind="fileSaved",text="已保存智能运维报告"});
        }catch(InventoryIssue e){Emit(new{kind="policyFileError",text=e.Message});}
         catch{Emit(new{kind="policyFileError",text="报告未保存，请核对文件名和本机目录。"});}
        finally{inDialog=false;}
    }
#endif
}
}
