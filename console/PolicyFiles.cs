using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed class TrialLine {
    public int line;
    public string from,to,name;
    public int? rule;
}
internal sealed partial class ConsoleHost {
    static int NumberField(string raw,int max){
        int n;
        Catalog.Check(int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out n)&&n<=max&&n.ToString(CultureInfo.InvariantCulture)==raw,"行号无效。");
        return n;
    }
    static bool Destination(string t){return t=="DIRECT"||t=="PROXY"||t=="REJECT";}
    internal static byte[] TrialFile(string wire,out string extension,out bool named){
        var input=wire.Split('|');
        Catalog.Check(input.Length==3&&(input[0]=="csv"||input[0]=="json")&&(input[1]=="0"||input[1]=="1"),"报告格式无效。");
        extension=input[0];named=input[1]=="1";
        var lines=input[2].Split(';');
        Catalog.Check(lines.Length<=128,"超过 128 条试算记录。");
        var rows=new TrialLine[lines.Length];
        int previous=0;
        for(int i=0;i<lines.Length;i++){
            string[] parts=lines[i].Split(',');
            int n=NumberField(parts[0],10000);
            Catalog.Check(n>previous&&(parts.Length==1||parts.Length==5),"试算记录无效。");
            previous=n;
            var row=rows[i]=new TrialLine{line=n};
            if(parts.Length==1)continue; // never serialize rejected input
            Catalog.Check(Destination(parts[1])&&Destination(parts[2]),"路径无效。");
            row.from=parts[1];row.to=parts[2];row.rule=NumberField(parts[3],32);
            Catalog.Check(row.rule!=0||row.to!="REJECT","默认路径无效。");
            if(named){
                Catalog.Check(Regex.IsMatch(parts[4],@"\A[a-zA-Z0-9][a-zA-Z0-9._-]{0,58}\.[Ee][Xx][Ee]\z")&&!parts[4].Contains(".."),"进程名无效。");
                row.name=parts[4];
            }else Catalog.Check(parts[4]=="","匿名报告不能包含应用名称。");
        }
        if(extension=="json"){
            var record=new{schema="RouteDeck.Batch/1",source="desktop",includesNames=named,rows};
            return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record));
        }
        var body=new StringBuilder("\uFEFFline,from,to,rule,name\r\n");
        foreach(var row in rows)body.Append(row.line).Append(',').Append(row.from).Append(',').Append(row.to)
            .Append(',').Append(row.rule).Append(',').Append(row.name).Append("\r\n");
        return Encoding.UTF8.GetBytes(body.ToString());
    }
    internal static byte[] CaseFile(string wire){
        var parts=wire.Split(',');
        Catalog.Check(parts.Length<=33&&(parts[0]=="DIRECT"||parts[0]=="PROXY")&&parts.All(Destination),"校验样本格式不正确。");
        return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new{schema="RouteDeck.CoreCase/1",fallback=parts[0],targets=parts.Skip(1).ToArray()}));
    }
#if !DECKTEST
    void SavePolicyFile(string command){
        inDialog=true;
        try{
            bool lab=command.StartsWith("case|",StringComparison.Ordinal);
            bool named=false;
            string extension="json";
            var content=lab?CaseFile(command.Substring(5)):TrialFile(command.Substring(6),out extension,out named);
            if(named&&!Ask("此报告包含有效的进程文件名，保存为明文。确定继续？","枢径  /  导出试算报告"))return;
            if(SaveLocal(lab?"RouteDeck-CoreCase":"RouteDeck-Batch",extension,lab?"导出匿名校验样本":"导出批量试算报告",content))
                Emit(new{kind="fileSaved",text=lab?"已保存匿名校验样本":"已保存试算报告"});
        }catch(InventoryIssue e){Emit(new{kind="policyFileError",text=e.Message});}
         catch{Emit(new{kind="policyFileError",text="未保存，请检查文件名与目录权限。"});}
        finally{inDialog=false;}
    }
#endif
}
}
