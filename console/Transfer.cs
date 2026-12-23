using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed class PendingMerge {
    internal int revision,skipped,detached;
    internal Asset[] add;
}
internal sealed partial class Catalog {
    const int BackupLimit=2*1024*1024;
    static readonly byte[] Binding=Encoding.UTF8.GetBytes("RouteDeck/Assets/1");
    static readonly JavaScriptSerializer BackupJson=new JavaScriptSerializer{MaxJsonLength=BackupLimit,RecursionLimit=10};
    internal byte[] Backup(int version){
        var b=Read();
        Check(version==b.revision,"设备库已更新，请刷新后重试。");
        // Only the device records are included. Never load access_ref bodies for a backup.
        var clear=Encoding.UTF8.GetBytes(BackupJson.Serialize(b.records.Values.ToArray()));
        try{
            var bytes=ProtectedData.Protect(clear,Binding,DataProtectionScope.CurrentUser);
            Check(bytes.Length<=BackupLimit,"备份过大，未生成文件。");
            return bytes;
        }finally{Array.Clear(clear,0,clear.Length);}
    }
    internal PendingMerge Preview(int version,byte[] file){
        Check(file!=null&&file.Length>0&&file.Length<=BackupLimit,"文件为空或超过 2 MiB。");
        var err=new InventoryIssue("备份无效、已损坏或不属于当前 Windows 用户。");
        Asset[] rows;
        try{
            byte[] raw=ProtectedData.Unprotect(file,Binding,DataProtectionScope.CurrentUser);
            try{rows=BackupJson.Deserialize<Asset[]>(new UTF8Encoding(false,true).GetString(raw));}
            finally{Array.Clear(raw,0,raw.Length);}
        }catch(CryptographicException){throw err;}
         catch(ArgumentException){throw err;}
         catch(InvalidOperationException){throw err;}
        var b=Read();
        Check(version==b.revision,"设备库已更新，请刷新后重试。");
        return PreviewRows(b,rows);
    }
    internal static Book ReadDevices(string file){
        if(!File.Exists(file))return new Book();
        using(var c=new Catalog(new LocalDb(file,true)))return c.Read();
    }
    internal static void CheckRows(Asset[] rows){
        Check(rows!=null&&rows.Length<=Max,"设备备份格式有误。");
        var source=new Book();
        foreach(var a in rows){
            Normalize(a);
            Check(!source.records.ContainsKey(a.id),"设备标识重复。");
            source.records.Add(a.id,a);
        }
        Validate(source);
    }
    internal static PendingMerge PreviewRows(Book b,Asset[] rows){
        CheckRows(rows);
        int version=b.revision;
        var occupied=new HashSet<string>(b.records.Values.Where(x=>!x.archived).Select(x=>x.group+"\0"+x.host),StringComparer.OrdinalIgnoreCase);
        var add=rows.Where(x=>!b.records.ContainsKey(x.id)&&(x.archived||!occupied.Contains(x.group+"\0"+x.host))).ToArray();
        Check(add.Length+b.records.Count<=Max,"导入后将超过 256 台设备，未写入。");
        var ids=new HashSet<string>(add.Select(a=>a.id));
        var result=new PendingMerge{revision=version,skipped=rows.Length-add.Length,add=add};
        // Never attach an imported edge to an existing identity, even when the address is the same.
        foreach(var a in add){
            if(a.parent!=""&&!ids.Contains(a.parent)){a.parent="";result.detached++;}
            result.detached+=a.links.Count(p=>!ids.Contains(p));
            a.links=a.links.Where(p=>ids.Contains(p)).ToArray();
            b.records.Add(a.id,a);
        }
        Validate(b);return result;
    }
    internal void Merge(PendingMerge plan){
        Check(plan.add.Length>0,"没有可新增的记录。");
        Change(plan.revision,b=>{
            foreach(var a in plan.add){
                Check(!b.records.ContainsKey(a.id),"设备已存在，导入已撤销。");
                b.records.Add(a.id,a);Save(a,true);
            }
        });
    }
    internal static byte[] ReadBackup(string file){
        using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Check(f.Length>0&&f.Length<=BackupLimit,"文件为空或超过 2 MiB。");
            var bytes=new byte[(int)f.Length];
            for(int i=0;i<bytes.Length;){
                int n=f.Read(bytes,i,bytes.Length-i);
                if(n==0)throw new EndOfStreamException();
                i+=n;
            }
            return bytes;
        }
    }
}
internal sealed partial class ConsoleHost {
    // Rebuild the report from bounded counters and known enums. No free text can be written by the page.
    internal static string Harness(string data){
        var ids=new[]{"adapter","route","dns","plan","recovery","meter","inventory","links"};
        var parts=data.Split('|');
        Catalog.Check(parts.Length==2,"报告字段不完整。");
        var states=parts[1].Split(',');
        Catalog.Check(states.Length==ids.Length&&states.All(x=>new[]{"ok","review","blocked","unknown"}.Contains(x)),"未知诊断状态。");
        object counts=null;
        if(parts[0]!="-"){
            var raw=parts[0].Split(',');
            int[] nums=new int[4];
            Catalog.Check(raw.Length==4,"统计字段不完整。");
            for(int i=0;i<4;i++)
                Catalog.Check(Int32.TryParse(raw[i],NumberStyles.None,CultureInfo.InvariantCulture,out nums[i])&&raw[i]==nums[i].ToString(CultureInfo.InvariantCulture),"统计数值无效。");
            Catalog.Check(nums[0]<=256&&nums[1]<=256-nums[0]&&nums[2]<=9*nums[0]&&nums[3]<=nums[0],"统计数值越界。");
            counts=new{active=nums[0],archived=nums[1],connections=nums[2],isolated=nums[3]};
        }
        var obj=new{schema="RouteDeck.Harness/1",readOnly=true,source="desktop",counts,
                    checks=ids.Select((id,i)=>new{id,status=states[i]}).ToArray()};
        return new JavaScriptSerializer().Serialize(obj);
    }
    internal static void NewLocalFile(string path,byte[] bytes){
        var temp=Path.Combine(Path.GetDirectoryName(path),"."+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;f.Write(bytes,0,bytes.Length);f.Flush(true);
            }
            File.Move(temp,path);
        }finally{if(created&&File.Exists(temp))File.Delete(temp);}
    }
