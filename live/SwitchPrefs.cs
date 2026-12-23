using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace RouteDeckLive {
internal static class SwitchFiles {
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RouteDeck","Live");
    internal static byte[] Read(string file,int limit){
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            long size=stream.Length;
            if(size<1||size>limit)throw new InvalidDataException();
            using(var reader=new BinaryReader(stream)){
                var bytes=reader.ReadBytes((int)size);
                if(bytes.Length!=size)throw new EndOfStreamException();
                return bytes;
            }
        }
    }
    internal static void Write(string file,byte[] bytes){
        var folder=Path.GetDirectoryName(file);
        Directory.CreateDirectory(folder);
        var tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                f.Write(bytes,0,bytes.Length);f.Flush(true);
            }
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
internal sealed class SwitchPrefs {
    internal bool CloseToTray,AutoKeepSaved=true,AutoCheckExit,CompactWindow;
    static string FileName(string folder){return Path.Combine(folder??SwitchFiles.Root,"prefs.v1");}
    internal static SwitchPrefs Load(string folder=null,bool strict=false){
        try{
            var s=Encoding.ASCII.GetString(SwitchFiles.Read(FileName(folder),9));
            if(!System.Text.RegularExpressions.Regex.IsMatch(s,@"\A(?:1\|[01]\|[01]\|[01]|2\|[01]\|[01]\|[01]\|[01])\z"))throw new InvalidDataException();
            return new SwitchPrefs{CloseToTray=s[2]=='1',AutoKeepSaved=s[4]=='1',AutoCheckExit=s[6]=='1',CompactWindow=s.Length==9&&s[8]=='1'};
        }catch(FileNotFoundException){return new SwitchPrefs();}
        catch(DirectoryNotFoundException){return new SwitchPrefs();}
        catch{if(strict)throw;return new SwitchPrefs{AutoKeepSaved=false};}
    }
    internal void Save(string folder=null){
        var line=(CompactWindow?"2|":"1|")+(CloseToTray?"1":"0")+"|"+(AutoKeepSaved?"1":"0")+"|"+(AutoCheckExit?"1":"0")+(CompactWindow?"|1":"");
        using(new ConfigurationLock())SwitchFiles.Write(FileName(folder),Encoding.ASCII.GetBytes(line));
    }
}
internal interface IStartupStore {
    string Read();
    void Set(string value);
}
internal static class Startup {
#if SWITCH
    const string Executable="RouteDeck.Console.exe";
#else
    const string Executable="Sinan.Switch.exe";
#endif
    internal static string Command(string path){
        if(String.IsNullOrEmpty(path)||path.Length<4||path[1]!=':'||path[2]!='\\'||
           path.IndexOfAny(new[]{'"','*','?',':'},2)>=0||
           path.IndexOfAny(Path.GetInvalidPathChars())>=0||Path.GetFullPath(path)!=path||
           !String.Equals(Path.GetFileName(path),Executable,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException();
        return "\""+path+"\" --tray";
    }
    internal static bool Enabled(IStartupStore store,string path){
        return String.Equals(Command(path),store.Read(),StringComparison.OrdinalIgnoreCase);
    }
    internal static void Set(IStartupStore store,string path,bool enabled){
        string command=Command(path);
        if(!enabled&&!Enabled(store,path))throw new InvalidOperationException();
        store.Set(enabled?command:null);
        bool applied=enabled?Enabled(store,path):store.Read()==null;
        if(!applied)throw new IOException();
    }
}
#if SWITCH && !DECKTEST
internal sealed class RunKeyStore:IStartupStore {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run",Name="SinanSwitch";
    public string Read(){
        using(var key=Registry.CurrentUser.OpenSubKey(Key,false)){
            if(key==null)return null;
            var value=key.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(value==null)return null;
            return key.GetValueKind(Name)==RegistryValueKind.String?(string)value:"";
        }
    }
    public void Set(string value){
        if(value!=null&&value!=Startup.Command(System.Windows.Forms.Application.ExecutablePath))throw new ArgumentException();
        using(var key=value==null?Registry.CurrentUser.OpenSubKey(Key,true):Registry.CurrentUser.CreateSubKey(Key)){
            if(key==null)throw new IOException();
            if(value==null){
                // Recheck on the writable handle so a moved or edited entry is not removed.
                if(key.GetValueKind(Name)!=RegistryValueKind.String||
                    !String.Equals(key.GetValue(Name) as string,Startup.Command(System.Windows.Forms.Application.ExecutablePath),
                        StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException();
                key.DeleteValue(Name,true);
            }
            else key.SetValue(Name,value,RegistryValueKind.String);
        }
    }
}
#endif
}
