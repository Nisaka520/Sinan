using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// The worker owns one simulated, volatile interface. Only four finite profile codes
// can cross the anonymous pipes. It cannot address a Windows network adapter.
internal sealed class ChangeGuard : IDisposable {
    private Process worker;
    private readonly Action<string> emit;
    private bool disposed, userDecision;
    private string transaction;
    internal ChangeGuard(Action<string> callback) { emit=callback; }

    private static string BoundedLine(int milliseconds) {
        var read = Task.Factory.StartNew(()=>Console.ReadLine());
        return read.Wait(milliseconds) ? read.Result : "timeout";
    }
    private static void Say(string value) {
        Console.WriteLine(value);
        Console.Out.Flush();
    }
    internal static int RunWorker(){
        try {
            var request=BoundedLine(5000);
            if(request==null||!Regex.IsMatch(request,@"^[SDPQ]:[SDPQ]$") || request[0]==request[2]) return 3;
            var original = request[0];
            var current = request[2];
            var timer=Stopwatch.StartNew();
            var until=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+20000;
            Say("ready:"+current+":"+until);
            var response=BoundedLine(Math.Max(1,20000-(int)timer.ElapsedMilliseconds));
            string cause=response==null?"disconnect":
                (timer.ElapsedMilliseconds>=20000 || response=="timeout" || DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>=until)?"expired":
                response=="keep"?"kept":"undo";
            if (cause!="kept")current=original;
            Say(cause+":"+current);
            return 0;
        } catch { return 4; }
    }
    internal void Dispatch(string message) {
        if(disposed)return;
        var fields=message.Split(':');
        if(fields.Length<3 || !Regex.IsMatch(fields[2],@"^RD-[0-9]{4,9}$"))return;
        var id=fields[2];
        if(fields[1]=="arm"&&fields.Length==5){
            if(worker!=null||!Regex.IsMatch(fields[3]+":"+fields[4],@"^[SDPQ]:[SDPQ]$")){
                emit("guard:"+id+":error");return;
            }
            Start(id,fields[3],fields[4]);
        }else if(id==transaction && worker!=null && !userDecision &&
                  (fields[1]=="keep"||fields[1]=="undo")){
            userDecision=true;
            try {worker.StandardInput.WriteLine(fields[1]);}
            catch { // The worker may already have completed the timed rollback.
            }
        }
    }
    private async void Start(string id,string oldValue,string newValue){
        transaction=id;
        userDecision=false;
        var p=new Process();
        worker=p;
        string result="error";
        try {
            p.StartInfo=new ProcessStartInfo(Application.ExecutablePath,"--guard-worker"){
                UseShellExecute=false, CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardInput=true
            };
            if(!p.Start())throw new InvalidOperationException();
            p.StandardInput.AutoFlush=true;
            p.StandardInput.WriteLine(oldValue+":"+newValue);
            var ready=await ReadWithin(p,5000);
            if(!Regex.IsMatch(ready,"^ready:"+newValue+":[0-9]{13}$"))throw new FormatException();
            if(!disposed)emit("guard:"+id+":"+ready);
            var done=await ReadWithin(p,22500);
            if(done=="kept:"+newValue||done=="expired:"+oldValue||done=="undo:"+oldValue)
                result=done;
        }catch {result="error";}
        finally {
            try { p.StandardInput.Close(); } catch {}
            p.Dispose();
            worker=null;
            transaction=null;
        }
        if(!disposed)emit("guard:"+id+":"+result);
    }
    private static async Task<string> ReadWithin(Process p,int limit){
        var line=p.StandardOutput.ReadLineAsync();
        if(await Task.WhenAny(line,Task.Delay(limit))!=line)throw new TimeoutException();
        return await line ?? "";
    }
    public void Dispose(){
        disposed=true;
        if(worker!=null)try {worker.StandardInput.Close();}catch{}
    }
}
