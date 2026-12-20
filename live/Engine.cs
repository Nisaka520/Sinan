using System;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
public sealed class Route {
    public string gateway;
    public int metric;
    public bool published;
}
public sealed class Plan {
    public string gateway;
    public string[] dns;
    public string Describe(){return gateway+"   /   "+String.Join(" → ",dns);}
    public bool Same(Plan p){return gateway==p.gateway && dns.SequenceEqual(p.dns);}
    public static Plan Parse(string gw,string servers){
        return new Plan{gateway=gw.Trim(),dns=Regex.Split(servers.Trim(),@"[\s,，;；]+")};
    }
}
public sealed class State {
    public string guid,name,ip,registration;
    public int index,prefix,addressCount,otherRoutes;
    public bool hardware,connected,manual,staticDns;
    public bool unmanagedLifetime,splitDefault;
    public string[] dns,v6Gateway,v6Dns;
    public Route[] active,saved;
    public Plan Current(){return new Plan{gateway=active.Single().gateway,dns=dns.ToArray()};}
    public string Problem(){
        Guid g;
        if(!Guid.TryParse(guid,out g)||index<1||!connected)return "网卡未就绪或标识不可用";
        if(!hardware)return "虚拟接口或 VPN 仅可查看";
        if(!manual||addressCount!=1)return "仅支持单个手动 IPv4 地址，不修改 DHCP 网卡";
        if(prefix<8||prefix>30||!Addr.Valid(ip))return "此 IPv4 地址或前缀不支持静态切换";
        if(otherRoutes!=0||active.Length!=1||splitDefault)return "存在多个活动默认路由、缺少默认路由或有分段接管";
        if(unmanagedLifetime)return "有临时、动态或策略下发的默认路由，仅可查看";
        if(saved.Length!=1||active[0].gateway!=saved[0].gateway||active[0].metric!=saved[0].metric)
            return "活动与持久默认路由不一致，请先核实";
        if(active[0].published||saved[0].published||active[0].metric<1||active[0].metric>9999)
            return "不支持已发布的路由或当前跃点数";
        if(!staticDns||!new[]{"none","primary","both"}.Contains(registration))return "DNS 来源不明、自动或受策略托管";
        try{Verify(Current());}catch(Exception ex){return "原配置不能无损恢复 · "+ex.Message;}
        return null;
    }
    public void Verify(Plan dest){
        if(dest==null||!Addr.InLan(ip,prefix,dest.gateway))throw new InvalidOperationException("网关必须是同网段的有效主机地址");
        if(dest.dns==null||dest.dns.Length<1||dest.dns.Length>4||dest.dns.Distinct().Count()!=dest.dns.Length||
            dest.dns.Any(x=>!Addr.Server(ip,prefix,x)))throw new InvalidOperationException("请填写 1 至 4 个不同的有效 IPv4 DNS 地址");
    }
    internal State AtRecoveryIndex(int currentIndex){
        if(currentIndex<1)throw new InvalidDataException("原网卡尚未就绪。");
        var copy=(State)MemberwiseClone();
        copy.index=currentIndex;
        return copy;
    }
    public bool Bound(State s){
        return s.guid==guid&&s.index==index&&s.ip==ip&&s.prefix==prefix&&s.addressCount==1&&s.name==name&&
            s.connected&&s.hardware&&s.manual&&registration==s.registration;
    }
    public bool V6Same(State s){
        // IPv6 resolvers are observed only. IPv6 route changes still fence every write.
        return v6Gateway.SequenceEqual(s.v6Gateway);
    }
    public bool Same(State s){
        return Bound(s)&&s.Problem()==null&&V6Same(s)&&active[0].metric==s.active[0].metric&&Current().Same(s.Current());
    }
}
static class Addr{
    public static bool Valid(string value){
        if(String.IsNullOrEmpty(value))return false;
        var parts=value.Split('.');
        byte b;
        return parts.Length==4&&parts.All(s=>Byte.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out b)&&b.ToString()==s)&&
             parts[0]!="0"&&parts[0]!="127"&&Int32.Parse(parts[0])<224;
    }
    static uint Number(string value){
        return value.Split('.').Aggregate(0u,(x,v)=>(x<<8)+uint.Parse(v));
    }
    public static bool InLan(string ip,int prefix,string gateway){
        if(!Valid(ip)||!Valid(gateway)||ip==gateway||prefix<8||prefix>30)return false;
        uint mask=uint.MaxValue<<(32-prefix),n=Number(ip),g=Number(gateway);
        return (n&mask)==(g&mask)&&(g&~mask)!=0&&(g&~mask)!=~mask;
    }
    public static bool Server(string ip,int prefix,string address){
        if(!Valid(ip)||!Valid(address)||address==ip||prefix<8||prefix>30)return false;
        var mask=uint.MaxValue<<(32-prefix);
        return (Number(address)&mask)!=(Number(ip)&mask)||InLan(ip,prefix,address);
    }
}
public sealed class Change {
    public bool api,direct;
    [ScriptIgnore] public bool allowOfflineDirect;
    internal bool NeedsPreflight {get{return !direct||!allowOfflineDirect;}}
    public State before;
    public Plan target;
    public int owner;
    public long ownerStarted;
    // Resolve only before opening a recovery transaction. Keep the stored
    // snapshot intact and pin all subsequent reads and writes to one index.
    internal Change ForRecovery(Func<string,int> resolve){
        Validate();
        var copy=(Change)MemberwiseClone();
        copy.before=before.AtRecoveryIndex(resolve(before.guid));
        return copy;
    }
    public void Validate(){
        var err=before.Problem();
        if(err!=null)throw new InvalidOperationException(err);
        before.Verify(target);
        if(before.Current().Same(target))throw new InvalidOperationException("目标配置已生效，无需重复提交");
    }
}
internal interface IDnsCache {void Flush();}
public interface IAdapter {
    State Read(int index);
    void Add(int index,string gw,int metric,bool activeOnly);
    void Remove(int index,string gw);
    void SetDns(int index,string dns,string registration);
    void AppendDns(int index,string dns,int order);
}
// The UI never constructs a shell command. Both fake and native adapters exercise
// these same transitions, including compensation after partial writes.
public sealed class SwitchTransaction {
    readonly Change request;
    readonly IAdapter io;
    readonly State baseline;
    readonly Plan target,source;
    readonly int index,metric;
    // These values belong to this worker only. A cold recovery has no proof
    // that any truncated DNS list was written by the interrupted worker.
    string[] dnsBeforeAttempt,dnsAfterAttempt;
    public bool Started { get; private set; }
    public Func<bool> OwnerPresent=()=>true;
    public SwitchTransaction(Change data,IAdapter link){
        data.Validate();
        request=data; io=link; baseline=data.before; target=data.target;source=baseline.Current();
        index=baseline.index;metric=baseline.active[0].metric;
    }
    static void ValidateRouteScope(State baseline,Plan target,State s){
        var metric=baseline.active[0].metric;
        var source=baseline.Current();
        if(!baseline.Bound(s))throw new InvalidOperationException("接口标识、地址、来源或注册方式已改变，停止写入");
        if(s.otherRoutes>0||s.splitDefault||s.unmanagedLifetime||!baseline.V6Same(s))throw new InvalidOperationException("其他路由或 IPv6 状态已改变");
        if(s.active.Select(r=>r.gateway).Distinct().Count()!=s.active.Length||
           s.saved.Select(r=>r.gateway).Distinct().Count()!=s.saved.Length)
            throw new InvalidOperationException("检测到重复默认路由，停止写入");
        foreach(var r in s.active.Concat(s.saved)){
            if(r.published||r.metric!=metric||(r.gateway!=source.gateway&&r.gateway!=target.gateway))
                throw new InvalidOperationException("检测到未预期的第三方路由，不覆盖外部修改");
        }
    }
    static bool MatchesDns(State s,string[] values){
        return s.staticDns&&values!=null&&s.dns.SequenceEqual(values);
    }
    internal static bool HasCompleteDns(Change request,State current){
        return MatchesDns(current,request.before.dns)||MatchesDns(current,request.target.dns);
    }
    public static bool CanRepair(Change request,State current){
        try{
            request.Validate();
            ValidateRouteScope(request.before,request.target,current);
            return HasCompleteDns(request,current)&&
                !request.before.Same(current);
        }catch{return false;}
    }
    State Inspect(){
        var s=io.Read(index);
        ValidateRouteScope(baseline,target,s);
        bool known=dnsAfterAttempt==null
            ?MatchesDns(s,source.dns)||MatchesDns(s,target.dns)
            :MatchesDns(s,dnsBeforeAttempt)||MatchesDns(s,dnsAfterAttempt);
        if(!known)throw new InvalidOperationException("DNS 与可核实的写入状态不一致，已停止覆盖");
        return s;
    }
    void WriteDns(Plan to,int count,bool recovery,State observed){
        var current=Inspect();
        if(!current.dns.SequenceEqual(observed.dns))
            throw new InvalidOperationException("DNS 在写入前已改变，已停止覆盖");
        BeforeWrite(recovery);
        dnsBeforeAttempt=current.dns.ToArray();
        dnsAfterAttempt=to.dns.Take(count).ToArray();
        if(count==1)io.SetDns(index,to.dns[0],baseline.registration);
        else io.AppendDns(index,to.dns[count-1],count);
        if(!MatchesDns(Inspect(),dnsAfterAttempt))
            throw new InvalidOperationException("DNS 列表与本次写入顺序不符");
        dnsBeforeAttempt=null;
    }
    static bool Has(Route[] list,string gw){return list.Any(r=>r.gateway==gw);}
    static bool HasBoth(State s,string gw){return Has(s.active,gw)&&Has(s.saved,gw);}
    void BeforeWrite(bool recovery){
        if(!recovery&&!OwnerPresent())throw new InvalidOperationException("发起窗口已退出，停止写入");
        Started=true;
    }
    void Move(Plan from,Plan to,bool recovery,State s){
        if(!Has(s.saved,to.gateway)){
            BeforeWrite(recovery);
            io.Add(index,to.gateway,metric,false);
            s=Inspect();
        }
        if(Has(s.saved,to.gateway)&&!Has(s.active,to.gateway)){
            BeforeWrite(recovery);
            io.Add(index,to.gateway,metric,true);
            s=Inspect();
        }
        if(!HasBoth(s,to.gateway))throw new InvalidOperationException("新路由尚未在两个路由表生效");
        if(from.gateway!=to.gateway&&(Has(s.active,from.gateway)||Has(s.saved,from.gateway))){
            BeforeWrite(recovery);
            io.Remove(index,from.gateway);
            s=Inspect();
        }
        if(!HasBoth(s,to.gateway)||s.saved.Length!=1||s.active.Length!=1)throw new InvalidOperationException("路由切换后回读失败");
        if(!s.dns.SequenceEqual(to.dns)){
            WriteDns(to,1,recovery,s);
            for(int count=2;count<=to.dns.Length;count++)
                WriteDns(to,count,recovery,Inspect());
        }
        Verify(to);
        var cache=io as IDnsCache;
        if(cache!=null&&Started)cache.Flush();
    }
    public void Verify(Plan desired){
        var actual=Inspect();
        if(!HasBoth(actual,desired.gateway)||actual.saved.Length!=1||actual.active.Length!=1||
           !actual.dns.SequenceEqual(desired.dns))throw new InvalidOperationException("网关或 DNS 顺序回读不一致");
    }
    public void Apply(){
        request.Validate();
        var actual=io.Read(index);
        if(!baseline.Same(actual))throw new InvalidOperationException("预览后网络配置已变化，请刷新并重新确认");
        Move(source,target,false,actual);
    }
    public void Revert(){
        Move(target,source,true,Inspect());
    }
}
static class Data {
    public static string Encode(object item){
        var json=new JavaScriptSerializer().Serialize(item);
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(json),null,DataProtectionScope.CurrentUser));
    }
    public static T Decode<T>(string content){
        var bytes=ProtectedData.Unprotect(Convert.FromBase64String(content),null,DataProtectionScope.CurrentUser);
        return new JavaScriptSerializer().Deserialize<T>(Encoding.UTF8.GetString(bytes));
    }
}
}
