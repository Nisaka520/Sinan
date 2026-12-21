using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.ComponentModel;
using System.Reflection;
#if DECK
[assembly: AssemblyTitle("司南 Sinan 控制台")]
[assembly: AssemblyProduct("Sinan Console")]
#elif RESCUE
[assembly: AssemblyTitle("司南 Sinan 离线救援")]
[assembly: AssemblyProduct("Sinan Rescue")]
#else
[assembly: AssemblyTitle("司南 Sinan Live")]
[assembly: AssemblyProduct("Sinan Live")]
#endif
[assembly: AssemblyVersion("0.39.0.0")]

namespace RouteDeckLive {
internal sealed class DesktopButton:Button {
    protected override void OnPaint(PaintEventArgs e){
        if(Enabled){base.OnPaint(e);return;}
        e.Graphics.Clear(Color.FromArgb(34,37,42));
        TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Color.FromArgb(133,141,155),
            TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPrefix);
    }
}
internal class ScreenBase : Form {
    protected static readonly Color Canvas=Color.FromArgb(27,29,32),PanelColor=Color.FromArgb(38,42,48),
      White=Color.FromArgb(236,238,242),Dim=Color.FromArgb(171,178,190),Amber=Color.FromArgb(229,146,46),
      Green=Color.FromArgb(44,176,155),Red=Color.FromArgb(255,114,110);
    protected readonly float scale;
    protected int S(int n){return (int)Math.Round(n*scale);}
    protected ScreenBase(string title,int w,int h){
        Text=title;BackColor=Canvas;ForeColor=White;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        var area=Screen.PrimaryScreen.WorkingArea;
        float dpi;
        using(var g=CreateGraphics())dpi=g.DpiX/96f;
        scale=Math.Min(dpi,Math.Min((area.Width-20f)/w,(area.Height-60f)/h));
        ClientSize=new Size(S(w),S(h));
        Font=Face(10,false);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    }
    protected Font Face(float size,bool bold){
        return new Font("Microsoft YaHei UI",size*scale*1.32f,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    protected void Place(Control c,int x,int y,int w,int h){
        c.SetBounds(S(x),S(y),S(w),S(h));Controls.Add(c);
    }
    protected Label LabelAt(string text,int x,int y,int w,int h,float size,Color color,bool bold=false){
        var c=new Label{Text=text,ForeColor=color,Font=Face(size,bold),UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        Place(c,x,y,w,h);return c;
    }
    protected Button ActionAt(string text,int x,int y,int w,int h,Color bg){
        var b=new DesktopButton{FlatStyle=FlatStyle.Flat,BackColor=bg,ForeColor=bg==PanelColor?White:Canvas,
            Text=text,Font=Face(10,true),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderSize=0;
        Place(b,x,y,w,h);return b;
    }
    protected TextBox Input(string name,int x,int y,int w){
        var c=new TextBox{AccessibleName=name,BackColor=PanelColor,ForeColor=White,BorderStyle=BorderStyle.FixedSingle,
          Font=new Font("Consolas",16*scale,FontStyle.Regular,GraphicsUnit.Pixel),MaxLength=90,AutoSize=false};
        Place(c,x,y,w,30);return c;
    }
}
#if !RESCUE && !DECK
#if !ALLOW_CHANGE
internal sealed class Dashboard : ScreenBase {
    bool api;
    State state;
    readonly Label card,addr,net,server,v6,status,note;
    readonly TextBox[] gw=new TextBox[2],dns=new TextBox[2];
    readonly Button[] choose=new Button[2];
    readonly Button exits;
    readonly Button reload,save,loadOld,restore,rescue,traffic,review,linux;
    readonly Label path;
    readonly NotifyIcon tray=new NotifyIcon();
    internal readonly ToolStripItem TrayExit;
    readonly CheckBox background=new CheckBox();
    readonly bool fixture;
    SwitchPrefs prefs;
    readonly SwitchHistory history=new SwitchHistory();
    readonly CheckBox autoSave=new CheckBox(),autoExit=new CheckBox(),startup=new CheckBox();
    readonly Button historyButton;
    IStartupStore startupStore=null;
    bool binding,quitting;
    CancellationTokenSource activeExits;
    void CancelExits(){
        var previous=activeExits;
        activeExits=null;
        if(previous!=null)previous.Cancel();
    }
    Icon indicator;
    string trayState;
    int matchedSlot=-1;
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    bool busy;
    string loaded;
    public Dashboard(bool demo=false,int reviewSlot=-1,bool silent=false):base(BuildPolicy.CanChange||demo?"司南 Sinan    /    网络切换器 0.39.0":"司南 Sinan Live    /    Windows 实机版",886,BuildPolicy.CanChange||demo?680:625){
        fixture=demo;
        prefs=demo||!BuildPolicy.CanChange?new SwitchPrefs():SwitchPrefs.Load();
        binding=true;
        LabelAt(BuildPolicy.CanChange||demo?"司南   网络切换器   0.39.0":"司南   Sinan Live",26,16,340,38,17,White,true);
        LabelAt(demo?"受保护的实机切换 · 离线样本":BuildPolicy.CanChange?"受保护的实机切换":"开发保护已锁定  /  禁止改网",373,20,246,32,10,Amber,true);
        var safety=ActionAt("断网保护",625,19,111,34,PanelColor);
        safety.Click+=delegate{
            if(busy)return;
            using(var screen=new SafetyInfo(state,api,fixture)){
                if(screen.ShowDialog(this)==DialogResult.OK)api=screen.Api;
            }
        };
        reload=ActionAt("刷新配置",753,19,106,34,PanelColor);
        status=LabelAt("正在只读获取活动网卡…",26,67,833,38,10,Amber);
        status.BackColor=PanelColor;
        card=LabelAt("当前网卡",26,121,552,28,12,White,true);
        path=LabelAt("路径待核验",591,121,266,28,11,Dim,true);
        path.TextAlign=ContentAlignment.MiddleRight;
        addr=LabelAt("IPv4",26,154,375,26,10,Dim);
        net=LabelAt("网关",424,154,426,26,10,Dim);
        server=LabelAt("DNS",26,183,811,25,10,Dim);
        v6=LabelAt("IPv6",26,212,811,25,10,Dim);
        LabelAt("目标配置     /     网关切换仅作用于此网卡 IPv4。多个 DNS 按顺序用空格分隔。",26,257,680,28,10,White,true);
        loadOld=ActionAt("从旧版导入",721,254,138,33,PanelColor);
        LabelAt("路径",26,304,125,25,9,Dim);
        LabelAt("默认网关",155,304,183,25,9,Dim);
        LabelAt("有序 DNS 服务器",348,304,335,25,9,Dim);
        for(int i=0;i<2;i++){
            int y=336+i*61;
            LabelAt(i==0?"主路由直连":"小主机分流",26,y,126,33,11,i==0?Green:Amber,true);
            gw[i]=Input("目标网关 "+(i+1),155,y,176);
            dns[i]=Input("有序 DNS "+(i+1),348,y,355);
            gw[i].TextChanged+=delegate{MatchProfiles();};
            dns[i].TextChanged+=delegate{MatchProfiles();};
            choose[i]=ActionAt("切换…",721,y-2,138,35,i==0?Green:Amber);
            int slot=i;
            choose[i].Click+=async delegate{await Start(slot);};
        }
        note=LabelAt("提交前会保存原配置，未确认将尝试恢复。保存方案不会修改网络。",26,461,823,48,10,Dim);
        save=ActionAt("加密保存两条方案",26,520,187,39,PanelColor);
        traffic=ActionAt("查看网卡流量",225,520,152,39,PanelColor);
        review=ActionAt("预检与演练",389,520,96,39,PanelColor);
        review.Click+=delegate{Try(Review);};
        traffic.Click+=delegate{
            if(state!=null&&!busy)using(var graph=new Traffic(state,fixture))graph.ShowDialog(this);
        };
        restore=ActionAt("恢复上次配置…",496,520,172,39,PanelColor);
        rescue=ActionAt("离线救援与快照",685,520,174,39,PanelColor);
        exits=ActionAt("测出口 IP",26,576,135,35,PanelColor);
        exits.Visible=BuildPolicy.CanChange;
        exits.Click+=async delegate{await CheckExits();};
        if(BuildPolicy.CanChange)LabelAt("仅切换 IPv4   ·   IPv6 保持不变",179,581,277,26,9,Dim);
        else LabelAt("当前 Windows 用户加密     ·     无云同步     ·     不配置 IPv6",26,581,435,26,9,Dim);
        linux=ActionAt("小主机状态…",469,576,161,35,PanelColor);
        linux.Click+=delegate{Try(delegate{
            if(state!=null&&!busy)using(var detail=new LinuxStatus(state,gw[1].Text.Trim(),fixture))detail.ShowDialog(this);
        });};
        bool options=BuildPolicy.CanChange||demo;
        historyButton=ActionAt("切换历史…",720,625,139,35,PanelColor);
        historyButton.Visible=options;
        historyButton.Click+=delegate{
            if(!fixture&&!busy)using(var dialog=new HistoryWindow(history))dialog.ShowDialog(this);
        };
        autoSave.Text="常用方案检测通过后自动保留";
        autoExit.Text="保留后后台测出口 IP";
        startup.Text="开机静默启动";
        autoSave.ForeColor=autoExit.ForeColor=startup.ForeColor=White;
        Place(autoSave,26,625,256,35);
        Place(autoExit,292,625,221,35);
        Place(startup,528,625,176,35);
        autoExit.Visible=autoSave.Visible=options;
        startup.Visible=false;
        autoSave.Checked=prefs.AutoKeepSaved;
        autoExit.Checked=prefs.AutoCheckExit;
#if ALLOW_CHANGE
        if(BuildPolicy.CanChange&&!fixture&&String.Equals(Path.GetFileName(Application.ExecutablePath),"Sinan.Switch.exe",StringComparison.OrdinalIgnoreCase)){
            startupStore=new RunKeyStore();
            startup.Visible=true;
            SyncStartup();
            startup.CheckedChanged+=delegate{ChangeStartup();};
        }
#endif
        background.Text=options?"关闭到托盘":"关闭到托盘 · 本次有效";
        background.Checked=prefs.CloseToTray;
        background.ForeColor=Dim;
        background.Enabled=!fixture;
        Place(background,649,577,212,34);
        if(fixture){background.Visible=false;LabelAt("托盘选项仅在实机版可用",649,577,212,34,9,Dim);}
        tray.Icon=Icon;
        tray.Text="司南 · 正在读取";
        tray.DoubleClick+=delegate{OpenFromTray();};
        var menu=new ContextMenuStrip();
        menu.Items.Add("打开主窗口",null,delegate{OpenFromTray();});
        menu.Items.Add("刷新配置",null,async delegate{await RefreshLink();});
        if(BuildPolicy.CanChange){
            menu.Items.Add("主路由直连…",null,async delegate{await ReviewSlot(0);});
            menu.Items.Add("小主机分流…",null,async delegate{await ReviewSlot(1);});
        }
        if(BuildPolicy.CanChange)menu.Items.Add("测出口 IP…",null,async delegate{OpenFromTray();await CheckExits();});
        TrayExit=menu.Items.Add("退出",null,delegate{
            if(busy){OpenFromTray();return;}
            quitting=true;
            bool hidden=silent&&!Visible;
            try{Close();}
            finally{
                // A never-shown form has no ApplicationContext.MainForm to end Run().
                if(hidden&&!IsDisposed)Dispose();
            }
        });
        tray.ContextMenuStrip=menu;
        binding=false;
        foreach(var option in new[]{background,autoSave,autoExit})option.CheckedChanged+=delegate{SaveOptions();};
        Disposed+=delegate{
            try{
                CancelExits();
                tray.Visible=false;tray.Dispose();menu.Dispose();
                if(indicator!=null)indicator.Dispose();
            }finally{
                if(silent&&Application.MessageLoop)Application.ExitThread();
            }
        };
        save.Click+=delegate{Try(Save);};
        loadOld.Click+=delegate{Try(Import);};
        restore.Click+=async delegate{await Start(-1);};
        rescue.Click+=delegate{Try(Evidence);};
        reload.Click+=async delegate{await RefreshLink();};
        if(!silent)Shown+=async delegate{
            if(fixture)return;
            await RefreshLink();
            if(!IsDisposed&&reviewSlot>=0)await ReviewSlot(reviewSlot);
        };
        KeyPreview=true;
        KeyDown+=delegate(object o,KeyEventArgs e){
            if(e.Control&&e.KeyCode==Keys.R&&reload.Enabled)reload.PerformClick();
            if(e.Alt&&(e.KeyCode==Keys.D1||e.KeyCode==Keys.D2)){
                var action=choose[e.KeyCode==Keys.D1?0:1];
                if(action.Enabled)action.PerformClick();
                e.SuppressKeyPress=true;
            }
        };
        FormClosing+=delegate(object o,FormClosingEventArgs e){
            if(e.CloseReason!=CloseReason.UserClosing)return;
            if(busy){e.Cancel=true;return;}
            if(!quitting&&background.Checked){e.Cancel=true;Hide();}
        };
        EnableUi();
        if(!fixture)tray.Visible=BuildPolicy.CanChange||silent||background.Checked;
    }
    internal void BeginSilent(){
        // Create the message handle without ever showing or minimizing a form.
        QueueInitialRead(RefreshLink);
    }
    internal void QueueInitialRead(Func<Task> refresh){
        var handle=Handle;
        BeginInvoke((Action)(async delegate{await refresh();}));
    }
    void SaveOptions(){
        if(binding||fixture)return;
        binding=true;
        try{
            if(autoExit.Checked&&!prefs.AutoCheckExit&&MessageBox.Show(this,
                "保留后将通过 "+SwitchTools.Sources+" 查询出口。服务会看到出口地址，结果仅显示在窗口内。是否启用？",
                "司南",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                autoExit.Checked=false;
            var next=new SwitchPrefs{CloseToTray=background.Checked,AutoKeepSaved=autoSave.Checked,AutoCheckExit=autoExit.Checked};
            if(BuildPolicy.CanChange)next.Save();
            if(!next.AutoCheckExit)CancelExits();
            prefs=next;
            tray.Visible=BuildPolicy.CanChange||background.Checked||!Visible;
        }catch{
            background.Checked=prefs.CloseToTray;autoSave.Checked=prefs.AutoKeepSaved;autoExit.Checked=prefs.AutoCheckExit;
            Message("偏好保存失败，已恢复原选项。",true);
        }finally{binding=false;}
    }
    void SyncStartup(){
        bool previous=binding;binding=true;
        try{startup.Checked=Startup.Enabled(startupStore,Application.ExecutablePath);startup.Enabled=true;}
        catch{startup.Checked=false;startup.Enabled=false;Message("无法读取当前用户的启动项。",true);}
        finally{binding=previous;}
    }
    void ChangeStartup(){
        if(binding||fixture||!BuildPolicy.CanChange||startupStore==null)return;
        try{
            var question=startup.Checked?"为当前用户启用登录后静默启动？将设置或替换 SinanSwitch 启动项。启动后仅在托盘显示，不自动切换。":
                "移除当前用户的 SinanSwitch 启动项？";
            if(MessageBox.Show(this,question,"司南",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                Startup.Set(startupStore,Application.ExecutablePath,startup.Checked);
        }catch{Message("启动项未能更新，请检查权限或启动路径。",true);}
        finally{SyncStartup();}
    }
    internal string TrayLabel {get{return trayState;}}
    internal void UpdateTray(bool pending){
        string label=pending?"待核对快照":state==null?"待核对网卡":
            matchedSlot==0?"主路由直连":matchedSlot==1?"小主机分流":"未匹配方案";
        if(label==trayState)return;
        Color color=pending?Red:state==null?Dim:matchedSlot==0?Green:matchedSlot==1?Amber:Dim;
        using(var bitmap=new Bitmap(32,32)){
            using(var g=Graphics.FromImage(bitmap)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawIcon(Icon,new Rectangle(0,0,32,32));
                using(var brush=new SolidBrush(color)){
                    g.FillEllipse(Brushes.Black,14,14,18,18);
                    g.FillEllipse(brush,16,16,14,14);
                }
            }
            var raw=bitmap.GetHicon();
            try{
                using(var borrowed=Icon.FromHandle(raw)){
                    var next=(Icon)borrowed.Clone();
                    try{tray.Icon=next;}catch{next.Dispose();throw;}
                    if(indicator!=null)indicator.Dispose();
                    indicator=next;
                }
            }finally{DestroyIcon(raw);}
        }
        tray.Text="司南 · "+label;
        trayState=label;
    }
    void OpenFromTray(){
        Show();WindowState=FormWindowState.Normal;Activate();
        tray.Visible=BuildPolicy.CanChange||background.Checked;
    }
    async Task ReviewSlot(int slot){
        if(busy||fixture||!BuildPolicy.CanChange)return;
        // PerformClick requires a visible parent. Use the same entry as the dashboard
        // so a tray action can stay in the tray throughout a successful switch.
        if(choose[slot].Enabled)await Start(slot);
        else{
            OpenFromTray();
            Message("所选方案已生效或暂不可切换，请核对网卡、方案及恢复快照。",true);
        }
    }
    async Task CheckExits(){
        if(busy||fixture||state==null||!exits.Enabled)return;
        if(MessageBox.Show(this,"经当前 IPv4 查询 "+SwitchTools.Sources+"？访问的服务会看到各自的出口 IP。结果仅显示在此窗口，不保存。","司南  /  测出口 IP",
            MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        busy=true;EnableUi();
        try{await ReadExits(state,false);}
        finally{busy=false;EnableUi();}
    }
    async void BackgroundExits(State expected){
        await ReadExits(expected,true);
    }
    async Task ReadExits(State expected,bool backgroundQuery){
        CancelExits();
        using(var request=new CancellationTokenSource()){
            activeExits=request;
            try{
                if(!backgroundQuery)Message("正在通过 HTTPS 查询两个站点看到的 IPv4 出口…");
                var results=await SwitchTools.CheckedExits(expected,request.Token,
                    abroad=>SwitchTools.Exit(expected.ip,abroad,request.Token),
                    ()=>ReadOnlyProbe.Read(0));
                if(IsDisposed||request.IsCancellationRequested)return;
                if(results==null){
                    if(!backgroundQuery)Message("网卡状态已变化，已丢弃本次出口结果。请刷新。",true);
                    return;
                }
                Message((backgroundQuery?"配置已保留 · ":"")+"国内站  "+results[0].Display+"      /      国际站  "+results[1].Display+
                    "\n"+(results.Any(r=>r.Previous!=null)?"已尝试备用站。":"")+"仅代表查询站点看到的出口，不代表所有应用。",
                    results.Any(r=>!r.Ok));
            }catch{
                if(!IsDisposed&&!request.IsCancellationRequested)Message(backgroundQuery?"配置已保留，未完成后台出口复查。":"出口检测未完成，请刷新后重试。",true);
            }finally{if(activeExits==request)activeExits=null;}
        }
    }
    void Review(){
        if(state==null||busy)return;
        var direct=Plan.Parse(gw[0].Text,dns[0].Text);
        var split=Plan.Parse(gw[1].Text,dns[1].Text);
        using(var preview=new Preview(state,direct,split))preview.ShowDialog(this);
    }
    void MatchProfiles(){
        if(path==null||choose[1]==null)return;
        matchedSlot=-1;
        path.Text="尚未匹配方案";
        path.ForeColor=Dim;
        bool ready=state!=null&&state.Problem()==null;
        bool pending=!fixture&&Vault.Exists("pending");
        for(int i=0;i<2;i++){
            bool same=false,valid=false;
            if(ready){
                try{
                    var plan=GetPlan(i);
                    valid=true;
                    same=state.Current().Same(plan);
                    if(same){
                        matchedSlot=matchedSlot<0?i:-1;
                        path.Text=matchedSlot<0?"两条方案相同，请核对":i==0?"当前方案   /   主路由直连":"当前方案   /   小主机分流";
                        path.ForeColor=matchedSlot<0?Dim:i==0?Green:Amber;
                    }
                }catch(InvalidOperationException){}
            }
            choose[i].Text=same?"当前配置":BuildPolicy.CanChange||fixture?"切换…":"开发保护已锁定";
            choose[i].Enabled=BuildPolicy.CanChange&&ready&&!same&&!busy&&valid&&!pending&&!fixture;
        }
        Try(()=>UpdateTray(pending));
    }
    void EnableUi(){
        bool known=state!=null&&!busy;
        bool eligible=known&&state.Problem()==null&&!fixture;
        reload.Enabled=!busy&&!fixture;
        traffic.Enabled=review.Enabled=linux.Enabled=known;
        background.Enabled=!busy&&!fixture;
        historyButton.Enabled=autoSave.Enabled=autoExit.Enabled=!fixture&&!busy&&BuildPolicy.CanChange;
        loadOld.Enabled=save.Enabled=eligible;
        exits.Enabled=BuildPolicy.CanChange&&eligible&&!Vault.Exists("pending");
        var pending=!fixture&&Vault.Exists("pending");
        MatchProfiles();
        foreach(var field in gw.Concat(dns))field.ReadOnly=!eligible;
        rescue.Enabled=!busy&&!fixture&&(pending||Vault.Exists("last"));
        restore.Enabled=BuildPolicy.CanChange&&eligible&&rescue.Enabled;
        if(BuildPolicy.CanChange&&known&&pending)Try(delegate{
            restore.Enabled=false;
            restore.Enabled=!ElevatedWorker.Running()&&SwitchTransaction.CanRepair(
                Vault.Load<Change>("pending").ForRecovery(ReadOnlyProbe.RecoveryIndex),state);
        });
    }
    bool warning;
    void Message(string text,bool warn=false){warning=warn;note.Text=text;note.ForeColor=warn?Red:Dim;}
    void Try(Action action){try{action();}catch(Exception ex){Message(ex.Message,true);}}
    internal void Fill(Profiles p){
        int i=0;
        foreach(var item in new[]{p.direct,p.split}){
            gw[i].Text=item.gateway;dns[i].Text=String.Join(" ",item.dns);i++;
        }
    }
    void Save(){
        var p=new Profiles{adapter=state.guid,direct=GetPlan(0),split=GetPlan(1)};
        if(p.direct.Same(p.split))throw new InvalidOperationException("两条方案完全相同，请检查");
        Vault.Save("profiles",p);Message("已加密保存在当前用户目录。网络配置未改变。");
    }
    Plan GetPlan(int i){
        var plan=Plan.Parse(gw[i].Text,dns[i].Text);
        state.Verify(plan);
        return plan;
    }
    void Import(){
        using(var picker=new OpenFileDialog()){
            picker.Title="选择旧版网络切换器的 app.cs · 仅读取地址常量";
            picker.Filter="旧版 C# 源文件|app.cs|C# 源文件|*.cs";
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp");
            if(Directory.Exists(dir))picker.InitialDirectory=dir;
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            if(new FileInfo(picker.FileName).Length>256000)throw new InvalidDataException("所选源码过大");
            var profile=Vault.Import(state,File.ReadAllText(picker.FileName));
            Fill(profile);
            Message("已从旧版导入两个网关，各自沿用原版单个 DNS。请核对后选择保存或预览。");
        }
    }
    internal void Display(State a){
        state=a;
        string reason=state.Problem();
        status.Text=reason==null?"   已核验静态 IPv4 网卡    /    可预览变更，尚未验证公网连通性":"   只读    /    "+reason;
        status.ForeColor=reason==null?Green:Amber;
        card.Text=a.name+"     ·     接口 "+a.index+"     ·     "+(a.manual?"静态 IPv4":"自动 / 其他");
        addr.Text="IPv4 地址     "+a.ip+"/"+a.prefix;
        net.Text="默认网关     "+String.Join("、",a.active.Select(x=>x.gateway));
        server.Text="IPv4 DNS      "+String.Join("   →   ",a.dns);
        v6.Text="IPv6 未托管     "+(a.v6Gateway.Length==0?"无默认路由":String.Join("、",a.v6Gateway))+
            "     DNS  "+(a.v6Dns.Length==0?"无":String.Join("、",a.v6Dns));
        if(!fixture&&startupStore!=null)SyncStartup();
        if(!fixture&&loaded!=state.guid){
            loaded=state.guid;
            foreach(var box in gw.Concat(dns))box.Clear();
            Try(delegate{
                var item=Vault.Load<Profiles>("profiles");
                if(item!=null&&item.adapter==a.guid)Fill(item);
                else if(BuildPolicy.CanChange&&item==null&&a.Problem()==null&&!Vault.Exists("pending")){
                    var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"_netapp","app.cs");
                    Fill(SwitchTools.Legacy(a,file));
                    Message("已识别旧切换器，两条方案仅在内存中。请核对地址后选择「加密保存两条方案」。");
                }else Message("首次使用可从旧版 app.cs 导入，或填写下方两条方案。导入与保存都不会修改网卡。");
            });
        }
        EnableUi();
    }
    async Task RefreshLink(){
        if(busy||fixture)return;
        CancelExits();
        busy=true; EnableUi();
        status.Text="   正在重新读取接口与路由…";
        try{
            string pendingGuid=null;
            bool pendingUnreadable=false;
            if(Vault.Exists("pending")){
                try{
                    var interrupted=Vault.Load<Change>("pending");
                    if(interrupted==null)throw new InvalidDataException();
                    interrupted.Validate();
                    pendingGuid=interrupted.before.guid;
                }catch{pendingUnreadable=true;}
            }
            var a=await Task.Run(()=>ReadOnlyProbe.Read(pendingGuid==null?0:ReadOnlyProbe.RecoveryIndex(pendingGuid)));
            Display(a);
            if(pendingUnreadable)Message("待处理快照无法读取，已保留并锁定新切换。当前显示本机只读网卡信息。",true);
            else Reconcile(a);
        }catch(Exception ex){
            state=null;
            status.Text="   "+ex.Message;
            status.ForeColor=Red;
            card.Text="未取得可验证的当前配置";
            addr.Text=net.Text=server.Text=v6.Text="";
        }finally{busy=false;EnableUi();}
    }
    void Reconcile(State a){
        if(!Vault.Exists("pending"))return;
        Change job;
        try{
            job=Vault.Load<Change>("pending");
            if(job==null)return;
            job.Validate();
        }catch{
            Message("待处理快照无法读取，已保留并锁定新切换。请打开离线救援核对。",true);
            return;
        }
        if(ElevatedWorker.Running()){
            Message("独立保护窗口仍在工作，请等它完成后刷新。",true);
            return;
        }
        var review=Recovery.Assess(job.ForRecovery(guid=>a.index),a,true);
        if(review==RecoveryState.Restored){
            if(BuildPolicy.CanChange)Vault.Clear("pending");
            Message("已核对原配置，与上次待处理的快照一致。");return;
        }
        if(review==RecoveryState.DnsConflict){
            Message("待处理快照的 DNS 与当前列表不一致，已锁定新切换。请打开离线救援并手动核对。",true);
            return;
        }
        if(review==RecoveryState.Ready){
            Message("发现未完成的变更，已核对同一网卡和快照。请打开离线救援查看原值与当前值。",true);
            return;
        }
        Message("检测到未完成的变更，已锁定新切换。请先核对快照并恢复，或手动恢复后刷新。",true);
    }
    void Evidence(){
        var snapshot=Vault.Load<Change>(Vault.Exists("pending")?"pending":"last");
        if(snapshot==null)return;
        var s=snapshot.before;
        var text="原接口    "+s.name+"    "+s.guid+"\nIPv4    "+s.ip+"/"+s.prefix+
            "\n原网关    "+s.Current().gateway+"    跃点 "+s.active[0].metric+
            "\n原 DNS    "+String.Join(" → ",s.dns)+"\n\n上次目标    "+snapshot.target.Describe()+
            "\n\n仅核对原接口。软件无法自动回退时，请在 Windows 网络适配器属性中核对上述静态 IPv4 配置。";
        MessageBox.Show(this,text,"离线救援 · 当前用户快照",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    async Task Start(int slot){
        if(!BuildPolicy.CanChange||busy||fixture||state==null)return;
        bool restoring=slot<0;
        bool pending=Vault.Exists("pending");
        bool repair=pending&&restoring;
        if(!repair&&state.Problem()!=null)return;
        if(!restoring&&pending)return;
        bool tracked=false,launched=false;
        State retained=null;
        var action=restoring?SwitchAction.Restore:slot==0?SwitchAction.Direct:SwitchAction.Split;
        // A refusal before submission is a cancellation. Once launched, require
        // an explicit safe result before downgrading the rescue warning.
        var outcome=SwitchOutcome.Cancelled;
        var elapsed=Stopwatch.StartNew();
        try{
            Plan dest;
            Change unresolved=null;
            if(repair){
                unresolved=Vault.Load<Change>("pending").ForRecovery(ReadOnlyProbe.RecoveryIndex);
                if(!SwitchTransaction.CanRepair(unresolved,state))
                    throw new InvalidOperationException("存在无关配置变更，不能覆盖。请核对离线快照。");
                dest=unresolved.before.Current();
            }else if(restoring){
                Change saved=Vault.Load<Change>(pending?"pending":"last");
                if(saved!=null)saved=saved.ForRecovery(ReadOnlyProbe.RecoveryIndex);
                if(saved==null||!saved.before.Bound(state)||!saved.before.V6Same(state)||
                   !saved.target.Same(state.Current())||state.active[0].metric!=saved.before.active[0].metric)
                    throw new InvalidOperationException("当前配置与已记录的变更不一致，已停止回退。请打开离线救援核对。");
                dest=saved.before.Current();
            }else dest=GetPlan(slot);
            using(var parent=Process.GetCurrentProcess()){
                var job=unresolved??new Change{before=state,target=dest,api=api,direct=slot==0||restoring&&SwitchTools.DirectTarget(dest,Plan.Parse(gw[0].Text,dns[0].Text))};
                job.owner=parent.Id;
                job.ownerStarted=parent.StartTime.ToUniversalTime().Ticks;
                job.Validate();
                if(repair&&MessageBox.Show(this,"即将请求管理员权限，仅恢复原网关和 DNS，不检查外网。\n"+dest.Describe(),
                    "核对离线修复",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK){
                    outcome=SwitchOutcome.Cancelled;return;
                }
                CancelExits();
                busy=true;EnableUi();
                Message("等待管理员确认及独立回退进程完成。请勿结束进程。");
                if(!repair){Vault.Save("pending",job,true);tracked=true;Try(()=>UpdateTray(true));}
                var psi=new ProcessStartInfo(Application.ExecutablePath,(repair?"--repair ":"--commit ")+Data.Encode(job)){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
                };
                int code;
                using(var child=Process.Start(psi)){
                    launched=true;outcome=SwitchOutcome.Rescue;
                    await Task.Run(()=>child.WaitForExit());
                    code=child.ExitCode;
                }
                if(code>=ElevatedWorker.EmergencyFlag&&code<=ElevatedWorker.EmergencyFlag+ElevatedWorker.Undone&&job.direct&&!repair){
                    code-=ElevatedWorker.EmergencyFlag;
                    action=SwitchAction.Emergency;
                }
                if(code==ElevatedWorker.Kept||code==ElevatedWorker.AutoKept){
                    var actual=await Task.Run(()=>ReadOnlyProbe.Read(state.index));
                    if(actual.Problem()!=null||!state.Bound(actual)||!state.V6Same(actual)||state.active[0].metric!=actual.active[0].metric||!dest.Same(actual.Current()))
                        throw new InvalidOperationException("主窗口复核失败，保留快照供核对。");
                    if(restoring)Vault.Clear(pending?"pending":"last");
                    else Vault.Save("last",job);
                    if(!repair){
                        Vault.Clear("pending");tracked=false;
                    }
                    outcome=code==ElevatedWorker.AutoKept?SwitchOutcome.AutoKept:SwitchOutcome.Kept;
                    retained=actual;
                    Message(restoring?"已回读并恢复原配置。":code==ElevatedWorker.AutoKept?"配置已保留（自动），可恢复上次配置。":"配置已保留，可恢复上次配置。");
                }else{
                    outcome=SwitchOutcome.Cancelled;
                    switch(code){
                        case ElevatedWorker.Unprotected:Message("开机保护未就绪，已停止切换。请检查任务计划程序及系统目录权限。",true);break;
                        case ElevatedWorker.Offline:outcome=SwitchOutcome.Offline;Message("切换前未通过 HTTPS 入口检测，未写入。",true);break;
                        case ElevatedWorker.Undone:
                        case ElevatedWorker.Restored:
                            outcome=code==ElevatedWorker.Undone?SwitchOutcome.Undone:SwitchOutcome.RolledBack;
                            Message("未保留此次变更，已回读原网关与 DNS。");break;
                        case ElevatedWorker.Cancelled:outcome=SwitchOutcome.Cancelled;Message("已取消，未写入。");break;
                        case ElevatedWorker.Rejected:Message("预检未通过，未提交配置。请刷新后重新核对。",true);break;
                        case ElevatedWorker.Busy:Message("另一项变更尚未结束。",true);break;
                        default:outcome=SwitchOutcome.Rescue;Message("未能确认操作结果，请核对离线快照。",true);tracked=false;break;
                    }
                }
                if(tracked){
                    Vault.Clear("pending");
                    tracked=false;
                }
            }
        }catch(Win32Exception ex){
            if(!launched&&ex.NativeErrorCode==1223)outcome=SwitchOutcome.Cancelled;
            Message(ex.NativeErrorCode==1223?"用户取消了提权，未提交。":"系统未能启动或完成操作。",true);}
        catch(Exception ex){Message(ex.Message,true);}
        finally{
            if(tracked&&!launched)Try(()=>{Vault.Clear("pending");tracked=false;});
            if(tracked)outcome=SwitchOutcome.Rescue;
            if(!history.Add(action,outcome,elapsed.ElapsedMilliseconds))note.Text+="  历史记录不可用。";
        }
        if(!Visible&&warning)OpenFromTray();
        if(busy){
            busy=false;
            if(retained==null)await RefreshLink();
            else{
                Display(retained);
                status.Text=repair?"   原配置已恢复，未检测公网连通性":"   配置已保留，已通过最终配置与 HTTPS 复核";
                if(!repair&&prefs.AutoCheckExit)BackgroundExits(retained);
            }
        }
    }
}
#endif
internal static class Program {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [STAThread] static int Main(string[] args){
        try{SetProcessDpiAwarenessContext((IntPtr)(-4));}catch(EntryPointNotFoundException){}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(BuildPolicy.CanChange&&args.Length==2&&(args[0]=="--commit"||args[0]=="--repair"))return ElevatedWorker.Execute(args[1],args[0]=="--repair");
#if ALLOW_CHANGE
        return NativeSwitchSession.Start(args);
#else
        if(args.Length!=0)return 1;
        using(var dashboard=new Dashboard())Application.Run(dashboard);
        return 0;
#endif
    }
}
#endif
}
