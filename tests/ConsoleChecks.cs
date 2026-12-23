using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace RouteDeckLive {
internal static class Fake {
    internal static State Fixture(){
        var route=new Route{gateway="192.0.2.1",metric=1};
        return new State{name="以太网 2",guid="8a4c2b10-9f11-4e2a-9b01-000000008f3a",index=8,ip="192.0.2.57",prefix=24,
          addressCount=1,manual=true,hardware=true,staticDns=true,connected=true,registration="primary",active=new[]{route},
          saved=new[]{route},dns=new[]{"192.0.2.1"},v6Dns=new[]{"2001:db8::1"},v6Gateway=new[]{"fe80::1"}};
    }
}
internal sealed partial class ConsoleHost {
    async Task Expect(string expression){
        for(int n=0;n<320;n++){
            if(await view.CoreWebView2.ExecuteScriptAsync("!!("+expression+")")=="true")return;
            await Task.Delay(90);
        }
        throw new Exception("missing: "+expression);
    }
    async Task TestHost(){
        var core=view.CoreWebView2;
#if DECKREAD
        await Expect("state && state.ip && state.index>0 && !loading && !demo && samples.length>0 && $('rate0').innerText!=='—'");
        await core.ExecuteScriptAsync("act('hide');act('page1')");
        await Expect("hide && !document.body.innerText.includes(state.ip) && !!$('diagram')");
        await core.ExecuteScriptAsync("act('page2')");
        await Expect("samples.length>1 && !!$('stats') && $('stats').innerText.includes('峰值')");
        await core.ExecuteScriptAsync("act('page9');act('insight:report')");
        await Expect("insightUI.report.source==='desktop' && insightUI.report.checks.length===12 && !$('insightJSON').innerText.includes(state.ip) && !watch.gateway.active && !watch.local.active");
        File.WriteAllText(Path.Combine("work","console-read.log"),"PASS real read-only renderer, display masking, live counters and local Insight preview");
#else
        await Expect("!demo && state && plans[1] && which()===0 && !loading");
        await TestBackupAndUpdate("readonly");
        TestCatalog();
        TestInsightReport();
        TestPolicyTrial();
        TestAppRoutes();
        TestCoverageLocal();
        TestTraffic();
        TestProxySnapshot();
        CloudChecks.Run();
        await CheckHealthWatch();
        await CheckProxyPanel();
        await CheckCoveragePanel();
        await CheckInsights();
        await CheckTrialPanel();
        await TestAssetPage();
        await TestSafetyFeatures();
        await TestSettings();
        await core.ExecuteScriptAsync("act('preview1')");
        await Expect("document.querySelectorAll('.stepGrid p').length>=7");
        await core.ExecuteScriptAsync("$('separate').click()");
        await Expect("$('fault').options.length===6");
        await core.ExecuteScriptAsync("$('fault').value=2; runTrial()");
        await Expect("document.querySelectorAll('.stepGrid div:first-child p').length===2");
        await core.ExecuteScriptAsync("act('dismiss'); act('edit'); $('dns1').value='192.0.2.50';act('save')");
        await Expect("!$('modal').open && plans[1].dns.length===1 && revision===2");
        await core.ExecuteScriptAsync("act('rescue');act('evidence')");
        await Expect("$('evidence').innerText.includes('192.0.2.1')");
        await core.ExecuteScriptAsync("act('dismiss');act('page2')");
        await Expect("samples.length>0 && $('rate0').innerText!=='—'");
        await core.ExecuteScriptAsync("send('save|0|192.0.2.12|192.0.2.1|192.0.2.15|192.0.2.1');send('commit');send('arbitrary:command');send('trial|2|-1|7|0|0')");
        await Task.Delay(200);
        if(revision!=2||!state.Same(Fake.Fixture()))throw new Exception("rejected commands");
        await core.ExecuteScriptAsync("act('page6'); act('tray')");
        await Expect("tray===true");
        Close();
        if(Visible||!tray.Visible)throw new Exception("hide");
        RestoreWindow();
        await core.ExecuteScriptAsync("act('refresh')");
        await Expect("revision===3 && !loading");
        File.WriteAllText(Path.Combine("work","console-test.log"),"PASS native WebView2, commands, profile draft, evidence, rehearsal, counters, tray, refresh, SQLite, DPAPI, identity boundaries, proxy snapshot, application routes, traffic counters, insight reports, policy trial and comparison, IPv6, UDP, trend, read-only preflight, rollback, protected backup, merge conflicts, classification, Harness and offline rules");
#endif
        Environment.ExitCode=0;exiting=true;Close();
    }
}
}
