using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal static class WatchedApps {
    static readonly string[] Core={"ChatGPT","Codex","codex-app-server"};
    static readonly byte[] Purpose=Encoding.ASCII.GetBytes("RouteDeck/WatchedApps/1");
    internal static string Normalize(string value){
        const string error="进程名仅支持 1–48 个英文字母、数字、点、下划线或连字符。";
        Catalog.Check(value!=null&&!value.Any(Char.IsControl),error);
        value=value.Trim();
        if(value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))value=value.Substring(0,value.Length-4);
        Catalog.Check(Regex.IsMatch(value,@"\A[A-Za-z0-9._-]{1,48}\z")&&
                      !value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase),error);
        return value;
    }
    internal static string[] Parse(string csv){
        if(csv=="")return new string[0];
        Catalog.Check(csv!=null&&csv.Length<=512,"关注列表过长。");
        var names=new List<string>();
        foreach(string raw in csv.Split(',')){
            string name=Normalize(raw);
            Catalog.Check(!Core.Contains(name,StringComparer.OrdinalIgnoreCase),"核心应用已固定关注。");
            if(!names.Contains(name,StringComparer.OrdinalIgnoreCase))names.Add(name);
            Catalog.Check(names.Count<=7,"最多添加 7 个自定义应用。");
        }
        return names.ToArray();
    }
    internal static string[] Names(string[] extras){
        extras=extras??new string[0];
        Catalog.Check(extras.Length<=7&&extras.All(x=>Normalize(x)==x)&&
            Parse(String.Join(",",extras)).SequenceEqual(extras),"关注列表格式无效。");
        return Core.Concat(extras).ToArray();
    }
    static string[] Read(string file){
        if(!File.Exists(file))return new string[0];
        var info=new FileInfo(file);
        Catalog.Check(info.Length>0&&info.Length<=4096&&(info.Attributes&FileAttributes.ReparsePoint)==0,"关注列表文件异常。");
        var raw=ProtectedData.Unprotect(File.ReadAllBytes(file),Purpose,DataProtectionScope.CurrentUser);
        try{
            string csv=new UTF8Encoding(false,true).GetString(raw);
            var extra=Parse(csv);
            Catalog.Check(csv==String.Join(",",extra),"关注列表格式无效。");
            return extra;
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    internal static string[] Load(string file,out bool damaged){
        try{damaged=false;return Read(file);}
        catch{damaged=true;return new string[0];}
    }
    internal static void Save(string file,string[] expected,string[] extra){
        Names(extra);
        var raw=Encoding.UTF8.GetBytes(String.Join(",",extra));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            ConsoleHost.NewLocalFile(temp,ProtectedData.Protect(raw,Purpose,DataProtectionScope.CurrentUser));
            using(var mutex=new System.Threading.Mutex(false,@"Local\RouteDeck.WatchedApps.1")){
                bool acquired;
                try{acquired=mutex.WaitOne(1500);}catch(System.Threading.AbandonedMutexException){acquired=true;}
                Catalog.Check(acquired,"其他窗口正在保存，请稍后再试。");
                try{
                    Catalog.Check(Read(file).SequenceEqual(expected),"清单已变化，请重新读取后再保存。");
                    if(File.Exists(file))File.Replace(temp,file,null);
                    else File.Move(temp,file);
                }finally{mutex.ReleaseMutex();}
            }
        }finally{Array.Clear(raw,0,raw.Length);if(File.Exists(temp))File.Delete(temp);}
    }
}
internal sealed class RouteSample {
    internal string[] AppNames;
    public int[] counts,ipv6;
    public int more;
    public string peer;
    public RouteAppSample[] apps;
}
internal sealed class RouteAppSample {
    public int app,via,other,v6,loop,unknown;
    public int? udp4,udp6,v6Other;
}
internal sealed partial class ConsoleHost {
    bool observing;
    internal static RouteSample ParseSummary(string line){
        string[] fields=(line??"").Split('|');
        Catalog.Check((fields.Length==12||fields.Length==13)&&new[]{"same","different","none","unknown"}.Contains(fields[6]),"路径统计格式无效。");
        int[] counts=fields.Take(5).Select(x=>NumberField(x,32)).ToArray();
        int more=NumberField(fields[5],1000000);
        Catalog.Check(counts.Sum()<=32&&(more==0||counts.Sum()==32),"路径统计数量无效。");
        var ipv6=fields.Skip(7).Take(5).All(x=>x=="-")?null:fields.Skip(7).Take(5).Select(x=>NumberField(x,1000000)).ToArray();
        Catalog.Check(ipv6==null?fields[6]=="unknown":ipv6[1]<=ipv6[0]&&ipv6[4]>=counts[2],"IPv6 统计无效。");
        var apps=fields.Length==13?ParseRouteApps(fields[12],counts,more,ipv6):null;
        return new RouteSample{counts=counts,more=more,peer=fields[6],ipv6=ipv6,apps=apps};
    }
    static int? OptionalRouteCount(string field){
        return field=="-"?(int?)null:NumberField(field,1000000);
    }
    static RouteAppSample[] ParseRouteApps(string field,int[] counts,int more,int[] ipv6){
        string[] rows=field.Split(';');
        Catalog.Check(rows.Length>=3&&rows.Length<=10,"应用路径统计格式无效。");
        var apps=new RouteAppSample[rows.Length];
        for(int i=0;i<rows.Length;i++){
            string[] values=rows[i].Split(',');
            Catalog.Check(values.Length==9&&values[0]==i.ToString(),"应用路径统计格式无效。");
            var tcp=values.Skip(1).Take(5).Select(x=>NumberField(x,1000000)).ToArray();
            var app=new RouteAppSample{app=i,via=tcp[0],other=tcp[1],v6=tcp[2],loop=tcp[3],unknown=tcp[4],
                udp4=OptionalRouteCount(values[6]),udp6=OptionalRouteCount(values[7]),v6Other=OptionalRouteCount(values[8])};
            Catalog.Check(app.udp4.HasValue==app.udp6.HasValue&&
                (app.v6Other.HasValue?app.v6Other.Value<=app.v6:app.v6>0||app.unknown>0),"应用路径统计数量无效。");
            apps[i]=app;
        }
        int[] totals={apps.Sum(x=>x.via),apps.Sum(x=>x.other),apps.Sum(x=>x.v6),apps.Sum(x=>x.loop),apps.Sum(x=>x.unknown)};
        Catalog.Check(totals.Take(4).Select((total,i)=>counts[i]==0?total==0:total>=counts[i]).All(x=>x)&&
            totals[4]>=counts[4]+more&&(counts[4]+more!=0||totals[4]==0)&&
            (ipv6==null||(ipv6[4]>=totals[2]&&ipv6[4]<=totals[2]+(more==0?0:totals[4])))&&
            apps.All(x=>x.udp4.HasValue==apps[0].udp4.HasValue),"应用路径统计数量无效。");
        return apps;
    }
    internal static string ConnectionText(State source,bool pairs,string[] extraApps=null){
        if(source==null||source.Problem()!=null)throw new InvalidOperationException();
        var names=WatchedApps.Names(extraApps);
        return RunConnectionReader(source.index+"|"+source.guid+"|"+source.active[0].gateway+"|"+String.Join(",",source.dns)+
            "|"+source.ip+"|"+(pairs?"pairs":"summary")+"|"+String.Join(",",names.Skip(3)));
    }
    static string RunConnectionReader(string request){
        string script;
        using(var input=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("ConnectionSummary.ps1")))
            script=input.ReadToEnd();
        if(script.Contains("\""))throw new InvalidOperationException();
        string system=Environment.SystemDirectory;
        var start=new ProcessStartInfo(Path.Combine(system,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoLogo -NoProfile -NonInteractive -Command \"& {\n"+script+"\n}\""){
            WorkingDirectory=system,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        start.EnvironmentVariables["PSModulePath"]=Path.Combine(system,@"WindowsPowerShell\v1.0\Modules");
        using(var child=Process.Start(start)){
            child.ErrorDataReceived+=delegate{};child.BeginErrorReadLine();
            var output=child.StandardOutput.ReadToEndAsync();
            try{
                child.StandardInput.WriteLine(request);
                child.StandardInput.Close();
                if(!child.WaitForExit(20000)||child.ExitCode!=0||!output.Wait(1000))throw new IOException();
                return output.Result.Trim();
            }finally{if(!child.HasExited)child.Kill();}
        }
    }
    internal static RouteSample ReadConnections(State source,string[] extraApps=null){
        var names=WatchedApps.Names(extraApps);
        var sample=ParseSummary(ConnectionText(source,false,extraApps));
        Catalog.Check(sample.apps!=null&&sample.apps.Length==names.Length,"应用路径统计数量无效。");
        sample.AppNames=names;
        return sample;
    }
    string WatchedFile {
        get{
#if DECKTEST
            return catalogFile+".watched-apps.v1";
#else
            return Path.Combine(Path.GetDirectoryName(PreferenceFile),"watched-apps.v1");
#endif
        }
    }
    // Replace, never mutate. Each outstanding read retains its own slot ordering.
    string[] extraApps=new string[0];
    bool watchedDamaged,scanningApps;
    void PublishApps(bool saved=false){
        if(!saved)extraApps=WatchedApps.Load(WatchedFile,out watchedDamaged);
        Emit(new{kind="apps",appNames=WatchedApps.Names(extraApps),saved,damaged=watchedDamaged});
    }
    internal static object[] ParseActiveApps(string raw){
        Catalog.Check(raw!=null&&raw.Length<=1024,"扫描结果过长。");
        if(raw=="")return new object[0];
        var rows=raw.Replace("\r\n","\n").Split('\n');
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Catalog.Check(rows.Length<=12,"扫描结果过多。");
        return rows.Select(row=>{
            var f=row.Split('|');
            Catalog.Check(f.Length==2&&WatchedApps.Normalize(f[0])==f[0]&&seen.Add(f[0])&&
                !new[]{"Idle","System"}.Contains(f[0],StringComparer.OrdinalIgnoreCase),"扫描结果无效。");
            int count=NumberField(f[1],1000000);
            Catalog.Check(count>0,"扫描计数无效。");
            return (object)new{name=f[0],count};
        }).ToArray();
    }
    async Task AppCommand(string command){
        try{
            if(command=="apps|read"){PublishApps();return;}
            if(command.StartsWith("apps|save|",StringComparison.Ordinal)){
                Catalog.Check(!watchedDamaged,"清单损坏，已保留原文件。");
                var next=WatchedApps.Parse(command.Substring(10));
                WatchedApps.Save(WatchedFile,extraApps,next);
                extraApps=next;PublishApps(true);return;
            }
            if(command!="apps|scan"||scanningApps)return;
            scanningApps=true;
            try{
#if DECKTEST
                await Task.Yield();
                string raw="chrome|24\nCode|13\nTelegram|6";
#else
                string raw=await Task.Run(()=>RunConnectionReader("scan"));
#endif
                Emit(new{kind="appsScan",rows=ParseActiveApps(raw)});
            }finally{scanningApps=false;}
        }catch(InventoryIssue e){Emit(new{kind="appsError",text=e.Message});}
         catch{Emit(new{kind="appsError",text="操作未完成，已保留原清单。请检查本地配置或稍后重试。"});}
    }
    async Task Observe(){
        if(observing)return;
        int requested=revision;var current=state;var extra=extraApps;
        observing=true;
        try{
            if(loading||PathReference.Inspect(ReferenceFile,current,plans)[0]!="match")throw new InvalidOperationException();
#if DECKTEST && !DECKREAD
            await Task.Delay(2);
            var summary=ParseSummary("3|1|1|0|0|0|different|1|0|0|1|2|0,2,0,0,0,0,1,0,0;1,1,1,2,0,0,0,1,1;2,0,0,0,0,0,0,0,0"+
                String.Concat(extra.Select((name,i)=>";"+(i+3)+",0,0,0,0,0,0,0,0")));
            summary.AppNames=WatchedApps.Names(extra);
#else
            var summary=await Task.Run(()=>ReadConnections(current,extra));
#endif
            Emit(new{kind="connections",revision=requested,summary,appNames=summary.AppNames??WatchedApps.Names(null)});
        }catch{Emit(new{kind="connections",revision=requested,summary=(object)null});}
        finally{observing=false;}
    }
}
}
