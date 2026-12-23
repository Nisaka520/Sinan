#if SWITCH
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    // Only a reviewed, fixed sibling binary may perform a switch. No address, file
    // path, or elevation request is accepted from WebView.
    static FileStream LockedCompanion(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("switch.sha256"))
            using(var reader=new StreamReader(input))
            using(var sha=SHA256.Create()){
                var expected=reader.ReadToEnd().Trim();
                if(BitConverter.ToString(sha.ComputeHash(locked)).Replace("-","")!=expected)
                    throw new InvalidDataException();
            }
            return locked;
        }catch{locked.Dispose();throw;}
    }
    bool switching,hasPending,exitConsent;
    CancellationTokenSource exitRequest;
#if DECKTEST
    readonly string switchFolder=Path.GetFullPath(Path.Combine("work","switch-test-"+Guid.NewGuid().ToString("N")));
    readonly IStartupStore startupStore=new TestStartup();
    const string startupPath=@"C:\Fixture\RouteDeck.Console.exe";
#else
    readonly string switchFolder=null;
    readonly IStartupStore startupStore=new RunKeyStore();
    readonly string startupPath=Application.ExecutablePath;
#endif
    void SwitchStatus(){
        var prefs=SwitchPrefs.Load(switchFolder);
        var history=new SwitchHistory(switchFolder);
        var rows=history.Read().OrderByDescending(r=>r.Utc).Select(r=>new{
            when=Ms(r.Utc),action=r.ActionText,result=r.ResultText,ms=r.Milliseconds,summary=r.Summary
        }).ToArray();
        bool? startup=null;
        try{startup=Startup.Enabled(startupStore,startupPath);}catch{}
        Emit(new{kind="switchStatus",compact,compactDefault=prefs.CompactWindow,quietPath=QuietPath(),advanced=AdvancedNavigation(),autoKeep=prefs.AutoKeepSaved,autoExit=prefs.AutoCheckExit,startup,rows,damaged=history.Damaged});
        UpdateWatchTray();
    }
    bool ApproveSwitchSetting(string text){
#if DECKTEST
        return approveFixture;
#else
        return Ask(text,"司南网络管理中心");
#endif
    }
    async Task SwitchDispatch(string command){
        if(command=="switch|direct"){await RunSwitch(0);return;}
        if(command=="switch|split"){await RunSwitch(1);return;}
        if(command=="switch|restore"){await RunSwitch(2);return;}
        if(loading||switching)return;
        inDialog=true;
        try{
            var prefs=SwitchPrefs.Load(switchFolder);
            switch(command){
                case "switch|read":break;
                case "switch|locate":
                    if(state==null||state.Problem()!=null||hasPending||exitRequest!=null)return;
                    if(!exitConsent&&!ApproveSwitchSetting("查询当前出口与定位？将访问 "+SwitchTools.Sources+"。这些站点可看到出口地址。本次会话手动查询不再重复确认，不会定时查询。"))return;
                    exitConsent=true;
                    StartExitQuery(state,revision);return;
                case "switch|clear":
                    if(ApproveSwitchSetting("清空本机最近 50 条切换历史？清空后无法撤销，救援快照不受影响。")){
                        new SwitchHistory(switchFolder).Clear();
                        Emit(new{kind="switchNotice",text="切换历史已清空"});
                    }
                    break;
                case "switch|startup1":case "switch|startup0":
                    bool enable=command=="switch|startup1";
                    if(ApproveSwitchSetting(enable?"为当前用户设置或替换司南登录启动项？登录后仅在托盘启动网络管理中心，不切换线路。":"移除当前用户的司南网络管理中心启动项？"))
                        Startup.Set(startupStore,startupPath,enable);
                    break;
                case "switch|compact1":case "switch|compact0":
                    prefs.CompactWindow=command=="switch|compact1";prefs.Save(switchFolder);break;
                case "switch|advanced1":case "switch|advanced0":
                    WriteFlag(AdvancedFile,false,command=="switch|advanced1");break;
                case "switch|quiet1":case "switch|quiet0":
                    SaveQuietPath(command=="switch|quiet1");break;
                case "switch|keep1":case "switch|keep0":
                    prefs.AutoKeepSaved=command=="switch|keep1";prefs.Save(switchFolder);break;
                case "switch|exit1":case "switch|exit0":
                    bool check=command=="switch|exit1";
                    if(check&&!ApproveSwitchSetting("保留后后台查询 "+SwitchTools.Sources+"？站点会看到出口地址，结果只在本窗口显示。"))break;
                    prefs.AutoCheckExit=check;prefs.Save(switchFolder);
                    if(!check)CancelExitQuery();
                    break;
                default:return;
            }
        }catch{Error("未能更新切换设置或历史，请检查目录权限和启动路径。");}
        finally{inDialog=false;SwitchStatus();}
    }
    static string SwitchReport(int code,int slot){
        switch(code){
            case SwitchCode.Kept:return slot==2?"已恢复上次配置":"配置已保留";
            case SwitchCode.AutoKept:return slot==2?"已自动保留恢复后的配置":"检测通过，配置已自动保留";
            case SwitchCode.Undone:return "已撤销，原配置已恢复";
            case SwitchCode.RolledBack:return "检测未通过或超时，已自动回退";
            case SwitchCode.Cancelled:return "已取消，未提交";
            case SwitchCode.Busy:return "其他网络操作仍在进行，请稍后重试";
            case SwitchCode.Offline:return "原线路检测失败，未执行切换";
            case SwitchCode.MissingProfiles:return "请先在「本机路径 → 管理方案」中保存两条常用方案";
            case SwitchCode.Adapter:return "请刷新并核对静态网卡，再到「本机路径 → 管理方案」检查方案";
            case SwitchCode.Already:return "当前配置已生效";
            case SwitchCode.NoSnapshot:return "没有可恢复的快照";
            case SwitchCode.Reconciled:return "原配置已恢复，待处理快照已核销";
            case SwitchCode.Pending:return "有待处理快照，请先恢复或核对原配置";
            case SwitchCode.Unprotected:return "系统恢复保护未就绪，已停止切换";
            case SwitchCode.Rejected:return "方案或网卡核验未通过，请刷新后重试";
            default:return "结果未确认，请核对快照，必要时使用独立离线救援";
        }
    }
    async Task RunSwitch(int slot){
        if(inDialog||switching||!ready||IsDisposed)return;
        if(loading||probing||observing||GatewayReading||localReading){
            SwitchFeedback("正在核对网络，请稍后再切换",false);return;
        }
        bool started=false,watched=localPeriod!=0||gatewayPeriod!=0;
        string report="执行组件缺失、校验不符或无法启动，请重新完整解压。";
        int code=SwitchCode.Rescue;
        switching=inDialog=true;
        try{
            var argument=SwitchCode.Argument(slot);
            CancelExitQuery();
            Emit(new{kind="switchBusy"});
            timer.Stop();
#if DECKTEST
            started=true;
            code=await SimulateCompanion(argument);
#else
            var file=Path.Combine(Application.StartupPath,"Sinan.Switch.exe");
            using(var locked=LockedCompanion(file)){
                var start=new ProcessStartInfo(file,argument){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Application.StartupPath
                };
                using(var child=Process.Start(start)){
                    started=true;
                    await Task.Run(()=>child.WaitForExit());
                    code=child.ExitCode;
                }
            }
#endif
            report=SwitchReport(code,slot);
        }catch{if(started)report=SwitchReport(SwitchCode.Rescue,slot);}
        try{
            if(started&&!IsDisposed){
                await RefreshData(true);
                if(watched&&localPeriod==0&&gatewayPeriod==0)report+="。路径已变化，监测需重新核对基准";
            }
        }catch{report+="。刷新失败，请手动核对";code=SwitchCode.Rescue;}
        finally{
            switching=inDialog=false;
            if(!IsDisposed){
                if(state!=null)timer.Start();
                bool retained=code==SwitchCode.Kept||code==SwitchCode.AutoKept;
                SwitchFeedback(report,retained||code==SwitchCode.Reconciled);
                if(retained&&slot!=2&&state!=null&&state.Problem()==null&&SwitchPrefs.Load(switchFolder).AutoCheckExit)
                    StartExitQuery(state,revision);
            }
        }
    }
    void SwitchFeedback(string text,bool ok){
        Emit(new{kind="switchResult",text,ok});
#if !DECKTEST
        if(!Visible||WindowState==FormWindowState.Minimized)
            try{tray.ShowBalloonTip(5000,"司南网络管理中心",text,ToolTipIcon.Info);}catch{}
#endif
    }
    void CancelExitQuery(){
        var previous=exitRequest;exitRequest=null;
        if(previous!=null){previous.Cancel();Emit(new{kind="exitBusy",busy=false});}
    }
    static object ExitView(SwitchTools.ExitResult x){
        return new{address=x.Address,location=x.Location,isp=x.Isp,failure=x.Failure};
    }
    async void StartExitQuery(State expected,int generation){
        if(exitRequest!=null)return;
        using(var request=new CancellationTokenSource()){
            exitRequest=request;
            try{
                Emit(new{kind="exitBusy",busy=true});
#if DECKTEST
                await Task.Delay(20);
                var results=new[]{new SwitchTools.ExitResult("fixture","192.0.2.12",null,null,"示例地区","示例网络"),
                    new SwitchTools.ExitResult("fixture","203.0.113.12",null,null,"日本 · 东京","Example Transit")};
#else
                var results=await SwitchTools.CheckedExits(expected,request.Token,
                    abroad=>SwitchTools.Exit(expected.ip,abroad,request.Token),()=>ReadOnlyProbe.Read(0));
#endif
                if(IsDisposed||generation!=revision||exitRequest!=request)return;
                if(results==null)Emit(new{kind="switchNotice",text="当前配置已改变，请刷新后重新查询"});
                else Emit(new{kind="switchExits",revision=generation,domestic=ExitView(results[0]),international=ExitView(results[1])});
            }catch{
                if(!IsDisposed&&exitRequest==request)Emit(new{kind="switchNotice",text="出口查询未完成，请刷新配置后重试"});
            }finally{
                if(exitRequest==request){
                    exitRequest=null;
                    if(!IsDisposed)Emit(new{kind="exitBusy",busy=false});
                }
            }
        }
    }
}
}
#endif
