using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
// This is a fixed data contract, never a list of paths to extract.
internal sealed class ConfigBackup {
    internal sealed class Options {
        public bool compact {get;set;}
        public bool keep {get;set;}
        public bool exit {get;set;}
        public bool quiet {get;set;}
        public bool advanced {get;set;}
    }
    public int schema=1;
    public Profiles profiles;
    public string display;
    public Options options {get;set;}
    public string[] apps;
    public Asset[] assets;
    internal const int Limit=2*1024*1024;
    static readonly byte[] Purpose=Encoding.UTF8.GetBytes("RouteDeck/ConfigBackup/1");
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=10};}
    static void Require(bool valid){
        Catalog.Check(valid,"配置备份格式不正确，已取消操作。");
    }
    internal static void ValidateProfiles(Profiles pair){
        if(pair==null)return;
        Guid id;
        Require(Guid.TryParseExact(pair.adapter,"D",out id)&&id!=Guid.Empty&&pair.adapter==id.ToString("D"));
        foreach(var plan in new[]{pair.direct,pair.split}){
            Require(plan!=null&&Addr.Valid(plan.gateway)&&plan.dns!=null&&plan.dns.Length>=1&&plan.dns.Length<=4&&
                    plan.dns.All(Addr.Valid)&&plan.dns.Distinct().Count()==plan.dns.Length);
        }
        Require(!pair.direct.Same(pair.split));
    }
    void Validate(){
        Require(schema==1&&display!=null&&apps!=null&&assets!=null);
        DeckPreferences.Check(display);
        ValidateProfiles(profiles);
        WatchedApps.Names(apps);
        Catalog.CheckRows(assets);
        Require(assets.All(a=>a.modified>=0&&a.modified<=253402300799999L));
    }
    // Prefix the DPAPI blob with its digest to also detect appended/truncated bytes.
    // Authentication and confidentiality come from current-user DPAPI.
    internal static byte[] Protect(byte[] plain){
        Require(plain.Length>0&&plain.Length<=Limit);
        var blob=ProtectedData.Protect(plain,Purpose,DataProtectionScope.CurrentUser);
        Require(blob.Length<=Limit-32);
        using(var sha=SHA256.Create())return sha.ComputeHash(blob).Concat(blob).ToArray();
    }
    internal byte[] Encode(){
        Validate();
        var plain=Utf8.GetBytes(Json().Serialize(this));
        try{return Protect(plain);}finally{Array.Clear(plain,0,plain.Length);}
    }
    internal static byte[] Unprotect(byte[] file){
        Require(file!=null&&file.Length>32&&file.Length<=Limit);
        var blob=file.Skip(32).ToArray();
        using(var sha=SHA256.Create())Require(sha.ComputeHash(blob).SequenceEqual(file.Take(32)));
        return ProtectedData.Unprotect(blob,Purpose,DataProtectionScope.CurrentUser);
    }
    internal static ConfigBackup Decode(byte[] file){
        var raw=Unprotect(file);
        try{
            Require(raw.Length>0&&raw.Length<=Limit);
            var text=Utf8.GetString(raw);
            var json=Json();
            var data=json.Deserialize<ConfigBackup>(text);
            Require(data!=null);
            data.Validate();
            // Reject unknown, duplicate, missing, coerced or non-canonical fields at any depth.
            Require(json.Serialize(data)==text);
            return data;
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    internal string Summary(){
        return "显示与窗口偏好"+(options==null?"":"、切换偏好与导航")+
            "\n"+(profiles==null?"未保存双线路方案":"双线路方案与网卡标识")+
            "\n自定义关注应用 "+apps.Length+" 项，设备资料 "+assets.Length+" 台（含备注与拓扑）";
    }
}

internal sealed class ConfigStore {
    readonly string preferences,watched,profiles,live,database;
    internal ConfigStore(string display,string apps,string folder,string catalog){
        preferences=display;watched=apps;live=folder;database=catalog;
        profiles=Path.Combine(folder,"profiles.bin");
    }
    internal static void Ordinary(string path){
        // Check ancestors first, including a link above a not-yet-created destination.
        var full=Path.GetFullPath(path);
        Catalog.Check(full==path&&full.Length>3&&full[1]==':'&&full.IndexOf(':',2)<0&&
            new DriveInfo(full.Substring(0,1)).DriveType==DriveType.Fixed,"请选择普通本机文件。");
        var stack=new Stack<string>();
        for(string p=full;p!=null;p=Path.GetDirectoryName(p))stack.Push(p);
        while(stack.Count>0){
            try{Catalog.Check((File.GetAttributes(stack.Pop())&FileAttributes.ReparsePoint)==0,"请勿使用链接文件或链接目录。");}
            catch(FileNotFoundException){break;}
            catch(DirectoryNotFoundException){break;}
        }
    }
    internal static byte[] ReadFile(string file){
        Ordinary(file);
        return Catalog.ReadBackup(file);
    }
    IEnumerable<string> Targets(bool withProfiles,bool withOptions){
        yield return preferences;
        yield return watched;
        if(withProfiles)yield return profiles;
#if SWITCH
        if(withOptions){
            yield return Path.Combine(live,"prefs.v1");
            yield return Path.Combine(live,"path-alert.v1");
            yield return Path.Combine(live,"advanced-nav.v1");
        }
#endif
    }
    internal ConfigBackup Capture(){
        using(new ConfigurationLock())
        using(new ConfigurationLock(@"Local\RouteDeck.Preferences.1"))
        using(new ConfigurationLock(@"Local\RouteDeck.WatchedApps.1")){
            foreach(var file in Targets(true,true))Ordinary(file);
            Ordinary(database);
            bool damaged;
            var data=new ConfigBackup{
                display=DeckPreferences.Read(preferences)??DeckPreferences.Default,
                apps=WatchedApps.Load(watched,out damaged),
                profiles=File.Exists(profiles)?Data.Decode<Profiles>(Encoding.ASCII.GetString(ReadFile(profiles))):null,
                assets=Catalog.ReadDevices(database).records.Values.ToArray()
            };
            Catalog.Check(!damaged,"关注应用清单异常，未导出。");
#if SWITCH
            var prefs=SwitchPrefs.Load(live,true);
            var quiet=ConsoleHost.ReadFlag(Path.Combine(live,"path-alert.v1"),true);
            var advanced=ConsoleHost.ReadFlag(Path.Combine(live,"advanced-nav.v1"),false);
            Catalog.Check(quiet.HasValue&&advanced.HasValue,"导航或提醒偏好异常，未导出。");
            data.options=new ConfigBackup.Options{compact=prefs.CompactWindow,keep=prefs.AutoKeepSaved,
                exit=prefs.AutoCheckExit,quiet=quiet.Value,advanced=advanced.Value};
#endif
            return data;
        }
    }
    internal sealed class Preview {
        internal bool includeProfiles;
        internal string notice;
        internal PendingMerge merge;
        internal ConfigBackup data;
        internal Dictionary<string,byte[]> before;
    }
    static byte[] Previous(string path){
        Ordinary(path);
        if(!File.Exists(path))return null;
        Catalog.Check(new FileInfo(path).Length<=65536,"现有配置异常，已取消恢复。");
        return ReadFile(path);
    }
    static bool Matches(Profiles pair,State state){
        if(pair==null||state==null||pair.adapter!=state.guid)return false;
        state.Verify(pair.direct);state.Verify(pair.split);
        return true;
    }
    internal Preview Prepare(byte[] file,Func<State> readAdapter){
        var data=ConfigBackup.Decode(file);
        var state=data.profiles==null?null:readAdapter();
        bool apply=Matches(data.profiles,state);
        Ordinary(database);
        var plan=Catalog.PreviewRows(Catalog.ReadDevices(database),data.assets);
        string profile=data.profiles==null?"备份不含方案，保留现有方案":apply?"覆盖当前网卡的双线路方案":
            state==null?"未能核对网卡，已跳过方案覆盖":"方案属于其他网卡，已跳过方案覆盖";
        string options="";
#if SWITCH
        if(data.options!=null)options="\n切换与导航偏好，自动保留"+(data.options.keep?"开启":"关闭")+
            "，保留后查询出口"+(data.options.exit?"开启":"关闭");
#else
        if(data.options!=null)options="\n只读版跳过一体化切换与导航偏好";
#endif
        var preview=new Preview{data=data,includeProfiles=apply,merge=plan,
            before=Targets(apply,data.options!=null).ToDictionary(p=>p,Previous),
            notice=profile+"\n覆盖显示与窗口偏好，地址遮罩"+(data.display[0]=='1'?"开启":"关闭")+options+"\n替换自定义关注应用 "+data.apps.Length+" 项"+
                "\n设备资产新增 "+plan.add.Length+" 台，跳过 "+plan.skipped+" 台，忽略 "+plan.detached+" 条关联。"+
                "\n\n保留已有设备与凭据。不会切网、修改开机自启或恢复快照。\n确认恢复？"};
        return preview;
    }
    static void Replace(string path,byte[] bytes){
        Ordinary(path);
        if(bytes==null){File.Delete(path);return;}
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        ConsoleHost.NewLocalFile(temp,bytes);
        try{
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal void Restore(Preview preview,State current){
        var data=preview.data;
        using(new ConfigurationLock())
        using(new ConfigurationLock(@"Local\RouteDeck.Preferences.1"))
        using(new ConfigurationLock(@"Local\RouteDeck.WatchedApps.1")){
            Catalog.Check(!preview.includeProfiles||Matches(data.profiles,current),"网卡已变化，请重新核对。");
            Ordinary(database);
            Catalog.Check(Catalog.ReadDevices(database).revision==preview.merge.revision,"设备库已更新，请重新核对。");
            foreach(var entry in preview.before){
                var bytes=Previous(entry.Key);
                Catalog.Check(entry.Value==null?bytes==null:bytes!=null&&bytes.SequenceEqual(entry.Value),"偏好或方案已变化，请重新核对。");
            }
            bool damaged;
            var previousApps=WatchedApps.Load(watched,out damaged);
            Catalog.Check(!damaged,"本机关注应用损坏，已保留原文件。");
            var oldDisplay=DeckPreferences.Read(preferences);
#if SWITCH
            var opt=data.options;
            var prefs=opt==null?null:SwitchPrefs.Load(live,true);
            string alerts=Path.Combine(live,"path-alert.v1"),nav=Path.Combine(live,"advanced-nav.v1");
            if(opt!=null)Catalog.Check(ConsoleHost.ReadFlag(alerts,true).HasValue&&ConsoleHost.ReadFlag(nav,false).HasValue,
                "本机偏好异常，已保留原文件。");
#endif
            // Keep the old bytes in memory only. SQLite is committed last.
            var written=new Stack<string>();
            try{
                DeckPreferences.Write(preferences,oldDisplay,data.display);written.Push(preferences);
                WatchedApps.Save(watched,previousApps,data.apps);written.Push(watched);
#if SWITCH
                if(opt!=null){
                    prefs.CompactWindow=opt.compact;prefs.AutoKeepSaved=opt.keep;prefs.AutoCheckExit=opt.exit;
                    prefs.Save(live);written.Push(Path.Combine(live,"prefs.v1"));
                    written.Push(alerts);ConsoleHost.WriteFlag(alerts,true,opt.quiet);
                    written.Push(nav);ConsoleHost.WriteFlag(nav,false,opt.advanced);
                }
#endif
                if(preview.includeProfiles){
                    Replace(profiles,Encoding.ASCII.GetBytes(Data.Encode(data.profiles)));written.Push(profiles);
                }
                if(preview.merge.add.Length>0)using(var c=new Catalog(database))c.Merge(preview.merge);
            }catch{
                bool failed=false;
                foreach(var path in written){
                    try{Replace(path,preview.before[path]);}catch{failed=true;}
                }
                if(failed)throw new InventoryIssue("部分偏好未能还原，请检查目录权限并核对当前设置。");
                throw;
            }
        }
    }
}

#if !DECKTEST
internal sealed partial class ConsoleHost {
    static State RestoreAdapter(){
        try{return ReadOnlyProbe.Read(0);}catch{return null;}
    }
    async Task TransferConfiguration(bool restore){
        if(loading||probing||observing||scanningApps||GatewayReading
#if SWITCH
            ||switching
#endif
        ){Error("请等待当前操作结束后重试。");return;}
        inDialog=true;
        try{
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RouteDeck","Live");
            var store=new ConfigStore(PreferenceFile,WatchedFile,folder,catalogFile);
            const string filter="司南加密配置|*.sinan-backup";
            if(!restore){
                var data=store.Capture();
                var file=data.Encode();
                if(!Ask(data.Summary()+"\n\n仅限当前 Windows 用户在本机恢复。请妥善保管，设备资料中不要填写凭据。"+
                    "\n不含 SSH 身份、控制口密钥、开机自启、历史或恢复快照。确认导出？","司南  /  导出加密备份"))return;
                using(var save=new SaveFileDialog{Filter=filter,DefaultExt="sinan-backup",AddExtension=true,
                    FileName="Sinan-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".sinan-backup",
                    DereferenceLinks=false,RestoreDirectory=true,OverwritePrompt=false,Title="新建加密备份"}){
                    if(save.ShowDialog(this)!=DialogResult.OK)return;
                    LocalName(save.FileName,"sinan-backup");ConfigStore.Ordinary(save.FileName);
                    Catalog.Check(!File.Exists(save.FileName),"请使用新的备份文件名。");
                    NewLocalFile(save.FileName,file);
                }
                Emit(new{kind="fileSaved",text="已导出当前 Windows 用户的加密配置"});return;
            }
            byte[] bytes;
            using(var open=new OpenFileDialog{Filter=filter,Title="选择加密配置备份",RestoreDirectory=true,
                DereferenceLinks=false,CheckFileExists=true}){
                if(open.ShowDialog(this)!=DialogResult.OK)return;
                LocalName(open.FileName,"sinan-backup");bytes=ConfigStore.ReadFile(open.FileName);
            }
            var preview=await Task.Run(()=>store.Prepare(bytes,RestoreAdapter));
            if(IsDisposed||!Ask(preview.notice,"司南  /  核对配置恢复范围"))return;
            var current=preview.includeProfiles?await Task.Run(()=>RestoreAdapter()):null;
            if(IsDisposed)return;
            store.Restore(preview,current);
            LoadPreferences();PublishApps();
            using(var c=new Catalog(catalogFile))EmitInventory(c.Read(),"","");
            await RefreshData();
            if(!IsDisposed)Emit(new{kind="fileSaved",text="配置已恢复，新增设备 "+preview.merge.add.Length+" 台"});
        }catch(InventoryIssue e){Emit(new{kind="settingsError",text=e.Message});}
        catch{Emit(new{kind="settingsError",text=restore?"恢复未完成，请核对备份、Windows 用户和目录权限。":"未能导出，请检查本机配置和目录权限。"});}
        finally{inDialog=false;}
    }
}
#endif
}
