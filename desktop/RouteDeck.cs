using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
[assembly: AssemblyTitle("枢径 RouteDeck · 离线演练")]
[assembly: AssemblyProduct("RouteDeck Offline")]
[assembly: AssemblyVersion("0.3.0.0")]

class RouteDeck : Form {
    readonly WebView2 view = new WebView2();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly bool test;
    ChangeGuard guard;
    bool minimize, exiting;
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr handle,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    RouteDeck(bool selfTest) {
        test = selfTest;
        Text = "枢径 RouteDeck · 离线演练";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.None;
        BackColor=Color.FromArgb(20,21,23);
        var area=Screen.PrimaryScreen.WorkingArea;
        float scale;
        using(var g=CreateGraphics())scale=g.DpiX/96f;
        MinimumSize=new Size(Math.Min(area.Width, (int)(800*scale)), Math.Min(area.Height, (int)(560*scale)));
        Size=new Size(Math.Min(area.Width,(int)(1280*scale)+8), Math.Min(area.Height,(int)(800*scale)+8));
        Padding=new Padding(4);
        if (test) { ShowInTaskbar=false; Opacity=0; }
        tray.Icon=Icon;
        tray.Text=Text;
        tray.DoubleClick+=delegate{ OpenWindow(); };
        var menu=new ContextMenuStrip();
        menu.Items.Add("打开枢径",null,delegate{ OpenWindow(); });
        menu.Items.Add("完全退出",null,delegate{ exiting=true; Close(); });
        tray.ContextMenuStrip=menu;
        FormClosing+=delegate(object o, FormClosingEventArgs e){
            if(minimize&&!exiting&&e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                Hide();
            }
        };
        FormClosed+=delegate{ if(guard!=null)guard.Dispose(); tray.Visible=false;tray.Dispose();menu.Dispose(); };
        view.Dock=DockStyle.Fill;
        view.AllowExternalDrop=false;
        view.DefaultBackgroundColor=BackColor;
        Controls.Add(view);
        Shown+=async delegate {
            try { await LoadPage(); }
            catch(Exception ex) { Fail(ex.Message); }
        };
    }
    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
        if(m.Msg!=0x84||WindowState!=FormWindowState.Normal)return;
        var p=PointToClient(Cursor.Position);
        bool l=p.X<4,r=p.X>=Width-4,t=p.Y<4,b=p.Y>=Height-4;
        int hit=t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:r?11:0;
        if(hit>0)m.Result=(IntPtr)hit;
    }
    void OpenWindow() {
        Show();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();
    }
    void Fail(string reason) {
        if(!test)MessageBox.Show("请检查 WebView2 运行时，或打开离线 HTML。\n"+reason, Text);
        Environment.ExitCode=1;
        exiting=true;
        Close();
    }
    void WindowCommand(string message) {
        switch(message){
            case "tray:on":case "tray:off": tray.Visible=minimize=message=="tray:on";break;
            case "drag":
                if(WindowState==FormWindowState.Normal){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}
                break;
            case "min": WindowState=FormWindowState.Minimized;break;
            case "max":
                MaximizedBounds=Screen.FromControl(this).WorkingArea;
                WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;
                break;
            case "close":Close();break;
        }
    }
    async Task LoadPage() {
        string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RouteDeckPreview","WebView2");
        var env=await CoreWebView2Environment.CreateAsync(null,profile);
        await view.EnsureCoreWebView2Async(env);
        var core=view.CoreWebView2;
        guard=new ChangeGuard(text=>{
            if(!IsDisposed&&!view.IsDisposed)core.PostWebMessageAsString(text);
        });
        await core.AddScriptToExecuteOnDocumentCreatedAsync("window.routeDeckNative=1");
        core.Settings.AreDevToolsEnabled=false;
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.AreHostObjectsAllowed=false;
        core.Settings.AreBrowserAcceleratorKeysEnabled=false;
        core.NewWindowRequested+=delegate(object o,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};
        bool initial=true;
        core.NavigationStarting+=delegate(object o,CoreWebView2NavigationStartingEventArgs e){
            e.Cancel=!initial;
            initial=false;
        };
        core.WebMessageReceived+=delegate(object o,CoreWebView2WebMessageReceivedEventArgs e){
            if(e.Source!="about:blank")return;
            var msg=e.TryGetWebMessageAsString();
            if(msg.StartsWith("guard:",StringComparison.Ordinal))guard.Dispatch(msg);
            else WindowCommand(msg);
        };
        if(test)core.NavigationCompleted+=async delegate(object sender,CoreWebView2NavigationCompletedEventArgs args){
            try{
                if(!args.IsSuccess)throw new Exception("navigation");
                if(await core.ExecuteScriptAsync("document.querySelectorAll('.signal').length")!="4")throw new Exception("render");
                await core.ExecuteScriptAsync("act('plan-direct');act('commit-direct')");
                for(int i=0;i<50;i++){
                    await Task.Delay(100);
                    if(await core.ExecuteScriptAsync("independent && d.phase==='guard'")=="true")break;
                }
                if(await core.ExecuteScriptAsync("d.phase")!="\"guard\"")throw new Exception("guard");
                await core.ExecuteScriptAsync("act('undo')");
                await Task.Delay(1400);
                if(await core.ExecuteScriptAsync("d.phase==='idle' && d.config.mode==='split'")!="true")throw new Exception("rollback");
                await core.ExecuteScriptAsync("act('nav6');document.querySelector('.trayOption').click()");
                await Task.Delay(350);
                if(!tray.Visible||!minimize)throw new Exception("tray");
                Close();
                if(Visible)throw new Exception("hide");
                OpenWindow();
                if(!Visible)throw new Exception("reopen");
                exiting=true;
                Environment.ExitCode=0;
                Close();
            }catch(Exception ex){Fail(ex.Message);}
        };
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("preview.html")))
            core.NavigateToString(reader.ReadToEnd());
    }
    [STAThread] static void Main(string[] args) {
        if(args.Length==1&&args[0]=="--guard-worker"){
            Environment.ExitCode=ChangeGuard.RunWorker();
            return;
        }
        try { SetProcessDpiAwarenessContext((IntPtr)(-4)); } catch(EntryPointNotFoundException){}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool test=Array.IndexOf(args,"--self-test")>=0;
        if(test)Environment.ExitCode=2;
        Application.Run(new RouteDeck(test));
    }
}
