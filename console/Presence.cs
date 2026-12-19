using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    sealed class PresenceItem {
        public string id {get;set;}
        public string status {get;set;}
    }
    int presenceVersion=-1;
    KeyValuePair<string,string>[] presenceTargets;
    bool readingPresence;

    void EmitInventory(Book book,string message,string selected){
        // Reuse the inventory already read by the catalog operation. Presence never opens the database.
        var addresses=book.records.Values.Where(a=>!a.archived).GroupBy(a=>a.host,StringComparer.OrdinalIgnoreCase);
        presenceTargets=addresses.Where(g=>g.Count()==1).Select(g=>g.Single())
            .Where(a=>a.kind!="cloud"&&(Addr.Valid(a.host)||a.host.Contains(":")))
            .Select(a=>new KeyValuePair<string,string>(a.id,a.host)).ToArray();
        presenceVersion=book.revision;
        Emit(View(book,message,selected));
    }

    static PresenceItem[] DecodePresence(string text,KeyValuePair<string,string>[] targets){
        var expected=new HashSet<string>(targets.Select(pair=>pair.Key),StringComparer.Ordinal);
        using(var reader=new StringReader(text)){
            if(reader.ReadLine()!="presence-v1")throw new IOException();
            var items=new List<PresenceItem>();
            string line;
            while((line=reader.ReadLine())!=null){
                var fields=line.Split('|');
                if(fields.Length!=2||!expected.Remove(fields[0])||(fields[1]!="recent"&&fields[1]!="cached"))throw new IOException();
                items.Add(new PresenceItem{id=fields[0],status=fields[1]});
            }
            return items.ToArray();
        }
    }

    static PresenceItem[] LocalPresence(State source,KeyValuePair<string,string>[] targets){
        string script;
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Presence.ps1")))
            script=reader.ReadToEnd();
        var encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        string system=Environment.SystemDirectory;
        var start=new ProcessStartInfo(Path.Combine(system,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoLogo -NoProfile -NonInteractive -EncodedCommand "+encoded){
            WorkingDirectory=system,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        start.EnvironmentVariables["PSModulePath"]=Path.Combine(system,@"WindowsPowerShell\v1.0\Modules");
        using(var child=Process.Start(start)){
            child.ErrorDataReceived+=delegate{};
            child.BeginErrorReadLine();
            var output=child.StandardOutput.ReadToEndAsync();
            var input=Task.Run(()=>{
                using(var writer=child.StandardInput){
                    writer.WriteLine(String.Join("|",source.index.ToString(CultureInfo.InvariantCulture),source.guid,
                        source.ip,source.prefix.ToString(CultureInfo.InvariantCulture)));
                    foreach(var pair in targets)writer.WriteLine(pair.Key+"|"+pair.Value);
                }
            });
            try{
                if(!child.WaitForExit(15000)||child.ExitCode!=0||!Task.WaitAll(new Task[]{input,output},1000))throw new IOException();
                return DecodePresence(output.Result,targets);
            }finally{if(!child.HasExited)child.Kill();}
        }
    }

    async Task ReadPresence(){
        if(readingPresence)return;
        var requested=revision;
        var version=presenceVersion;
        var current=state;
        var targets=presenceTargets;
        PresenceItem[] items=null;
        readingPresence=true;
        try{
            Guid guid;
            if(loading||inDialog||targets==null||current==null||!current.connected||current.index<1||
                !Guid.TryParse(current.guid,out guid)||!Addr.Valid(current.ip)||current.prefix<1||current.prefix>32)throw new InvalidOperationException();
#if DECKTEST
            await Task.Delay(2);
            items=DecodePresence("presence-v1\n"+String.Join("\n",targets.Take(1).Select(x=>x.Key+"|recent")),targets);
#else
            items=await Task.Run(()=>LocalPresence(current,targets));
#endif
            if(revision!=requested||presenceTargets!=targets||state!=current||loading)items=null;
        }catch{items=null;}
        finally{readingPresence=false;}
        if(!IsDisposed)Emit(new{kind="presence",revision=requested,version,items});
    }
}
}
