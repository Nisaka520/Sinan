using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace RouteDeckLive {
internal static class RuleDraft {
    // One small, fixed-format local document. Never accept paths, endpoints or client config.
    static readonly byte[] Scope=Encoding.UTF8.GetBytes("RouteDeck/ProcessDraft/1");
    static readonly Regex Entry=new Regex(@"\A[01],([a-zA-Z0-9][a-zA-Z0-9._-]{0,58}\.[Ee][Xx][Ee]),(DIRECT|PROXY|REJECT)\z",RegexOptions.CultureInvariant);
    internal static int Validate(string value){
        Catalog.Check(value!=null&&value.Length<=3072,"规则过长。");
        var rows=value.Split('|');
        Catalog.Check(rows.Length<=33&&(rows[0]=="DIRECT"||rows[0]=="PROXY"),"默认路径或规则数量无效。");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=1;i<rows.Length;i++){
            var m=Entry.Match(rows[i]);
            Catalog.Check(m.Success&&!rows[i].Contains("..")&&names.Add(m.Groups[1].Value),"规则格式无法保存，请核对进程名和路径。");
        }
        return rows.Length-1;
    }
    internal static string Read(string file){
        if(!File.Exists(file))return null;
        Catalog.Check(new FileInfo(file).Length<=8192,"草稿异常。");
        var value=new UTF8Encoding(false,true).GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),Scope,DataProtectionScope.CurrentUser));
        Validate(value);return value;
    }
#if DECKTEST
    internal static void Save(string file,string value){
        Validate(value);
        var raw=ProtectedData.Protect(Encoding.UTF8.GetBytes(value),Scope,DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        ConsoleHost.NewLocalFile(temp,raw);
        try{
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
#endif
}

// A collection is a selected index followed by name + tab + validated v1 rules on each line.
// The old single draft is read only when there is no v2 file. Never write to the legacy path.
internal static class RuleCollection {
    const int Limit=12;
    static readonly byte[] Context=Encoding.UTF8.GetBytes("RouteDeck/ProcessDraft/2");
    static readonly Regex Title=new Regex(@"\A[a-zA-Z0-9\u4e00-\u9fff _().（）-]{1,24}\z",RegexOptions.CultureInvariant);
    internal static int Validate(string raw){
        Catalog.Check(raw!=null&&raw.Length<=38000,"方案内容过长。");
        string[] lines=raw.Split('\n');
        int index;
        Catalog.Check(lines.Length>=2&&lines.Length<=Limit+1&&Int32.TryParse(lines[0],out index)&&index>=0&&
            index<lines.Length-1&&index.ToString()==lines[0],"方案数量或选择无效。");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=1;i<lines.Length;i++){
            string[] parts=lines[i].Split('\t');
            Catalog.Check(parts.Length==2&&Title.IsMatch(parts[0])&&parts[0].Trim()==parts[0]&&names.Add(parts[0]),
                "方案名称无效或重复。");
            RuleDraft.Validate(parts[1]);
        }
        return lines.Length-1;
    }
    internal static string Read(string file){
        if(!File.Exists(file))return null;
        Catalog.Check(new FileInfo(file).Length<=65536,"多方案文件异常。");
        byte[] bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),Context,DataProtectionScope.CurrentUser);
        try{
            string text=new UTF8Encoding(false,true).GetString(bytes);
            Validate(text);return text;
        }finally{Array.Clear(bytes,0,bytes.Length);}
    }
    internal static void Save(string file,string expected,string value){
        Validate(value);
        byte[] cipher=ProtectedData.Protect(Encoding.UTF8.GetBytes(value),Context,DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        ConsoleHost.NewLocalFile(temp,cipher);
        try{
            using(var gate=new System.Threading.Mutex(false,@"Local\RouteDeck.RuleCollection.2")){
                bool acquired;
                try{acquired=gate.WaitOne(1500);}catch(System.Threading.AbandonedMutexException){acquired=true;}
                Catalog.Check(acquired,"方案正在保存，请稍后重试。");
                try{
                    Catalog.Check(Read(file)==expected,"本机方案已被其他窗口修改，未覆盖。请重新打开控制台。");
                    if(expected==null)File.Move(temp,file);
                    else File.Replace(temp,file,null);
                }finally{gate.ReleaseMutex();}
            }
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
internal sealed partial class ConsoleHost {
    string DraftFile {
        get{
#if DECKTEST
            return catalogFile+".draft";
#else
            return Path.Combine(Path.GetDirectoryName(catalogFile),"rules.bin");
#endif
        }
    }
    string RuleFile {
        get{
#if DECKTEST
            return catalogFile+".sets";
#else
            return Path.Combine(Path.GetDirectoryName(catalogFile),"rulesets.bin");
#endif
        }
    }
    bool rulesReadable;
    string lastCollection;
    void ReadRules(){
        rulesReadable=false;
        try{
            lastCollection=RuleCollection.Read(RuleFile);
            string previous=lastCollection==null?RuleDraft.Read(DraftFile):null;
            string saved=previous==null?lastCollection:"0\n原有草稿\t"+previous;
            if(saved!=null)Emit(new{kind="ruleDraft",saved,legacy=previous!=null});
            rulesReadable=true;
        }catch{Emit(new{kind="ruleNotice",locked=true,text="无法读取分流方案，已锁定保存并保留原文件。"});}
    }
    void WriteRules(string value){
        inDialog=true;
        try{
            Catalog.Check(rulesReadable,"未能读取现有方案，已阻止覆盖。");
            int count=RuleCollection.Validate(value);
#if !DECKTEST
            if(!Ask("在本机保存全部 "+count+" 套分流方案及当前选择？\n\n这将替换已保存的多方案文件，包含停用项和删除操作。旧版草稿保持原样。保存不会启动代理或改变网络。","枢径  /  保存全部方案"))return;
#endif
            RuleCollection.Save(RuleFile,lastCollection,value);
            lastCollection=value;
            Emit(new{kind="ruleNotice",text="已在本机加密保存 "+count+" 套分流方案",saved=value});
        }catch(InventoryIssue e){Emit(new{kind="ruleNotice",text=e.Message});}
         catch{Emit(new{kind="ruleNotice",text="分流方案保存失败，原文件已保留。"});}
        finally{inDialog=false;}
    }
}
}
