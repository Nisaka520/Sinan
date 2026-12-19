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
#if DECK || ALLOW_CHANGE
[assembly: AssemblyVersion("0.36.1.0")]
#else
[assembly: AssemblyVersion("0.6.0.0")]
#endif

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
    readonly CheckBox background=new CheckBox();
    readonly bool fixture;
    bool busy;
    string loaded;
    public Dashboard(bool demo=false,int reviewSlot=-1):base(BuildPolicy.CanChange?"司南 Sinan    /    网络切换器 · 本地测试":"司南 Sinan Live    /    Windows 实机版",886,625){
        fixture=demo;
        LabelAt(BuildPolicy.CanChange?"司南   网络切换器   0.36.1":"司南   Sinan Live",26,16,340,38,17,White,true);
        LabelAt(demo?"离线样本  /  禁止提交":BuildPolicy.CanChange?"本地测试  /  实机变更需确认":"开发保护已锁定  /  禁止改网",373,20,246,32,10,Amber,true);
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
            choose[i]=ActionAt("预览并切换…",721,y-2,138,35,i==0?Green:Amber);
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
        background.Text="关闭到托盘 · 本次有效";
        background.ForeColor=Dim;
        background.Enabled=!fixture;
        Place(background,649,577,212,34);
        if(fixture){background.Visible=false;LabelAt("托盘选项仅在实机版可用",649,577,212,34,9,Dim);}
        tray.Icon=Icon;
        tray.Text="Sinan Live · 实机";
        tray.DoubleClick+=delegate{OpenFromTray();};
        var menu=new ContextMenuStrip();
        menu.Items.Add("打开实机版",null,delegate{OpenFromTray();});
        menu.Items.Add("刷新网卡信息",null,async delegate{OpenFromTray();await RefreshLink();});
        if(BuildPolicy.CanChange){
            menu.Items.Add("主路由直连…",null,delegate{OpenFromTray();ReviewSlot(0);});
            menu.Items.Add("小主机分流…",null,delegate{OpenFromTray();ReviewSlot(1);});
        }
        if(BuildPolicy.CanChange)menu.Items.Add("测出口 IP…",null,async delegate{OpenFromTray();await CheckExits();});
        menu.Items.Add("退出",null,delegate{if(!busy){background.Checked=false;Close();}else OpenFromTray();});
        tray.ContextMenuStrip=menu;
        background.CheckedChanged+=delegate{tray.Visible=background.Checked;};
        FormClosed+=delegate{tray.Visible=false;tray.Dispose();menu.Dispose();};
        save.Click+=delegate{Try(Save);};
        loadOld.Click+=delegate{Try(Import);};
        restore.Click+=async delegate{await Start(-1);};
        rescue.Click+=delegate{Try(Evidence);};
        reload.Click+=async delegate{await RefreshLink();};
        Shown+=async delegate{
            if(fixture)return;
            await RefreshLink();
            if(!IsDisposed&&reviewSlot>=0)ReviewSlot(reviewSlot);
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
            if(background.Checked){e.Cancel=true;Hide();}
        };
        EnableUi();
    }
    void OpenFromTray(){
        Show();WindowState=FormWindowState.Normal;Activate();
    }
    void ReviewSlot(int slot){
        if(busy||fixture||!BuildPolicy.CanChange)return;
        if(choose[slot].Enabled)choose[slot].PerformClick();
        else Message("所选方案已生效或暂不可切换，请核对网卡、方案及恢复快照。",true);
    }
    async Task CheckExits(){
        if(busy||fixture||state==null||!exits.Enabled)return;
        if(MessageBox.Show(this,"经当前 IPv4 查询 "+SwitchTools.Sources+"？访问的服务会看到各自的出口 IP。结果仅显示在此窗口，不保存。","司南  /  测出口 IP",
            MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        busy=true;EnableUi();
        try{await ReadExits(state);}
        catch{Message("出口检测未完成，请刷新后重试。",true);}
        finally{busy=false;EnableUi();}
    }
    async Task ReadExits(State expected){
        Message("正在通过 HTTPS 查询两个站点看到的 IPv4 出口…");
        var ip=expected.ip;
        var results=await Task.WhenAll(SwitchTools.Exit(ip,false),SwitchTools.Exit(ip,true));
        var actual=await Task.Run(()=>ReadOnlyProbe.Read(0));
        if(!expected.Same(actual)){Message("网卡状态已变化，已丢弃本次出口结果。请刷新。",true);return;}
        Message("国内站  "+results[0].Display+"      /      国际站  "+results[1].Display+
                "\n"+(results.Any(r=>r.Previous!=null)?"已尝试备用站。":"")+"仅代表查询站点看到的出口，不代表所有应用。",
                results.Any(r=>!r.Ok));
    }
    void Review(){
        if(state==null||busy)return;
        var direct=Plan.Parse(gw[0].Text,dns[0].Text);
        var split=Plan.Parse(gw[1].Text,dns[1].Text);
        using(var preview=new Preview(state,direct,split))preview.ShowDialog(this);
    }
    void MatchProfiles(){
        if(path==null||choose[1]==null)return;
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
                        path.Text=i==0?"当前方案   /   主路由直连":"当前方案   /   小主机分流";
                        path.ForeColor=i==0?Green:Amber;
                    }
                }catch(InvalidOperationException){}
            }
            choose[i].Text=same?"当前配置":BuildPolicy.CanChange?"预览并切换…":"开发保护已锁定";
            choose[i].Enabled=BuildPolicy.CanChange&&ready&&!same&&!busy&&valid&&!pending&&!fixture;
        }
    }
    void EnableUi(){
        bool known=state!=null&&!busy;
        bool eligible=known&&state.Problem()==null&&!fixture;
        reload.Enabled=!busy&&!fixture;
        traffic.Enabled=review.Enabled=linux.Enabled=known;
        background.Enabled=!busy&&!fixture;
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
    void Message(string text,bool warn=false){note.Text=text;note.ForeColor=warn?Red:Dim;}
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
        v6.Text="IPv6 未托管     "+(a.v6Gateway.Length==0?"无默认路由":String.Join("、",a.v6Gateway));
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
                var warning=job.direct?"直连可能中断 ChatGPT、Codex 和代理连接。只检查国内连通性。":"分流将检查国内站点与 "+Health.Host(job.api)+"。";
                if(MessageBox.Show(this,"即将请求管理员权限并修改网关及 DNS。新切换必须先启动临时系统恢复任务。\n"+
                    (repair?"只恢复原配置，不检查外网。":warning+"\n保留后自动查询 "+SwitchTools.Sources+" 的出口 IP。")+"\n\n"+
                    state.name+"   /   IPv4\n当前网关与 DNS   "+String.Join("、",state.active.Select(x=>x.gateway))+"   /   "+String.Join(" → ",state.dns)+"\n目标网关与 DNS   "+dest.Describe(),
                    restoring?"核对实机恢复":"核对实机切换",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                busy=true;EnableUi();
                Message("等待管理员确认及独立回退进程完成。请勿结束进程。");
                if(!repair){Vault.Save("pending",job,true);tracked=true;}
                var psi=new ProcessStartInfo(Application.ExecutablePath,(repair?"--repair ":"--commit ")+Data.Encode(job)){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
                };
                int code;
                using(var child=Process.Start(psi)){
                    launched=true;
                    await Task.Run(()=>child.WaitForExit());
                    code=child.ExitCode;
                }
                if(code==ElevatedWorker.Kept){
                    var actual=await Task.Run(()=>ReadOnlyProbe.Read(state.index));
                    if(actual.Problem()!=null||!state.Bound(actual)||!state.V6Same(actual)||!dest.Same(actual.Current()))
                        throw new InvalidOperationException("主窗口复核失败，保留快照供核对。");
                    if(restoring)Vault.Clear(pending?"pending":"last");
                    else Vault.Save("last",job);
                    Message(restoring?"已回读并恢复原配置。":"配置已保留，可用右下方按钮回退。");
                    if(!repair){
                        Vault.Clear("pending");
                        tracked=false;
                        try{await ReadExits(actual);}catch{Message("配置已保留，未完成出口复查。",true);}
                    }
                }else if(code==ElevatedWorker.Unprotected)Message("开机保护未就绪，已停止切换。请检查任务计划程序及系统目录权限。",true);
                else if(code==ElevatedWorker.Offline)Message("切换前未通过 HTTPS 入口检测，未写入。",true);
                else if(code==ElevatedWorker.Restored)Message("未保留此次变更，已回读原网关与 DNS。");
                else if(code==ElevatedWorker.Cancelled)Message("已取消，未写入。");
                else if(code==ElevatedWorker.Rejected)Message("预检未通过，未提交配置。请刷新后重新核对。",true);
                else if(code==ElevatedWorker.Busy)Message("另一项变更尚未结束。",true);
                else{Message("未能确认操作结果，请核对离线快照。",true);tracked=false;}
                if(tracked)Vault.Clear("pending");
            }
        }catch(Win32Exception ex){Message(ex.NativeErrorCode==1223?"用户取消了提权，未提交。":"系统未能启动或完成操作。",true);}
        catch(Exception ex){Message(ex.Message,true);}
        finally{
            if(tracked&&!launched)Try(()=>Vault.Clear("pending"));
        }
        if(busy){busy=false;await RefreshLink();}
    }
}
internal static class Program {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [STAThread] static int Main(string[] args){
        try{SetProcessDpiAwarenessContext((IntPtr)(-4));}catch(EntryPointNotFoundException){}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(BuildPolicy.CanChange&&args.Length==2&&(args[0]=="--commit"||args[0]=="--repair"))return ElevatedWorker.Execute(args[1],args[0]=="--repair");
        int slot=SwitchTools.Shortcut(args);
        if(slot==-2||(slot>=0&&!BuildPolicy.CanChange))return 1;
        bool first;
        using(var gate=new Mutex(true,@"Local\RouteDeck.Live.Dashboard.v1",out first)){
            if(!first){MessageBox.Show("实机版已运行，请切换到已有窗口。","司南");return 1;}
            Application.Run(new Dashboard(false,slot));
        }
        return 0;
    }
}
#endif
}
