using System;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed class RuleRevision {
    public string id,wire;
    public long when;
    internal static RuleRevision Make(string wire,long stamp){
        RuleCollection.Validate(wire);
        return new RuleRevision{id=Guid.NewGuid().ToString("N"),wire=wire,when=stamp};
    }
}
internal static class RuleJournal {
    static readonly byte[] Scope=Encoding.UTF8.GetBytes("RouteDeck/ProcessDraft/3");
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=800000,RecursionLimit=6};
    internal const int Limit=10;
    static void Validate(RuleRevision[] rows){
        Catalog.Check(rows!=null&&rows.Length>=1&&rows.Length<=Limit,"版本数量无效。");
        foreach(var r in rows){
            Catalog.Check(r!=null&&Catalog.IsId(r.id)&&r.when>=0&&r.when<253402300800000L,"版本标识或时间无效。");
            RuleCollection.Validate(r.wire);
        }
        Catalog.Check(rows.Select(x=>x.id).Distinct().Count()==rows.Length,"版本编号重复。");
    }
    internal static RuleRevision[] Read(string path){
        if(!File.Exists(path))return new RuleRevision[0];
        Catalog.Check(new FileInfo(path).Length<=1048576,"历史文件过大。");
        byte[] clear=ProtectedData.Unprotect(File.ReadAllBytes(path),Scope,DataProtectionScope.CurrentUser);
        try{
            var rows=Json.Deserialize<RuleRevision[]>(new UTF8Encoding(false,true).GetString(clear));
            Validate(rows);return rows;
        }finally{Array.Clear(clear,0,clear.Length);}
    }
    internal static RuleRevision[] Update(string file,RuleRevision[] previous,string wire,bool compact){
        RuleCollection.Validate(wire);
        var head=previous.FirstOrDefault();
        if(compact)Catalog.Check(previous.Length>1&&head.wire==wire,"不能清除当前版本。");
        var current=RuleRevision.Make(wire,compact?head.when:(DateTime.UtcNow.Ticks-621355968000000000L)/10000);
        var next=new[]{current}.Concat(previous.Where((r,i)=>!compact&&(i!=0||r.wire!=wire))).Take(Limit).ToArray();
        Validate(next);
        byte[] clear=Encoding.UTF8.GetBytes(Json.Serialize(next)),cipher;
        try{cipher=ProtectedData.Protect(clear,Scope,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(clear,0,clear.Length);}
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        ConsoleHost.NewLocalFile(temp,cipher);
        try{
            using(var gate=new System.Threading.Mutex(false,@"Local\RouteDeck.RuleCollection.3")){
                bool acquired;
                try{acquired=gate.WaitOne(1500);}catch(System.Threading.AbandonedMutexException){acquired=true;}
                Catalog.Check(acquired,"其他窗口正在保存，请稍后重试。");
                try{
                    var disk=Read(file);
                    bool imported=head!=null&&head.when==0;
                    bool same=disk.Length==0?(head==null||imported):(head!=null&&head.id==disk[0].id);
                    Catalog.Check(same,"历史文件已变化，未覆盖。请重新打开控制台。");
                    if(disk.Length==0)File.Move(temp,file);else File.Replace(temp,file,null);
                }finally{gate.ReleaseMutex();}
            }
            return next;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
internal sealed partial class ConsoleHost {
    string JournalFile {
        get{
#if DECKTEST
            return catalogFile+".history";
#else
            return Path.Combine(Path.GetDirectoryName(catalogFile),"rule-history.bin");
#endif
        }
    }
    RuleRevision[] history=new RuleRevision[0];
    bool rulesReadable;
    object Summaries(){
        return history.Select(r=>new{r.id,r.when,count=r.wire.Count(c=>c=='\n'),rules=r.wire.Count(c=>c=='|')}).ToArray();
    }
    void ReadRules(){
        rulesReadable=false;
        try{
            history=RuleJournal.Read(JournalFile);
            if(history.Length==0){
                string old=RuleCollection.Read(RuleFile);
                if(old==null){
                    string single=RuleDraft.Read(DraftFile);
                    if(single!=null)old="0\n原有草稿\t"+single;
                }
                if(old!=null)history=new[]{RuleRevision.Make(old,0)};
            }
            if(history.Length>0)Emit(new{kind="ruleDraft",saved=history[0].wire,legacy=history[0].when==0,versions=Summaries()});
            rulesReadable=true;
        }catch{Emit(new{kind="ruleNotice",locked=true,text="无法读取分流方案，已锁定保存并保留原文件。"});}
    }
    void ReviewRules(string id){
        if(!rulesReadable)return;
        var r=history.FirstOrDefault(x=>x.id==id);
        if(r!=null)Emit(new{kind="ruleVersion",r.id,r.wire});
    }
    void WriteRules(string value,bool compact=false){
        inDialog=true;
        try{
            Catalog.Check(rulesReadable,"现有方案未能读取，已阻止覆盖。");
            if(compact){
                Catalog.Check(history.Length>1&&value==history[0].id,"历史记录已更新，请重新查看。");
                value=history[0].wire;
            }
            int count=RuleCollection.Validate(value);
#if !DECKTEST
            string prompt=compact?"清除全部历史版本，仅保留最近保存的版本？\n\n此操作无法撤销。当前编辑内容和旧版独立文件不变。":
                "在本机加密保存全部 "+count+" 套分流方案及当前选择？\n\n保存范围包括停用项和删除操作。最近 10 个版本会保留在历史中，超出时移除最早版本。不会应用网络配置。";
            if(!Ask(prompt,"枢径  /  分流方案"))return;
#endif
            history=RuleJournal.Update(JournalFile,history,value,compact);
            if(compact)Emit(new{kind="rulePruned",versions=Summaries()});
            else Emit(new{kind="ruleNotice",text="已在本机加密保存 "+count+" 套分流方案",saved=value,versions=Summaries()});
        }catch(InventoryIssue e){Emit(new{kind="ruleNotice",text=e.Message});}
         catch{Emit(new{kind="ruleNotice",text="分流方案保存失败，未替换原文件。"});}
        finally{inDialog=false;}
    }
}
}
