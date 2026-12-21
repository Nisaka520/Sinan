using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    async Task CheckHealthWatch(){
        // Temporary baseline, never open an SSH dialog or issue a real route lookup in this build.
        var core=view.CoreWebView2;
        var fresh=new WatchFinding("same","ok","test");
        RequireTest(DisplayWatch(fresh,true,1,300001)==fresh&&DisplayWatch(fresh,true,1,300002).level=="idle"&&
            DisplayWatch(fresh,true,20,10).level=="idle"&&DisplayWatch(null,true,0,10).level=="idle","tray age");
        RequireTest(!File.Exists(WatchFile),"archive initially off");
        await Dispatch("apps|save|SlotMarker.exe,Editor");
        await Expect("watched.names.length===5&&watched.names[3]==='SlotMarker'");
        await Dispatch("apps|scan|unexpected");
        await Expect("!watched.scan");
        await Dispatch("apps|save|SlotMarker|extra");
        await Dispatch("apps|read");
        RequireTest(extraApps.SequenceEqual(new[]{"SlotMarker","Editor"}),"closed watch-list bridge");
        await core.ExecuteScriptAsync("if(hide)act('hide');act('apps:open')");
        await Dispatch("apps|scan");
        await Expect("watched.scan?.length===3 && watched.scan[0].name==='chrome'");
        await core.ExecuteScriptAsync("act('dismiss')");
        SetWatchArchive(true);
        RecordWatch("gateway","domain","bad",10000);
        RecordWatch("gateway","proxy","ok",20000);
        RequireTest(File.Exists(WatchFile)&&transitions.Count==2,"archive enabled");
        var raw=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(WatchFile),WatchPurpose,
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        RequireTest(raw.Length==80&&!System.Text.Encoding.UTF8.GetString(raw).Contains("SlotMarker"),"only numeric watch transitions");
        await Dispatch("apps|save|");
        await Expect("watched.names.length===3");
        File.Delete(WatchedFile);
        transitions.Clear();OpenWatchArchive();
        RequireTest(transitions.Count==2&&transitions[1][1]==20000&&!archiveLocked,"archive roundtrip");
        SetWatchArchive(false);
        RequireTest(!File.Exists(WatchFile)&&transitions.Count==0,"archive disabled");
        SetWatchArchive(true);
        File.WriteAllText(WatchFile,"invalid");
        RecordWatch("local","drift","bad",30000);
        RequireTest(archiveLocked&&File.ReadAllText(WatchFile)=="invalid","external change preserved");
        archiveLocked=false;transitions.Clear();OpenWatchArchive();
        RequireTest(archiveLocked&&transitions.Count==0,"archive corruption locked");
        File.Delete(WatchFile);archiveLocked=false;OpenWatchArchive();
        var safe=WatchFinding.Local(ParseSummary("3|0|0|0|0|0|different|1|0|0|0|0"));
        var bypass=WatchFinding.Local(ParseSummary("2|1|0|0|0|0|different|1|0|0|0|0"));
        var v6=WatchFinding.Local(ParseSummary("0|0|1|0|0|0|different|1|0|0|1|1"));
        var none=WatchFinding.Local(ParseSummary("0|0|0|0|0|0|none|0|0|0|0|0"));
        RequireTest(safe.level=="ok"&&bypass.level=="bad"&&v6.level=="warn"&&none.level=="idle","local severity");
        RequireTest(!ShouldNotify("local",safe,bypass,0),"notifications default off");
        notifyWatch=true;
        RequireTest(ShouldNotify("local",safe,bypass,0)&&!ShouldNotify("local",bypass,bypass,700000)&&
           !ShouldNotify("local",safe,bypass,599999)&&ShouldNotify("local",safe,bypass,600000)&&
           !ShouldNotify("local",bypass,none,600001),"notification debounce");
        notifyWatch=false;
        var g=new GatewayReadingData{status="ok",stats=new int?[]{1,0,21,4,52,75},states=new[]{"运行中"},
            cpu=16,counts=new[]{2,0,0,0,0,2,1,2,2,0}};
        RequireTest(WatchFinding.Gateway(g).code=="proxy","proxy classified");
        g.cpu=90;RequireTest(WatchFinding.Gateway(g).code=="cpu","CPU threshold");
        g.stats[5]=95;RequireTest(WatchFinding.Gateway(g).code=="disk","disk threshold");
        g.counts=new[]{1,1,0,0,0,2,1,2,1,1};
        RequireTest(WatchFinding.Gateway(g).code=="domain","direct takes precedence");
        await WatchDispatch("watch|local|1");
        await WatchDispatch("watch|gateway|30");
        RequireTest(localPeriod==0&&gatewayPeriod==0&&!GatewayWatching,"unsupported intervals");
        PathReference.Capture(ReferenceFile,state);
        try{
            Config(false,"");
            await Expect("reference[0]==='match'");
            await core.ExecuteScriptAsync("act('page11');act('watch:local')");
            await Expect("watch.local.active && watch.local.finding?.code==='same' && watch.events.length>=2");
            RequireTest(localPeriod==60&&tray.Visible&&!minimize,"session tray");
            long next=nextLocal;
            await WatchTick();
            RequireTest(nextLocal==next,"cooldown");
            nextLocal=0;
            Hide();await WatchTick();RestoreWindow();
            RequireTest(nextLocal>clock.ElapsedMilliseconds,"local watch continues hidden");
            await core.ExecuteScriptAsync("act('watch:notify')");
            await Expect("watch.notify");
            await core.ExecuteScriptAsync("act('watch:notify')");
            await Expect("!watch.notify");
            gatewayPeriod=120;
            OnGatewayWatch("started",g);
            await Expect("watch.gateway.active && watch.history.length===1 && watch.gateway.finding.code==='domain'");
            OnGatewayWatch("failed",new GatewayWatchFailure{reason="timeout",message="模拟超时"});
            await Expect("!watch.gateway.active && watch.gateway.finding.code==='timeout' && !gatewaySample");
            RequireTest(tray.Text.Contains("模拟超时"),"alert tray");
            await core.ExecuteScriptAsync("act('watch:stop')");
            await Expect("!watch.local.active && !watch.gateway.finding");
            RequireTest(!tray.Visible&&localPeriod==0,"tray visibility restored");
            var pending=WatchDispatch("watch|local|60");
            StopLocal();
            await pending;
            RequireTest(localPeriod==0&&localFlag==null,"late poll ignored");
        }finally{
            StopAllWatches();
            File.Delete(ReferenceFile);
            Config(false,"");
        }
        await core.ExecuteScriptAsync("act('page0')");
        await Expect("reference[0]==='unset' && !watch.local.active && !watch.history.length");
    }
}
}
