using System;
using System.Text;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    async Task CheckInsights(){
        var core=view.CoreWebView2;
        await core.ExecuteScriptAsync("act('page9')");
        await Expect("!demo && typeof window.insightExample==='undefined' && !$('insightScenario') && document.querySelectorAll('.insightItem').length===12");
        await Expect("document.querySelector('[data-id=baseline]').dataset.state==='unknown' && !watch.local.active && !watch.gateway.active");
        await core.ExecuteScriptAsync("act('insight:pin');act('insight:tab:2')");
        await Expect("document.querySelectorAll('[data-diff]').length===12 && document.querySelector('[data-diff=baseline]').innerText.includes('无变化')");
        await core.ExecuteScriptAsync("act('insight:pick:baseline');act('insight:report')");
        await Expect("$('insightJSON') && !document.querySelector('dialog').innerText.includes(state.ip) && !document.querySelector('dialog').innerText.includes(state.name)");
        string wire=json.Deserialize<string>(await core.ExecuteScriptAsync("insightUI.report.checks.map(c=>c.status).join(',')"));
        string preview=json.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify(insightUI.report)"));
        RequireTest(Encoding.UTF8.GetString(InsightFile(wire))==preview,"native Insight export must match frozen preview");
        await core.ExecuteScriptAsync("act('insight:format')");
        string detail=json.Deserialize<string>(await core.ExecuteScriptAsync("diagnosticWire(insightUI.report)"));
        string full=json.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify(insightUI.report)"));
        RequireTest(full.Contains("Insight/2")&&Encoding.UTF8.GetString(InsightFile(detail))==full,"detailed native report matches preview");
        await core.ExecuteScriptAsync("act('dismiss');act('insight:tab:2');act('insight:clear');act('insight:confirm');act('insight:tab:0');act('insight:link:guard')");
        await Expect("page===5 && !insightUI.report && !insightUI.pinned && !modalKind");
        PathReference.Capture(ReferenceFile,state);
        try{
            Config(false,"");
            await Expect("reference[0]==='match'");
            await core.ExecuteScriptAsync("act('page9');act('risk:observe')");
            await Expect("!observing && observation && document.querySelector('[data-id=ipv6]').dataset.state==='review' && document.querySelector('[data-id=tcp]').dataset.state==='review' && !gatewaySample");
        }finally{
            System.IO.File.Delete(ReferenceFile);
            Config(false,"");
        }
        await core.ExecuteScriptAsync("act('page0')");
        await Expect("!observation && reference[0]==='unset'");
    }
}
}
