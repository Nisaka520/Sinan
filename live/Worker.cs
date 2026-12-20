using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace RouteDeckLive {
static class ElevatedWorker {
    internal const int Unprotected=16, Kept=0, Cancelled=10, Restored=11, Rejected=12, Rescue=13, Busy=14, Offline=15;
    internal const int AutoKept=17, Undone=18, EmergencyFlag=32;
    static bool SameParent(Change c, Process owner){
        try{
            return !owner.HasExited && owner.StartTime.ToUniversalTime().Ticks==c.ownerStarted &&
                Process.GetCurrentProcess().SessionId==owner.SessionId &&
                String.Equals(owner.MainModule.FileName,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    internal static bool IsParentAlive(Change c){
        try{using(var owner=Process.GetProcessById(c.owner))return SameParent(c,owner);}catch{return false;}
    }
    internal const string MutexName=@"Global\RouteDeckLive.StaticIPv4.Transaction.v1";
    internal static bool Running(){
        try{using(var gate=Mutex.OpenExisting(MutexName))return true;}
        catch(WaitHandleCannotBeOpenedException){return false;}
        catch(UnauthorizedAccessException){return true;}
    }
#if !RESCUE
    internal static int Execute(string ticket,bool repair){
        if(!BuildPolicy.CanChange)return Rejected;
        using(var mutex=new Mutex(false,MutexName)){
            try{if(!mutex.WaitOne(0))return Busy;}catch(AbandonedMutexException){}
            try{
                Change job=Data.Decode<Change>(ticket);
                if(!IsParentAlive(job))return Rejected;
                job.Validate();
                using(var link=new WindowsLink()){
                    var tx=new SwitchTransaction(job,link);
                    var actual=link.Read(job.before.index);
                    if(repair?!SwitchTransaction.CanRepair(job,actual):!job.before.Same(actual))return Rejected;
                    bool trustedProfile=false;
                    if(!repair){
                        try{trustedProfile=SwitchTools.Trusted(job,Vault.Load<Profiles>("profiles"),false);}
                        catch{trustedProfile=false;}
                    }
                    bool autoKeep=!repair&&trustedProfile&&SwitchPrefs.Load().AutoKeepSaved;
                    using(var preview=new Confirmation(job,repair?actual:null,trustedProfile,autoKeep)){
                        if(preview.ShowDialog()!=DialogResult.OK)return Cancelled;
                    }
                    int mode=job.allowOfflineDirect?EmergencyFlag:0;
                    var stored=Vault.Load<Change>("pending");
                    if(!IsParentAlive(job)||stored==null||
                        !Vault.Matches(job,repair?stored.ForRecovery(ReadOnlyProbe.RecoveryIndex):stored))return mode|Rejected;
                    // Revalidate the fast path after the user has reviewed the target.
                    if(trustedProfile&&(!SwitchTools.Trusted(job,Vault.Load<Profiles>("profiles"),repair)||
                        (autoKeep&&!SwitchPrefs.Load().AutoKeepSaved)))return mode|Rejected;
                    if(repair){
                        try{tx.Revert();return Kept;}
                        catch{return Rescue;}
                    }
#if ALLOW_CHANGE
                    BootGuard guard;
                    try{guard=BootGuard.Arm(job);}catch{return mode|Unprotected;}
#endif
                    try{
                        Func<Signal> domestic=()=>Health.Probe(job.before.ip,false,true);
                        using(var progress=new GuardScreen(()=>SwitchTools.Guard(false,job.direct,domestic,()=>Health.Probe(job.before.ip,job.api)),1500,domestic,autoKeep)){
                            progress.Execute(job,tx);
#if ALLOW_CHANGE
                            if(progress.Result!=Rescue)guard.Close();
#endif
                            return mode|progress.Result;
                        }
                    }catch{
#if ALLOW_CHANGE
                        if(!tx.Started)try{guard.Close();}catch{return Rescue;}
#endif
                        return mode|(tx.Started?Rescue:Rejected);
                    }
                }
            }catch{return Rejected;}
            finally{mutex.ReleaseMutex();}
        }
    }
#endif
}
internal sealed class Confirmation : ScreenBase {
    internal Confirmation(Change job,State repair=null,bool trustedProfile=false,bool autoKeep=false):base("司南  /  确认实机变更",704,repair==null&&job.direct?524:484){
        bool trusted=repair==null&&trustedProfile;
        job.allowOfflineDirect=false; // Consent belongs only to this elevated dialog.
        int offset=repair==null&&job.direct?40:0;
        var from=repair==null?job.before.Current():new Plan{gateway=String.Join("、",Array.ConvertAll(repair.active,r=>r.gateway)),dns=repair.dns};
        var dest=repair==null?job.target:job.before.Current();
        LabelAt("管理员确认    /    "+(repair!=null?"离线修复":job.direct?"主路由直连":"小主机分流"),26,18,640,30,13,Amber,true);
        LabelAt(repair==null?"仅改 IPv4 网关和 DNS。将创建临时系统任务，未确认中断时自动尝试恢复。":"只恢复原网卡的 IPv4 默认网关和 DNS，IPv6 保持不变。",26,58,655,28,10,White);
        LabelAt(job.before.name+"    ·    "+job.before.ip+"/"+job.before.prefix,26,93,650,30,11,Dim);
        string[] caps={"当前网关","目标网关","当前 DNS","目标 DNS"};
        string[] values={from.gateway,dest.gateway,String.Join("   →   ",from.dns),String.Join("   →   ",dest.dns)};
        for(int i=0;i<caps.Length;i++){
            LabelAt(caps[i],26,137+42*i,113,39,10,Dim);
            var val=LabelAt(values[i],140,137+42*i,532,39,10,i%2==0?White:Amber);
            val.BackColor=PanelColor;
        }
        LabelAt(repair==null?"默认切换前后检查 www.baidu.com，"+(job.direct?"直连可能中断代理。":"分流另查 "+Health.Host(job.api)+"。")+(autoKeep&&trusted?"20 秒内未通过复核将尝试恢复。":"回读后 20 秒未确认或检测失败将尝试恢复。"):"离线救援只还原快照中的原网关与 DNS，不会回到异常的中间状态。",26,315,650,48,10,Amber);
        CheckBox emergency=null;
        if(offset!=0){
            emergency=new CheckBox{Name="offlineDirect",Text="原线路已断网，跳过切换前外网检查并应急切回直连",ForeColor=Amber,BackColor=Canvas};
            Place(emergency,26,367,650,34);
        }
        CheckBox notice=null;
        if(trusted){
            LabelAt(autoKeep?"已核对为已保存方案。已开启自动保留：连续两次检测通过后复核并自动保留，失败仍自动回退。":
                "已核对为已保存方案。检测通过后请手动保留。",26,363+offset,650,52,10,Green,true);
        }else{
            notice=new CheckBox{Text="我已核对地址，确认修改这台电脑的网络",ForeColor=White,BackColor=Canvas};
            Place(notice,26,367+offset,620,34);
        }
        var cancel=ActionAt("取消",356,421+offset,130,40,PanelColor);
        var submit=ActionAt("确认应用",501,421+offset,175,40,Amber);
        submit.Enabled=trusted;
        if(!trusted)notice.CheckedChanged+=delegate{submit.Enabled=notice.Checked;};
        cancel.DialogResult=DialogResult.Cancel;
        CancelButton=cancel;
        submit.Click+=delegate{
            if(!trusted&&!notice.Checked)return;
            job.allowOfflineDirect=emergency!=null&&emergency.Checked;
            DialogResult=DialogResult.OK;
        };
        ActiveControl=cancel;
        Shown+=delegate{cancel.Focus();};
    }
}
#if !RESCUE
internal sealed class GuardScreen : ScreenBase {
    readonly Label title,detail,clock,foot;
    readonly Button keep,undo;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly Stopwatch timeout=new Stopwatch();
    readonly ManualResetEventSlim decision=new ManualResetEventSlim(false);
    readonly bool autoKeep;
    volatile bool retain,waiting,done,eligible,withdrawn;
    bool committed; // Only the UI thread may close the cancellation window.
    readonly Func<Signal> test,preflight;
    readonly int pause;
    internal int Result=ElevatedWorker.Rescue;
    internal GuardScreen(Func<Signal> probe,int interval=1500,Func<Signal> before=null,bool autoKeep=false):base("司南  /  实机保护",630,340){
        if(probe==null)throw new ArgumentNullException("probe");
        this.autoKeep=autoKeep;
        test=probe;preflight=before??probe;pause=interval;
        TopMost=true;
        title=LabelAt("正在核对接口与快照…",24,18,580,40,15,White,true);
        detail=LabelAt("请勿关闭计算机。写入和恢复均会回读路由及 DNS。",24,70,575,50,10,Dim);
        clock=LabelAt("准备中",24,125,580,44,19,Amber,true);
        foot=LabelAt("此窗口独立于主程序，主程序退出时将尝试回退。",24,179,575,52,10,Dim);
        undo=ActionAt("立即撤销并恢复",24,266,270,43,PanelColor);
        keep=ActionAt("保留新配置",326,266,275,43,Amber);
        keep.Enabled=false;
        undo.Click+=delegate{Decide(false);};
        keep.Click+=delegate{Decide(true);};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(!done){e.Cancel=true;Decide(false);}
        };
        KeyPreview=true;
        KeyDown+=delegate(object o,KeyEventArgs e){
            if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Decide(false);}
        };
        timer.Interval=100;
        timer.Tick+=delegate{
            clock.Text=Math.Ceiling((double)Math.Max(0,20000-timeout.ElapsedMilliseconds)/1000)+" 秒后自动回退";
        };
    }
    void Decide(bool save){
        if(done||committed||withdrawn)return;
        if(save&&(decision.IsSet||!waiting||!eligible||autoKeep))return;
        if(!save)withdrawn=true;
        retain=save&&timeout.ElapsedMilliseconds<20000;
        decision.Set();
        keep.Enabled=false;undo.Enabled=save;
        if(!save&&!waiting){
            title.Text="已请求撤销，等待当前步骤结束…";
            clock.Text="停止后续变更";
        }
    }
    void Note(string text,bool verifying=false){
        try { BeginInvoke((Action)delegate{
            timer.Stop();
            keep.Enabled=false;undo.Enabled=verifying&&!withdrawn;
            title.Text=text;
            detail.Text="正在检查 IPv4 默认路由、DNS 顺序与原网卡身份。";
            clock.Text="正在核验…";
        }); }catch{}
    }
    void PostSignal(Signal signal,SignalHistory history){
        eligible=history.Eligible;
        string message=Health.Describe(signal)+(history.Eligible?"    /    请核对实际连接后决定是否保留":
          history.passes==1?"    /    等待再次确认":"    /    等待重试");
        BeginInvoke((Action)delegate{
            if(!waiting||decision.IsSet)return;
            keep.Enabled=eligible&&!autoKeep;
            foot.Text=message;
            foot.ForeColor=signal==Signal.Reachable?Green:Amber;
        });
    }
    int ChangeAndGuard(Change job,SwitchTransaction tx){
        using(var owner=Process.GetProcessById(job.owner)){
            try{
                if(!ElevatedWorker.IsParentAlive(job))return ElevatedWorker.Rejected;
                tx.OwnerPresent=()=>!owner.HasExited&&!decision.IsSet;
                if(job.NeedsPreflight){
                    BeginInvoke((Action)delegate{
                        title.Text="正在检查 www.baidu.com 的 HTTPS 连接…";
                        detail.Text="检测失败将停止本次操作，保留原配置。";
                    });
                    var baseline=Health.Bounded(preflight,()=>!tx.OwnerPresent(),Health.Limit);
                    if(!tx.OwnerPresent())return ElevatedWorker.Cancelled;
                    if(baseline!=Signal.Reachable)return ElevatedWorker.Offline;
                }
                BeginInvoke((Action)delegate{
                    title.Text="正在应用配置并回读网关与 DNS…";
                    detail.Text="可以提前撤销，当前步骤完成后尝试回退。";
                });
                tx.Apply();
                timeout.Start();
                waiting=true;
                BeginInvoke((Action)delegate{
                    if(decision.IsSet||!waiting)return;
                    title.Text=autoKeep?"配置已回读，检测通过后自动保留":"配置已回读，连接能正常使用吗？";
                    if(autoKeep)keep.Text="等待自动保留";
                    detail.Text="网关 "+job.target.gateway+"     DNS  "+String.Join(" → ",job.target.dns);
                    foot.Text=job.direct?"仅核对国内入口。请自行确认是否仍需要代理。":"正在检查国内和分流入口，无法替代实际模型请求。";
                    keep.Enabled=false;undo.Enabled=true;
                    clock.Text="20 秒后自动回退";
                    timer.Start();
                    undo.Focus();
                });
                var history=new SignalHistory();
                Func<bool> expired=()=>owner.HasExited||timeout.ElapsedMilliseconds>=20000;
                bool automatic=false;
                while(!expired()&&!decision.IsSet){
                    var signal=Health.Bounded(test,()=>expired()||decision.IsSet,Health.Limit);
                    if(expired()||decision.IsSet)break;
                    history.Record(signal);
                    if(history.Lost){eligible=false;break;}
                    if(autoKeep&&history.Eligible){
                        eligible=true;automatic=true;
                        break;
                    }
                    PostSignal(signal,history);
                    long next=timeout.ElapsedMilliseconds+pause;
                    while(timeout.ElapsedMilliseconds<next&&!expired()&&!decision.Wait(50)){}
                }
                waiting=false;
                Func<bool> aborted=()=>withdrawn||expired();
                if((automatic||(retain&&decision.IsSet))&&eligible&&!aborted()){
                    Note("正在复核保留的配置…",true);
                    tx.Verify(job.target);
                    if(!aborted()&&Health.Bounded(test,aborted,Health.Limit)==Signal.Reachable&&!aborted()){
                        tx.Verify(job.target);
                        // Drain earlier clicks/Esc before accepting either manual or automatic retention.
                        Invoke((Action)delegate{
                            if(!aborted()){committed=true;undo.Enabled=false;keep.Enabled=false;}
                        });
                        if(committed)return automatic?ElevatedWorker.AutoKept:ElevatedWorker.Kept;
                    }
                }
            }catch{
                if(!tx.Started)return decision.IsSet?ElevatedWorker.Cancelled:ElevatedWorker.Rejected;
            }
            waiting=false;
            decision.Set();
            bool userUndo=withdrawn;
            Note("正在恢复原配置…");
            for(int i=0;i<2;i++){
                try{tx.Revert();return userUndo?ElevatedWorker.Undone:ElevatedWorker.Restored;}
                catch{if(i==0)Thread.Sleep(650);}
            }
            return ElevatedWorker.Rescue;
        }
    }
    internal void Execute(Change job,SwitchTransaction tx){
        Shown+=async delegate{
            try{Result=await Task.Run(()=>ChangeAndGuard(job,tx));}
            catch{Result=tx.Started?ElevatedWorker.Rescue:ElevatedWorker.Rejected;}
            timer.Stop();
            if(Result==ElevatedWorker.Rescue){
                MessageBox.Show(this,"回退未能通过核验。请在主窗口打开离线救援，核对原配置。\n\n原网关与 DNS\n"+job.before.Current().Describe(),
                    Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            done=true;
            Close();
        };
        ShowDialog();
        timer.Dispose();
        decision.Dispose();
    }
}
#endif
}
