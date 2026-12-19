// Only compiled in the test executable without ALLOW_CHANGE or ALLOW_RESCUE.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace RouteDeckLive {
static class BootChecks {
    static void Check(bool valid,string description){
        if(!valid)throw new InvalidOperationException(description);
    }
    static BootResult Restore(BootRecord record,Fake link,bool armed=true){
        return BootPolicy.Restore(record,link,()=>armed,()=>DateTime.UtcNow.Ticks,()=>{},3);
    }
    internal static int Replay(string id){
        var record=BootPolicy.Open(Convert.FromBase64String(Console.ReadLine()),id);
        var state=Data.Decode<State>(Console.ReadLine());
        var link=new Fake{value=state};
        var result=Restore(record,link);
        return result==BootResult.Restored&&record.change.before.Same(link.value)?0:1;
    }
    internal static void Run(Change job){
        Check(!BuildPolicy.CanChange&&!BuildPolicy.CanRescue,"tests must not write to real adapters");
        Check(BootPolicy.Gate==ElevatedWorker.MutexName,"worker transaction gate");
        var now=DateTime.UtcNow.Ticks;
        var r=new BootRecord{id=Guid.NewGuid().ToString("N"),change=job,created=now};
        var encoded=BootPolicy.Seal(r);
        var opened=BootPolicy.Open(encoded,r.id);
        Check(Vault.Matches(job,opened.change),"recovery snapshot roundtrip");
        foreach(bool badId in new[]{true,false}){
            bool refused=false;
            try{BootPolicy.Open(badId?encoded:encoded.Take(9).ToArray(),badId?Guid.NewGuid().ToString("N"):r.id);}
            catch{refused=true;}
            Check(refused,"foreign receipt or truncated state accepted");
        }
        var initial=new Fake{value=Data.Decode<State>(Data.Encode(job.before))};
        string reason;
        Check(BootPolicy.Preflight(job,initial,()=>{},out reason)&&initial.writes==0,"read-only standby");
        initial.value.name="different";
        Check(!BootPolicy.Preflight(job,initial,()=>{},out reason)&&reason=="name"&&initial.writes==0,"standby rejected drift");
        Check(BootPolicy.Preflight(job,initial,()=>{initial.value.name=job.before.name;},out reason)&&initial.writes==0,"preflight retry");
        Check(Restore(opened,initial)==BootResult.Original&&initial.writes==0,"already restored");
        new SwitchTransaction(job,initial).Apply();
        var after=Data.Encode(initial.value);
        var keep=new Fake{value=Data.Decode<State>(after)};
        Check(Restore(opened,keep,false)==BootResult.Invalid&&keep.writes==0,"kept target was undone");
        opened.created=DateTime.UtcNow.AddDays(-2).Ticks;
        Check(Restore(opened,keep)==BootResult.Expired&&keep.writes==0,"expired snapshot");
        opened.created=now;
        foreach(var conflict in new[]{"dns","v6","gateway","metric","adapter"}){
            var link=new Fake{value=Data.Decode<State>(after)};
            if(conflict=="dns")link.value.dns=new[]{"192.0.2.221"};
            if(conflict=="v6")link.value.v6Gateway=new[]{"fe80::abc"};
            if(conflict=="gateway")link.value.active[0].gateway="192.0.2.222";
            if(conflict=="metric")link.value.active[0].metric++;
            if(conflict=="adapter")link.value.guid=Guid.NewGuid().ToString();
            Check(Restore(opened,link)==BootResult.Conflict&&link.writes==0,"external change: "+conflict);
        }
        var late=new Fake{value=Data.Decode<State>(after)};
        var settling=new Fake{value=Data.Decode<State>(after)};
        settling.value.staticDns=false;
        Check(BootPolicy.Restore(opened,settling,()=>true,()=>DateTime.UtcNow.Ticks,
            ()=>{Check(settling.writes==0,"wrote during mismatch");settling.value.staticDns=true;},3)==BootResult.Restored&&
            job.before.Same(settling.value),"recheck after incomplete read");
        late.value.connected=false;
        Check(BootPolicy.Restore(opened,late,()=>true,()=>DateTime.UtcNow.Ticks,
            ()=>{late.value.connected=true;},3)==BootResult.Restored&&job.before.Same(late.value),"adapter readiness");
        for(int cut=1;cut<=2;cut++){
            var interrupted=new Fake{value=Data.Decode<State>(Data.Encode(job.before)),inject=cut};
            try{new SwitchTransaction(job,interrupted).Apply();}catch(InvalidOperationException){}
            interrupted.inject=0;
            Check(Restore(opened,interrupted)==BootResult.Restored&&job.before.Same(interrupted.value),"route interrupted");
        }
        string file=Path.Combine("work","boot-fixture-"+r.id+".bin");
        try{
            File.WriteAllBytes(file,encoded);
            var start=new ProcessStartInfo(Application.ExecutablePath,"--replay "+r.id){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true
            };
            using(var child=Process.Start(start)){
                child.StandardInput.WriteLine(Convert.ToBase64String(File.ReadAllBytes(file)));
                child.StandardInput.WriteLine(after);
                child.StandardInput.Close();
                Check(child.WaitForExit(12000)&&child.ExitCode==0,"fresh-process disk recovery");
            }
        }finally{File.Delete(file);}
        Console.WriteLine("PASS sealed boot snapshot, cold process, interrupted routes, stale state, disarm, late adapter and external changes");
    }
    internal static bool Confirm(Change job,bool accept){
        using(var form=new Confirmation(job)){
            form.ShowInTaskbar=false;form.Opacity=0;
            var submit=form.Controls.OfType<Button>().Single(b=>b.Text=="确认应用");
            var cancel=form.Controls.OfType<Button>().Single(b=>b.Text=="取消");
            var box=form.Controls.OfType<CheckBox>().Single();
            form.Shown+=delegate{
                form.BeginInvoke((Action)delegate{
                    if(submit.Enabled||box.Checked){form.DialogResult=DialogResult.Abort;return;}
                    if(!accept){cancel.PerformClick();return;}
                    box.Checked=true;
                    if(!submit.Enabled){form.DialogResult=DialogResult.Abort;return;}
                    submit.PerformClick();
                });
            };
            Check(form.ShowDialog()==(accept?DialogResult.OK:DialogResult.Cancel),"GUI consent result");
            return accept;
        }
    }
}
}
