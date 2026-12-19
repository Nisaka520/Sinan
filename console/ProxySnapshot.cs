using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RouteDeckLive {
internal sealed class ProxySnapshot {
    public int totalGroups,totalNodes;
    public ProxyGroup[] groups;
    public ProxyNode[] nodes;
}

internal sealed class ProxyGroup {
    public string id,type,now;
    public string[] members;
    public int total;
}

internal sealed class ProxyNode {
    public string id,type;
    public bool? alive;
    public int? delay,age;
}

internal sealed partial class ConsoleHost {
    static readonly HashSet<string> ProxyGroupTypes=new HashSet<string>(
        "selector urltest fallback loadbalance relay".Split(' '),StringComparer.Ordinal);
    static readonly HashSet<string> ProxyNodeTypes=new HashSet<string>(
        ("direct reject rejectdrop compatible pass passrule rematch dns shadowsocks shadowsocksr snell "+
         "socks5 http vmess vless trojan hysteria hysteria2 wireguard tuic ssh mieru anytls sudoku masque "+
         "trusttunnel shadowquic openvpn tailscale zerotier easytier gostrelay other").Split(' '),StringComparer.Ordinal);

    internal static ProxySnapshot ParseProxySnapshot(string line){
        const string bad="网关代理快照格式无效。";
        const int maxTotal=1000000;
        Catalog.Check(line!=null&&line.Length<5000&&line.StartsWith("proxy=",StringComparison.Ordinal)&&
            line.All(c=>c>=' '&&c<='~'),bad);
        if(line=="proxy=-")return null;
        var sections=line.Substring(6).Split('|');
        Catalog.Check(sections.Length==3,bad);
        var totals=sections[0].Split(',');
        Catalog.Check(totals.Length==2,bad);
        int totalGroups=NumberField(totals[0],maxTotal),totalNodes=NumberField(totals[1],maxTotal);
        var groups=sections[1]==""?new string[0]:sections[1].Split(';');
        var nodes=sections[2]==""?new string[0]:sections[2].Split(';');
        Catalog.Check(groups.Length<=12&&groups.Length<=totalGroups&&(groups.Length>0||totalGroups==0)&&
            nodes.Length<=48&&nodes.Length<=totalNodes&&(nodes.Length>0||totalNodes==0),bad);

        var groupIds=Enumerable.Range(1,groups.Length).Select(i=>"g"+i.ToString(CultureInfo.InvariantCulture)).ToArray();
        var nodeIds=Enumerable.Range(1,nodes.Length).Select(i=>"n"+i.ToString(CultureInfo.InvariantCulture)).ToArray();
        var ids=new HashSet<string>(groupIds.Concat(nodeIds),StringComparer.Ordinal);
        var groupRows=new ProxyGroup[groups.Length];
        for(int i=0;i<groups.Length;i++){
            var fields=groups[i].Split(',');
            Catalog.Check(fields.Length>=3&&fields.Length<=19&&ProxyGroupTypes.Contains(fields[0]),bad);
            int total=NumberField(fields[2],maxTotal);
            var members=fields.Skip(3).ToArray();
            Catalog.Check(members.Length<=total&&members.Distinct(StringComparer.Ordinal).Count()==members.Length&&
                members.All(id=>ids.Contains(id)&&id!=groupIds[i])&&
                (fields[1]==""||members.Contains(fields[1],StringComparer.Ordinal)),bad);
            groupRows[i]=new ProxyGroup{id=groupIds[i],type=fields[0],now=fields[1],members=members,total=total};
        }
        var nodeRows=new ProxyNode[nodes.Length];
        for(int i=0;i<nodes.Length;i++){
            var fields=nodes[i].Split(',');
            Catalog.Check(fields.Length==4&&ProxyNodeTypes.Contains(fields[0])&&
                (fields[1]=="-"||fields[1]=="0"||fields[1]=="1"),bad);
            int? delay=fields[2]=="-"?(int?)null:NumberField(fields[2],65534);
            Catalog.Check(delay!=0,bad);
            nodeRows[i]=new ProxyNode{id=nodeIds[i],type=fields[0],alive=fields[1]=="-"?(bool?)null:fields[1]=="1",
                delay=delay,age=fields[3]=="-"?(int?)null:NumberField(fields[3],Int32.MaxValue)};
        }
        return new ProxySnapshot{totalGroups=totalGroups,totalNodes=totalNodes,groups=groupRows,nodes=nodeRows};
    }
}
}
