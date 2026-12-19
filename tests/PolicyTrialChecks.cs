using System.Globalization;
using System.Linq;
using System.Text;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestPolicyTrial(){
        const string ordinary="DIRECT,1:PROXY,4:REJECT|PROXY,2:DIRECT|1:PROXY,2:PROXY,3:PROXY";
        const string envelope="{\"schema\":\"RouteDeck.PolicyTrial/1\",\"source\":\"desktop\",";
        const string required="1:PROXY,2:PROXY,3:PROXY";
        const string requiredJson="{\"slot\":1,\"target\":\"PROXY\"},{\"slot\":2,\"target\":\"PROXY\"},{\"slot\":3,\"target\":\"PROXY\"}";
        RequireTest(Encoding.UTF8.GetString(PolicyTrialFile(ordinary))==envelope+
            "\"before\":{\"fallback\":\"DIRECT\",\"rules\":[{\"slot\":1,\"target\":\"PROXY\"},{\"slot\":4,\"target\":\"REJECT\"}]},"+
            "\"after\":{\"fallback\":\"PROXY\",\"rules\":[{\"slot\":2,\"target\":\"DIRECT\"}]},\"expected\":["+requiredJson+"]}",
            "policy trial JSON fields and order");
        RequireTest(Encoding.UTF8.GetString(PolicyTrialFile("DIRECT|PROXY|"+required))==envelope+
            "\"before\":{\"fallback\":\"DIRECT\",\"rules\":[]},\"after\":{\"fallback\":\"PROXY\",\"rules\":[]},\"expected\":["+requiredJson+"]}",
            "policy trial empty policies");
        var reordered=Encoding.UTF8.GetString(PolicyTrialFile("DIRECT,5:REJECT,4:PROXY|PROXY,5:DIRECT|"+required+",5:DIRECT,4:REJECT"));
        RequireTest(reordered.Contains("[{\"slot\":5,\"target\":\"REJECT\"},{\"slot\":4,\"target\":\"PROXY\"}]")&&
            reordered.EndsWith("["+requiredJson+",{\"slot\":5,\"target\":\"DIRECT\"},{\"slot\":4,\"target\":\"REJECT\"}]}",System.StringComparison.Ordinal),
            "policy trial preserves list order and shared slots");

        var fullBefore="DIRECT,"+string.Join(",",Enumerable.Range(17,32).Select(i=>i.ToString(CultureInfo.InvariantCulture)+":REJECT"));
        var fullAfter="PROXY,"+string.Join(",",Enumerable.Range(49,32).Select(i=>i.ToString(CultureInfo.InvariantCulture)+":DIRECT"));
        var fullExpected=required+","+string.Join(",",Enumerable.Range(4,13).Select(i=>i.ToString(CultureInfo.InvariantCulture)+":REJECT"));
        PolicyTrialFile(fullBefore+"|"+fullAfter+"|"+fullExpected);
        Reject(()=>PolicyTrialFile(fullBefore+",1:PROXY|"+fullAfter+"|"+fullExpected));
        Reject(()=>PolicyTrialFile(fullBefore+"|"+fullAfter+",1:PROXY|"+fullExpected));
        Reject(()=>PolicyTrialFile(fullBefore+"|"+fullAfter+"|"+fullExpected+",17:PROXY"));

        Reject(()=>PolicyTrialFile(null));
        Reject(()=>PolicyTrialFile(ordinary+new string('x',813)));
        Reject(()=>PolicyTrialFile("trialcase|"+ordinary));
        Reject(()=>PolicyTrialFile(ordinary+"|"));
        Reject(()=>PolicyTrialFile("DIRECT|PROXY|1:PROXY,2:PROXY"));
        Reject(()=>PolicyTrialFile("REJECT|PROXY|"+required));
        Reject(()=>PolicyTrialFile("DIRECT|REJECT|"+required));
        Reject(()=>PolicyTrialFile("DIRECT,|PROXY|"+required));
        Reject(()=>PolicyTrialFile("DIRECT,1:PROXY,1:DIRECT|PROXY|"+required));
        Reject(()=>PolicyTrialFile("DIRECT|PROXY,1:PROXY,1:DIRECT|"+required));
        Reject(()=>PolicyTrialFile(ordinary+",3:REJECT"));
        Reject(()=>PolicyTrialFile("DIRECT|PROXY|2:PROXY,1:PROXY,3:PROXY"));
        Reject(()=>PolicyTrialFile("DIRECT|PROXY|1:PROXY,2:DIRECT,3:PROXY"));
        Reject(()=>PolicyTrialFile("DIRECT,5:PROXY|PROXY|"+required));
        foreach(var invalid in new[]{"0:PROXY","81:PROXY","01:PROXY","+1:PROXY","-1:PROXY"," 1:PROXY","１:PROXY",
            "1:proxy","1: PROXY","1:PROXY\n","1:PROXY:app.exe","1:app.exe","1"}){
            Reject(()=>PolicyTrialFile("DIRECT,"+invalid+"|PROXY|"+required));
        }
    }
}
}
