using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RouteDeckLive {
// Only selected fields from the read-only probe and profile store may enter the document.
// No administrative adapter or elevated worker runs inside WebView. SWITCH can request one fixed action from the verified sibling.
internal sealed partial class ConsoleHost:Form {
    readonly WebView2 view=new WebView2();
#if SWITCH && DECKTEST
    readonly TestTray tray=new TestTray();
#else
    readonly NotifyIcon tray=new NotifyIcon();
#endif
    readonly Timer timer=new Timer{Interval=1000};
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly List<object> samples=new List<object>();
    State state;
    Plan[] plans=new Plan[2];
    int revision;
    bool ready,loading,exiting,minimize,inDialog,probing,reading;
    Reading last;
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr p,int m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    readonly bool silent;
    ApplicationContext hiddenLoop;
#if SWITCH
    bool compact;
    Size fullSize;
    float fullScale;
    static Size FitWindow(Rectangle area,float scale,int width,int height,int frame){
        return new Size(Math.Min(area.Width,(int)Math.Round(width*scale)+frame),
                        Math.Min(area.Height,(int)Math.Round(height*scale)+frame));
    }
    void SizeWindow(bool small,Rectangle area,float scale,bool first=false){
        if(!first&&WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
        var origin=Bounds;
        if(!compact&&!first){fullSize=Size;fullScale=scale;}
        compact=small;
        SuspendLayout();
        try{
            MinimumSize=MaximumSize=Size.Empty;
            MaximizeBox=!small;
            Padding=new Padding(small?0:4);
            // Remember physical bounds exactly on one monitor. Rescale only when DPI changes.
            var size=small?FitWindow(area,scale,380,216,0):
                FitWindow(area,scale/fullScale,fullSize.Width-8,fullSize.Height-8,8);
            MinimumSize=small?size:FitWindow(area,scale,800,560,8);
            if(small)MaximumSize=size;
            size=new Size(Math.Max(size.Width,MinimumSize.Width),Math.Max(size.Height,MinimumSize.Height));
            int x=first?area.Left+(area.Width-size.Width)/2:origin.Left+(origin.Width-size.Width)/2;
            int y=first?area.Top+(area.Height-size.Height)/2:origin.Top+(origin.Height-size.Height)/2;
            Bounds=new Rectangle(Math.Max(area.Left,Math.Min(x,area.Right-size.Width)),
                                 Math.Max(area.Top,Math.Min(y,area.Bottom-size.Height)),size.Width,size.Height);
        }finally{ResumeLayout(true);}
    }
    void SetCompact(bool small,bool remember=true){
        if(inDialog||IsDisposed)return;
        if(compact!=small){
            float scale;
            using(var g=CreateGraphics())scale=g.DpiX/96f;
            SizeWindow(small,Screen.FromControl(this).WorkingArea,scale);
        }
        var prefs=SwitchPrefs.Load(switchFolder);
        bool saved=true;
        if(remember&&prefs.CompactWindow!=small){
            prefs.CompactWindow=small;
            try{prefs.Save(switchFolder);}catch{saved=false;prefs=SwitchPrefs.Load(switchFolder);}
        }
        Emit(new{kind="windowMode",canSwitch=true,compact,compactDefault=prefs.CompactWindow,saved});
    }
    async void OpenMode(bool small){
        if(inDialog||IsDisposed)return;
        // Keep an open full-panel editor intact when the tray is used.
        if(small&&!compact&&ready&&view.CoreWebView2!=null){
            try{
                if(await view.CoreWebView2.ExecuteScriptAsync("!!document.querySelector('dialog[open]')")!="false"){
                    if(!IsDisposed)RestoreWindow();
                    return;
                }
            }catch{return;}
            if(inDialog||IsDisposed)return;
        }
        SetCompact(small);
        RestoreWindow();
    }
#endif
    ConsoleHost(bool silent=false
#if SWITCH && DECKTEST
        ,string fixtureFolder=null
#endif
    ){
        this.silent=silent;
#if SWITCH
        Text="司南网络管理中心";
#else
        Text="司南 Sinan · 开发保护";
#endif
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor=Color.FromArgb(20,21,23);
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;
        var area=Screen.PrimaryScreen.WorkingArea;
        float scale;
        using(var g=CreateGraphics())scale=g.DpiX/96f;
#if SWITCH
#if DECKTEST
        if(fixtureFolder!=null)switchFolder=fixtureFolder;
#endif
        fullSize=FitWindow(area,scale,1280,800,8);
        fullScale=scale;
        StartPosition=FormStartPosition.Manual;
        SizeWindow(SwitchPrefs.Load(switchFolder).CompactWindow,area,scale,true);
#else
        MinimumSize=new Size(Math.Min(area.Width,(int)(800*scale)+8),Math.Min(area.Height,(int)(560*scale)+8));
        Size=new Size(Math.Min(area.Width,(int)(1280*scale)+8),Math.Min(area.Height,(int)(800*scale)+8));
        Padding=new Padding(4);
#endif
        view.DefaultBackgroundColor=BackColor;
        view.AllowExternalDrop=false;view.Dock=DockStyle.Fill;
        Controls.Add(view);
        var menu=new ContextMenuStrip();
        tray.Icon=Icon;tray.Text=Text;tray.ContextMenuStrip=menu;
#if !SWITCH
        tray.DoubleClick+=delegate{RestoreWindow();};
        menu.Items.Add("打开控制台",null,delegate{RestoreWindow();});
#else
        tray.MouseClick+=TrayMouseClick;
        tray.MouseDoubleClick+=TrayMouseClick;
        menu.Items.Add("打开小窗口",null,delegate{OpenMode(true);});
        menu.Items.Add("打开完整面板",null,delegate{OpenMode(false);});
        menu.Items.Add("恢复上次配置…",null,async delegate{await RunSwitch(2);});
        menu.Items.Add("主路由直连…",null,async delegate{await RunSwitch(0);});
        menu.Items.Add("小主机分流…",null,async delegate{await RunSwitch(1);});
#endif
        SetUpWatchTray(menu);
        menu.Items.Add("完全退出",null,delegate{
            if(inDialog)return;
            exiting=true;
            try{Close();}finally{if(silent&&!IsDisposed)Dispose();}
        });
#if SWITCH
        // The close button works even before WebView2 sends its ready message.
        LoadPreferences();
#endif
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
#if SWITCH
            if(switching&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;return;}
#endif
            if(!exiting&&minimize&&e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                Emit(new{kind="windowHidden"});
                Hide();
            }
        };
        // Close() and the outer using scope can both dispose this form.
        bool cleanedUp=false;
        Disposed+=delegate{
            if(cleanedUp)return;
            cleanedUp=true;
            try{
#if SWITCH
                CancelExitQuery();
#endif
                timer.Dispose();DisposeWatch();tray.Visible=false;tray.Dispose();menu.Dispose();
            }finally{if(hiddenLoop!=null)hiddenLoop.ExitThread();}
        };
        timer.Tick+=async delegate{await WatchTick();};
        timer.Tick+=async delegate{await Sample();};
#if DECKTEST
        FormClosed+=delegate{
            if(File.Exists(catalogFile))File.Delete(catalogFile);
            if(File.Exists(DraftFile))File.Delete(DraftFile);
            if(File.Exists(RuleFile))File.Delete(RuleFile);
            if(File.Exists(JournalFile))File.Delete(JournalFile);
            if(File.Exists(OldJournalFile))File.Delete(OldJournalFile);
            if(File.Exists(PreferenceFile))File.Delete(PreferenceFile);
            if(File.Exists(ReferenceFile))File.Delete(ReferenceFile);
        };
        ShowInTaskbar=false;Opacity=0;
#if SWITCH
        VisibleChanged+=delegate{wasVisible|=Visible;};
#endif
#endif
        if(!silent)Shown+=async delegate{await LoadView();};
    }
    async Task LoadView(){
        try{await Initialize();}catch{if(!IsDisposed)Fail("无法加载 WebView2。请完整解压并检查运行时。");}
    }
    void RunWindow(){
        if(!silent){Application.Run(this);return;}
        var handle=Handle;
        var webHandle=view.Handle;
        BeginInvoke((Action)(async delegate{await LoadView();}));
        using(hiddenLoop=new ApplicationContext())Application.Run(hiddenLoop);
    }
#if SWITCH
    void TrayMouseClick(object sender,MouseEventArgs e){
        if(e.Button==MouseButtons.Left&&!exiting&&!IsDisposed&&!inDialog)RestoreWindow();
    }
#endif
    void RestoreWindow(){
        Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();
    }
    protected override void WndProc(ref Message m){
#if SWITCH
        if(compact&&m.Msg==0x112&&(m.WParam.ToInt64()&0xfff0)==0xf030)return;
#endif
        base.WndProc(ref m);
#if SWITCH
        if(compact){
            if(m.Msg==0x02e0)SizeWindow(true,Screen.FromControl(this).WorkingArea,(m.WParam.ToInt64()&65535)/96f);
            return;
        }
#endif
        if(m.Msg!=0x84||WindowState!=FormWindowState.Normal)return;
        var p=PointToClient(Cursor.Position);
        bool l=p.X<4,r=p.X>=Width-4,t=p.Y<4,b=p.Y>=Height-4;
        int hit=t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:r?11:0;
        if(hit!=0)m.Result=(IntPtr)hit;
    }
    void Fail(string message){
#if DECKTEST
        File.WriteAllText(Path.Combine("work","console-test.log"),message);
#else
        MessageBox.Show(this,message,Text);
#endif
        Environment.ExitCode=2;exiting=true;Close();
    }
    async Task Initialize(){
#if DECKTEST
        var profile=Path.GetFullPath(Path.Combine("work","console-test-profile"));
#else
        var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RouteDeck","Console","WebView2");
#endif
        var env=await CoreWebView2Environment.CreateAsync(null,profile);
        if(IsDisposed)return;
        await view.EnsureCoreWebView2Async(env);
        if(IsDisposed)return;
        var core=view.CoreWebView2;
        core.Settings.AreDevToolsEnabled=false;
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.AreHostObjectsAllowed=false;
        core.Settings.AreBrowserAcceleratorKeysEnabled=false;
        core.Settings.IsZoomControlEnabled=false;
        core.Settings.IsPasswordAutosaveEnabled=false;
        core.Settings.IsGeneralAutofillEnabled=false;
        core.Settings.IsStatusBarEnabled=false;
        core.NewWindowRequested+=delegate(object o,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};
        core.DownloadStarting+=delegate(object o,CoreWebView2DownloadStartingEventArgs e){e.Cancel=true;};
        core.PermissionRequested+=delegate(object o,CoreWebView2PermissionRequestedEventArgs e){e.State=CoreWebView2PermissionState.Deny;};
        foreach(string rule in new[]{"https://*","http://*","file://*"})core.AddWebResourceRequestedFilter(rule,CoreWebView2WebResourceContext.All);
        core.WebResourceRequested+=delegate(object o,CoreWebView2WebResourceRequestedEventArgs e){
            e.Response=env.CreateWebResourceResponse(null,403,"Blocked","");
        };
        bool first=true;
        core.NavigationStarting+=delegate(object o,CoreWebView2NavigationStartingEventArgs e){e.Cancel=!first;first=false;};
        core.WebMessageReceived+=delegate(object o,CoreWebView2WebMessageReceivedEventArgs e){
            if(e.Source!="about:blank")return;
            string cmd;
            try{cmd=e.TryGetWebMessageAsString();}catch{return;}
            if(String.IsNullOrEmpty(cmd)||cmd.Length>54006)return;
            int limit=cmd.StartsWith("apps|save|",StringComparison.Ordinal)?522:cmd.StartsWith("inv:",StringComparison.Ordinal)?8192:cmd.StartsWith("report|",StringComparison.Ordinal)?1024:
                      cmd.StartsWith("trialcase|",StringComparison.Ordinal)?1024:cmd.StartsWith("batch|",StringComparison.Ordinal)?16000:cmd.StartsWith("draft|",StringComparison.Ordinal)?54006:256;
            if(cmd.Length>limit)return;
            // Dispatch after the WebView callback returns. Native modal dialogs require a free message loop.
            BeginInvoke((Action)(async delegate{try{await Dispatch(cmd);}catch{Error("未能完成操作，请刷新后重试。");}}));
        };
#if DECKTEST
        core.NavigationCompleted+=async delegate{try{
#if SWITCH
            await TestIntegrated();
#else
            await TestHost();
#endif
            }catch(Exception e){Fail("selftest "+e.Message);}};
#endif
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("console.html")))
        {
            var html=reader.ReadToEnd();
#if SWITCH
            if(compact)html=html.Replace("<body>","<body class=\"compact\">");
#endif
            core.NavigateToString(html);
        }
    }
    void Emit(object data){
        if(!IsDisposed&&!view.IsDisposed&&view.CoreWebView2!=null)
            view.CoreWebView2.PostWebMessageAsJson(json.Serialize(data));
    }
    void Error(string message){Emit(new{kind="error",text=message});}
    void Config(bool saved,string info,bool keepWatches=false,bool hasProfiles=true){
        var s=state;
        var current=s==null?null:new{s.name,s.index,s.ip,s.prefix,s.guid,s.manual,s.connected,s.hardware,s.dns,s.v6Gateway,s.v6Dns,s.active};
#if DECKTEST
        var snapshot="last";
#else
        var snapshot=Vault.Exists("pending")?"pending":Vault.Exists("last")?"last":"";
#endif
        var reference=PathReference.Inspect(ReferenceFile,s,plans);
        Emit(new{kind="config",
#if SWITCH
            canSwitch=true,keepWatches,hasProfiles,
#endif
            canQuickGateway=CanQuickGateway(),revision,state=current,problem=s==null?"":s.Problem(),plans,saved,info,snapshot,reference});
#if SWITCH
        hasPending=snapshot=="pending";
        SwitchStatus();
#endif
    }
    async Task RefreshData(bool afterSwitch=false){
        if(loading||probing){Error("当前操作还未完成。");return;}
        State prior=state;
#if SWITCH
        CancelExitQuery();
#endif
        if(!afterSwitch)StopAllWatches();
        loading=true;
        last=null;samples.Clear();
        if(!afterSwitch)revision++;
        string info="";
        bool hasProfiles=false;
        state=null;plans=new Plan[2];
        try{
#if DECKTEST && !DECKREAD
            await Task.Delay(20);
            state=Fake.Fixture();state.name="以太网 2";hasProfiles=true;
            plans=new[]{state.Current(),Plan.Parse("192.0.2.50","192.0.2.50 192.0.2.1")};
#else
            state=await Task.Run(()=>ReadOnlyProbe.Read(0));
            try{
                var profile=Vault.Load<Profiles>("profiles");
                if(profile!=null&&profile.adapter==state.guid){
                    state.Verify(profile.direct);state.Verify(profile.split);
                    plans=new[]{profile.direct,profile.split};
                    hasProfiles=!profile.direct.Same(profile.split);
                }
#if SWITCH
                else if(profile==null&&state.Problem()==null&&!Vault.Exists("pending")){
                    var old=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp","app.cs");
                    if(File.Exists(old)){
                        try{
                            var legacy=SwitchTools.Legacy(state,old);
                            plans=new[]{legacy.direct,legacy.split};
                            info="已识别旧版两条路径，仅供本次核对，尚未保存。";
                        }catch{info="旧版配置未通过核对，请在本机路径中管理方案。";}
                    }
                }
#endif
            }catch{info="已保存的方案不适用于当前网卡，请重新核对。";}
#endif
        }catch{info="系统读取失败，未保留上一网卡的状态。";}
        finally{loading=false;}
        if(IsDisposed)return;
        // A gateway monitoring session is pinned to the original route and revision.
        bool keep=afterSwitch&&prior!=null&&state!=null&&prior.Problem()==null&&prior.Same(state)
            &&((localPeriod==0&&gatewayPeriod==0)||PathReference.Inspect(ReferenceFile,state,plans)[0]=="match");
        if(afterSwitch&&!keep){StopAllWatches();revision++;}
        Config(false,info,keep,hasProfiles);
        if(state!=null&&!IsDisposed){timer.Start();await Sample();}
    }
    static long Ms(DateTime date){return (date.ToUniversalTime().Ticks-621355968000000000L)/10000;}
    async Task Sample(){
        if(loading||reading||state==null||!Visible||WindowState==FormWindowState.Minimized)return;
        reading=true;
        var gen=revision;string guid=state.guid;
        try{
#if DECKTEST && !DECKREAD
            await Task.Delay(1);
            double t=clock.Elapsed.TotalSeconds;
            var cur=new Reading{Seconds=t,Received=(long)(t*1500),Sent=(long)(t*1000)};
#else
            var cur=await Task.Run(()=>Rates.Read(guid,clock.Elapsed.TotalSeconds));
#endif
            if(gen!=revision||IsDisposed)return;
            double dt=last==null?0:cur.Seconds-last.Seconds;
            if(dt>0&&dt<3&&last.Received<=cur.Received&&last.Sent<=cur.Sent){
                samples.Add(new{time=Ms(DateTime.UtcNow),down=(cur.Received-last.Received)/dt,up=(cur.Sent-last.Sent)/dt,
                     received=cur.Received,sent=cur.Sent});
                if(samples.Count>60)samples.RemoveAt(0);
            }else samples.Clear();
            last=cur;
            Emit(new{kind="meter",revision,samples});
        }catch{
            if(gen==revision){samples.Clear();last=null;Emit(new{kind="meter",revision,failed=true});}
        }finally{reading=false;}
    }
    void Trial(string[] tokens){
        int i,at,n;
        if(tokens.Length!=6||tokens[1]!=revision.ToString()||!Int32.TryParse(tokens[2],out i)||i<0||i>1||
           !Int32.TryParse(tokens[3],out at)||at<0||at>7||!Int32.TryParse(tokens[5],out n)||n<0||
           (tokens[4]!="1"&&tokens[4]!="0")||plans[i]==null||state.Problem()!=null)return;
        var full=new Rehearsal(state,plans[i],0,tokens[4]=="1");
        if(at>full.forward.Count)return;
        var test=at==0?full:new Rehearsal(state,plans[i],at,tokens[4]=="1");
        Emit(new{kind="trial",seq=n,forward=test.forward,back=test.back,count=full.forward.Count});
    }
    bool Ask(string message,string title){
        return MessageBox.Show(this,message,title,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,
                 MessageBoxDefaultButton.Button2)==DialogResult.OK;
    }
    void Edit(string[] tokens){
        if(tokens.Length!=6||tokens[1]!=revision.ToString()||state.Problem()!=null){Error("网卡已更新或不支持保存，请刷新。");return;}
        var direct=Plan.Parse(tokens[2],tokens[3]);var split=Plan.Parse(tokens[4],tokens[5]);
        try{state.Verify(direct);state.Verify(split);}catch(InvalidOperationException e){Error(e.Message);return;}
        if(direct.Same(split)){Error("两条方案完全一致。");return;}
        var next=new Profiles{adapter=state.guid,direct=direct,split=split};
#if !DECKTEST
        if(!Ask("为 "+state.name+" 加密保存两条本地方案？这会覆盖之前保存的方案，不会应用到网卡。\n\n直连    "+direct.Describe()+
              "\n分流    "+split.Describe(),"司南  /  核对本地方案"))return;
        Vault.Save("profiles",next);
#endif
        StopAllWatches();
#if SWITCH
        CancelExitQuery();
#endif
        plans=new[]{next.direct,next.split};revision++;
        Config(true,"");
    }
    async Task Dispatch(string command){
        if(IsDisposed||inDialog)return;
        if(command=="ready"){
            if(!ready){
                ready=true;
#if SWITCH
                Emit(new{kind="windowMode",canSwitch=true,compact,compactDefault=SwitchPrefs.Load(switchFolder).CompactWindow,saved=true});
                PublishPreferences();
#else
                LoadPreferences();
#endif
                PublishApps();OpenWatchArchive();Inventory("inv:read");ReadRules();await RefreshData();}
            return;
        }
        if(!ready)return;
#if SWITCH
        if(command=="compact|1"||command=="compact|0"){SetCompact(command=="compact|1");return;}
        if(compact&&command=="max")return;
        if(command.StartsWith("switch|",StringComparison.Ordinal)){await SwitchDispatch(command);return;}
#endif
        if(command.StartsWith("watch|",StringComparison.Ordinal)){await WatchDispatch(command);return;}
        if(command.StartsWith("apps|",StringComparison.Ordinal)){await AppCommand(command);return;}
        if(command=="observe"){await Observe();return;}
        if(command=="gateway|quick"){await QuickGateway();return;}
        if(command=="gateway"){
            if(GatewayWatching||GatewayReading)Emit(new{kind="gateway",revision,result=(object)null});
            else OpenGateway();
            return;
        }
        if(command=="presence"){await ReadPresence();return;}
        if(command.StartsWith("pin|",StringComparison.Ordinal)){await PinCurrent(command.Substring(4));return;}
        if(command.StartsWith("exercise|",StringComparison.Ordinal)){
#if !DECKTEST
            SaveExercise(command);
#endif
            return;
        }
        if(command.StartsWith("prefs|",StringComparison.Ordinal)){SavePreferences(command.Substring(6));return;}
        if(command=="notices"){ReadNotices();return;}
        if(command=="configBackup"||command=="configRestore"){
#if !DECKTEST
            await TransferConfiguration(command=="configRestore");
#endif
            return;
        }
        if(command=="checkLatest"||command=="openLatest"){
#if !DECKTEST
            if(command=="checkLatest")await CheckLatest();else OpenLatest();
#endif
            return;
        }
        if(command=="release"){
#if !DECKTEST
            await CheckRelease();
#endif
            return;
        }
        if(command.StartsWith("draft|",StringComparison.Ordinal)){WriteRules(command.Substring(6));return;}
        if(command.StartsWith("version|",StringComparison.Ordinal)){ReviewRules(command.Substring(8));return;}
        if(command.StartsWith("prune|",StringComparison.Ordinal)){WriteRules(command.Substring(6),true);return;}
        if(command.StartsWith("batch|",StringComparison.Ordinal)||command.StartsWith("case|",StringComparison.Ordinal)){
#if !DECKTEST
            SavePolicyFile(command);
#endif
            return;
        }
        if(command.StartsWith("inv:",StringComparison.Ordinal)){Inventory(command);return;}
        if(command.StartsWith("trialcase|",StringComparison.Ordinal)){
#if !DECKTEST
            ExportPolicyTrial(command.Substring(10));
#endif
            return;
        }
        if(command.StartsWith("insight|",StringComparison.Ordinal)){
#if !DECKTEST
            ExportInsightReport(command.Substring(8));
#endif
            return;
        }
        if(command.StartsWith("report|",StringComparison.Ordinal)){
#if !DECKTEST
            SaveReport(command.Substring(7));
#endif
            return;
        }
        switch(command){
          case "min":WindowState=FormWindowState.Minimized;return;
          case "max":MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;return;
          case "drag":if(WindowState==FormWindowState.Normal){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}return;
          case "close":Close();return;
          case "tray0":case "tray1":
            minimize=command=="tray1";UpdateWatchTray();Emit(new{kind="tray",enabled=minimize});return;
          case "refresh":await RefreshData();return;
        }
        if(loading){Error("请等待网卡刷新完成。");return;}
        if(command=="evidence"){
#if DECKTEST
            Emit(new{kind="evidence",name="以太网 2",gateway="192.0.2.1",dns=new[]{"192.0.2.1"}});
#else
            var job=Vault.Load<Change>(Vault.Exists("pending")?"pending":"last");
            if(job==null){Error("没有可用的快照。");return;}
            job.Validate();
            var original=job.before.Current();
            Emit(new{kind="evidence",name=job.before.name,original.gateway,original.dns});
#endif
            return;
        }
        if(state==null)return;
        if(command.StartsWith("trial|",StringComparison.Ordinal)){Trial(command.Split('|'));return;}
        inDialog=true;
        bool startProbe=false;
        try{
            if(command.StartsWith("save|",StringComparison.Ordinal)){Edit(command.Split('|'));return;}
#if !DECKTEST
            if(command=="import"&&state.Problem()==null){
                using(var f=new OpenFileDialog{Title="选择旧版 app.cs · 仅解析地址",Filter="C# 源文件|*.cs",RestoreDirectory=true}){
                    var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp");
                    if(Directory.Exists(folder))f.InitialDirectory=folder;
                    if(f.ShowDialog(this)!=DialogResult.OK)return;
                    if(new FileInfo(f.FileName).Length>256000){Error("文件过大，未读取。");return;}
                    var profiles=Vault.Import(state,File.ReadAllText(f.FileName));
                    Emit(new{kind="imported",plans=new[]{profiles.direct,profiles.split}});
                }
            }else if(command=="linux"){
                using(var f=new LinuxStatus(state,plans[1]==null?"":plans[1].gateway,false)){
                    f.ShowDialog(this);
                    GatewayCapability();
                    var value=f.LastResult;
                    Emit(new{kind="linux",value=value==null?null:new{value.kernel,value.seconds,time=Ms(f.CheckedAt),
                        states=value.states.Select(k=>LinuxSnapshot.States[k]).ToArray()}});
                }
            }else if(command=="probeChat"||command=="probeApi"){
                if(probing)return;
                if(PathReference.Inspect(ReferenceFile,state,plans)[0]!="unset"){
                    Error("已设置保护路径，控制台不执行直连入口检测。");return;
                }
                if(!Ask("通过已选 IPv4 地址直接检查 "+Health.Host(command=="probeApi")+" 的 HTTPS 入口？\n\n仅发送未认证 HEAD 请求，不使用模型凭据。","司南  /  手动检测")){
                    Emit(new{kind="health",revision});return;
                }
                startProbe=true;
            }
#endif
        }finally{inDialog=false;}
        if(startProbe){
            bool api=command=="probeApi";string local=state.ip;int requested=revision;
            probing=true;
            try{
                var signal=await Task.Run(()=>Health.Bounded(()=>Health.Probe(local,api),()=>false,Health.Limit));
                Emit(new{kind="health",revision=requested,result=Health.Describe(signal),ok=signal==Signal.Reachable});
            }finally{probing=false;}
        }
    }
    [STAThread] static int Main(string[] args){
        bool silent=false;
#if SWITCH
        silent=SwitchTools.IsTray(args);
#endif
        if(!silent&&args.Length!=0)return 1;
        try{SetProcessDpiAwarenessContext((IntPtr)(-4));}catch(EntryPointNotFoundException){}
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
#if DECKTEST
        Environment.ExitCode=3;
        using(var host=new ConsoleHost(silent)){
            host.RunWindow();
#if SWITCH
            if(!silent||!host.IsDisposed||Application.MessageLoop||host.wasVisible||host.tray.Visible||!host.tray.Disposed)return 4;
#endif
        }
#else
        bool created;
        using(var m=new System.Threading.Mutex(true,@"Local\RouteDeck.Console.v05",out created)){
            if(!created){if(silent)return 0;MessageBox.Show("控制台已运行，请查看已有窗口或系统托盘。","司南");return 1;}
            using(var host=new ConsoleHost(silent))host.RunWindow();
        }
#endif
        return Environment.ExitCode;
    }
}
}
