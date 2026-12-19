using System.Linq;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestTraffic(){
        const string sys="kernel=6.1\nuptime=1\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\n";
        // The report matches the stdout asserted by the mocked collector in gateway.py.
        const string collector="metrics=0|0|0|4|-|12|-\naudit=ok|3|1|1|3|1|2|3|7|2|0\n"+
            "proxy=1,3|selector,,0|hysteria2,-,-,-;direct,-,-,-;reject,-,-,-\napps=PdruuuPmp\n"+
            "bytes=0,9007199254740991;-;-;-;-;-;-;-;-\nudp=1,1,1,1\n";
        const string owners="001112222";
        var sample=GatewayResult(sys+collector,9,0,owners,true);
        RequireTest(sample.apps[0].upload==0&&sample.apps[0].download==9007199254740991L&&
            sample.apps[0].measured==1&&sample.apps[1].measured==0&&sample.apps[2].missing==1&&
            sample.udp.SequenceEqual(new[]{1,1,1,1}),"collector wire and local traffic attribution");
        var sums=GatewayResult(sys+collector.Replace("0,9007199254740991;-","2,8;3,5"),9,0,owners,true);
        RequireTest(sums.apps[0].upload==5&&sums.apps[0].download==13&&sums.apps[0].measured==2,"TCP byte sums");
        var zero=GatewayResult(sys+collector.Replace("0,9007199254740991;-","0,0;-").Replace("udp=1,1,1,1","udp=0,0,0,0"),9,0,owners,true);
        RequireTest(zero.apps[0].measured==1&&zero.apps[0].download==0&&zero.udp.Sum()==0,"observed zero counters");
        var old=GatewayResult(sys+collector.Substring(0,collector.IndexOf("bytes=")),9,0,owners);
        RequireTest(old.udp==null&&old.apps[0].measured==0,"legacy sample");
        Reject(()=>GatewayResult(sys+collector.Substring(0,collector.IndexOf("bytes=")),9,0,owners,true));
        foreach(var value in new[]{"01,4","-1,4","1.0,4","1,+4","1","1,4,5","1,9007199254740992","1,9223372036854775808"})
            Reject(()=>GatewayResult(sys+collector.Replace("0,9007199254740991",value),9,0,owners,true));
        Reject(()=>GatewayResult(sys+collector.Replace("9007199254740991;-","9007199254740991;0,1"),9,0,owners,true));
        Reject(()=>GatewayResult(sys+collector.Replace(";-;-\nudp=",";0,1;-\nudp="),9,0,owners,true));
        foreach(var udp in new[]{"-","1,1,1","1,1,1,1,1","1,1,1,-1","01,1,1,1","4194304,1,0,0"})
            Reject(()=>GatewayResult(sys+collector.Replace("udp=1,1,1,1","udp="+udp),9,0,owners,true));
        const string empty="metrics=-|-|-|-|-|-\naudit=missing\nproxy=-\napps=\nbytes=\nudp=-\n";
        RequireTest(GatewayResult(sys+empty,9,0,owners,true).udp==null,"unavailable UDP source");
        Reject(()=>GatewayResult(sys+empty.Replace("udp=-","udp=0,0,0,0"),9,0,owners,true));
        const string partial="metrics=0|0|0|4|-|12|-\naudit=partial|0|0|0|8|1|2|0|7|0|0\n"+
            "proxy=-\napps=UuuuuuUmu\nbytes=0,9007199254740991;-;-;-;-;-;-;-;-\nudp=0,0,0,4\n";
        var partialSample=GatewayResult(sys+partial,9,0,owners,true);
        RequireTest(partialSample.udp[3]==4&&partialSample.apps[0].measured==1,"partial sample retains measurements");
        Reject(()=>GatewayResult(sys+partial.Replace("udp=0,0,0,4","udp=1,0,0,3"),9,0,owners,true));
    }
}
}
