using System;
using System.Windows.Forms;
using System.Linq;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Text;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;

namespace RouteDeckLive {
internal enum RecoveryState { Unread, Restored, AdapterMismatch, DnsConflict, Conflict, Ready }
internal static class Recovery {
    internal static string Stamp(Change job){
        job.Validate();
        using(var sha=SHA256.Create()){
            var data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(job));
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
        }
    }
    internal static Change Local(){
        var job=Vault.Load<Change>(Vault.Exists("pending")?"pending":"last");
        if(job==null)throw new InvalidDataException("没有可用快照。请确认使用原 Windows 用户运行。");
        job.Validate();return job;
    }
    internal static bool Allowed(Change job,State current,bool pending=true){
        return Assess(job,current,pending)==RecoveryState.Ready;
    }
    internal static RecoveryState Assess(Change job,State current,bool pending){
        if(current==null)return RecoveryState.Unread;
        if(job.before.Same(current))return RecoveryState.Restored;
        if(!job.before.Bound(current))return RecoveryState.AdapterMismatch;
        if(!SwitchTransaction.HasCompleteDns(job,current))return RecoveryState.DnsConflict;
        if(!SwitchTransaction.CanRepair(job,current))return RecoveryState.Conflict;
        return pending||(current.Problem()==null&&job.target.Same(current.Current()))?
            RecoveryState.Ready:RecoveryState.Conflict;
    }
    internal static bool Repair(Change job,IAdapter link){
        SwitchTransaction tx=null;
        for(int n=0;n<2;n++){
            try{
                State state=link.Read(job.before.index);
                if(job.before.Same(state))return true;
                if(tx==null){
                    if(!Allowed(job,state))return false;
                    tx=new SwitchTransaction(job,link);
                }
                tx.Revert();
                if(job.before.Same(link.Read(job.before.index)))return true;
            }catch{if(n==1)return false;}
        }
        return false;
    }
    internal static int RunAdmin(string stamp){
        if(!BuildPolicy.CanRescue)return ElevatedWorker.Rejected;
        using(var mutex=new Mutex(false,ElevatedWorker.MutexName)){
            try{if(!mutex.WaitOne(0))return ElevatedWorker.Busy;}catch(AbandonedMutexException){}
            try{
                var stored=Local();
                if(Stamp(stored)!=stamp)return ElevatedWorker.Rejected;
                var job=stored.ForRecovery(ReadOnlyProbe.RecoveryIndex);
                using(var link=new WindowsLink()){
                    var actual=link.Read(job.before.index);
                    bool pending=Vault.Exists("pending");
                    if(!Allowed(job,actual,pending))return ElevatedWorker.Rejected;
                    using(var form=new Confirmation(job,actual)){
                        if(form.ShowDialog()!=DialogResult.OK)return ElevatedWorker.Cancelled;
                    }
                    if(Stamp(Local())!=stamp||pending!=Vault.Exists("pending")||
                        !Allowed(job,link.Read(job.before.index),pending))return ElevatedWorker.Rejected;
                    if(!pending)Vault.Save("pending",stored,true);
                    if(Stamp(Local())!=stamp)return ElevatedWorker.Rejected;
                    return Repair(job,link)?ElevatedWorker.Restored:ElevatedWorker.Rescue;
                }
            }catch{return ElevatedWorker.Rescue;}
            finally{mutex.ReleaseMutex();}
        }
    }
}
internal sealed class RescueWindow:ScreenBase {
    readonly Label intro,nic,source,original,observed,message;
    readonly Button read,apply;
    Change job;
    bool displayedPending;
    readonly bool sample;
    bool busy;
    internal RescueWindow(bool fixture=false):base("司南   /   离线救援",756,538){
        sample=fixture;
        LabelAt("离线救援",26,13,297,41,17,White,true);
        intro=LabelAt(sample?"离线样本  /  禁止提交":"仅恢复已有快照  /  无需联网",405,15,324,38,10,Amber,true);
        intro.TextAlign=System.Drawing.ContentAlignment.MiddleRight;
        nic=LabelAt("读取当前用户的加密快照…",26,62,700,50,10,White);
        source=LabelAt("原始配置",26,118,702,27,10,Green,true);
        original=LabelAt("—",26,150,702,61,10,White);
        original.BackColor=PanelColor;
        LabelAt("当前配置",26,222,702,29,10,Dim,true);
        observed=LabelAt("—",26,254,702,63,10,White);
        observed.BackColor=PanelColor;
        message=LabelAt("正在核对本机网卡…",26,327,702,55,10,Amber,true);
        LabelAt("无法自动恢复时，按 Win+R 输入 ncpa.cpl，核对同一网卡的 IPv4 地址、网关与 DNS 顺序。请勿把快照套用到其他网卡。",26,388,702,59,10,Dim);
        read=ActionAt("重新读取",26,470,145,40,PanelColor);
        apply=ActionAt("申请管理员权限并核对…",475,470,253,40,Amber);
        apply.Enabled=read.Enabled=false;
        read.Click+=async delegate{await RefreshSnapshot("");};
        apply.Click+=async delegate{await Restore();};
        FormClosing+=delegate(object o,FormClosingEventArgs e){if(busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        Shown+=async delegate{if(!sample)await RefreshSnapshot("");};
    }
    void Busy(bool value){
        busy=value;read.Enabled=!value&&!sample;
        if(value)apply.Enabled=false;
    }
    internal void Display(Change saved,State current,bool pending){
        job=saved;
        displayedPending=pending;
        var s=job.before;
        source.Text=pending?"待处理快照    /    恢复到变更前":"上次保留的变更    /    恢复到变更前";
        var indexLabel=current!=null&&current.guid==s.guid&&current.index!=s.index?
            s.index+" → "+current.index:s.index.ToString();
        nic.Text=s.name+"   ·   "+s.ip+"/"+s.prefix+"   ·   接口 "+indexLabel+"\n"+s.guid;
        original.Text="   网关   "+s.active[0].gateway+"    跃点数   "+s.active[0].metric+"\n   DNS   "+String.Join(" → ",s.dns);
        observed.Text=current==null?"   未取得当前配置":"   网关   "+String.Join("、",current.active.Select(x=>x.gateway))+
          "\n   DNS   "+String.Join(" → ",current.dns);
        var status=current==null?RecoveryState.Unread:
            Recovery.Assess(saved.ForRecovery(guid=>current.index),current,pending);
        bool matched=status==RecoveryState.Restored;
        bool safe=status==RecoveryState.Ready;
        apply.Enabled=safe&&!sample&&BuildPolicy.CanRescue;
        message.ForeColor=matched?Green:Amber;
        message.Text=matched?"与原配置一致，无需恢复。":safe?"接口与快照一致。仅恢复原网关和 DNS，确认后将实际修改网络。":
          status==RecoveryState.Unread?"正在读取原网卡的当前配置…":
          status==RecoveryState.DnsConflict?"当前 DNS 与快照中的完整列表均不匹配。已保留快照，请在同一网卡上手动核对。":
          status==RecoveryState.AdapterMismatch?"当前网卡与快照不匹配。请核对网卡标识和 IPv4 地址。":
          "当前配置包含与快照不一致的变更。请手动核对原值。";
    }
    async Task RefreshSnapshot(string prefix){
        if(sample||busy)return;
        Busy(true);job=null;
        nic.Text="正在核对快照…";observed.Text=original.Text="—";source.Text="原始配置";
        bool pending=Vault.Exists("pending");
        try{
            var entry=Recovery.Local();
            string stamp=Recovery.Stamp(entry);
            Display(entry,null,pending);
            var current=await Task.Run(()=>ReadOnlyProbe.Read(ReadOnlyProbe.RecoveryIndex(entry.before.guid)));
            if(!SnapshotMatches(stamp,pending)){
                job=null;observed.Text=original.Text="—";source.Text="快照已变化";
                nic.Text="请重新读取快照";
                message.Text="读取期间快照有变化。请重新读取后再核对。";
                return;
            }
            Display(entry,current,pending);
            if(ElevatedWorker.Running()){apply.Enabled=false;message.Text="保护进程正在工作，请等待完成再重新读取。";}
        }catch(Exception){
            message.Text=job!=null?"无法读取对应网卡。请根据上方原始配置手动核对。":
                pending?"待处理快照无法读取，已保留。请使用保存快照的 Windows 用户重新读取。":
                "未找到可用的快照。请使用保存快照的 Windows 用户运行。";
            message.ForeColor=Red;apply.Enabled=false;
        }finally{Busy(false);message.Text=prefix+message.Text;}
    }
    static bool SnapshotMatches(string stamp,bool pending){
        try{
            return pending==Vault.Exists("pending")&&stamp==Recovery.Stamp(Recovery.Local())&&
                pending==Vault.Exists("pending");
        }catch{return false;}
    }
    async Task Restore(){
        if(sample||busy||!BuildPolicy.CanRescue||!apply.Enabled||job==null)return;
        Busy(true);
        string result="未能确认恢复结果。";
        try{
            if(!SnapshotMatches(Recovery.Stamp(job),displayedPending))throw new InvalidOperationException();
            if(ElevatedWorker.Running())throw new InvalidOperationException("保护进程仍在运行");
            var start=new ProcessStartInfo(Application.ExecutablePath,"--recover "+Recovery.Stamp(job)){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
            };
            using(var p=Process.Start(start)){
                message.Text="请在管理员窗口核对实际恢复目标。";
                await Task.Run(()=>p.WaitForExit());
                result=p.ExitCode==ElevatedWorker.Restored?"恢复进程已回读原值。":
                  p.ExitCode==ElevatedWorker.Cancelled?"已取消。":p.ExitCode==ElevatedWorker.Busy?"保护进程忙。":"未能确认恢复，请核对。";
            }
        }catch(Win32Exception){result="未获得管理员权限。";}
        catch(Exception){result="快照变化或无法启动救援。";}
        finally{Busy(false);}
        await RefreshSnapshot(result+"  ");
    }
}
#if RESCUE
internal static class RescueMain {
    [STAThread] public static int Main(string[] args){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==2&&args[0]=="--recover"&&args[1].Length==64)return Recovery.RunAdmin(args[1]);
        if(args.Length!=0)return 1;
        Application.Run(new RescueWindow());
        return 0;
    }
}
#endif
}
