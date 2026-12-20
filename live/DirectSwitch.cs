using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace RouteDeckLive {
// The only cross-process API available to the console. No addresses or tickets.
internal static class SwitchCode {
    internal const int Kept=0,Cancelled=10,RolledBack=11,Rejected=12,Rescue=13,Busy=14,
        Offline=15,Unprotected=16,AutoKept=17,Undone=18,MissingProfiles=19,
        Adapter=20,NoSnapshot=21,Already=22,Pending=23,Reconciled=24;
    internal static string Argument(int slot){
        switch(slot){
            case 0:return "--switch-direct";
            case 1:return "--switch-split";
            case 2:return "--switch-restore";
            default:throw new ArgumentOutOfRangeException("slot");
        }
    }
    internal static int Parse(string[] args){
        if(args.Length==1)for(int i=0;i<3;i++)if(args[0]==Argument(i))return i;
        return -1;
    }
}
#if !DECK
internal interface ISwitchSession {
    State Read(int index);
    int Resolve(string guid);
    Profiles Saved();
    bool Pending {get;}
    Change Snapshot(bool pending);
    void Save(Change job,bool pending);
    void Clear(bool pending);
    int Confirm(Change job,bool repair);
    void Record(SwitchAction action,SwitchOutcome outcome,long elapsed);
}
internal static class DirectSwitch {
    internal static int Run(int slot,ISwitchSession io){
        if(slot<0||slot>2)return SwitchCode.Rejected;
        var watch=Stopwatch.StartNew();
        var action=slot==2?SwitchAction.Restore:slot==0?SwitchAction.Direct:SwitchAction.Split;
        var outcome=SwitchOutcome.Cancelled;
        bool own=false,submitted=false;
        try{
            bool repair=io.Pending;
            if(repair&&slot!=2)return SwitchCode.Pending;
            Change previous=null;
            State current;
            if(slot==2){
                previous=io.Snapshot(repair);
                if(previous==null)return repair?SwitchCode.Rescue:SwitchCode.NoSnapshot;
                previous=previous.ForRecovery(io.Resolve);
                current=io.Read(previous.before.index);
                if(repair&&previous.before.Same(current)){
                    // A completed system recovery can leave a user-side receipt.
                    io.Clear(true);
                    outcome=SwitchOutcome.RolledBack;
                    return SwitchCode.Reconciled;
                }
                if(!Recovery.Allowed(previous,current,repair)){
                    outcome=SwitchOutcome.Rescue;
                    return SwitchCode.Rescue;
                }
            }else current=io.Read(0);
            if(!repair&&current.Problem()!=null)return SwitchCode.Adapter;
            Profiles p=null;
            if(!repair)try{p=io.Saved();}catch{if(slot!=2)return SwitchCode.MissingProfiles;}
            Change job;
            if(repair)job=previous;
            else if(slot==2){
                var dest=previous.before.Current();
                job=new Change{before=current,target=dest,direct=p!=null&&p.adapter==current.guid&&
                    SwitchTools.DirectTarget(dest,p.direct)};
            }else{
                if(p==null)return SwitchCode.MissingProfiles;
                job=new Change{before=current,target=slot==0?p.direct:p.split,direct=slot==0};
                if(!SwitchTools.Trusted(job,p,false))return SwitchCode.MissingProfiles;
                if(current.Current().Same(job.target))return SwitchCode.Already;
            }
            using(var self=Process.GetCurrentProcess()){
                job.owner=self.Id;job.ownerStarted=self.StartTime.ToUniversalTime().Ticks;
            }
            job.Validate();
            if(!repair){io.Save(job,true);own=true;}
            submitted=true;
            int code=io.Confirm(job,repair);
            if(job.direct&&!repair&&code>=ElevatedWorker.EmergencyFlag&&code<=ElevatedWorker.EmergencyFlag+ElevatedWorker.Undone){
                code-=ElevatedWorker.EmergencyFlag;action=SwitchAction.Emergency;
            }
            switch(code){
                case ElevatedWorker.Kept:case ElevatedWorker.AutoKept:
                    var actual=io.Read(current.index);
                    if(repair?!previous.before.Same(actual):
                        actual.Problem()!=null||!current.Bound(actual)||!current.V6Same(actual)||
                        current.active[0].metric!=actual.active[0].metric||!job.target.Same(actual.Current()))
                        throw new InvalidDataException();
                    if(slot!=2)io.Save(job,false);
                    else if(!repair)io.Clear(false);
                    io.Clear(true);
                    outcome=code==ElevatedWorker.Kept?SwitchOutcome.Kept:SwitchOutcome.AutoKept;
                    return code;
                case ElevatedWorker.Undone:case ElevatedWorker.Restored:
                    if(repair||!current.Same(io.Read(current.index)))throw new InvalidDataException();
                    outcome=code==ElevatedWorker.Undone?SwitchOutcome.Undone:SwitchOutcome.RolledBack;
                    break;
                case ElevatedWorker.Offline:outcome=SwitchOutcome.Offline;break;
                case ElevatedWorker.Cancelled:case ElevatedWorker.Unprotected:
                case ElevatedWorker.Rejected:case ElevatedWorker.Busy:break;
                default:outcome=SwitchOutcome.Rescue;return SwitchCode.Rescue;
            }
            if(own)io.Clear(true);
            return code;
        }catch{
            if(submitted||own||slot==2){outcome=SwitchOutcome.Rescue;return SwitchCode.Rescue;}
            return SwitchCode.Adapter;
        }finally{
            try{io.Record(action,outcome,watch.ElapsedMilliseconds);}catch{}
        }
    }
}
#if ALLOW_CHANGE
internal sealed class NativeSwitchSession:ISwitchSession {
    public State Read(int index){return ReadOnlyProbe.Read(index);}
    public int Resolve(string guid){return ReadOnlyProbe.RecoveryIndex(guid);}
    public Profiles Saved(){return Vault.Load<Profiles>("profiles");}
    public bool Pending {get{return Vault.Exists("pending");}}
    public Change Snapshot(bool pending){return Vault.Load<Change>(pending?"pending":"last");}
    public void Save(Change job,bool pending){Vault.Save(pending?"pending":"last",job,pending);}
    public void Clear(bool pending){Vault.Clear(pending?"pending":"last");}
    public void Record(SwitchAction action,SwitchOutcome outcome,long elapsed){new SwitchHistory().Add(action,outcome,elapsed);}
    public int Confirm(Change job,bool repair){
        var start=new ProcessStartInfo(Application.ExecutablePath,(repair?"--repair ":"--commit ")+Data.Encode(job)){
            UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
        };
        Process child;
        try{child=Process.Start(start);}
        catch(System.ComponentModel.Win32Exception e){return e.NativeErrorCode==1223?ElevatedWorker.Cancelled:ElevatedWorker.Rejected;}
        using(child){child.WaitForExit();return child.ExitCode;}
    }
    internal static int Start(string[] args){
        var slot=SwitchCode.Parse(args);
        if(slot<0||!BuildPolicy.CanChange)return SwitchCode.Rejected;
        bool first;
        using(var gate=new Mutex(true,@"Local\RouteDeck.Live.Dashboard.v1",out first)){
            if(!first||ElevatedWorker.Running())return SwitchCode.Busy;
            return DirectSwitch.Run(slot,new NativeSwitchSession());
        }
    }
}
#endif
#endif
}