#if !DECKTEST
    static void LocalName(string path,string extension){
        Catalog.Check(Path.GetExtension(path).Equals("."+extension,StringComparison.OrdinalIgnoreCase)&&
            path.Length>=4&&path[1]==':'&&path.IndexOf(':',2)<0&&new DriveInfo(path.Substring(0,1)).DriveType==DriveType.Fixed,
            "请在本机固定磁盘上选择扩展名为 ."+extension+" 的文件。");
    }
    bool SaveLocal(string stem,string extension,string title,byte[] bytes){
        using(var dlg=new SaveFileDialog{Title=title+"（请选择新文件）",AddExtension=true,DefaultExt=extension,
            Filter=stem+"|*."+extension,FileName=stem+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"."+extension,
            RestoreDirectory=true,OverwritePrompt=false}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return false;
            LocalName(dlg.FileName,extension);
            Catalog.Check(!File.Exists(dlg.FileName),"已有同名文件，请另选文件名。");
            NewLocalFile(dlg.FileName,bytes);
            return true;
        }
    }
    void SaveReport(string input){
        inDialog=true;
        try{
            var body=Encoding.UTF8.GetBytes(Harness(input));
            if(SaveLocal("Sinan-Harness","json","保存脱敏诊断报告",body))
                Emit(new{kind="fileSaved",text="已保存脱敏报告"});
        }catch(InventoryIssue e){Emit(new{kind="inventoryError",initial=false,text=e.Message});}
         catch{Emit(new{kind="inventoryError",initial=false,text="报告保存失败，请检查目录权限。"});}
        finally{inDialog=false;}
    }
    void Transfer(Catalog c,int version,bool backup){
        if(backup){
            if(SaveLocal("Sinan-Assets","rdassets","保存当前用户加密备份",c.Backup(version)))
                Emit(new{kind="fileSaved",text="设备备份已加密保存，未包含 SSH 身份"});
            return;
        }
        using(var dlg=new OpenFileDialog{Title="打开本机加密设备备份",Filter="司南设备备份|*.rdassets",RestoreDirectory=true}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            LocalName(dlg.FileName,"rdassets");
            var p=c.Preview(version,Catalog.ReadBackup(dlg.FileName));
            if(p.add.Length==0){Emit(new{kind="fileSaved",text="没有可新增的设备，跳过 "+p.skipped+" 台"});return;}
            string notice="即将新增 "+p.add.Length+" 台（其中归档 "+p.add.Count(x=>x.archived)+" 台）。\n跳过已有标识或同组地址 "+
                p.skipped+" 台，忽略与跳过设备关联的 "+p.detached+" 条连接。\n\n"+
                String.Join("\n",p.add.Take(6).Select(x=>"•  "+x.name+"   /   "+x.group))+
                (p.add.Length>6?"\n…":"")+"\n\n仅新增资料，不覆盖现有记录，不恢复 SSH 身份。确认导入？";
            if(!Ask(notice,"司南  /  确认合并备份"))return;
            c.Merge(p);
            EmitInventory(c.Read(),"已导入 "+p.add.Length+" 台，跳过 "+p.skipped+" 台",p.add[0].id);
        }
    }
#endif
}
}
