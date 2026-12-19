using System.IO;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    async Task CheckProxyPanel(){
        const string sys="kernel=6.1\nuptime=1\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45\n";
        const string report="audit=ok|2|0|0|0|1|1|2|2|1|0\nproxy=1,1|selector,n1,1,n1|hysteria2,1,66,29\napps=Ppm";
        RequireTest(GatewayResult(sys+report,3,1,"012").apps[2].missing==1,"wire classification");
        RequireTest(GatewayResult(sys+"audit=empty\nproxy=0,0||\napps=",0,1,"").proxy!=null,"no TCP with proxy state");
        RequireTest(GatewayResult(sys+"audit=missing\nproxy=-\napps=",1,1,"1").apps==null,"missing Python");
        Reject(()=>GatewayResult(sys+report,3,1,"00"));
        Reject(()=>GatewayResult(sys+report.Replace("Ppm","ppm"),3,1,"012"));
        Reject(()=>GatewayResult(sys+report.Replace("1,1|selector,n1,1,n1|hysteria2,1,66,29","-"),3,1,"012"));
        Reject(()=>GatewayResult(sys+report+"\nextra",3,1,"012"));
        var core=view.CoreWebView2;
        await core.ExecuteScriptAsync("act('page12')");
        await Expect("!proxyView.current && !gatewayReady() && document.querySelector('.proxyBlank')");
        PathReference.Capture(ReferenceFile,state);
        try{
            Config(false,"");
            await Expect("gatewayReady() && page===12");
            await core.ExecuteScriptAsync("act('gateway')");
            await Expect("proxyView.current?.proxy?.groups[0].now==='n1' && proxyView.history.length===1 && document.querySelectorAll('[data-member]').length===2");
            await core.ExecuteScriptAsync("act('lineReview:g1:n2')");
            await Expect("modalKind==='lineReview' && $('modal').innerText.includes('111 ms') && $('modal').innerText.includes('32 ms')");
            await core.ExecuteScriptAsync("act('dismiss');act('proxy:tab:1');act('proxy:sort')");
            await Expect("document.querySelector('[data-node]').dataset.node==='n1'");
            await core.ExecuteScriptAsync("act('proxy:tab:2');act('proxy:app:3')");
            await Expect("document.querySelectorAll('[data-app]').length===1 && proxyView.current.apps[2].missing===1 && proxyView.current.apps[0].relatedProxy===1");
            await core.ExecuteScriptAsync("act('proxy:tab:3')");
            await Expect("document.querySelectorAll('[data-compare]').length===3 && document.querySelector('[data-compare=\"2\"]').innerText.includes('出口待核实')");
        }finally{
            File.Delete(ReferenceFile);
            Config(false,"");
        }
        await core.ExecuteScriptAsync("act('page0')");
        await Expect("!proxyView.current && !proxyView.history.length && reference[0]==='unset'");
    }
}
}
