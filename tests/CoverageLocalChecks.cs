namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestCoverageLocal(){
        const string legacy="1|0|1|0|0|0|none|0|0|0|0|2";
        const string chatgpt="0,3,0,0,0,0,1,0,0";
        const string codex="1,2,0,2,0,0,0,1,1";
        const string server="2,0,0,0,0,0,0,0,0";
        RequireTest(ParseSummary(legacy).apps==null,"legacy local coverage");
        var report=ParseSummary(legacy+"|"+chatgpt+";"+codex+";"+server);
        RequireTest(report.apps.Length==3&&report.apps[0].via==3&&report.apps[0].udp4==1&&
            report.apps[1].app==1&&report.apps[1].v6==2&&report.apps[1].udp6==1&&report.apps[1].v6Other==1,
            "local coverage counts");
        Reject(()=>ParseSummary(legacy+"|"+chatgpt+";"+codex+";"+codex));
        Reject(()=>ParseSummary(legacy+"|"+chatgpt+";"+codex));
        Reject(()=>ParseSummary(legacy+"|"+chatgpt+";1,2,0,2,0,0,0,1,3;"+server));
        Reject(()=>ParseSummary(legacy+"|"+chatgpt+";1,2,0,2,0,0,-,1,1;"+server));
        Reject(()=>ParseSummary(legacy+"|"+chatgpt+";1,02,0,2,0,0,0,1,1;"+server));
        Reject(()=>ParseSummary(legacy+"|"+chatgpt+";1,2,0,3,0,0,0,1,1;"+server));
    }
}
}
