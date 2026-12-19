using System;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static readonly string[] Scenarios={"loss","transient","final_failure","parent_exit","stable"};
    // Only event offsets and fixed reason codes cross the bridge. Derive outcomes here.
    internal static byte[] ExerciseFile(string wire){
        var fields=wire.Split('|');
        Catalog.Check(fields.Length==5&&fields[0]=="exercise","演练报告格式无效。");
        int mode=NumberField(fields[1],4);
        string reason=fields[2];
        int ms=NumberField(fields[3],int.MaxValue);
        var times=fields[4].Length==0?new int[0]:fields[4].Split(',').Select(x=>NumberField(x,19999)).ToArray();
        int n=times.Length;
        Catalog.Check(n<=13&&(mode!=0||n<=2),"检查次数无效。");
        for(int i=0;i<n;i++){
            Catalog.Check(times[i]>=500+1500*i&&times[i]<=ms&&(i==0||times[i]>=times[i-1])&&
                (mode!=3||times[i]<2200),"检查时间无效。");
        }
        bool keep=reason=="confirmed";
        bool? finalCheck=null;
        if(mode==0&&n==2)Catalog.Check(reason=="loss","连续失联后应模拟恢复。");
        else if(ms>=20000)Catalog.Check(reason=="timeout","确认期已过。");
        else if(mode==3&&ms>=2200)Catalog.Check(reason=="parent_exit","主窗口已退出。");
        else if(keep||reason=="final_failure"){
            Catalog.Check(keep?(mode==4&&n>=2||mode==1&&n>=3):(mode==2&&n>=2),"模拟复核结果无效。");
            finalCheck=keep;
        }else Catalog.Check(reason=="cancelled"||reason=="closed","演练结束原因无效。");
        var record=new{schema="RouteDeck.Drill/1",source="desktop",simulated=true,scenario=Scenarios[mode],
            elapsedMs=ms,reason,outcome=keep?"kept":"restored",
            checks=times.Select((t,i)=>new{ms=t,passed=mode!=0&&(mode!=1||i!=0)}).ToArray(),finalCheck};
        return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record));
    }
#if !DECKTEST
    void SaveExercise(string wire){
        inDialog=true;
        try{
            if(SaveLocal("RouteDeck-Drill","json","导出自救演练报告",ExerciseFile(wire)))
                Emit(new{kind="fileSaved",text="已保存模拟演练报告"});
        }catch(InventoryIssue e){Emit(new{kind="policyFileError",text=e.Message});}
         catch{Emit(new{kind="policyFileError",text="报告未保存，请核对文件名和本机目录。"});}
        finally{inDialog=false;}
    }
#endif
}
}
