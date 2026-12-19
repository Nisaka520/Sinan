using System;
using System.Linq;

namespace RouteDeckLive {
internal static class CloudChecks {
    const string Payload="RD-CLOUD-1\n6.8.0-52-generic\n361298\n0.18\n4194304\n2752512\n83886080\n60293120\n";
    static void Check(bool condition,string detail){
        if(!condition)throw new Exception("Cloud checks: "+detail);
    }
    static void Reject(Action operation,string detail){
        try{operation();}
        catch(InventoryIssue){return;}
        throw new Exception("Cloud checks: accepted "+detail);
    }
    internal static void Run(){
        // The strings here are parsed or passed to delegates. The tests never start an SSH process.
        string[] blocked={"example.invalid","0.0.0.0","10.0.0.1","100.64.0.1","100.127.255.255",
            "127.0.0.1","169.254.0.42","172.31.255.255",String.Join(".",new[]{192,168,0,1}),"192.0.0.1","192.0.2.80",
            "192.88.99.1","198.18.0.1","198.51.100.80","203.0.113.80","224.0.0.1","255.255.255.255",
            "::ffff:192.0.2.80","2001:db8::80","11.0.00.1","11.0.0.1 -o ProxyCommand=x"};
        Check(blocked.All(x=>!CloudStatus.PublicIPv4(x)),"special ranges and hostname");
        string publicLiteral=String.Join(".",Enumerable.Repeat(11,4));
        var asset=new Asset{host=publicLiteral,kind="cloud"};
        CloudStatus.Target(asset,true);
        Reject(()=>CloudStatus.Target(asset,false),"unbound asset");
        asset.archived=true;
        Reject(()=>CloudStatus.Target(asset,true),"archived asset");
        asset.archived=false;asset.kind="linux";
        Reject(()=>CloudStatus.Target(asset,true),"LAN asset");
        var current=Fake.Fixture();
        var login=new LinuxProfile{address=publicLiteral,user="fixture",port=22001};
        var args=CloudStatus.Arguments(current,login);
        Check(args.StartsWith("-F none -T -x -a -4")&&args.Contains(" -o StrictHostKeyChecking=yes")&&
            args.Contains(" -o UpdateHostKeys=no")&&args.Contains(" -o VerifyHostKeyDNS=no")&&
            args.Contains(" -o ConnectionAttempts=1")&&args.Contains(" -o PasswordAuthentication=no")&&
            args.Contains(" -o ProxyCommand=none")&&
            args.EndsWith(" -b 192.0.2.57 -p 22001 -l fixture "+publicLiteral+" sh -s"),"fixed SSH invocation");
        const string route="192.0.2.57|8|192.0.2.1";
        Check(CloudStatus.RouteMatches(current,route+"\n"+route),"both route choices match");
        foreach(string altered in new[]{route.Replace("|8|","|9|"),route.Replace(".57|",".58|"),
            "192.0.2.57|8|0.0.0.0",route+"0",""}){
            Check(!CloudStatus.RouteMatches(current,route+"\n"+altered)&&
                !CloudStatus.RouteMatches(current,altered+"\n"+route),"both route choices must match independently");
        }
        int checks=0,queries=0;
        Func<string> sample=()=>{queries++;return Payload;};
        Reject(()=>CloudStatus.SampleOnce(()=>{checks++;return false;},sample),"preflight mismatch");
        Check(checks==1&&queries==0,"preflight prevents SSH");
        checks=0;
        Reject(()=>CloudStatus.SampleOnce(()=>++checks==1,sample),"postflight mismatch");
        Check(checks==2&&queries==1,"discarded after one attempt");
        checks=queries=0;
        var data=CloudStatus.SampleOnce(()=>++checks<=2,sample);
        Check(checks==2&&queries==1&&data.kernel=="6.8.0-52-generic"&&data.seconds==361298&&
            data.load==0.18m&&data.memoryKiB==4194304&&data.diskAvailableKiB==60293120,"valid resource sample");
        foreach(string invalid in new[]{"",Payload+"extra",Payload.Replace("6.8.0-52-generic","<script>"),
            Payload.Replace("361298","-1"),Payload.Replace("0.18","1e2"),Payload.Replace("2752512","4194305"),
            Payload.Replace("60293120","83886081"),Payload.Replace("83886080","0"),new string('1',513)}){
            Reject(()=>CloudStatus.Parse(invalid),"malformed status");
        }
    }
}
}
