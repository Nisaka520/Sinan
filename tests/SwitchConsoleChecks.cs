#if SWITCH && DECKTEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    // Exercise the same event wiring without registering a shell icon on the desktop.
    sealed class TestTray:IDisposable {
        internal bool Visible,Disposed;
        internal string Text;
        internal System.Drawing.Icon Icon;
        internal ContextMenuStrip ContextMenuStrip;
        internal event MouseEventHandler MouseClick,MouseDoubleClick;
        internal event EventHandler BalloonTipClicked;
        internal void Click(MouseButtons button,int count=1){
            if(!Visible||Disposed)throw new Exception("unavailable tray");
            var handler=count==1?MouseClick:MouseDoubleClick;
            handler(this,new MouseEventArgs(button,count,0,0,0));
        }
        public void Dispose(){
            if(Visible||BalloonTipClicked==null)throw new Exception("tray disposal");
            Disposed=true;
        }
    }
    sealed class TestStartup:IStartupStore {
        public string value;
        public string Read(){return value;}
        public void Set(string command){value=command;}
    }
    int settingApprovals;
    bool wasVisible,approveFixture=true;
    int calls;
    async Task<int> SimulateCompanion(string arg){
        if(!switching||!inDialog||timer.Enabled||Visible||IsDisposed)throw new Exception("switch lifecycle");
        await Task.Delay(20);
        calls++;
        if(arg=="--switch-split"){
            new SwitchHistory(switchFolder).Add(SwitchAction.Split,SwitchOutcome.AutoKept,230);
            return SwitchCode.AutoKept;
        }
        if(arg=="--switch-restore")return SwitchCode.Undone;
        return SwitchCode.MissingProfiles;
    }
    // A background runner can request activation but cannot guarantee Windows grants focus.
    int activationRequests;
    new void Activate(){
        base.Activate();
        activationRequests++;
    }
    static void CheckTrayRestore(ConsoleHost form,bool small){
        form.Show();
        form.Close();
        if(form.Visible||form.IsDisposed||!form.tray.Visible||form.exiting)
            throw new Exception("close must hide");
        form.tray.Click(MouseButtons.Right);
        if(form.Visible)throw new Exception("right-click opened panel");
        bool activated=false;
        form.Activated+=delegate{activated=true;};
        int before=form.activationRequests;
        form.tray.Click(MouseButtons.Left);
        if(!form.Visible||form.compact!=small||form.WindowState!=FormWindowState.Normal)
            throw new Exception("single click visibility or mode");
        if(form.activationRequests!=before+1)throw new Exception("single click activation request");
        File.AppendAllText(Path.Combine("work","tray-focus.log"),(small?"compact":"full")+
            " visible, activation requested, Activated="+activated+", active="+(Form.ActiveForm==form)+Environment.NewLine);
        form.WindowState=FormWindowState.Minimized;
        form.tray.Click(MouseButtons.Left,2);
        if(form.WindowState!=FormWindowState.Normal||!form.Visible||form.compact!=small)
            throw new Exception("double click restore");
    }
    async Task TestTrayPreferences(){
        var web=view.CoreWebView2;
        await Expect("tray && pref.saved==='0|1|60' && prefsWire()===pref.saved");
        if(!minimize||!tray.Visible||tray.Icon==null||!tray.Text.Contains("主路由直连")||File.Exists(PreferenceFile))
            throw new Exception("missing tray default");
        using(var form=new ConsoleHost(true,switchFolder)){
            if(!form.minimize||!form.tray.Visible||form.ready)throw new Exception("early tray state");
            CheckTrayRestore(form,false);
            form.SetCompact(true);
            CheckTrayRestore(form,true);
            form.SetCompact(false);
            form.Close();
            form.tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(i=>i.Text=="完全退出").PerformClick();
            if(!form.IsDisposed||!form.tray.Disposed||form.tray.Visible)throw new Exception("explicit tray exit");
        }
        await web.ExecuteScriptAsync("act('page6');act('tray')");
        await Expect("!tray && prefsWire()==='0|0|60'");
        await web.ExecuteScriptAsync("act('pref:save')");
        await Expect("pref.saved==='0|0|60'");
        if(DeckPreferences.Read(PreferenceFile)!="0|0|60")throw new Exception("save opt out");
        await Dispatch("tray1");
        LoadPreferences();
        await Expect("!tray && pref.saved==='0|0|60'");
        if(minimize||!tray.Visible)throw new Exception("opt-out readback");
        using(var off=new ConsoleHost(true,switchFolder)){
            DeckPreferences.Write(off.PreferenceFile,null,"0|0|60");
            off.LoadPreferences();off.Show();off.Close();
            if(!off.IsDisposed)throw new Exception("disabled close must exit");
        }
        await web.ExecuteScriptAsync("act('pref:undo')");
        await Expect("tray && prefsWire()==='0|1|60' && pref.saved==='0|0|60'");
        await web.ExecuteScriptAsync("act('pref:save')");
        await Expect("pref.saved==='0|1|60'");
        LoadPreferences();
        if(!minimize||!tray.Visible)throw new Exception("restore saved default");
        File.WriteAllText(PreferenceFile,"invalid");
        LoadPreferences();
        await Expect("pref.locked && hide && tray && prefsWire()==='1|1|60'");
        await Dispatch("prefs|1|1|60");
        if(!minimize||!tray.Visible||File.ReadAllText(PreferenceFile)!="invalid")throw new Exception("malformed prefs");
        File.Delete(PreferenceFile);
        LoadPreferences();
        await Expect("!pref.locked && tray && !hide && pref.saved==='0|1|60'");
        await web.ExecuteScriptAsync("act('page0')");
    }
    async Task TestCompact(){
        var web=view.CoreWebView2;
        var original=Size;
        var minimum=MinimumSize;
        await Dispatch("compact|1|extra");await Dispatch("compact|01");
        if(compact||Size!=original)throw new Exception("invalid mode dispatch");
        await web.ExecuteScriptAsync("act('sw:compact')");
        await Expect("switchData.compactDefault===true && !compact");
        var area=Screen.FromControl(this).WorkingArea;
        var expected=FitWindow(area,fullScale,380,216,0);
        if(FitWindow(new System.Drawing.Rectangle(0,0,1280,800),1.25f,380,216,0)!=new System.Drawing.Size(475,270))
            throw new Exception("compact DPI");
        using(var first=new ConsoleHost(true,switchFolder)){
            if(!first.compact||first.Size!=expected||first.MinimumSize!=expected||first.Visible||!area.Contains(first.Bounds))
                throw new Exception("compact first layout");
            var items=first.tray.ContextMenuStrip.Items.Cast<ToolStripItem>();
            items.Single(i=>i.Text=="打开完整面板").PerformClick();
            if(!first.Visible||first.compact||first.MinimumSize!=minimum||first.Size!=original)throw new Exception("full tray");
            var custom=new System.Drawing.Size(Math.Min(area.Width,minimum.Width+17),Math.Min(area.Height,minimum.Height+11));
            first.Size=custom;
            first.Hide();
            items.Single(i=>i.Text=="打开小窗口").PerformClick();
            if(!first.Visible||!first.compact||first.Size!=expected||first.MaximumSize!=expected)throw new Exception("compact tray");
            first.SetCompact(false);
            if(first.Size!=custom||!first.MaximumSize.IsEmpty||first.MinimumSize!=minimum)throw new Exception("restore custom size");
            first.WindowState=FormWindowState.Maximized;
            first.SetCompact(true);
            if(first.WindowState!=FormWindowState.Normal||first.Size!=expected)throw new Exception("max to compact");
        }
        await web.ExecuteScriptAsync("act('compact')");
        await Expect("compact && document.body.classList.contains('compact') && document.querySelectorAll('.quickRoute').length===2");
        await Dispatch("max");
        if(!compact||Size!=expected||MinimumSize!=expected||!SwitchPrefs.Load(switchFolder).CompactWindow)
            throw new Exception("compact runtime size");
        await web.ExecuteScriptAsync("document.querySelector('.quickRoute.split').click()");
        await Expect("!switchBusy && switchMessage.includes('自动保留') && compact");
        if(calls!=1)throw new Exception("compact dispatch");
        await web.ExecuteScriptAsync("act('full')");
        await Expect("!compact && !switchData.compactDefault && !document.body.classList.contains('compact')");
        if(Size!=original||MinimumSize!=minimum||!MaximumSize.IsEmpty||SwitchPrefs.Load(switchFolder).CompactWindow)
            throw new Exception("full restore");
        calls=0;
        new SwitchHistory(switchFolder).Clear();
        await Dispatch("switch|read");
        await Expect("switchData.rows.length===0");
    }
    async Task TestIntegrated(){
        try{
            await Expect("canSwitch && state && switchData.autoKeep && switchData.startup===false");
            if(Visible||wasVisible||!silent)throw new Exception("unexpected visible window");
            await TestBackupAndUpdate("full");
            await TestTrayPreferences();
            await TestCompact();
            await Dispatch("switch|split|192.0.2.1");
            await Dispatch("openSwitcher");
            if(calls!=0)throw new Exception("switch argument injection");
            var web=view.CoreWebView2;
            await Expect("!exitBusy && !exitPair");
            approveFixture=false;
            int prompts=settingApprovals;
            await web.ExecuteScriptAsync("act('sw:locate')");
            await Expect("!exitBusy && exitPair?.[0].location==='示例地区' && exitPair[0].isp==='示例网络'");
            await Expect("exitPair[0].ms===180 && exitPair[1].ms===420 && exitPair[1].host==='ipwho.is' && Object.keys(exitPair[0]).sort().join(',')==='address,failure,host,isp,location,ms'");
            if(settingApprovals!=prompts)throw new Exception("manual locate prompted");
            await Dispatch("switch|exit1");
            if(settingApprovals!=prompts+1||SwitchPrefs.Load(switchFolder).AutoCheckExit)throw new Exception("automatic query bypassed approval");
            approveFixture=true;
            await web.ExecuteScriptAsync("act('sw:split')");
            await Expect("!switchBusy && switchMessage.includes('自动保留') && switchData.rows.length===1");
            if(calls!=1||!timer.Enabled||inDialog)throw new Exception("refresh and resume");
            await web.ExecuteScriptAsync("act('sw:history')");
            await Expect("page===3 && document.querySelector('.switchBook').textContent.includes('自动保留')");
            approveFixture=false;
            await Dispatch("switch|clear");
            if(new SwitchHistory(switchFolder).Read().Count!=1)throw new Exception("clear without approval");
            approveFixture=true;
            await Dispatch("switch|clear");
            await Expect("switchData.rows.length===0");
            await web.ExecuteScriptAsync("act('page6');act('sw:keep')");
            await Expect("switchData.autoKeep===false");
            await Expect("switchData.advanced===false && !showPlanning()");
            if(AdvancedNavigation()!=false||File.Exists(AdvancedFile))throw new Exception("fresh nav default");
            await web.ExecuteScriptAsync("act('sw:advanced')");
            await Expect("switchData.advanced===true && showPlanning()");
            if(AdvancedNavigation()!=true||File.ReadAllBytes(AdvancedFile).Single()!=1)throw new Exception("nav persistence");
            await Dispatch("switch|read");
            await Expect("switchData.advanced===true");
            await Dispatch("switch|advanced0");
            await Expect("switchData.advanced===false");
            if(AdvancedNavigation()!=false||File.ReadAllBytes(AdvancedFile).Single()!=0)throw new Exception("nav off");
            foreach(var bytes in new[]{new byte[0],new byte[]{0,1},new byte[]{2}}){
                File.WriteAllBytes(AdvancedFile,bytes);
                await Dispatch("switch|read");
                await Expect("switchData.advanced===null && !showPlanning() && document.querySelector('[data-act=\"sw:advanced\"]').disabled");
                if(AdvancedNavigation()!=null||!File.ReadAllBytes(AdvancedFile).SequenceEqual(bytes))throw new Exception("corrupt nav");
                try{WriteFlag(AdvancedFile,false,true);throw new Exception("corrupt nav saved");}catch(InvalidDataException){}
                if(!File.ReadAllBytes(AdvancedFile).SequenceEqual(bytes))throw new Exception("corrupt nav replaced");
            }
            File.Delete(AdvancedFile);
            await Dispatch("switch|read");
            await Expect("switchData.advanced===false");
            await Expect("switchData.quietPath===true");
            await web.ExecuteScriptAsync("act('sw:quiet')");
            await Expect("switchData.quietPath===false");
            if(QuietPath()!=false)throw new Exception("strict reminder persistence");
            await Dispatch("switch|read");
            await Expect("switchData.quietPath===false");
            await Dispatch("switch|quiet1");
            await Expect("switchData.quietPath===true");
            File.WriteAllBytes(PathAlertFile,new byte[]{2});
            await Dispatch("switch|read");
            await Expect("switchData.quietPath===null");
            if(File.ReadAllBytes(PathAlertFile)[0]!=2)throw new Exception("invalid preference changed");
            if(File.Exists(PathAlertFile))File.Delete(PathAlertFile);
            await Dispatch("switch|exit1");await Dispatch("switch|startup1");
            await Expect("switchData.autoExit && switchData.startup");
            var prefs=SwitchPrefs.Load(switchFolder);
            if(prefs.AutoKeepSaved||!prefs.AutoCheckExit||startupStore.Read()!="\""+startupPath+"\" --tray")
                throw new Exception("preference readback");
            await Dispatch("switch|startup0");
            if(startupStore.Read()!=null)throw new Exception("startup disable");
            tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(i=>i.Text=="主路由直连…").PerformClick();
            await Expect("switchMessage.includes('管理方案') && !switchBusy");
            await Dispatch("switch|restore");
            await Expect("switchMessage.includes('已撤销') && !switchBusy");
            if(calls!=3||wasVisible)throw new Exception("tray action count");
            File.WriteAllText(Path.Combine("work","integrated.log"),
                "PASS locate no prompt, six exit fields, auto query approval required\r\nPASS advanced nav default, on/off reload, invalid value and size, preservation\r\nPASS tray defaults before ready, full and compact hide, left activation request, right menu, double click, complete exit, opt-out reload, restore and corrupt fallback\r\nPASS compact startup, DPI, tray, maximize, custom size, persistence, strict dispatch, direct bridge\r\nPASS silent WebView, strict dispatch, mock direct/split/restore, timer resume, feedback, history, clear confirmation, preferences, quiet/strict path alerts, corrupt preference isolation, fake startup, tray exit requested");
            Environment.ExitCode=0;
            // Return from the WebView2 callback before processing a native tray click.
            BeginInvoke((Action)delegate{
                tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(i=>i.Text=="完全退出").PerformClick();
            });
        }finally{
            if(File.Exists(AdvancedFile))File.Delete(AdvancedFile);
            if(File.Exists(PathAlertFile))File.Delete(PathAlertFile);
            if(Directory.Exists(switchFolder)){
                File.Delete(Path.Combine(switchFolder,"prefs.v1"));
                new SwitchHistory(switchFolder).Clear();
                Directory.Delete(switchFolder);
            }
        }
    }
}
}
#endif
