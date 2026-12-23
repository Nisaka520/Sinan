using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace RouteDeckLive {
// Only retain explicit choices. Never persist paths, device names, log messages or application lists.
internal static class DeckPreferences {
#if SWITCH
    internal const string Default="0|1|60",Damaged="1|1|60";
#else
    internal const string Default="0|0|60",Damaged="1|0|60";
#endif
    internal static void Check(string value){
        Catalog.Check(Regex.IsMatch(value,@"\A[01]\|[01]\|(15|30|60)\z"),"显示设置无效。");
    }
    internal static string Read(string file){
        if(!File.Exists(file))return null;
        Catalog.Check(new FileInfo(file).Length==6,"设置文件内容异常。");
        string value=Encoding.ASCII.GetString(File.ReadAllBytes(file));
        Check(value);return value;
    }
    internal static void Write(string file,string expected,string value){
        Check(value);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        ConsoleHost.NewLocalFile(temp,Encoding.ASCII.GetBytes(value));
        try{
            using(var gate=new System.Threading.Mutex(false,@"Local\RouteDeck.Preferences.1")){
                bool acquired;
                try{acquired=gate.WaitOne(1500);}catch(System.Threading.AbandonedMutexException){acquired=true;}
                Catalog.Check(acquired,"另一窗口正在保存设置。");
                try{
                    Catalog.Check(Read(file)==expected,"偏好已在其他窗口更改，请重新打开控制台。");
                    if(expected==null)File.Move(temp,file);
                    else File.Replace(temp,file,null);
                }finally{gate.ReleaseMutex();}
            }
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

internal static class ConsoleArchive {
    // Only compare a chosen local package to its adjacent list. Do not extract, load or launch it.
    internal static Version Verify(string file){
        string name=Path.GetFileName(file);
        const string component=@"(?:0|[1-9][0-9]{0,3})";
#if SWITCH
        var match=Regex.Match(name,@"\ASinan-Switch-("+component+@"\."+component+@"\."+component+@")-x64\.zip\z");
        Catalog.Check(match.Success,"请选择原名为 Sinan-Switch-版本号-x64.zip 的一体化包。");
#else
        var match=Regex.Match(name,@"\A(?:Sinan|RouteDeck)-Console-("+component+@"\."+component+@"\."+component+@")-x64\.zip\z");
        Catalog.Check(match.Success,"请选择原名为 Sinan-Console-版本号-x64.zip 的控制台包，也支持旧版 RouteDeck 包。");
#endif
        string list=Path.Combine(Path.GetDirectoryName(file),"SHA256SUMS.txt");
        Catalog.Check(File.Exists(list),"同目录缺少 SHA256SUMS.txt。");
        foreach(var item in new[]{file,list}){
            for(var dir=new FileInfo(item).Directory;dir!=null;dir=dir.Parent)
                Catalog.Check((dir.Attributes&FileAttributes.ReparsePoint)==0,"请在普通本机目录中核对。");
            Catalog.Check((File.GetAttributes(item)&FileAttributes.ReparsePoint)==0,"不能校验链接文件。");
        }
        string expected=null;
        using(var stream=File.OpenRead(list)){
            Catalog.Check(stream.Length>0&&stream.Length<=32768,"校验清单大小无效。");
            using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),false)){
                string line;
                while((line=reader.ReadLine())!=null){
                    if(line.Length==0)continue;
                    var row=Regex.Match(line,@"\A([a-fA-F0-9]{64})  ([a-zA-Z0-9_.-]{1,160})\z");
                    Catalog.Check(row.Success,"校验清单格式无效。");
                    if(row.Groups[2].Value!=name)continue;
                    Catalog.Check(expected==null,"清单中存在重复条目。");
                    expected=row.Groups[1].Value;
                }
            }
        }
        Catalog.Check(expected!=null,"清单中未列出这个文件。");
        using(var stream=File.OpenRead(file))
        using(var sha=SHA256.Create()){
            Catalog.Check(stream.Length>0&&stream.Length<=256L*1024*1024,"压缩包为空或超过 256 MiB。");
            string actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
            Catalog.Check(String.Equals(actual,expected,StringComparison.OrdinalIgnoreCase),"SHA-256 不匹配，请勿使用此包。");
        }
        return new Version(match.Groups[1].Value);
    }
}

internal sealed partial class ConsoleHost {
#if SWITCH
    // Independent of the display and switching preferences used by older builds.
    string PathAlertFile {get{return Path.Combine(switchFolder??SwitchFiles.Root,"path-alert.v1");}}
    string AdvancedFile {get{return Path.Combine(switchFolder??SwitchFiles.Root,"advanced-nav.v1");}}
    internal static bool? ReadFlag(string path,bool initial){
        try{
            var value=SwitchFiles.Read(path,1)[0];
            if(value==0||value==1)return value==1;
        }catch(FileNotFoundException){return initial;}
        catch(DirectoryNotFoundException){return initial;}
        catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    internal static void WriteFlag(string path,bool initial,bool enabled){
        using(new ConfigurationLock()){
            if(!ReadFlag(path,initial).HasValue)throw new InvalidDataException();
            SwitchFiles.Write(path,new byte[]{(byte)(enabled?1:0)});
            if(ReadFlag(path,initial)!=enabled)throw new IOException();
        }
    }
    bool? QuietPath(){return ReadFlag(PathAlertFile,true);}
    void SaveQuietPath(bool quiet){WriteFlag(PathAlertFile,true,quiet);}
    bool? AdvancedNavigation(){return ReadFlag(AdvancedFile,false);}
#endif
    string PreferenceFile {
        get{
#if DECKTEST
            return catalogFile+".prefs";
#else
            return Path.Combine(Path.GetDirectoryName(catalogFile),"preferences.v1");
#endif
        }
    }
    string remembered;
    bool preferencesLocked;
    string DisplayDefaults {
        get{return preferencesLocked?DeckPreferences.Damaged:DeckPreferences.Default;}
    }
    void LoadPreferences(){
        preferencesLocked=false;
        try{remembered=DeckPreferences.Read(PreferenceFile);}
        catch{remembered=null;preferencesLocked=true;}
        minimize=(remembered??DisplayDefaults)[2]=='1';
#if SWITCH
        UpdateWatchTray();
#else
        tray.Visible=minimize;
#endif
        if(ready)PublishPreferences();
    }
    void PublishPreferences(){
        Emit(new{kind="preferences",value=remembered??DisplayDefaults,locked=preferencesLocked,initial=true});
    }
    void SavePreferences(string value){
        inDialog=true;
        try{
            Catalog.Check(!preferencesLocked,"偏好无法读取，原文件已保留。");
            DeckPreferences.Check(value);
            Catalog.Check((value[2]=='1')==minimize,"托盘状态已改变，请重新核对。");
#if !DECKTEST
            if(!Ask("下次启动时使用以下设置？\n\n地址遮罩    "+(value[0]=='1'?"开启":"关闭")+
                "\n关闭到托盘    "+(minimize?"开启":"关闭")+"\n流量图范围    "+value.Substring(4)+" 秒","司南  /  启动偏好"))return;
#endif
            DeckPreferences.Write(PreferenceFile,remembered,value);
            remembered=value;Emit(new{kind="preferences",value,locked=false,initial=false});
        }catch(InventoryIssue e){Emit(new{kind="settingsError",text=e.Message});}
         catch{Emit(new{kind="settingsError",text="无法保存启动偏好，原有文件未替换。"});}
        finally{inDialog=false;}
    }
    void ReadNotices(){
        var assembly=Assembly.GetExecutingAssembly();
        using(var first=new StreamReader(assembly.GetManifestResourceStream("component-license.txt")))
        using(var second=new StreamReader(assembly.GetManifestResourceStream("component-notice.txt")))
        using(var project=new StreamReader(assembly.GetManifestResourceStream("project-license.txt")))
            Emit(new{kind="notices",gpl=project.ReadToEnd(),license=first.ReadToEnd(),notice=second.ReadToEnd()});
    }
#if !DECKTEST
    async Task CheckRelease(){
        inDialog=true;
        try{
#if SWITCH
            const string filter="司南网络管理中心|Sinan-Switch-*-x64.zip";
#else
            const string filter="司南控制台|Sinan-Console-*-x64.zip;RouteDeck-Console-*-x64.zip";
#endif
            using(var dlg=new OpenFileDialog{Title="选择 ZIP，与 SHA256SUMS.txt 放在同一目录",CheckFileExists=true,
                Filter=filter,RestoreDirectory=true,DereferenceLinks=false}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                string file=dlg.FileName;
                LocalName(file,"zip");
                var candidate=await Task.Run(()=>ConsoleArchive.Verify(file));
                var installed=new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
                Emit(new{kind="archiveResult",version=candidate.ToString(),order=candidate.CompareTo(installed)});
            }
        }catch(InventoryIssue e){Emit(new{kind="archiveResult",error=e.Message});}
         catch{Emit(new{kind="archiveResult",error="未能读取本地压缩包或校验清单。"});}
        finally{inDialog=false;}
    }
#endif
}
}
