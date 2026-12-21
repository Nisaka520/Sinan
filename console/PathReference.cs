using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace RouteDeckLive {
// A reference for comparison only. It cannot supply parameters to a network writer.
internal sealed class PathReference {
    static readonly byte[] Scope=Encoding.ASCII.GetBytes("RouteDeck/ReadOnlyPath/1");
    readonly string adapter,gateway;
    readonly string[] dns;
    PathReference(string guid,string hop,string[] servers){
        Guid id;
        Catalog.Check(Guid.TryParseExact(guid,"D",out id)&&Addr.Valid(hop)&&servers.Length>=1&&servers.Length<=4&&
            servers.Distinct().Count()==servers.Length&&servers.All(Addr.Valid),"路径基准格式无效。");
        adapter=guid;gateway=hop;dns=servers;
    }
    internal static void Capture(string file,State current){
        Catalog.Check(current!=null&&current.Problem()==null,"请先核对网卡，当前配置不可作为基准。");
        var p=new PathReference(current.guid,current.active.Single().gateway,current.dns);
        var raw=Encoding.ASCII.GetBytes(p.adapter+"|"+p.gateway+"|"+String.Join(",",p.dns));
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            ConsoleHost.NewLocalFile(file,ProtectedData.Protect(raw,Scope,DataProtectionScope.CurrentUser));
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    static PathReference Read(string file){
        Catalog.Check(new FileInfo(file).Length<=4096,"路径基准过大。");
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),Scope,DataProtectionScope.CurrentUser);
        try{
            string[] parts=Encoding.ASCII.GetString(bytes).Split('|');
            Catalog.Check(parts.Length==3,"路径基准格式无效。");
            return new PathReference(parts[0],parts[1],parts[2].Split(','));
        }finally{Array.Clear(bytes,0,bytes.Length);}
    }
    string Compare(State s,Plan p){
        if(s==null||p==null)return "unknown";
        if(!String.Equals(s.guid,adapter,StringComparison.OrdinalIgnoreCase))return "adapter";
        if(p.gateway!=gateway)return "gateway";
        return p.dns.SequenceEqual(dns)?"match":"dns";
    }
    internal static string[] Inspect(string file,State s,Plan[] choices){
        try{
            if(!File.Exists(file)&&!Directory.Exists(file))return new[]{"unset","unset","unset"};
            var reference=Read(file);
            var current=s==null||s.Problem()!=null?null:s.Current();
            return new[]{reference.Compare(s,current),reference.Compare(s,choices[0]),reference.Compare(s,choices[1])};
        }catch{return new[]{"unreadable","unreadable","unreadable"};}
    }
}
internal sealed partial class ConsoleHost {
    string ReferenceFile {
        get{
#if DECKTEST
            return catalogFile+".reference";
#else
            return Path.Combine(Path.GetDirectoryName(catalogFile),"protected-route.bin");
#endif
        }
    }
    async Task PinCurrent(string id){
        if(loading||probing||state==null||id!=revision.ToString()||state.Problem()!=null)return;
        inDialog=true;
        try{
            Catalog.Check(!File.Exists(ReferenceFile),"已有路径基准，未覆盖。");
#if !DECKTEST
            Catalog.Check(!Vault.Exists("pending"),"请先核对待处理的恢复快照。");
            if(!Ask("将以下网卡、IPv4 网关和 DNS 顺序记为本机保护基准？\n\n"+state.name+"\n"+state.Current().Describe()+
                "\n\n保存后控制台不再发起直连入口测试。只用于比对，不会设置系统路由。","司南  /  记录保护路径"))return;
            var now=await Task.Run(()=>ReadOnlyProbe.Read(0));
            Catalog.Check(state.Same(now),"网卡配置已变化，请刷新后重新核对。");
#else
            await Task.Yield();
#endif
            PathReference.Capture(ReferenceFile,state);
            Emit(new{kind="pathSaved",canQuickGateway=CanQuickGateway(),reference=PathReference.Inspect(ReferenceFile,state,plans)});
        }catch(InventoryIssue e){Error(e.Message);}
         catch{Error("未能记录路径基准，请刷新并核对本机目录。");}
        finally{inDialog=false;}
    }
}
}
