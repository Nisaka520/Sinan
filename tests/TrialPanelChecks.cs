using System.Text;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    async Task CheckTrialPanel(){
        var core=view.CoreWebView2;
        await core.ExecuteScriptAsync("act('page10');act('profile:view:4')");
        await Expect("profiles.view===4 && currentTrial().rows.filter(r=>r.core && r.miss).length===3 && !demo");
        await core.ExecuteScriptAsync("act('policy:plan');act('policy:apply');act('policy:sample')");
        await Expect("currentTrial().rows.every(r=>!r.miss) && $('trialJSON') && !$('trialJSON').innerText.includes('.exe')");
        var preview=json.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify(JSON.parse($('trialJSON').innerText))"));
        var wire=json.Deserialize<string>(await core.ExecuteScriptAsync("policyPanel.pending.wire"));
        RequireTest(Encoding.UTF8.GetString(PolicyTrialFile(wire))==preview,"trial export equals preview");
        await core.ExecuteScriptAsync("act('dismiss');act('rule:undo');act('profile:view:0');act('page0')");
        await Expect("!policyPanel.pending && !ruleUI.model.rules.length && !ruleUI.past && page===0");
    }
}
}
