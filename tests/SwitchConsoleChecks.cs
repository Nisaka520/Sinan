#if SWITCH && DECKTEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    sealed class TestStartup:IStartupStore {
        public string value;
        public string Read(){return value;}
        public void Set(string command){value=command;}
    }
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
    async Task TestIntegrated(){
        try{
            await Expect("canSwitch && state && switchData.autoKeep && switchData.startup===false");
            if(Visible||wasVisible||!silent)throw new Exception("unexpected visible window");
            await Dispatch("switch|split|192.0.2.1");
            await Dispatch("openSwitcher");
            if(calls!=0)throw new Exception("switch argument injection");
            var web=view.CoreWebView2;
            await Expect("!exitBusy && !exitPair");
            await web.ExecuteScriptAsync("act('sw:locate')");
            await Expect("!exitBusy && exitPair?.[0].location==='示例地区' && exitPair[0].isp==='示例网络'");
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
            File.Delete(PathAlertFile);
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
                "PASS silent WebView, strict dispatch, mock direct/split/restore, timer resume, feedback, history, clear confirmation, preferences, quiet/strict path alerts, corrupt preference isolation, fake startup, tray exit requested");
            Environment.ExitCode=0;
            // Return from the WebView2 callback before processing a native tray click.
            BeginInvoke((Action)delegate{
                tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(i=>i.Text=="完全退出").PerformClick();
            });
        }finally{
            File.Delete(PathAlertFile);
            File.Delete(Path.Combine(switchFolder,"prefs.v1"));
            new SwitchHistory(switchFolder).Clear();
            if(Directory.Exists(switchFolder))Directory.Delete(switchFolder);
        }
    }
}
}
#endif
