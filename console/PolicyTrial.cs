using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    sealed class PolicyTrialRow {
        public int slot;
        public string target;
    }

    static PolicyTrialRow[] ReadPolicyTrialRows(string[] fields,int start,HashSet<int> allSlots){
        var rows=new PolicyTrialRow[fields.Length-start];
        var slots=new HashSet<int>();
        for(int i=0;i<rows.Length;i++){
            var parts=fields[i+start].Split(':');
            Catalog.Check(parts.Length==2&&Destination(parts[1]),"策略验证目标无效。");
            int slot=NumberField(parts[0],80);
            Catalog.Check(slot>0&&slots.Add(slot),"策略验证槽位无效或重复。");
            allSlots.Add(slot);
            rows[i]=new PolicyTrialRow{slot=slot,target=parts[1]};
        }
        return rows;
    }

    internal static byte[] PolicyTrialFile(string wire){
        // The largest wire has two fallbacks and at most 80 entries of up to ten characters each.
        Catalog.Check(wire!=null&&wire.Length<=813,"策略验证样本格式无效。");
        var fields=wire.Split('|');
        Catalog.Check(fields.Length==3,"策略验证样本格式无效。");
        var before=fields[0].Split(',');
        var after=fields[1].Split(',');
        var expected=fields[2].Split(',');
        Catalog.Check(before.Length<=33&&after.Length<=33&&expected.Length>=3&&expected.Length<=16,
            "策略验证样本条数无效。");
        Catalog.Check((before[0]=="DIRECT"||before[0]=="PROXY")&&(after[0]=="DIRECT"||after[0]=="PROXY"),
            "策略验证默认路径无效。");
        var slots=new HashSet<int>();
        var beforeRows=ReadPolicyTrialRows(before,1,slots);
        var afterRows=ReadPolicyTrialRows(after,1,slots);
        var expectedRows=ReadPolicyTrialRows(expected,0,slots);
        for(int i=0;i<3;i++){
            Catalog.Check(expectedRows[i].slot==i+1&&expectedRows[i].target=="PROXY","策略验证基准预期无效。");
        }
        Catalog.Check(slots.Max()==slots.Count,"策略验证槽位必须连续编号。");
        var record=new{schema="RouteDeck.PolicyTrial/1",source="desktop",
            before=new{fallback=before[0],rules=beforeRows},
            after=new{fallback=after[0],rules=afterRows},expected=expectedRows};
        return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record));
    }

#if !DECKTEST
    void ExportPolicyTrial(string wire){
        inDialog=true;
        try{
            if(SaveLocal("RouteDeck-PolicyTrial","json","导出匿名策略验证样本",PolicyTrialFile(wire)))
                Emit(new{kind="fileSaved",text="已保存匿名策略验证样本"});
        }catch(InventoryIssue e){Emit(new{kind="policyFileError",text=e.Message});}
         catch{Emit(new{kind="policyFileError",text="样本未保存，请核对文件名和本机目录。"});}
        finally{inDialog=false;}
    }
#endif
}
}
