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
        Catalog.Check(rows.Length==3,"应用路径统计格式无效。");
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
            object summary=ParseSummary("3|1|1|0|0|0|different|1|0|0|1|2|0,2,0,0,0,0,1,0,0;1,1,1,2,0,0,0,1,1;2,0,0,0,0,0,0,0,0");
#else
            var summary=await Task.Run(()=>ReadConnections(current));
#endif
            Emit(new{kind="connections",revision=requested,summary});
        }catch{Emit(new{kind="connections",revision=requested,summary=(object)null});}
        finally{observing=false;}
    }
}
}
