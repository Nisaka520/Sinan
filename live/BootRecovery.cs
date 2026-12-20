using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Web.Script.Serialization;

#if BOOT_AGENT
[assembly: System.Reflection.AssemblyVersion("0.38.0.0")]
#endif
namespace RouteDeckLive {
// This record lives only for the duration of an unconfirmed change.
// Separate from the user's manual rescue snapshot and last retained profile.
internal sealed class BootRecord {
    public string id {get;set;}
    public long created {get;set;}
    public Change change {get;set;}
    public bool acceptance {get;set;}
    public bool bootOnly {get;set;}
}
internal enum BootResult { Original, Restored, Conflict, Expired, Unavailable, Invalid }
internal static class BootPolicy {
    internal const string Gate=@"Global\RouteDeckLive.StaticIPv4.Transaction.v1";
    // Report field names only. Do not copy addresses or adapter names into logs.
    internal static string Differences(State expected,State observed){
        var json=new JavaScriptSerializer();
        return String.Join(",",typeof(State).GetFields()
            .Where(f=>json.Serialize(f.GetValue(expected))!=json.Serialize(f.GetValue(observed)))
            .Select(f=>f.Name));
    }
    internal static bool StandbyReady(bool bootOnly,int state){
        // TASK_STATE_READY only after the handshake exits; normal protection must be RUNNING.
        return state==(bootOnly?3:4);
    }
    internal static bool HandshakeOnly(BootRecord record,bool acquired){
        return !acquired&&record.acceptance&&record.bootOnly;
    }
    internal static bool Preflight(Change job,IAdapter link,Action wait,out string reason){
        reason="read";
        for(int n=0;n<3;n++){
            if(n>0)wait();
            try{
                var state=link.Read(job.before.index);
                if(job.before.Same(state))return true;
                reason=Differences(job.before,state);
            }catch(Exception ex){reason=ex.GetType().Name;}
        }
        return false;
    }
    static readonly byte[] Scope=Encoding.ASCII.GetBytes("Sinan/BootRecovery/1");
    internal static byte[] Seal(BootRecord record){
        record.change.Validate();
        byte[] payload=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record));
        try{return ProtectedData.Protect(payload,Scope,DataProtectionScope.LocalMachine);}
        finally{Array.Clear(payload,0,payload.Length);}
    }
    internal static BootRecord Open(byte[] blob,string id){
        if(blob==null||blob.Length==0||blob.Length>65536)throw new InvalidDataException();
        var payload=ProtectedData.Unprotect(blob,Scope,DataProtectionScope.LocalMachine);
        try{
            var r=new JavaScriptSerializer().Deserialize<BootRecord>(Encoding.UTF8.GetString(payload));
            Guid key;
            if(r==null||!Guid.TryParseExact(id,"N",out key)||id!=r.id||r.change==null)throw new InvalidDataException();
            r.change.Validate();
            return r;
        }finally{Array.Clear(payload,0,payload.Length);}
    }
    internal static BootResult Restore(BootRecord record,IAdapter link,Func<bool> pending,Func<long> now,Action wait,int attempts,Func<string,int> resolve,Action<string> diagnostic=null){
        Change job=null;
        int conflicts=0;
        for(int n=0;n<attempts;n++){
            if(n>0)wait();
            if(!pending())return BootResult.Invalid;
            long time=now();
            if(record.created<=0||record.created>time||time-record.created>TimeSpan.FromHours(24).Ticks)
                return BootResult.Expired;
            State current;
            try{
                if(job==null)job=record.change.ForRecovery(resolve);
                current=link.Read(job.before.index);
            }catch{continue;}
            if(job.before.Same(current))return BootResult.Original;
            if(!current.connected||current.addressCount==0)continue;
            if(!SwitchTransaction.CanRepair(job,current)){
                if(diagnostic!=null)diagnostic(Differences(job.before,current));
                // Do not write on a mismatched snapshot. Allow a short interval
                // for Windows to finish publishing the new adapter state.
                if(++conflicts<3&&n+1<attempts)continue;
                return BootResult.Conflict;
            }
            if(!pending())return BootResult.Invalid;
            try{
                // Revert inspects the original and candidate sets again before each operation.
                new SwitchTransaction(job,link).Revert();
                if(job.before.Same(link.Read(job.before.index)))return BootResult.Restored;
            }catch(Exception ex){
                if(diagnostic!=null)diagnostic(ex.GetType().Name);
                if(n>=1)return BootResult.Unavailable;
            }
        }
        return BootResult.Unavailable;
    }
}
#if BOOT_AGENT || ALLOW_CHANGE
internal static class BootStore {
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Sinan Network Recovery");
    internal static readonly string Pending=Path.Combine(Root,"armed.bin");
    internal static string Ready(string id){return Path.Combine(Root,id+".ready");}
    internal static string Result(string id){return Path.Combine(Root,id+".result");}
    internal static string Name(string id){return "Sinan-Recover-"+id;}
    internal static void SecureRoot(bool create){
        // Machine DPAPI alone cannot restrict other local users. Reject inherited or extra ACLs.
        if(!Path.IsPathRooted(Root))throw new IOException();
        if(create&&!Directory.Exists(Root)){
            var acl=new DirectorySecurity();
            acl.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)");
            Directory.CreateDirectory(Root,acl);
        }
        if((File.GetAttributes(Root)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        var security=Directory.GetAccessControl(Root);
        var owner=security.GetOwner(typeof(SecurityIdentifier)).Value;
        if(!security.AreAccessRulesProtected||!(owner=="S-1-5-18"||owner=="S-1-5-32-544"))throw new UnauthorizedAccessException();
        var rules=security.GetAccessRules(true,true,typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
        if(rules.Length!=2||!rules.Any(r=>r.IdentityReference.Value=="S-1-5-18")||
           !rules.Any(r=>r.IdentityReference.Value=="S-1-5-32-544")||
           rules.Any(r=>r.AccessControlType!=AccessControlType.Allow||r.FileSystemRights!=FileSystemRights.FullControl||
           r.InheritanceFlags!=(InheritanceFlags.ObjectInherit|InheritanceFlags.ContainerInherit)||r.PropagationFlags!=PropagationFlags.None))
            throw new UnauthorizedAccessException();
    }
    internal static void WriteNew(string path,byte[] data){
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)){
            file.Write(data,0,data.Length);file.Flush(true);
        }
    }
    internal static bool Same(byte[] blob){
        try{return blob!=null&&new FileInfo(Pending).Length==blob.Length&&File.ReadAllBytes(Pending).SequenceEqual(blob);}
        catch{return false;}
    }
    internal static void Retire(string id,byte[] blob){
        if(!Same(blob))throw new InvalidDataException();
        var done=Path.Combine(Root,id+".closed");
        if(!MoveFileEx(Pending,done,8))throw new IOException("无法关闭恢复记录。");
        try{File.Delete(done);}catch{}
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string from,string to,int flags);
    internal static dynamic Scheduler(){
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service;
    }
    internal static void RemoveTask(string id){
        try{Scheduler().GetFolder("\\").DeleteTask(Name(id),0);}catch{}
        try{File.Delete(Ready(id));}catch{}
    }
}
#endif
#if ALLOW_CHANGE
internal sealed class BootGuard {
    readonly string id;
    BootGuard(Guid key){id=key.ToString("N");}
    byte[] blob;
    bool registered;
    static string Agent(){
        byte[] bytes;
        using(var stream=typeof(BootGuard).Assembly.GetManifestResourceStream("Sinan.Recovery.exe"))
        using(var copy=new MemoryStream()){
            if(stream==null)throw new InvalidDataException();
            stream.CopyTo(copy);bytes=copy.ToArray();
        }
        string hash;
        using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        var path=Path.Combine(BootStore.Root,"Restore-"+hash+".exe");
        if(!File.Exists(path))BootStore.WriteNew(path,bytes);
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||!bytes.SequenceEqual(File.ReadAllBytes(path)))throw new InvalidDataException();
        return path;
    }
    internal string TaskId {get{return id;}}
    internal static BootGuard Arm(Change job,bool acceptance=false,bool bootOnly=false,Action<string> log=null,Guid? taskId=null){
        if(bootOnly&&!acceptance)throw new ArgumentException();
        if(taskId.HasValue&&!bootOnly)throw new ArgumentException();
        var guard=new BootGuard(taskId??Guid.NewGuid());
        try{guard.Register(job,acceptance,bootOnly,log);return guard;}
        catch{
            if(BootStore.Same(guard.blob))BootStore.Retire(guard.id,guard.blob);
            if(guard.registered)BootStore.RemoveTask(guard.id);
            throw;
        }
    }
    void Register(Change job,bool acceptance,bool bootOnly,Action<string> log){
        BootStore.SecureRoot(true);
        if(File.Exists(BootStore.Pending))throw new IOException("上次开机保护仍待处理。");
        string agent=Agent();
        dynamic service=BootStore.Scheduler();
        dynamic task=service.NewTask(0);
        task.RegistrationInfo.Description="司南临时网络保护。仅恢复本次未确认的网关和 DNS。";
        task.Principal.UserId="SYSTEM";
        task.Principal.LogonType=5;
        task.Settings.AllowDemandStart=true;
        task.Settings.DisallowStartIfOnBatteries=false;
        task.Settings.StopIfGoingOnBatteries=false;
        task.Settings.RunOnlyIfNetworkAvailable=false;
        task.Settings.MultipleInstances=2;
        task.Settings.ExecutionTimeLimit="PT10M";
        dynamic boot=task.Triggers.Create(8);
        boot.Delay="PT15S";
        dynamic action=task.Actions.Create(0);
        action.Path=agent;action.WorkingDirectory=BootStore.Root;action.Arguments=id;
        dynamic root=service.GetFolder("\\");
        dynamic saved=root.RegisterTaskDefinition(BootStore.Name(id),task,2,"SYSTEM",null,5,"D:P(A;;FA;;;SY)(A;;FA;;;BA)");
        registered=true;
        if(log!=null)log("TaskRegistered task="+id);
        blob=BootPolicy.Seal(new BootRecord{id=id,created=DateTime.UtcNow.Ticks,change=job,acceptance=acceptance,bootOnly=bootOnly});
        BootStore.WriteNew(BootStore.Pending,blob);
        saved.Run(null);
        for(int n=0;n<350;n++){
            if(File.Exists(BootStore.Ready(id))&&BootStore.Same(blob)&&BootPolicy.StandbyReady(bootOnly,(int)saved.State)){
                string status;
                try{status=File.ReadAllText(BootStore.Ready(id));}catch(IOException){Thread.Sleep(100);continue;}
                if(log!=null)log(status=="OK"?"StandbyReady SYSTEM=OK":"StandbyReady SYSTEM=Failed");
                if(status=="OK")return;
                throw new InvalidDataException("系统任务只读预检失败");
            }
            Thread.Sleep(100);
        }
        if(log!=null)log("StandbyReady SYSTEM=Timeout");
        throw new IOException("系统恢复进程未就绪。");
    }
    internal BootResult HandOff(Mutex gate,Action<string> log){
        // Only the explicit round-trip test asks the system worker to perform
        // the normal return trip. The controller re-acquires exclusivity before
        // checking or repairing. Nothing here suspends the GUI confirmation timer.
        gate.ReleaseMutex();
        try{
            for(int i=0;i<300&&File.Exists(BootStore.Pending);i++)Thread.Sleep(100);
        }finally{
            try{gate.WaitOne();}catch(AbandonedMutexException){}
        }
        string path=BootStore.Result(id);
        if(File.Exists(BootStore.Pending)||!File.Exists(path))return BootResult.Unavailable;
        string report=File.ReadAllText(path);
        File.Delete(path);
        BootResult result;
        if(!Enum.TryParse(report.Split(' ')[0],out result))result=BootResult.Invalid;
        log("系统任务返回 · "+result);
        return result;
    }
    internal bool IsArmed {get{return BootStore.Same(blob);}}
    internal void Close(){
        BootStore.Retire(id,blob);
        BootStore.RemoveTask(id);
    }
}
#endif
#if BOOT_AGENT
internal static class BuildPolicy {
    internal static bool CanChange {get{return false;}}
    internal static bool CanRescue {get{return WindowsIdentity.GetCurrent().IsSystem;}}
}
internal static class BootAgent {
    static int Main(string[] args){
        Guid key;
        if(!BuildPolicy.CanRescue||args.Length!=1||!Guid.TryParseExact(args[0],"N",out key))return 2;
        string id=key.ToString("N");
        try{
            BootStore.SecureRoot(false);
            if(!File.Exists(BootStore.Pending)){BootStore.RemoveTask(id);return 0;}
            if(new FileInfo(BootStore.Pending).Length>65536)return 2;
            var data=File.ReadAllBytes(BootStore.Pending);
            var job=BootPolicy.Open(data,id);
            using(var gate=new Mutex(false,BootPolicy.Gate)){
                // Cold starts must be able to recover a changed adapter. Only
                // the initial standby handshake expects the original state.
                bool acquired;
                try{acquired=gate.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
                if(!acquired){
                    if(!File.Exists(BootStore.Ready(id))){
                        string reason;
                        using(var link=new WindowsLink()){
                            bool ok=BootPolicy.Preflight(job.change,link,()=>Thread.Sleep(400),out reason);
                            if(!BootStore.Same(data))return 0;
                            BootStore.WriteNew(BootStore.Ready(id),Encoding.ASCII.GetBytes(ok?"OK":reason));
                        }
                    }
                    // The reboot trial must not resume on a mutex abandoned during logoff.
                    if(BootPolicy.HandshakeOnly(job,acquired))return 0;
                    try{if(!gate.WaitOne(TimeSpan.FromMinutes(6)))return 3;}catch(AbandonedMutexException){}
                }
                try{
                    if(!BootStore.Same(data))return 0;
                    BootResult result;
                    string detail="";
                    using(var link=new WindowsLink()){
                        result=BootPolicy.Restore(job,link,()=>BootStore.Same(data),()=>DateTime.UtcNow.Ticks,()=>Thread.Sleep(3000),25,ReadOnlyProbe.RecoveryIndex,
                            message=>detail=" "+message);
                    }
                    if(BootStore.Same(data))BootStore.Retire(id,data);
                    if(job.acceptance)BootStore.WriteNew(BootStore.Result(id),Encoding.ASCII.GetBytes(result+detail));
                    return result==BootResult.Original||result==BootResult.Restored?0:4;
                }finally{gate.ReleaseMutex();BootStore.RemoveTask(id);}
            }
        }catch{return 2;}
    }
}
#endif
}
