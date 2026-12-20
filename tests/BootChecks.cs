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
        return BootPolicy.Restore(record,link,()=>armed,()=>DateTime.UtcNow.Ticks,()=>{},3,guid=>link.value.index);
    }
    internal static int Replay(string id){
        var record=BootPolicy.Open(Convert.FromBase64String(Console.ReadLine()),id);
        var state=Data.Decode<State>(Console.ReadLine());
        var link=new Fake{value=state};
        var result=Restore(record,link);
        var current=record.change.ForRecovery(guid=>state.index);
        return result==BootResult.Restored&&record.change.before.index!=state.index&&
            current.before.Same(link.value)&&link.writes>0?0:1;
    }
    internal static void Run(Change job){
        Check(!BuildPolicy.CanChange&&!BuildPolicy.CanRescue,"tests must not write to real adapters");
        Check(BootPolicy.Gate==ElevatedWorker.MutexName,"worker transaction gate");
        var now=DateTime.UtcNow.Ticks;
        var r=new BootRecord{id=Guid.NewGuid().ToString("N"),change=job,created=now};
        var encoded=BootPolicy.Seal(r);
        var opened=BootPolicy.Open(encoded,r.id);
        for(int state=0;state<=4;state++){
            Check(BootPolicy.StandbyReady(true,state)==(state==3),"boot-only requires Ready");
            Check(BootPolicy.StandbyReady(false,state)==(state==4),"normal standby requires Running");
        }
        Console.WriteLine("PASS standby task state matrix for normal and boot-only modes");
        Check(!BootPolicy.HandshakeOnly(opened,false),"normal standby must stay alive");
        r.acceptance=true;
        Check(!BootPolicy.HandshakeOnly(r,false),"ordinary acceptance must hand off");
        r.bootOnly=true;
        encoded=BootPolicy.Seal(r);
        opened=BootPolicy.Open(encoded,r.id);
        Check(BootPolicy.HandshakeOnly(opened,false)&&!BootPolicy.HandshakeOnly(opened,true),"boot-only handshake and cold start");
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
        var reboot=new Fake{value=Data.Decode<State>(after)};
        reboot.value.v6Dns=new string[0];
        Check(Restore(opened,reboot)==BootResult.Restored&&job.before.Same(reboot.value),"boot-only cold restore");
        reboot.value.v6Dns=new[]{"2001:db8::2"};
        Check(Restore(opened,reboot)==BootResult.Original,"repeat is not restore evidence");
        Console.WriteLine("PASS boot-only handshake exit, v6Dns drift cold restore and original classification");
        int oldIndex=opened.change.before.index;
        string stamp=Recovery.Stamp(opened.change);
        var moved=new Fake{value=Data.Decode<State>(after)};
        moved.value.index=oldIndex+10;
        Check(!SwitchTransaction.CanRepair(opened.change,moved.value),"active transactions must stay pinned");
        int searches=0;
        Func<string,int> locate=guid=>{
            if(++searches==1)throw new IOException("adapter not ready");
            return guid==moved.value.guid?moved.value.index:0;
        };
        Check(BootPolicy.Restore(opened,moved,()=>true,()=>DateTime.UtcNow.Ticks,()=>{},3,locate)==BootResult.Restored&&
            searches==2&&moved.writes>0,"locate the same adapter after index reassignment");
        var rebound=opened.change.ForRecovery(guid=>moved.value.index);
        Check(Recovery.Assess(rebound,moved.value,true)==RecoveryState.Restored&&
            opened.change.before.index==oldIndex&&Recovery.Stamp(opened.change)==stamp,"preserve stored snapshot and stamp");
        var manual=new Fake{value=Data.Decode<State>(after)};
        manual.value.index=moved.value.index;
        Check(Recovery.Allowed(rebound,manual.value,false)&&Recovery.Repair(rebound,manual)&&
            rebound.before.Same(manual.value),"manual recovery after renumbering");
        var missing=new Fake{value=Data.Decode<State>(after)};
        Check(BootPolicy.Restore(opened,missing,()=>true,()=>DateTime.UtcNow.Ticks,()=>{},3,guid=>0)==BootResult.Unavailable&&
            missing.writes==0,"never fall back to the former index");
        var reused=new Fake{value=Data.Decode<State>(after)};
        reused.value.guid=Guid.NewGuid().ToString();
        Check(Restore(opened,reused)==BootResult.Conflict&&reused.writes==0,"old index now belongs to another adapter");
        Console.WriteLine("PASS recovery after index change, snapshot identity, late lookup and reused-index refusal");
        var keep=new Fake{value=Data.Decode<State>(after)};
        Check(Restore(opened,keep,false)==BootResult.Invalid&&keep.writes==0,"kept target was undone");
        opened.created=DateTime.UtcNow.AddDays(-2).Ticks;
        Check(Restore(opened,keep)==BootResult.Expired&&keep.writes==0,"expired snapshot");
        opened.created=now;
        var conflicts=Fake.Conflicts();
        conflicts.Add("reordered DNS",s=>s.dns=s.dns.Reverse().ToArray());
        conflicts.Add("partial DNS",s=>s.dns=s.dns.Take(1).ToArray());
        foreach(var conflict in conflicts){
            var link=new Fake{value=Data.Decode<State>(after)};
            link.value.v6Dns=new[]{"2001:db8::66"};
            conflict.Value(link.value);
            Check(Restore(opened,link)==BootResult.Conflict&&link.writes==0,"external change: "+conflict.Key);
        }
        Console.WriteLine("PASS cold recovery refused "+conflicts.Count+" protected changes despite v6Dns drift");
        var late=new Fake{value=Data.Decode<State>(after)};
        var settling=new Fake{value=Data.Decode<State>(after)};
        settling.value.staticDns=false;
        Check(BootPolicy.Restore(opened,settling,()=>true,()=>DateTime.UtcNow.Ticks,
            ()=>{Check(settling.writes==0,"wrote during mismatch");settling.value.staticDns=true;},3,guid=>settling.value.index)==BootResult.Restored&&
            job.before.Same(settling.value),"recheck after incomplete read");
        late.value.connected=false;
        Check(BootPolicy.Restore(opened,late,()=>true,()=>DateTime.UtcNow.Ticks,
            ()=>{late.value.connected=true;},3,guid=>late.value.index)==BootResult.Restored&&job.before.Same(late.value),"adapter readiness");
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
                var restarted=Data.Decode<State>(after);
                restarted.index=moved.value.index;
                child.StandardInput.WriteLine(Data.Encode(restarted));
                child.StandardInput.Close();
                Check(child.WaitForExit(12000)&&child.ExitCode==0,"fresh-process disk recovery");
            }
        }finally{File.Delete(file);}
        Console.WriteLine("PASS sealed boot snapshot, cold process, interrupted routes, stale state, disarm, late adapter and external changes");
    }
    internal static bool Confirm(Change job,bool accept,bool emergency=false,bool trusted=false,bool autoKeep=false){
        using(var form=new Confirmation(job,null,trusted,autoKeep)){
            form.ShowInTaskbar=false;form.Opacity=0;
            var submit=form.Controls.OfType<Button>().Single(b=>b.Text=="确认应用");
            var cancel=form.Controls.OfType<Button>().Single(b=>b.Text=="取消");
            var boxes=form.Controls.OfType<CheckBox>();
            var box=boxes.SingleOrDefault(b=>b.Name!="offlineDirect");
            Check((box==null)==trusted,"mandatory checkbox scope");
            Check(form.Controls.OfType<Label>().Any(l=>l.Text.Contains("已核对为已保存方案"))==trusted,"trusted indicator");
            Check(form.Controls.OfType<Label>().Any(l=>l.Text.Contains("已开启自动保留"))==(trusted&&autoKeep),"automatic notice");
            var option=boxes.SingleOrDefault(b=>b.Name=="offlineDirect");
            Check((option!=null)==job.direct&&!job.allowOfflineDirect&&(option==null||!option.Checked),"emergency must be opt-in");
            form.Shown+=delegate{
                form.BeginInvoke((Action)delegate{
                    if(form.ActiveControl!=cancel||submit.Enabled!=trusted||(!trusted&&box.Checked)){form.DialogResult=DialogResult.Abort;return;}
                    if(!accept){cancel.PerformClick();return;}
                    if(emergency)option.Checked=true;
                    if(trusted){submit.PerformClick();return;}
                    if(submit.Enabled){form.DialogResult=DialogResult.Abort;return;}
                    box.Checked=true;
                    if(!submit.Enabled){form.DialogResult=DialogResult.Abort;return;}
                    submit.PerformClick();
                });
            };
            Check(form.ShowDialog()==(accept?DialogResult.OK:DialogResult.Cancel),"GUI consent result");
            Check(job.allowOfflineDirect==(accept&&emergency),"confirmation scope");
            return accept;
        }
    }
}
}
