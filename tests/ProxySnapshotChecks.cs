using System;
using System.Linq;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void TestProxySnapshot(){
        RequireTest(ParseProxySnapshot("proxy=-")==null,"proxy unavailable");
        var empty=ParseProxySnapshot("proxy=0,0||");
        RequireTest(empty.totalGroups==0&&empty.totalNodes==0&&empty.groups.Length==0&&empty.nodes.Length==0,"known empty proxy table");
        const string groupA="selector,g2,3,g2,n2";
        const string groupB="urltest,n1,1,n1";
        const string nodes="hysteria2,1,66,29;http,0,-,10;other,-,-,-;direct,1,-,-";
        var result=ParseProxySnapshot("proxy=2,4|"+groupA+";"+groupB+"|"+nodes);
        RequireTest(result.totalGroups==2&&result.totalNodes==4&&result.groups[0].id=="g1"&&
            result.groups[0].now=="g2"&&result.groups[0].total-result.groups[0].members.Length==1&&
            result.groups[1].id=="g2"&&result.groups[1].now=="n1"&&result.groups[1].members.Single()=="n1","anonymous nested proxy groups");
        RequireTest(result.nodes.Select(n=>n.id).SequenceEqual(new[]{"n1","n2","n3","n4"})&&
            result.nodes[0].type=="hysteria2"&&result.nodes[0].delay==66&&result.nodes[0].age==29&&result.nodes[0].alive==true&&
            result.nodes[1].delay==null&&result.nodes[1].age==10&&result.nodes[1].alive==false&&
            result.nodes[2].alive==null&&result.nodes[3].alive==true&&result.nodes[3].delay==null,"historical delay and alive flags");
        string json=new JavaScriptSerializer().Serialize(result);
        RequireTest(json.Contains("\"totalGroups\":2")&&json.Contains("\"now\":\"g2\"")&&json.Contains("\"delay\":null"),"public anonymous JSON schema");

        var cappedGroups=Enumerable.Repeat("selector,,0",12);
        var cappedNodes=Enumerable.Repeat("gostrelay,1,65534,2147483647",48);
        var cap=ParseProxySnapshot("proxy=800,900|"+String.Join(";",cappedGroups)+"|"+String.Join(";",cappedNodes));
        RequireTest(cap.totalGroups==800&&cap.totalNodes==900&&cap.groups.Last().id=="g12"&&
            cap.nodes.Last().id=="n48"&&cap.nodes.Last().delay==65534&&cap.nodes.Last().age==Int32.MaxValue,"proxy wire bounds");
        var sixteen=String.Join(",",Enumerable.Range(1,16).Select(i=>"n"+i));
        var bounded=ParseProxySnapshot("proxy=1,48|selector,n16,200,"+sixteen+"|"+String.Join(";",cappedNodes));
        RequireTest(bounded.groups[0].members.Length==16&&bounded.groups[0].total==200,"proxy candidate bounds");

        foreach(var invalid in new[]{null,"proxy=0,0|","prefixproxy=0,0||","proxy=0,0|||","proxy=0,0||\n","proxy=-\0",
            "proxy=0,0|selector,,0|","proxy=1,0||","proxy=0,1||","proxy=00,0||","proxy=1000001,0||",
            "proxy=1,1|Selector,n1,1,n1|direct,1,4,0","proxy=1,1|selector,n1,2,n2|direct,1,4,0",
            "proxy=1,1|selector,n1,1,g1|direct,1,4,0","proxy=1,1|selector,,1,g1|direct,1,4,0",
            "proxy=1,1|selector,n1,2,n1,n1|direct,1,4,0","proxy=1,1|selector,n1,0,n1|direct,1,4,0",
            "proxy=1,1|selector,n1,1,n01|direct,1,4,0","proxy=1,1|selector,n1,1,n1,|direct,1,4,0",
            "proxy=0,1||host.example,1,4,0","proxy=0,1||direct,true,4,0","proxy=0,1||direct,1,0,0",
            "proxy=0,1||direct,1,65535,0","proxy=0,1||direct,1,04,0","proxy=0,1||direct,1,4,-1",
            "proxy=0,1||direct,1,4,2147483648","proxy=0,1||直连,1,4,0","proxy=0,1||direct,1,4,0;",
            "proxy=13,0|"+String.Join(";",cappedGroups.Concat(new[]{"selector,,0"}))+"|",
            "proxy=0,49||"+String.Join(";",cappedNodes.Concat(new[]{"direct,-,-,-"})),
            "proxy=1,48|selector,n16,200,"+sixteen+",n17|"+String.Join(";",cappedNodes),
            "proxy=0,1||direct,1,4,"+new String('2',5000)})
            Reject(()=>ParseProxySnapshot(invalid));
    }
}
}
