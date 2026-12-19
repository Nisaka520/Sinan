using System;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Linq;
using System.Windows.Forms;

namespace RouteDeckLive {
internal class UiChecks {
    static Change Sample(){
        var a=Fake.Fixture();
        a.name="以太网 2";
        using(var p=Process.GetCurrentProcess()){
            return new Change{before=a,target=Plan.Parse("192.0.2.50","192.0.2.50 192.0.2.1"),owner=p.Id,ownerStarted=p.StartTime.ToUniversalTime().Ticks};
        }
    }
    static void Capture(Form form,string name){
        form.ShowInTaskbar=false;
        form.Opacity=0;
        form.Show();
        Application.DoEvents();
        using(var image=new Bitmap(form.Width,form.Height)){
            form.DrawToBitmap(image,form.BoundsAtOrigin());
            image.Save(Path.Combine("work",name+".png"),ImageFormat.Png);
        }
        form.Hide();
    }
    static void RunTrial(string decision){
        var job=Sample();
        var adapter=new Fake{value=Sample().before};
        bool emergency=decision.StartsWith("emergency-");
        job.direct=emergency||decision=="direct-blocked";
        job.allowOfflineDirect=true; // An incoming flag must never preselect consent.
        if(!BootChecks.Confirm(job,decision!="cancel-dialog",emergency)){
            if(adapter.writes!=0)throw new Exception("cancelled dialog wrote");
            Console.WriteLine("PASS native confirmation cancel without write");
            return;
        }
        if(decision=="split-forced")job.allowOfflineDirect=true;
        bool blocked=decision=="direct-blocked"||decision=="split-forced";
        int prechecks=0;
        Func<Signal> offline=delegate{Interlocked.Increment(ref prechecks);return Signal.NoConnection;};
        var tx=new SwitchTransaction(job,adapter);
        var watch=Stopwatch.StartNew();
        int probes=0;
        Func<Signal> probe=delegate{
            int n=Interlocked.Increment(ref probes);
            if(decision=="emergency-lost"||decision=="blocked"||decision=="lost"&&n>1||decision=="recovered"&&n==2||
                decision=="final-loss"&&n>=4)return Signal.NoConnection;
            if(decision=="stuck"&&n>1)Thread.Sleep(8500);
            return Signal.Reachable;
        };
        using(var ghost=new Process())
        using(var f=new GuardScreen(probe,decision=="final-loss"?450:70,emergency||blocked?offline:null))
        using(var timer=new System.Windows.Forms.Timer()){
            if(decision=="disconnect"){
                ghost.StartInfo=new ProcessStartInfo(Application.ExecutablePath,"--standin"){
                    CreateNoWindow=true,UseShellExecute=false
                };
                ghost.Start();
                job.owner=ghost.Id;
                job.ownerStarted=ghost.StartTime.ToUniversalTime().Ticks;
            }
            if(decision=="fail")adapter.inject=3;
            f.Opacity=0; f.ShowInTaskbar=false;f.TopMost=false;
            if(decision=="close-early"){
                adapter.afterWrite=delegate(string action){
                    if(action=="add")f.Invoke((Action)delegate{f.Close();});
                };
            }
            if(decision=="cancel-early"){
                adapter.afterWrite=delegate(string action){
                    if(action=="dns")f.Invoke((Action)delegate{
                        f.Controls.OfType<Button>().First(b=>b.Text=="立即撤销并恢复").PerformClick();
                    });
                };
            }
            if(decision=="emergency-keep"||decision=="keep"||decision=="undo"||decision=="final-loss"||decision=="recovered"){
                timer.Interval=200;
                timer.Tick+=delegate{
                    var action=f.Controls.OfType<Button>().First(b=>b.Text==(decision!="undo"?"保留新配置":"立即撤销并恢复"));
                    if(action.Enabled){
                        if(emergency&&probes<2)throw new Exception("premature keep");
                        timer.Stop();action.PerformClick();
                    }
                };
                timer.Start();
            }
            f.Execute(job,tx);
            if(prechecks!=(blocked?1:0))throw new Exception("preflight scope");
            if(decision=="blocked"||blocked){
                if(tx.Started||adapter.writes!=0||f.Result!=ElevatedWorker.Offline)throw new Exception("offline baseline wrote");
                Console.WriteLine("PASS offline baseline blocked before writes "+decision);return;
            }
            if(!tx.Started)throw new Exception("No fake writes");
            if(decision=="emergency-lost"&&probes<2)throw new Exception("missing loss checks");
            if(decision=="emergency-keep"){
                if(probes<3||f.Result!=ElevatedWorker.Kept||!adapter.value.Current().Same(job.target))throw new Exception(decision);
            }else if(decision=="keep"||decision=="recovered"){
                if(probes<(decision=="recovered"?5:4))throw new Exception("missing postchecks");
                if(f.Result!=ElevatedWorker.Kept||!adapter.value.Current().Same(job.target))throw new Exception(decision);
            }else if(f.Result!=ElevatedWorker.Restored||!job.before.Same(adapter.value))throw new Exception(decision);
            if(decision=="timeout"&&watch.ElapsedMilliseconds<19900)throw new Exception("early rollback");
            if(decision=="lost"&&(watch.ElapsedMilliseconds>=4000||probes!=3))throw new Exception("not restored on loss");
            if(decision=="final-loss"&&(probes!=4||watch.ElapsedMilliseconds>4000))throw new Exception("not restored on final check");
            if(decision=="stuck"&&watch.ElapsedMilliseconds>12000)throw new Exception("blocked health stalled rollback");
            if(decision=="disconnect"&&watch.ElapsedMilliseconds>10000)throw new Exception("expected parent-loss recovery");
            if(decision=="close-early"&&(String.Join(",",adapter.log)!="add,remove"||watch.ElapsedMilliseconds>4000))
                throw new Exception("close should stop before original route removal");
            if(decision=="cancel-early"&&(String.Join(",",adapter.log)!="add,remove,dns,add,remove,dns,append"||watch.ElapsedMilliseconds>4000))
                throw new Exception("cancel should stop before new DNS append");
            Console.WriteLine("PASS simulated "+decision+" "+watch.ElapsedMilliseconds+" ms");
        }
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length==2&&args[0]=="--replay")return BootChecks.Replay(args[1]);
        if(args.Contains("--standin")){Thread.Sleep(1500);return 0;}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var req=Sample();
        BootChecks.Run(req);
        RunTrial("cancel-dialog");
        var repair=Sample();
        repair.direct=true;
        using(var dialog=new Confirmation(repair,repair.before))
            if(dialog.Controls.OfType<CheckBox>().Count()!=1)throw new Exception("repair bypass");
        using(var safety=new SafetyInfo(req.before,false,true))Capture(safety,"live-safety");
        using(var rescue=new RescueWindow(true)){
            var adapter=new Fake{value=Sample().before};
            new SwitchTransaction(req,adapter).Apply();
            rescue.Display(req,adapter.value,true);
            Capture(rescue,"live-rescue");
            if(rescue.Controls.OfType<Button>().Any(b=>b.Enabled))throw new Exception("rescue sample actions");
            adapter.value.dns=req.target.dns.Concat(new[]{"192.0.2.222"}).ToArray();
            rescue.Display(req,adapter.value,true);
            if(!rescue.Controls.OfType<Label>().Any(l=>l.Text.Contains("已保留快照")))
                throw new Exception("missing DNS conflict guidance");
            if(rescue.Controls.OfType<Button>().Any(b=>b.Enabled))throw new Exception("DNS conflict actions");
        }
        using(var dash=new Dashboard(true)){
            dash.Display(req.before);
            dash.Fill(new Profiles{adapter=req.before.guid,direct=req.before.Current(),split=req.target});
            Capture(dash,"live-sample");
        }
        using(var confirm=new Confirmation(req)){
            Capture(confirm,"live-confirm");
            if(confirm.Controls.OfType<Button>().Any(x=>x.Text=="确认应用"&&x.Enabled))throw new Exception("confirmation initially enabled");
        }
        using(var graph=new Traffic(req.before,true)){
            Capture(graph,"live-traffic");
        }
        using(var preview=new Preview(req.before,req.before.Current(),req.target)){
            var faults=preview.Controls.OfType<ComboBox>().Single();
            var steps=preview.Controls.OfType<Label>().Single(c=>c.AccessibleName=="模拟切换步骤");
            var back=preview.Controls.OfType<Label>().Single(c=>c.AccessibleName=="模拟恢复步骤");
            if(faults.Items.Count!=5||!back.Text.Contains("首选 DNS"))throw new Exception("preview steps");
            preview.Controls.OfType<CheckBox>().Single().Checked=true;
            if(faults.Items.Count!=6)throw new Exception("preview store split");
            faults.SelectedIndex=3;
            Capture(preview,"live-preview");
            if(!steps.Text.Contains("激活路由")||steps.Text.Contains("设置首选"))throw new Exception("preview interruption");
            preview.Show();
            preview.Controls.OfType<Button>().First(b=>b.Text=="主路由直连").PerformClick();
            if(faults.Enabled||!steps.Text.Contains("无需变更"))throw new Exception("matched preview");
            Console.WriteLine("PASS non-writing preview and interrupt selector");
        }
        using(var host=new LinuxStatus(req.before,req.target.gateway,true)){
            host.Display(LinuxSnapshot.Parse(Checks.StatusFixture));
            Capture(host,"live-linux");
            if(host.Controls.OfType<Button>().Any(b=>b.Enabled))throw new Exception("sample host allowed real operations");
            host.Controls.OfType<TextBox>().First(x=>x.AccessibleName=="小主机地址").Text="192.0.2.77";
            if(host.Controls.OfType<Label>().Any(x=>x.Text=="运行中"||x.Text.StartsWith("Linux   6.")))
                throw new Exception("stale Linux data after address change");
            Console.WriteLine("PASS isolated Linux snapshot and address reset");
        }
        foreach(var name in new[]{"direct-blocked","emergency-keep","emergency-lost","split-forced","keep","undo","fail","disconnect","close-early","cancel-early","blocked","lost","final-loss","recovered"})RunTrial(name);
        if(args.Contains("--real-time")){RunTrial("stuck");RunTrial("timeout");}
        return 0;
    }
}
static class Rect {
    internal static Rectangle BoundsAtOrigin(this Form form){return new Rectangle(0,0,form.Width,form.Height);}
}
}
