using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed class RouteSample {
    public int[] counts,ipv6;
    public int more;
    public string peer;
}
internal sealed partial class ConsoleHost {
    bool observing;
    internal static RouteSample ParseSummary(string line){
        string[] fields=(line??"").Split('|');
        Catalog.Check(fields.Length==12&&new[]{"same","different","none","unknown"}.Contains(fields[6]),"路径统计格式无效。");
        int[] counts=fields.Take(5).Select(x=>NumberField(x,32)).ToArray();
        int more=NumberField(fields[5],1000000);
        Catalog.Check(counts.Sum()<=32&&(more==0||counts.Sum()==32),"路径统计数量无效。");
        var ipv6=fields.Skip(7).All(x=>x=="-")?null:fields.Skip(7).Select(x=>NumberField(x,1000000)).ToArray();
        Catalog.Check(ipv6==null?fields[6]=="unknown":ipv6[1]<=ipv6[0]&&ipv6[4]>=counts[2],"IPv6 统计无效。");
        return new RouteSample{counts=counts,more=more,peer=fields[6],ipv6=ipv6};
    }
    internal static string ConnectionText(State source,bool pairs){
        if(source==null||source.Problem()!=null)throw new InvalidOperationException();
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
                child.StandardInput.WriteLine(source.index+"|"+source.guid+"|"+source.active[0].gateway+"|"+String.Join(",",source.dns)+"|"+source.ip+"|"+(pairs?"pairs":"summary"));
                child.StandardInput.Close();
                if(!child.WaitForExit(20000)||child.ExitCode!=0||!output.Wait(1000))throw new IOException();
                return output.Result.Trim();
            }finally{if(!child.HasExited)child.Kill();}
        }
    }
    internal static RouteSample ReadConnections(State source){return ParseSummary(ConnectionText(source,false));}
    async Task Observe(){
        if(observing)return;
        int requested=revision;var current=state;
        observing=true;
        try{
            if(loading||PathReference.Inspect(ReferenceFile,current,plans)[0]!="match")throw new InvalidOperationException();
#if DECKTEST && !DECKREAD
            await Task.Delay(2);
            object summary=ParseSummary("3|1|1|0|0|0|different|1|0|0|1|2");
#else
            var summary=await Task.Run(()=>ReadConnections(current));
#endif
            Emit(new{kind="connections",revision=requested,summary});
        }catch{Emit(new{kind="connections",revision=requested,summary=(object)null});}
        finally{observing=false;}
    }
}
}
