using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace RouteDeckLive {
public sealed class Profiles {
    public string adapter;
    public Plan direct,split;
}
// Serialize profile and switch preference writers with the unified restore.
internal sealed class ConfigurationLock:IDisposable {
    readonly System.Threading.Mutex gate;
    internal ConfigurationLock(string name=@"Local\RouteDeck.Config.1"){
        gate=new System.Threading.Mutex(false,name);
        try{
            try{if(!gate.WaitOne(1500))throw new IOException("其他窗口正在保存设置。");}
            catch(System.Threading.AbandonedMutexException){}
        }catch{gate.Dispose();throw;}
    }
    public void Dispose(){gate.ReleaseMutex();gate.Dispose();}
}
internal static class Vault {
    static readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RouteDeck","Live");
    static string FileName(string key){return Path.Combine(root,key+".bin");}
    public static bool Exists(string key){return File.Exists(FileName(key));}
    public static T Load<T>(string key) where T:class {
        if(!Exists(key))return null;
        return Data.Decode<T>(File.ReadAllText(FileName(key)));
    }
    public static void Save(string key,object item,bool createOnly=false){
        using(key=="profiles"?new ConfigurationLock():null)SaveFile(key,item,createOnly);
    }
    static void SaveFile(string key,object item,bool createOnly){
        Directory.CreateDirectory(root);
        var path=FileName(key);
        var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".tmp");
        var bytes=Encoding.ASCII.GetBytes(Data.Encode(item));
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                f.Write(bytes,0,bytes.Length);f.Flush(true);
            }
            if(!createOnly&&File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static void Clear(string key){File.Delete(FileName(key));}
    internal static bool Matches(Change expected,Change stored){
        try{
            expected.Validate();stored.Validate();
            return expected.before.Same(stored.before)&&expected.target.Same(stored.target)&&expected.api==stored.api&&expected.direct==stored.direct;
        }catch{return false;}
    }
    static string Constant(string source,string name){
        var match=Regex.Match(source,"(?m)^\\s*const\\s+string\\s+"+name+"\\s*=\\s*\"([0-9.]+)\"\\s*;");
        if(!match.Success||!Addr.Valid(match.Groups[1].Value))throw new InvalidDataException("旧版常量缺失或格式不同");
        return match.Groups[1].Value;
    }
    public static Profiles Import(State s,string text){
        var direct=Constant(text,"GW_DIRECT");
        var split=Constant(text,"GW_PROXY");
        if(Constant(text,"STATIC_IP")!=s.ip)throw new InvalidDataException("旧版地址与当前网卡不匹配");
        var result=new Profiles{adapter=s.guid,direct=Plan.Parse(direct,direct),split=Plan.Parse(split,split)};
        s.Verify(result.direct);s.Verify(result.split);
        return result;
    }
}
}
