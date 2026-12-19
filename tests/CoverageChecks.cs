using System.IO;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    async Task CheckCoveragePanel(){
        var core=view.CoreWebView2;
        var native=ParseSummary("3|0|1|0|0|0|different|1|0|0|1|2|0,2,0,0,0,0,1,0,0;1,1,0,2,0,0,0,1,1;2,0,0,0,0,0,0,0,0");
        RequireTest(WatchFinding.Local(native).code=="v6other","other adapter for IPv6 route");
        var gw=new GatewayReadingData{stats=new int?[]{1,0,1,1,10,10},states=new[]{"运行中"},counts=new[]{1,0,0,0,0,0,0,0,0,0},status="ok",udp=new[]{2,1,0,0}};
        RequireTest(WatchFinding.Gateway(gw).code=="udpDirect","UDP evidence without process attribution");
        gw.counts[1]=1;
        RequireTest(WatchFinding.Gateway(gw).code=="direct","TCP alerts take priority");
        PathReference.Capture(ReferenceFile,state);
        try{
            Config(false,"");
            await Expect("gatewayReady() && !coverage.rows[0].length");
            await core.ExecuteScriptAsync("act('page2');act('cover:tab:2');act('risk:observe')");
            await Expect("document.querySelectorAll('[data-path]').length===3 && coverage.rows[0][0].extra===1 && !observing");
            await core.ExecuteScriptAsync("act('gateway')");
            await Expect("gatewaySample?.apps[0].measured===1 && gatewaySample.udp[1]===2 && coverage.rows[1].length===1");
            await core.ExecuteScriptAsync("act('cover:tab:1')");
            await Expect("document.querySelector('[data-volume]').innerText.includes('4.00 MiB') && document.querySelectorAll('[data-volume]').length===3");
            await core.ExecuteScriptAsync("act('cover:tab:3');act('cover:source:1')");
            await Expect("!!$('covTrend') && $('covInspect').innerText.includes('UDP 直连')");
        }finally{
            File.Delete(ReferenceFile);
            Config(false,"");
        }
        await core.ExecuteScriptAsync("act('page0')");
        await Expect("!coverage.rows[1].length && reference[0]==='unset' && coverage.tab===0");
    }
}
}
