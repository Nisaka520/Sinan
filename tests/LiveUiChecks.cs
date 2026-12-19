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
        var tx=new SwitchTransaction(job,adapter);
        var watch=Stopwatch.StartNew();
        using(var ghost=new Process())
        using(var f=new GuardScreen())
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
            if(decision=="keep"||decision=="undo"){
                timer.Interval=200;
                timer.Tick+=delegate{
                    var action=f.Controls.OfType<Button>().First(b=>b.Text==(decision=="keep"?"保留新配置":"立即撤销并恢复"));
                    if(action.Enabled){timer.Stop();action.PerformClick();}
                };
                timer.Start();
            }
            f.Execute(job,tx);
            if(!tx.Started)throw new Exception("No fake writes");
            if(decision=="keep"){
                if(f.Result!=ElevatedWorker.Kept||!adapter.value.Current().Same(job.target))throw new Exception(decision);
            }else if(f.Result!=ElevatedWorker.Restored||!job.before.Same(adapter.value))throw new Exception(decision);
            if(decision=="timeout"&&watch.ElapsedMilliseconds<19900)throw new Exception("early rollback");
            if(decision=="disconnect"&&watch.ElapsedMilliseconds>10000)throw new Exception("expected parent-loss recovery");
            Console.WriteLine("PASS simulated "+decision+" "+watch.ElapsedMilliseconds+" ms");
        }
    }
    [STAThread] public static int Main(string[] args){
        if(args.Contains("--standin")){Thread.Sleep(1500);return 0;}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var req=Sample();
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
        foreach(var name in new[]{"keep","undo","fail","disconnect"})RunTrial(name);
        if(args.Contains("--real-time"))RunTrial("timeout");
        return 0;
    }
}
static class Rect {
    internal static Rectangle BoundsAtOrigin(this Form form){return new Rectangle(0,0,form.Width,form.Height);}
}
}
