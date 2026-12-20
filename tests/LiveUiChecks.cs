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
        bool automatic=decision.StartsWith("auto-");
        bool emergency=decision.StartsWith("emergency-");
        job.direct=emergency||decision=="direct-blocked";
        job.allowOfflineDirect=true; // An incoming flag must never preselect consent.
        if(!BootChecks.Confirm(job,decision!="cancel-dialog",emergency,automatic,automatic)){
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
            // A known original route reappearing during the final HTTPS check
            // must prevent retention, even though the request itself succeeds.
            if(decision=="auto-final-route"&&n==4)
                adapter.value.active=adapter.value.active.Concat(job.before.active).ToArray();
            if((decision=="auto-undo"||decision=="auto-esc")&&n==4)Thread.Sleep(500);
            if(decision=="auto-timeout"&&n%2==1&&n>1)return Signal.NoConnection;
            if(decision=="auto-loss"&&n>1||decision=="auto-final-loss"&&n>=4)return Signal.NoConnection;
            if(decision=="emergency-lost"||decision=="blocked"||decision=="lost"&&n>1||decision=="recovered"&&n==2||
                decision=="final-loss"&&n>=4)return Signal.NoConnection;
            if(decision=="stuck"&&n>1)Thread.Sleep(8500);
            return Signal.Reachable;
        };
        using(var ghost=new Process())
        using(var f=new GuardScreen(probe,decision=="final-loss"?450:70,emergency||blocked?offline:null,automatic))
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
            if(decision=="auto-undo"||decision=="auto-esc"){
                timer.Interval=25;
                timer.Tick+=delegate{
                    if(Volatile.Read(ref probes)<4)return;
                    timer.Stop();
                    if(decision=="auto-esc"){
                        // Dispatch only to this hidden test form. Never send a system keystroke.
                        typeof(Control).GetMethod("OnKeyDown",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                            .Invoke(f,new object[]{new KeyEventArgs(Keys.Escape)});
                    }else f.Controls.OfType<Button>().Single(b=>b.Text=="立即撤销并恢复").PerformClick();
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
            if(decision=="auto-keep"){
                if(probes!=4||f.Result!=ElevatedWorker.AutoKept||!adapter.value.Current().Same(job.target))throw new Exception(decision);
            }else if(decision=="emergency-keep"){
                if(probes<3||f.Result!=ElevatedWorker.Kept||!adapter.value.Current().Same(job.target))throw new Exception(decision);
            }else if(decision=="keep"||decision=="recovered"){
                if(probes<(decision=="recovered"?5:4))throw new Exception("missing postchecks");
                if(f.Result!=ElevatedWorker.Kept||!adapter.value.Current().Same(job.target))throw new Exception(decision);
            }else{
                bool undo=decision=="undo"||decision=="close-early"||decision=="cancel-early"||decision=="auto-undo"||decision=="auto-esc";
                if(f.Result!=(undo?ElevatedWorker.Undone:ElevatedWorker.Restored)||!job.before.Same(adapter.value))
                    throw new Exception(decision+" result="+f.Result);
                if((decision=="auto-undo"||decision=="auto-esc")&&probes!=4||decision=="auto-loss"&&probes!=3||
                   (decision=="auto-final-loss"||decision=="auto-final-route")&&probes!=4||decision=="auto-timeout"&&watch.ElapsedMilliseconds<19900)
                    throw new Exception("automatic protection timing");
            }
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
    static int SilentExitFixture(){
        if(BuildPolicy.CanChange||BuildPolicy.CanRescue)return 2;
        using(var hidden=new Dashboard(true,-1,true)){
            bool shown=false,clicked=false,disposed=false;
            hidden.VisibleChanged+=delegate{shown|=hidden.Visible;};
            hidden.Shown+=delegate{shown=true;};
            hidden.Disposed+=delegate{disposed=true;};
            hidden.BeginSilent();
            hidden.BeginInvoke((Action)delegate{
                clicked=Application.MessageLoop&&!hidden.Visible&&hidden.TrayExit.Text=="退出";
                hidden.TrayExit.PerformClick();
            });
            Application.Run();
            // Check before leaving the using block. Test cleanup must not cause the pass.
            return clicked&&!shown&&disposed&&hidden.IsDisposed&&!Application.MessageLoop?0:3;
        }
    }
    static void CheckSilentExit(){
        var start=new ProcessStartInfo(Application.ExecutablePath,"--silent-exit-fixture"){
            UseShellExecute=false,CreateNoWindow=true
        };
        var watch=Stopwatch.StartNew();
        using(var child=Process.Start(start)){
            if(!child.WaitForExit(8000)){
                if(!child.HasExited)child.Kill();
                child.WaitForExit();
                throw new Exception("silent tray message loop did not exit within 8 seconds");
            }
            if(child.ExitCode!=0)throw new Exception("silent tray lifecycle failed "+child.ExitCode);
        }
        Console.WriteLine("PASS never-shown tray menu exit, disposed form and stopped message loop "+watch.ElapsedMilliseconds+" ms");
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length==2&&args[0]=="--replay")return BootChecks.Replay(args[1]);
        if(args.Contains("--standin")){Thread.Sleep(1500);return 0;}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==1&&args[0]=="--silent-exit-fixture")return SilentExitFixture();
        CheckSilentExit();
        var req=Sample();
        BootChecks.Run(req);
        RunTrial("cancel-dialog");
        if(!BootChecks.Confirm(req,true,false,true,false))throw new Exception("saved one click");
        var savedDirect=Sample();savedDirect.direct=true;
        if(!BootChecks.Confirm(savedDirect,true,true,true,true))throw new Exception("saved direct emergency");
        if(BootChecks.Confirm(savedDirect,false,false,true,true))throw new Exception("saved cancellation");
        Console.WriteLine("PASS saved one-click, cancel focus, manual preference, emergency opt-in and cancel");
        var repair=Sample();
        repair.direct=true;
        using(var dialog=new Confirmation(repair,repair.before,true,true)){
            var checkbox=dialog.Controls.OfType<CheckBox>().Single();
            var submit=dialog.Controls.OfType<Button>().Single(b=>b.Text=="确认应用");
            if(submit.Enabled||checkbox.Checked||checkbox.Name=="offlineDirect"||
                dialog.Controls.OfType<Label>().Any(l=>l.Text.Contains("已开启自动保留")))throw new Exception("repair bypass");
            checkbox.Checked=true;
            if(!submit.Enabled)throw new Exception("repair acknowledgement");
            Console.WriteLine("PASS repair acknowledgement mandatory, no emergency or automatic retention");
        }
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
        using(var hidden=new Dashboard(true,-1,true)){
            bool read=false;
            hidden.QueueInitialRead(delegate{
                hidden.Display(req.before);
                read=true;
                return System.Threading.Tasks.Task.FromResult(true);
            });
            Application.DoEvents();
            if(!read||hidden.Visible)throw new Exception("silent startup showed dashboard or skipped read");
            Console.WriteLine("PASS silent tray message loop and simulated initial read");
        }
        using(var dash=new Dashboard(true)){
            dash.Display(req.before);
            dash.Fill(new Profiles{adapter=req.before.guid,direct=req.before.Current(),split=req.target});
            if(dash.TrayLabel!="主路由直连")throw new Exception("tray direct");
            dash.UpdateTray(true);
            if(dash.TrayLabel!="待核对快照")throw new Exception("pending tray priority");
            dash.Fill(new Profiles{adapter=req.before.guid,direct=req.before.Current(),split=req.before.Current()});
            if(dash.TrayLabel!="未匹配方案")throw new Exception("ambiguous tray path");
            dash.Fill(new Profiles{adapter=req.before.guid,direct=req.target,split=req.before.Current()});
            if(dash.TrayLabel!="小主机分流")throw new Exception("tray split");
            dash.Fill(new Profiles{adapter=req.before.guid,direct=req.before.Current(),split=req.target});
            if(dash.Controls.OfType<Button>().Count(b=>b.Text=="切换…")!=1||
               dash.Controls.OfType<Button>().Count(b=>b.Text=="当前配置")!=1||
               !dash.Controls.OfType<Label>().Any(l=>l.Text.Contains("网络切换器")&&l.Text.Contains("0.38.1")))
                throw new Exception("switcher title or action labels");
            // Render the normal palette on this inert sample. No store or real adapter is attached.
            foreach(var box in dash.Controls.OfType<CheckBox>())box.Enabled=true;
            Capture(dash,"live-sample");
            Console.WriteLine("PASS tray direct, split, pending and icon replacement");
        }
        var historyDir=Path.GetFullPath(Path.Combine("work","history-ui-"+Guid.NewGuid().ToString("N")));
        var log=new SwitchHistory(historyDir);
        try{
            if(!log.Add(SwitchAction.Split,SwitchOutcome.AutoKept,700)||!log.Add(SwitchAction.Restore,SwitchOutcome.Undone,800))
                throw new Exception("history sample");
            using(var history=new HistoryWindow(log)){
                var items=history.Controls.OfType<ListView>().Single().Items;
                if(items.Count!=2||items[0].SubItems[2].Text!="已撤销"||items[1].SubItems[2].Text!="自动保留")
                    throw new Exception("history order");
                Capture(history,"live-history");
                Console.WriteLine("PASS history window masked rows newest first");
            }
        }finally{log.Clear();if(Directory.Exists(historyDir))Directory.Delete(historyDir);}
        using(var saved=new Confirmation(savedDirect,null,true,true))Capture(saved,"live-confirm-saved");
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
        foreach(var name in new[]{"auto-keep","auto-loss","auto-final-loss","auto-final-route","auto-undo","auto-esc","auto-timeout","direct-blocked","emergency-keep","emergency-lost","split-forced","keep","undo","fail","disconnect","close-early","cancel-early","blocked","lost","final-loss","recovered"})RunTrial(name);
        if(args.Contains("--real-time")){RunTrial("stuck");RunTrial("timeout");}
        return 0;
    }
}
static class Rect {
    internal static Rectangle BoundsAtOrigin(this Form form){return new Rectangle(0,0,form.Width,form.Height);}
}
}
