#if SWITCH
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    // Only a reviewed, fixed sibling binary can be opened. No address, file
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
    async Task OpenSwitcher(int slot){
        if(inDialog||!ready||IsDisposed)return;
        RestoreWindow();
        if(loading||probing||observing||GatewayReading||localReading){
            Error("正在读取网络，请稍后再打开切换器。");return;
        }
        inDialog=true;
        bool launched=false;
        try{
            var file=Path.Combine(Application.StartupPath,"Sinan.Switch.exe");
            using(var locked=LockedCompanion(file)){
                if((localPeriod!=0||gatewayPeriod!=0)&&
                    !Ask("打开网络切换器会停止本机与网关监测。关闭切换器后将刷新网卡，监测需手动重新开启。继续吗？","司南  /  打开切换器"))return;
                StopAllWatches();
                var start=new ProcessStartInfo(file,slot==0?"--review-direct":slot==1?"--review-split":""){
                    UseShellExecute=false,WorkingDirectory=Application.StartupPath
                };
                using(var child=Process.Start(start)){
                    launched=true;
                    tray.Visible=false;
                    Hide();
                    await Task.Run(()=>child.WaitForExit());
                }
            }
        }catch{Error("切换器缺失、校验不符或无法启动。请重新完整解压切换版。");}
        finally{
            inDialog=false;
            if(launched&&!IsDisposed){
                tray.Visible=minimize;
                RestoreWindow();
            }
        }
        if(launched&&!IsDisposed)await RefreshData();
    }
}
}
#endif
