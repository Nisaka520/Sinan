// One round trip using the same switch engine and Windows adapter as Sinan 0.38.
// The controller keeps the global transaction lock. Only the isolated trial
// process applies the target. Neither process ever commits it as a new default.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RouteDeckLive {
internal static class LocalAcceptance {
    static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RouteDeck","Acceptance");
    static readonly string Folder=AppDomain.CurrentDomain.BaseDirectory;
    static string report,runId,baselinePath;
    static Guid? rebootTask;
    static readonly object logLock=new object();
    static volatile bool logFailed;
    static volatile bool stop;
    static bool interactive;
    static bool Admin(){
        return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    }
    static void Note(string message){
        var line=DateTime.Now.ToString("HH:mm:ss")+"  "+message;
        try{Console.WriteLine(line);}catch{}
        if(report==null)return;
        lock(logLock){
            try{
                var bytes=Encoding.UTF8.GetBytes(line+Environment.NewLine);
                using(var file=new FileStream(report,FileMode.Append,FileAccess.Write,FileShare.Read)){
                    file.Write(bytes,0,bytes.Length);
                    file.Flush(true);
                }
            }catch{logFailed=true;}
        }
    }
    static void Stage(string message){
        Note(message);
        Require(!logFailed,"阶段日志无法保存，停止验收。");
    }
    // Only messages authored here are safe to forward to the parent log.
    sealed class AcceptanceFailure : InvalidOperationException {
        internal AcceptanceFailure(string reason):base(reason){}
    }
    static string Failure(Exception ex){
        return ex is AcceptanceFailure?ex.Message:ex.GetType().Name;
    }
    static void Require(bool condition,string reason){
        if(!condition)throw new AcceptanceFailure(reason);
    }
    static void StartLog(string mode){
        if(mode=="reboot"){
            rebootTask=Guid.NewGuid();
            runId="boot-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N");
            var relative=Path.Combine("runs",runId,"baseline.json");
            baselinePath=Path.Combine(Folder,relative);
            var directory=Directory.CreateDirectory(Path.GetDirectoryName(baselinePath));
            var log=Path.Combine(directory.FullName,"stages.log");
            using(File.Open(log,FileMode.CreateNew,FileAccess.Write)){}
            report=log;
            Stage("runId="+runId);
            Stage("重启后若用户快照仍在，先打开司南切换器核对原配置，不切换、不手删快照。");
            Stage("在本验收程序所在目录用管理员 PowerShell 只读复核：");
            Stage(@"powershell.exe -NoProfile -NonInteractive -File .\boot-evidence.ps1 -Phase After -Record .\"+relative);
            return;
        }
        Directory.CreateDirectory(Root);
        report=Path.Combine(Root,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+mode+".txt");
        File.WriteAllText(report,"Sinan 1.0.1  /  "+mode+Environment.NewLine,Encoding.UTF8);
        Note("本轮报告仅记录状态，不写入地址和凭据。");
    }
    static Change Prepare(State s,Profiles p){
        Require(s!=null&&s.Problem()==null,"网卡不符合静态 IPv4 切换条件。");
        Require(p!=null&&p.adapter==s.guid,"方案与默认网卡不匹配。");
        s.Verify(p.direct);s.Verify(p.split);
        Require(p.direct.gateway!=p.split.gateway,"两条路径的网关相同。");
        // The emergency helper can only attest complete old/new DNS lists
        // after an abrupt process exit. Limit this one-off run to the old tool's exact format.
        Require(p.direct.dns.Length==1&&p.split.dns.Length==1&&
                p.direct.dns[0]==p.direct.gateway&&p.split.dns[0]==p.split.gateway,
                "本次验收只支持旧工具的单 DNS 双网关方案。");
        bool split=s.Current().Same(p.split);
        Require(split||s.Current().Same(p.direct),"当前网关和 DNS 未匹配任一路径。");
        using(var self=Process.GetCurrentProcess()){
            var job=new Change{before=s,target=split?p.direct:p.split,direct=split,
                owner=self.Id,ownerStarted=self.StartTime.ToUniversalTime().Ticks};
            job.Validate();
            return job;
        }
    }
    static Change Inspect(){
        Require(!Vault.Exists("pending"),"有未处理快照，请先核对离线救援，未覆盖原快照。");
        Require(!SystemInformation.TerminalServerSession,"请在本机操作，远程桌面会话不进行本次验收。");
        foreach(string name in new[]{"网络切换器","Sinan.Switch","RouteDeck.Guarded","RouteDeck.Rescue","RouteDeck.Live","RouteDeck.Console"}){
            var running=Process.GetProcessesByName(name);
            foreach(var item in running)item.Dispose();
            Require(running.Length==0,"请先关闭其他网络切换器、司南控制台及救援窗口。");
        }
        var s=ReadOnlyProbe.Read(0);
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp","app.cs");
        var old=SwitchTools.Legacy(s,file);
        var saved=Vault.Load<Profiles>("profiles");
        Require(saved==null||(saved.adapter==s.guid&&saved.direct.Same(old.direct)&&saved.split.Same(old.split)),
            "已保存方案与旧工具不一致，已停止。");
        var job=Prepare(s,old);
        Note("预检通过 · "+(job.direct?"小主机分流 → 主路由直连 → 小主机分流":"主路由直连 → 小主机分流 → 主路由直连"));
        return job;
    }
    static string SnapshotToken(){
        return File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RouteDeck","Live","pending.bin"),Encoding.ASCII);
    }
    static string Receipt(string token){
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(Convert.FromBase64String(token)));
    }
    static string ticket;
    static bool Match(Change job){
        try{
            var actual=SnapshotToken();
            if(String.IsNullOrEmpty(ticket)||actual!=ticket)return false;
            var stored=Data.Decode<Change>(actual);
            return Vault.Matches(job,stored)&&stored.owner==job.owner&&stored.ownerStarted==job.ownerStarted;
        }catch{return false;}
    }
    static bool Probe(Change job,bool direct,Func<bool> cancelled){
        Func<Signal> check=()=>SwitchTools.Guard(false,direct,
            ()=>Health.Probe(job.before.ip,false,true),()=>Health.Probe(job.before.ip,job.api));
        var signal=Health.Bounded(check,cancelled,Health.Limit);
        Note((direct?"直连":"分流")+"检测 · "+Health.Describe(signal));
        return signal==Signal.Reachable;
    }
    static bool Exits(Change job,Func<bool> cancelled){
        using(var stopQueries=new CancellationTokenSource()){
            var pair=Task.WhenAll(SwitchTools.Exit(job.before.ip,false,stopQueries.Token),
                                  SwitchTools.Exit(job.before.ip,true,stopQueries.Token));
            var time=Stopwatch.StartNew();
            while(!pair.Wait(100)){
                if(cancelled()||time.ElapsedMilliseconds>=Math.Max(SwitchTools.DomesticBudgetMs,SwitchTools.InternationalBudgetMs)+700){
                    stopQueries.Cancel();
                    Note("出口查询已中止。");
                    return false;
                }
            }
            var a=pair.Result[0];var b=pair.Result[1];
            Note("出口查询 · 国内站 "+a.Status+"，国际站 "+b.Status+
                (a.Ok&&b.Ok?(a.Address==b.Address?"，出口相同":"，出口不同"):""));
            return a.Ok&&b.Ok;
        }
    }
    static bool TargetMatches(Change job,State state){
        return state.Problem()==null&&job.before.Bound(state)&&job.before.V6Same(state)&&
            job.before.active[0].metric==state.active[0].metric&&job.target.Same(state.Current());
    }
    // Compensate locally on all errors. Only a verified target can pass to the armed system worker.
    static int Trial(Change job,IAdapter link,Func<bool> alive,Func<Func<bool>,bool> validate,bool handOff=false){
        var tx=new SwitchTransaction(job,link);
        var elapsed=Stopwatch.StartNew();
        tx.OwnerPresent=()=>alive()&&elapsed.ElapsedMilliseconds<40000;
        int result=2;
        try{
            Require(tx.OwnerPresent(),"控制进程不可用。");
            tx.Apply();
            var window=Stopwatch.StartNew();
            Func<bool> cancelled=()=>!tx.OwnerPresent()||window.ElapsedMilliseconds>=20000;
            Require(!cancelled()&&TargetMatches(job,link.Read(job.before.index)),"目标状态不匹配。");
            Note("TargetApplied readback=OK");
            Note("目标网关及有序 DNS 已回读，开始短时验收。");
            bool exits=validate(cancelled);
            Require(!cancelled()&&TargetMatches(job,link.Read(job.before.index))&&!cancelled(),"目标状态已变化或验收超时。");
            Note("目标路径通过两轮检测，IPv4 默认路由、DNS 和 IPv6 默认路由均已核对。");
            result=exits?0:4;
        }catch(Exception ex){
            Note("目标验收未通过或已取消。"+Failure(ex));
        }
        finally{
            if(tx.Started&&handOff&&(result==0||result==4)&&alive()){
                Note("目标状态已验证，交由独立系统恢复任务接手。");
            }else if(tx.Started){
                Note("正在还原原始网关、跃点和 DNS。");
                bool restored=false;
                for(int n=0;n<2&&!restored;n++){
                    try{
                        tx.Revert();
                        restored=job.before.Same(link.Read(job.before.index));
                    }catch{if(n==0)Thread.Sleep(600);}
                }
                if(!restored)result=3;
                else Note("执行进程已回读原配置。");
            }
        }
        return result;
    }
    static int Worker(bool inspectOnly){
        Require(Admin(),"子进程权限不足。");
        Require(Console.IsInputRedirected,"未建立独立通道。");
        var token=Console.ReadLine();
        Require(!String.IsNullOrEmpty(token),"缺少切换凭据。");
        Require(Receipt(token)==Console.ReadLine(),"跨进程密封快照摘要不一致。");
        ticket=token;
        var job=Data.Decode<Change>(token);
        job.Validate();
        Require(ElevatedWorker.IsParentAlive(job),"控制进程身份不一致。");
        Require(ElevatedWorker.Running(),"未检测到事务锁。");
        if(inspectOnly){
            Note("只读子进程核对控制进程、锁、原始配置及凭据。");
            var observed=ReadOnlyProbe.Read(0);
            var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
            foreach(var field in typeof(State).GetFields()){
                if(serializer.Serialize(field.GetValue(job.before))!=serializer.Serialize(field.GetValue(observed)))Note("网卡变化字段 "+field.Name);
            }
            Require(job.before.Same(observed),"进程间网卡快照不一致。");
            var profiles=SwitchTools.Legacy(observed,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp","app.cs"));
            var verified=Prepare(observed,profiles);
            Require(verified.target.Same(job.target)&&job.direct==verified.direct,"目标方案变化。");
            return 0;
        }
        Require(Match(job),"执行进程未通过快照核对。");
        Note("控制进程与快照核验通过，开始短时切换。");
        using(var owner=Process.GetProcessById(job.owner))
        using(var link=new WindowsLink()){
            var cancel=Task.Run(()=>Console.ReadLine());
            Func<bool> alive=()=>!owner.HasExited&&!cancel.IsCompleted&&Match(job);
            return Trial(job,link,alive,delegate(Func<bool> expired){
                Require(Probe(job,job.direct,expired),"第一次检测失败。");
                Thread.Sleep(750);
                Require(!expired()&&Probe(job,job.direct,expired),"第二次检测失败。");
                return !expired()&&Exits(job,expired);
            },true);
        }
    }
    static int Launch(Change job,bool simulate=false,bool inspectOnly=false){
        var start=new ProcessStartInfo(Application.ExecutablePath,simulate?"--fake":inspectOnly?"--review":"--trial"){
            WorkingDirectory=Environment.SystemDirectory,UseShellExecute=false,
            CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            StandardOutputEncoding=Encoding.UTF8
        };
        using(var child=Process.Start(start)){
            var elapsed=Stopwatch.StartNew();
            bool cancelSent=false;
            try{
                child.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null)Note(e.Data.Length>=10?e.Data.Substring(10):e.Data);};
                child.BeginOutputReadLine();
                var token=simulate||inspectOnly?Data.Encode(job):ticket;
                child.StandardInput.WriteLine(token);
                if(!simulate)child.StandardInput.WriteLine(Receipt(token));
                child.StandardInput.Flush();
                while(!child.WaitForExit(150)){
                    if(!cancelSent&&(stop||elapsed.ElapsedMilliseconds>=65000)){
                        cancelSent=true;
                        child.StandardInput.Close();
                    }
                    if(elapsed.ElapsedMilliseconds>=105000){
                        Note("执行进程超时，停止本次执行进程后复核。");
                        child.Kill();child.WaitForExit();
                        Thread.Sleep(9000);return 3;
                    }
                }
                child.WaitForExit();
                return child.ExitCode;
            }finally{
                if(!child.HasExited){
                    try{child.StandardInput.Close();}catch{}
                    if(!child.WaitForExit(90000)){
                        child.Kill();child.WaitForExit();Thread.Sleep(9000);
                    }
                }
            }
        }
    }
    static bool Recover(Change job){
        if(!Match(job))return false;
        using(var link=new WindowsLink()){
            if(!Recovery.Repair(job,link))return false;
            if(!job.before.Same(link.Read(job.before.index)))return false;
        }
        if(!job.before.Same(ReadOnlyProbe.Read(0))||!Match(job))return false;
        Vault.Clear("pending");
        return true;
    }
    static void Evidence(string phase,string taskId=null){
        var script=Path.Combine(Folder,"boot-evidence.ps1");
        string args=phase=="Simulate"?"":" -Record \""+baselinePath+"\"";
        if(taskId!=null)args+=" -TaskId "+taskId;
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -File \""+script+"\" -Phase "+phase+args){
            UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory
        };
        using(var check=Process.Start(psi)){
            if(!check.WaitForExit(20000)){check.Kill();throw new TimeoutException();}
            Require(check.ExitCode==0,"重启验收证据核对失败。");
        }
    }
    static void AwaitRestart(Change job,BootGuard guard){
        Func<bool> verified=()=>!stop&&guard.IsArmed&&Match(job)&&TargetMatches(job,ReadOnlyProbe.Read(0));
        Require(!logFailed&&verified(),"未确认受保护的目标配置或阶段日志。");
        Evidence("Armed",guard.TaskId);
        Stage("ArmedRecorded task="+guard.TaskId);
        Require(verified(),"受保护的目标配置已变化。");
        Stage("WaitingForReboot");
        var timer=Stopwatch.StartNew();
        Note("请现在重启 · 用 Windows 开始菜单选择「重启」。不要关闭此窗口。按 Esc 取消并恢复。");
        while(!stop&&guard.IsArmed&&timer.Elapsed.TotalSeconds<120){
            Console.Write("\r剩余 "+(120-(int)timer.Elapsed.TotalSeconds).ToString("000")+" 秒，超时将自动恢复。");
            if(Console.KeyAvailable&&Console.ReadKey(true).Key==ConsoleKey.Escape)break;
            Thread.Sleep(250);
        }
        Console.WriteLine();
        Stage("CancelledOrTimedOut 请勿重启，正在恢复原配置。");
    }
    static int Run(Change job,Mutex gate,bool reboot=false){
        Require(Admin(),"实机验收需要管理员权限。");
        Require(File.Exists(Path.Combine(Folder,"RouteDeck.Rescue.exe")),"缺少随附的离线救援程序。");
        Func<bool> cancelled=()=>stop;
        Note("原路径连通性预检，尚未改动网络。");
        Require(Baseline(job),"原路径检测失败，未写入。");
        bool originalExits=Exits(job,cancelled);
        Require(!stop&&job.before.Same(ReadOnlyProbe.Read(0)),"网卡已变化或验收取消。");
        if(reboot){Evidence("Before",rebootTask.Value.ToString("N"));Stage("BeforeSaved");}
        Note("正在保存仅当前用户可读的加密恢复快照。");
        int status=2;
        bool restored=false;
        BootGuard guard=null;
        Vault.Save("pending",job,true);
        try{
            Note("PendingSaved");
            ticket=SnapshotToken();
            Require(!logFailed,"阶段日志无法保存，停止验收。");
            Require(Match(job)&&!stop,"快照核验失败。");
            guard=BootGuard.Arm(job,acceptance:true,bootOnly:reboot,log:Stage,taskId:rebootTask);
            Note(reboot?"仅开机恢复，取消或超时由本窗口回退。":"临时系统任务已核对原网卡配置，独立保护进程已启用。");
            Require(!stop&&guard.IsArmed&&Match(job),"保护状态变化，未执行切换。");
            status=Launch(job);
            Note("执行进程退出码 "+status);
            if(status==0||status==4){
                if(reboot){
                    AwaitRestart(job,guard);
                    status=2; // No boot transition. Recover under the original lock in finally.
                }else{
                    var result=guard.HandOff(gate,Note);
                    var actual=ReadOnlyProbe.Read(0);
                    if(result!=BootResult.Restored||!job.before.Same(actual)){
                        Note("与原配置不同的字段 · "+BootPolicy.Differences(job.before,actual));
                        status=2;
                        Note("恢复任务未通过复核，控制进程尝试兜底。");
                    }else Note("PASS · 系统任务接管恢复，控制进程确认原始配置。");
                }
            }
        }catch(Exception ex){
            status=2;
            Note("保护流程中止，控制进程开始离线复核 · "+Failure(ex)+" "+ex.HResult.ToString("X8"));
        }
        finally{
            try{
                restored=Recover(job);
                if(restored&&guard!=null&&guard.IsArmed)guard.Close();
            }catch{restored=false;}
        }
        if(!restored){Note("RecoveryUnconfirmed");return 3;}
        Note("控制进程独立复核通过 · 默认网卡、IPv4、活动与持久路由、DNS 顺序、IPv6 默认路由均与原始快照一致。");
        try{
            bool online=Probe(job,!job.direct,()=>false);
            if(!online){Thread.Sleep(1200);online=Probe(job,!job.direct,()=>false);}
            if(!online||stop||status!=0&&status!=4)return 2;
            bool finalExits=Exits(job,()=>false);
            return !job.before.Same(ReadOnlyProbe.Read(0))?2:originalExits&&finalExits?status:4;
        }catch{return 2;}
    }

    static Change Sample(bool split){
        var s=Fake.Fixture();
        var p=new Profiles{adapter=s.guid,direct=Plan.Parse("192.0.2.1","192.0.2.1"),split=Plan.Parse("192.0.2.50","192.0.2.50")};
        var current=split?p.split:p.direct;
        s.active[0].gateway=current.gateway;
        s.saved[0].gateway=current.gateway;
        s.dns=current.dns.ToArray();
        return Prepare(s,p);
    }
    static int Simulate(){
        foreach(bool split in new[]{true,false}){
            foreach(string mode in new[]{"normal","first-write","second-write","dns","offline","cancel","no-exit","owner-lost","drift"}){
                var job=Sample(split);
                var io=new Fake{value=Sample(split).before};
                if(mode=="first-write")io.inject=1;
                if(mode=="second-write")io.inject=2;
                if(mode=="dns")io.inject=3;
                int code=Trial(job,io,()=>mode!="owner-lost"||io.writes<1,delegate(Func<bool> expired){
                    if(mode=="offline"||mode=="cancel")throw new InvalidOperationException();
                    if(mode=="drift")io.value.dns=new[]{"192.0.2.222"};
                    return mode!="no-exit";
                });
                if(mode=="drift"){
                    Require(code==3&&io.value.dns[0]=="192.0.2.222","不得覆盖外部修改。");
                    continue;
                }
                Require(job.before.Same(io.value),"模拟回退失败。");
                Require(code==(mode=="normal"?0:mode=="no-exit"?4:2),"模拟返回值错误。");
            }
            var original=Sample(split);
            var lost=new Fake{value=Sample(split).before};
            new SwitchTransaction(original,lost).Apply();
            Require(Recovery.Repair(original,lost)&&original.before.Same(lost.value),"控制进程模拟恢复失败。");
        }
        var handoff=Sample(true);
        var adapter=new Fake{value=Sample(true).before};
        Require(Trial(handoff,adapter,()=>true,expired=>true,true)==0&&TargetMatches(handoff,adapter.value),"模拟交接失败。");
        Require(Recovery.Repair(handoff,adapter)&&handoff.before.Same(adapter.value),"模拟取消后控制进程恢复失败。");
        var record=new BootRecord{acceptance=true,bootOnly=true,change=handoff,created=DateTime.UtcNow.Ticks};
        string reason;
        int writes=adapter.writes;
        Require(BootPolicy.Preflight(handoff,adapter,()=>{},out reason)&&adapter.writes==writes,"模拟只读预检失败。");
        Require(BootPolicy.HandshakeOnly(record,false)&&!BootPolicy.HandshakeOnly(record,true),"模拟握手分支失败。");
        new SwitchTransaction(handoff,adapter).Apply();
        adapter.value.v6Dns=new string[0];
        Require(TargetMatches(handoff,adapter.value),"模拟目标未保留到开机。");
        var conflicts=Fake.Conflicts();
        foreach(var drift in conflicts){
            var conflict=new Fake{value=adapter.Read(handoff.before.index)};
            drift.Value(conflict.value);
            Require(!Recovery.Repair(handoff,conflict)&&conflict.writes==0,"未拒绝恢复冲突 "+drift.Key);
            Require(BootPolicy.Restore(record,conflict,()=>true,()=>DateTime.UtcNow.Ticks,()=>{},3,g=>handoff.before.index)
                    ==BootResult.Conflict&&conflict.writes==0,"未拒绝开机冲突 "+drift.Key);
        }
        Func<BootResult> cold=()=>BootPolicy.Restore(record,adapter,()=>true,()=>DateTime.UtcNow.Ticks,()=>{},3,g=>handoff.before.index);
        Require(cold()==BootResult.Restored&&handoff.before.Same(adapter.value),"模拟开机恢复失败。");
        adapter.value.v6Dns=new[]{"2001:db8::4"};
        Note("PASS dynamic v6Dns cold recovery and "+conflicts.Count+" manual and boot conflict refusals");
        Require(cold()==BootResult.Original,"模拟原配置识别失败。");
        Evidence("Simulate");
        Require(Launch(Sample(true),true)==0,"独立进程握手或模拟回退失败。");
        Note("PASS · 双向 18 个场景、两次独立恢复、取消交接回退、仅握手退出、模拟开机恢复、Original 识别与子进程握手。");
        return 0;
    }
    static int SimChild(){
        var job=Data.Decode<Change>(Console.ReadLine());
        var cancel=Task.Run(()=>Console.ReadLine());
        var link=new Fake{value=Sample(true).before};
        return Trial(job,link,()=>ElevatedWorker.IsParentAlive(job)&&!cancel.IsCompleted,
            expired=>!expired()&&TargetMatches(job,link.Read(job.before.index)));
    }
    static int Control(string mode){
        if(mode=="--simulate")return Simulate();
          bool reboot=mode=="--reboot";
          bool real=mode=="--run"||mode=="--interactive"||reboot;
        Require(real||mode=="--check"||mode=="--online","参数错误。");
        if(real&&!Admin()){
            using(var admin=Process.Start(new ProcessStartInfo(Application.ExecutablePath,mode){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
            })){admin.WaitForExit();return admin.ExitCode;}
        }
        StartLog(mode.Substring(2));
        using(var gate=new Mutex(false,ElevatedWorker.MutexName)){
            try{Require(gate.WaitOne(0),"其他网络操作尚未结束。");}catch(AbandonedMutexException){}
            try{
                var job=Inspect();
                if(Admin())Require(Launch(job,false,true)==0,"子进程只读自检失败，未改动网络。");
                if(!real){
                    bool complete=true;
                    if(mode=="--online"){
                        bool ok=Baseline(job);
                        complete=Exits(job,()=>false);
                        Require(ok,"原路径连通性未通过，不执行切换。");
                    }
                    Require(job.before.Same(ReadOnlyProbe.Read(0)),"两次只读检查不一致。");
                    if(!complete)return 4;
                    Note("PASS · 两次读取一致，未修改网络。");
                    return 0;
                }
                var prompt="将临时切换本机网关及 DNS，可能中断 ChatGPT 和其他连接。完成或检测失败后自动尝试恢复。"+
                    "\n\n网卡   "+job.before.name+"\n当前   "+job.before.Current().Describe()+"\n目标   "+job.target.Describe()+
                    "\n\n会访问百度、ChatGPT 或 OpenAI 入口、"+SwitchTools.Sources+"。请保持开机，不要同时操作其他切换器。\n\n将临时注册系统恢复任务并验证其接手回退。开始本轮验收？";
                  if(reboot){
                      Require(!Console.IsInputRedirected&&!Console.IsOutputRedirected,"需要本机交互窗口。");
                      prompt="请先保存工作。将临时切换网关和 DNS，可能中断代理。系统将建立临时恢复任务，并检测网络和出口。\n\n"+
                          "仅在窗口提示「请现在重启」后手动重启。等待上限 120 秒，超时自动尝试恢复。\n\n现在开始准备？";
                      if(MessageBox.Show(prompt,"司南 · 正常重启验收",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 5;
                  }
                  if(interactive&&MessageBox.Show(prompt,"司南 · 一次性实机验收",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                    return 5;
                  return Run(job,gate,reboot);
            }finally{gate.ReleaseMutex();}
        }
    }
    static bool Baseline(Change job){
        if(Probe(job,!job.direct,()=>stop))return true;
        if(!job.direct||stop)return false;
        job.api=true;
        Note("尝试产品支持的备用 OpenAI API 入口。");
        return Probe(job,false,()=>stop);
    }
    [STAThread]
    static int Main(string[] args){
        try{Console.OutputEncoding=new UTF8Encoding(false);}catch{}
        if(args.Length>1)return 2;
        string mode=args.Length==0?"--interactive":args[0];
        if(mode=="--trial"||mode=="--fake"||mode=="--review"){
            try{return mode=="--fake"?SimChild():Worker(mode=="--review");}
            catch(Exception ex){Note("执行进程未能启动 · "+Failure(ex));return 2;}
        }
        interactive=mode=="--interactive";
        Console.CancelKeyPress+=delegate(object sender,ConsoleCancelEventArgs e){e.Cancel=true;stop=true;};
        int result;
        try{result=Control(mode);}
        catch(Exception ex){
            Note("操作未完成 · "+Failure(ex));
            result=2;
        }
        string summary=result==3?"恢复未确认。不要重复运行，请立即打开 RouteDeck.Rescue.exe 核对快照。":
            result==4?(mode=="--online"?"在线复查未取得全部出口，未改网。":"网关、DNS 和连通性检查通过，部分出口地址未取得。"):
            result==5?"已取消，未改网。":result!=0?"验收未通过，详见上方记录。":
            mode=="--run"||interactive?"PASS · 本轮切换与恢复均已通过。":"检查完成。";
        Note(summary);
        if(mode=="--reboot"&&result!=5&&report!=null)
            MessageBox.Show("请勿重启。本轮未跨重启完成。\n"+summary+"\n"+runId,"司南 · 验收已停止",
                MessageBoxButtons.OK,result==3?MessageBoxIcon.Error:MessageBoxIcon.Information);
        if(interactive&&report!=null)MessageBox.Show(summary+"\n\n报告\n"+report,"司南 · 验收结果",MessageBoxButtons.OK,
            result==0?MessageBoxIcon.Information:MessageBoxIcon.Warning);
        return result;
    }
}
}
