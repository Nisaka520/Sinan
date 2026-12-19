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
    void ReadRules(){
        try{
            string saved=RuleDraft.Read(DraftFile);
            if(saved!=null)Emit(new{kind="ruleDraft",saved});
        }catch{Emit(new{kind="ruleNotice",text="本机分流草稿无法打开，已保留原文件。"});}
    }
    void WriteRules(string value){
        inDialog=true;
        try{
            int count=RuleDraft.Validate(value);
#if !DECKTEST
            if(!Ask("保存 "+count+" 条应用规则和默认路径？\n\n这会覆盖本机上次保存的加密草稿，包含停用项。保存不会启动代理或修改网络。","枢径  /  保存分流草稿"))return;
#endif
            RuleDraft.Save(DraftFile,value);
            Emit(new{kind="ruleNotice",text="已在本机加密保存 "+count+" 条规则",saved=value});
        }catch(InventoryIssue e){Emit(new{kind="ruleNotice",text=e.Message});}
         catch{Emit(new{kind="ruleNotice",text="分流草稿保存失败，请核对目录权限。"});}
        finally{inDialog=false;}
    }
}
}
