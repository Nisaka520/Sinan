using System;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static readonly string[] InsightIds={
        "baseline","recovery","adapter","dns","tcp","ipv6","udp","egress","domain","service","resources","trend"
    };

    internal static byte[] InsightFile(string states){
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
