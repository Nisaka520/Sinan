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
        var legacy=sys+report+"|1,1,0\nbytes=2048,4194304;0,8192;-\nudp=1,2,0,1";
        RequireTest(GatewayResult(legacy,3,1,"012").proxy.nodes[0].active==null,"legacy 12 lines");
        var named=GatewayResult(legacy+"\nlabels=UFJPWFk,SlAtTm9kZS1B|4",3,1,"012");
        RequireTest(DisplayLabels(named)[1]=="JP-Node-A"&&named.proxy.nodes[0].active==4,"extended protocol");
        foreach(var bad in new[]{"labels=,|4\nextra","labels=U,|4","labels=,,|4",new string('X',8192)})
            Reject(()=>GatewayResult(legacy+"\n"+bad,3,1,"012"));
        var linked=GatewayResult(sys+report+"|1,1,0",3,1,"002").apps;
        RequireTest(linked[0].groupRoutes[0].proxy==2&&linked[0].linked==2&&linked[2].linked==0,"group evidence");
        var nested=ParseAppRoutes("000012","apps=PDruPm|3,2,1,3,0,0",new[]{2,1,1,1,1,3,0,0,2,1},null,2);
        var first=nested[0].groupRoutes[0];
        var second=nested[0].groupRoutes[1];
        RequireTest(first.proxy==1&&first.direct==0&&first.reject==1&&first.unknown==1&&
            second.proxy==1&&second.direct==1&&second.reject==0&&second.unknown==1&&
            nested[0].linked==4&&nested[1].groupRoutes[0].proxy==0&&nested[2].linked==0,"nested group route attribution");
        foreach(var bad in new[]{"|2,0,0","|1,1,1","|1,0","|1,0,0|0"})Reject(()=>GatewayResult(sys+report+bad,3,1,"012"));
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
            await Expect("nodeLabels.get('n1')==='JP-Node-A' && proxyView.current.proxy.nodes[0].active===8 && !JSON.stringify(gatewaySample).includes('JP-Node')");
            await Expect("document.querySelector('.groupUsage').innerText.includes('本组关联 · 2 条 TCP') && !('groupRoutes' in proxyView.history[0].apps[0])");
            await core.ExecuteScriptAsync("act('lineReview:g1:n2')");
            await Expect("modalKind==='lineReview' && $('modal').innerText.includes('111 ms') && $('modal').innerText.includes('32 ms')");
            await Expect("lineReview.plan.blocked && document.querySelectorAll('[data-core]').length===3");
            await Expect("lineReview.safety.length===15 && lineReview.safety.some(r=>r.id==='rollback' && r.status==='unknown')");
            await core.ExecuteScriptAsync("act('lineReview:policy');act('policy:plan');act('policy:apply');act('page12');act('lineReview:g1:n2');act('lineReview:start')");
            await Expect("lineReview.plan.phase==='waiting' && lineReview.plan.review && lineReview.plan.selected==='n2' && gatewaySample.proxy.groups[0].now==='n1'");
            await core.ExecuteScriptAsync("act('lineReview:cancel')");
            await Expect("lineReview.plan.phase==='reverted' && lineReview.plan.selected==='n1' && $('modal').innerText.includes('已取消演练')");
            await core.ExecuteScriptAsync("act('dismiss');act('lineReview:g1:n2');act('lineReview:start');act('tray')");
            await Expect("tray && lineReview.plan.phase==='waiting'");
            Close();
            RestoreWindow();
            await Expect("!lineReview && !modalKind && $('toast').innerText.includes('已回退') && gatewaySample.proxy.groups[0].now==='n1'");
            await core.ExecuteScriptAsync("act('tray');act('page10');act('rule:undo');act('profile:view:0');act('page12')");
            await Expect("!lineReview && !ruleUI.model.rules.length && proxyView.history.length===1");
            await core.ExecuteScriptAsync("act('proxy:tab:1');act('proxy:sort')");
            await Expect("document.querySelector('[data-node]').dataset.node==='n1'");
            await core.ExecuteScriptAsync("act('proxy:tab:2');act('proxy:app:3')");
            await Expect("document.querySelectorAll('[data-app]').length===1 && proxyView.current.apps[2].missing===1 && proxyView.current.apps[0].relatedProxy===1");
            await core.ExecuteScriptAsync("act('proxy:tab:3')");
            await Expect("document.querySelectorAll('[data-compare]').length===3 && document.querySelector('[data-compare=\"2\"]').innerText.includes('出口待核实')");
            await core.ExecuteScriptAsync("act('proxy:tab:4');act('proxy:pin')");
            await Expect("lineSafetyUI.pin.app1==='blocked' && lineSafetyUI.pin.mapping==='unknown' && !lineSafetyUI.pin.candidate && proxyView.history.length===1");
        }finally{
            File.Delete(ReferenceFile);
            Config(false,"");
        }
        await core.ExecuteScriptAsync("act('page0')");
        await Expect("!lineSafetyUI.pin && !proxyView.current && !proxyView.history.length && reference[0]==='unset'");
    }
}
}
