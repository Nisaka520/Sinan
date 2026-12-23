using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;
using Microsoft.Win32;

namespace RouteDeckLive {
// All native layouts below are the x64 Windows SDK layouts. Never infer a
// persistent route from an active one, or return a partially filled State.
internal static class NativeProbe {
    internal sealed class NoRoute:InvalidOperationException {
        internal NoRoute():base("无法读取网卡，请确认连接、IPv4 默认路由及系统网络组件"){}
    }
    internal sealed class PathRow {
        internal int index,metric;
        internal uint cost,protocol,valid,preferred;
        internal bool published;
        internal string prefix,hop;
        internal bool Default {get{return prefix=="0.0.0.0/0";}}
        internal Route Export(){return new Route{gateway=hop,metric=metric,published=published};}
    }
    internal static int SelectIndex(int index,IEnumerable<PathRow> rows){
        if(index<0)throw new ArgumentException();
        if(index>0)return index; // Setup and rollback may temporarily have no default.
        var best=rows.Where(r=>r.Default).OrderBy(r=>(long)r.metric+r.cost).FirstOrDefault();
        if(best==null)throw new NoRoute();
        return best.index;
    }
    internal static void Routes(State state,PathRow[] rows,PathRow[] stored){
        var current=rows.Where(r=>r.Default && r.index==state.index).ToArray();
        state.active=current.Select(r=>r.Export()).ToArray();
        state.saved=stored.Where(r=>r.Default && r.index==state.index).Select(r=>r.Export()).ToArray();
        state.otherRoutes=rows.Count(r=>r.Default && r.index!=state.index);
        state.splitDefault=rows.Any(r=>r.prefix=="0.0.0.0/1"||r.prefix=="128.0.0.0/1");
        state.unmanagedLifetime=current.Any(r=>r.protocol!=3||r.valid!=UInt32.MaxValue||r.preferred!=UInt32.MaxValue);
        // Inspect sorts next hops but only DNS has -Unique.
        state.v6Gateway=rows.Where(r=>r.index==state.index&&r.prefix=="::/0")
            .Select(r=>r.hop).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static void Dns(State state,string configured,string[] v4,string[] v6,bool register,bool suffix){
        var names=Regex.Split(configured??"",@"[,;\s]+").Where(x=>x.Length!=0).ToArray();
        state.dns=v4.Where(x=>!String.IsNullOrEmpty(x)).ToArray();
        state.staticDns=names.Length>0&&names.SequenceEqual(state.dns);
        state.registration=!register?"none":suffix?"both":"primary";
        state.v6Dns=v6.Where(x=>!String.IsNullOrEmpty(x)).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static void Adapter(State state,Guid id,string name,bool hardware,bool virtualDevice,bool up,
                                 bool dhcp,int count,string ip,int prefix,bool manual){
        if(id==Guid.Empty||String.IsNullOrEmpty(name)||count<1||prefix<0||prefix>32||String.IsNullOrEmpty(ip))
            throw new InvalidDataException();
        state.guid=id.ToString("D"); state.name=name; state.connected=up; state.hardware=hardware&&!virtualDevice;
        state.addressCount=count; state.ip=ip; state.prefix=prefix; state.manual=!dhcp&&manual;
    }

    const ushort V4=2,V6=23;
    [StructLayout(LayoutKind.Explicit,Size=104)]
    internal struct ForwardRow {
        [FieldOffset(8)] internal int index;
        [FieldOffset(12)] internal ushort family;
        [FieldOffset(16)] internal uint destination;
        [FieldOffset(40)] internal byte length;
        [FieldOffset(44)] internal ushort hopFamily;
        [FieldOffset(48)] internal uint gateway;
        [FieldOffset(52)] internal ulong high;
        [FieldOffset(60)] internal ulong low;
        [FieldOffset(76)] internal uint valid;
        [FieldOffset(80)] internal uint preferred;
        [FieldOffset(84)] internal int metric;
        [FieldOffset(88)] internal uint protocol;
        // Four adjacent BOOLEANs: loopback, autoconfigure, publish, immortal.
        [FieldOffset(94)] internal byte publish;
    }
    [StructLayout(LayoutKind.Explicit,Size=80)]
    struct UnicastRow {
        [FieldOffset(0)] internal ushort family;
        [FieldOffset(4)] internal uint address;
        [FieldOffset(40)] internal int index;
        [FieldOffset(44)] internal uint origin;
        [FieldOffset(60)] internal byte length;
    }
    [StructLayout(LayoutKind.Explicit,Size=168)]
    struct InterfaceRow {
        [FieldOffset(0)] internal ushort family;
        [FieldOffset(16)] internal int index;
        [FieldOffset(148)] internal uint metric;
    }
    [StructLayout(LayoutKind.Explicit,Size=112)]
    struct AdapterRow {
        [FieldOffset(0)] internal uint length;
        [FieldOffset(4)] internal int index;
        [FieldOffset(8)] internal IntPtr next;
        [FieldOffset(16)] internal IntPtr id;
        [FieldOffset(92)] internal uint flags;
        [FieldOffset(104)] internal int status;
    }
    [DllImport("iphlpapi.dll")] static extern int GetIpForwardTable2(ushort family,out IntPtr table);
    [DllImport("iphlpapi.dll")] static extern int GetUnicastIpAddressTable(ushort family,out IntPtr table);
    [DllImport("iphlpapi.dll")] static extern void FreeMibTable(IntPtr table);
    [DllImport("iphlpapi.dll")] static extern int GetIpInterfaceEntry(ref InterfaceRow row);
    [DllImport("iphlpapi.dll")] static extern int GetAdaptersAddresses(uint family,uint flags,IntPtr reserved,IntPtr buffer,ref uint size);
    delegate int ReadTable(ushort family,out IntPtr table);
    static void Require(bool valid){if(!valid)throw new InvalidDataException();}
    static T[] Table<T>(ReadTable read,ushort family) where T:struct {
        IntPtr ptr=IntPtr.Zero;
        try{
            int rc=read(family,out ptr);
            if(rc!=0)throw new Win32Exception(rc);
            Require(ptr!=IntPtr.Zero);
            int count=Marshal.ReadInt32(ptr),stride=Marshal.SizeOf(typeof(T));
            Require(count>=0&&count<=1048576);
            var rows=new T[count];
            for(int i=0;i<count;i++)
                rows[i]=(T)Marshal.PtrToStructure(IntPtr.Add(ptr,8+i*stride),typeof(T));
            return rows;
        }finally{if(ptr!=IntPtr.Zero)FreeMibTable(ptr);}
    }
    static uint Metric(int index){
        var row=new InterfaceRow{family=V4,index=index};
        int rc=GetIpInterfaceEntry(ref row);
        if(rc!=0)throw new Win32Exception(rc);
        Require(row.index==index&&row.family==V4);
        return row.metric;
    }
    internal static PathRow Decode(ForwardRow r){
        if(r.length!=0 && !(r.family==V4&&r.length==1))return null;
        Require(r.index>0&&(r.family==V4||r.family==V6)&&r.family==r.hopFamily&&r.metric>=0);
        bool v4=r.family==V4;
        var hop=v4?new IPAddress(r.gateway):new IPAddress(BitConverter.GetBytes(r.high).Concat(BitConverter.GetBytes(r.low)).ToArray());
        return new PathRow{index=r.index,prefix=v4?new IPAddress(r.destination)+"/"+r.length:"::/0",
            hop=hop.ToString(),metric=r.metric,protocol=r.protocol,valid=r.valid,preferred=r.preferred,published=r.publish!=0};
    }
    static AdapterRow FindAdapter(int index,Guid id){
        uint size=16384;
        for(int attempt=0;attempt<3;attempt++){
            Require(size>=112&&size<=16777216);
            int capacity=(int)size;
            IntPtr buffer=Marshal.AllocHGlobal(capacity);
            try{
                int rc=GetAdaptersAddresses(V4,0x0f,IntPtr.Zero,buffer,ref size);
                if(rc==111)continue; // ERROR_BUFFER_OVERFLOW
                if(rc!=0)throw new Win32Exception(rc);
                int limit=capacity/112;
                for(IntPtr p=buffer;p!=IntPtr.Zero;){
                    long offset=p.ToInt64()-buffer.ToInt64();
                    Require(--limit>=0&&offset>=0&&offset<=capacity-112);
                    var a=(AdapterRow)Marshal.PtrToStructure(p,typeof(AdapterRow));
                    Require(a.length>=112);
                    if(a.index==index){
                        Require(a.id!=IntPtr.Zero&&new Guid(Marshal.PtrToStringAnsi(a.id))==id);
                        a.id=a.next=IntPtr.Zero;
                        return a;
                    }
                    p=a.next;
                }
                throw new InvalidDataException();
            }finally{Marshal.FreeHGlobal(buffer);}
        }
        throw new InvalidDataException();
    }

    // Use the same local MI provider as the inbox CDXML cmdlets. PolicyStore
    // is a string query option, not a WQL column. Store=0 is PersistentStore.
    static T[] Query<T>(CimSession session,string query,Func<CimInstance,T> project,string store=null){
        var result=new List<T>();
        using(var options=new CimOperationOptions()){
            options.Timeout=TimeSpan.FromSeconds(3);
            if(store!=null)options.SetCustomOption("PolicyStore",store,false);
            foreach(var item in session.QueryInstances(@"root\StandardCimv2","WQL","SELECT * FROM "+query,options))
                using(item)result.Add(project(item));
        }
        return result.ToArray();
    }
    static object Value(CimInstance row,string key){
        var prop=row.CimInstanceProperties[key];
        Require(prop!=null&&prop.Value!=null);
        return prop.Value;
    }
    static int Number(CimInstance row,string key){return Convert.ToInt32(Value(row,key),CultureInfo.InvariantCulture);}
    static PathRow[] Defaults(CimSession session,bool persistent){
        return Query(session,"MSFT_NetRoute WHERE AddressFamily=2 AND DestinationPrefix='0.0.0.0/0'",r=>{
            Require(Number(r,"Store")== (persistent?0:1));
            return new PathRow{index=Number(r,"InterfaceIndex"),prefix="0.0.0.0/0",hop=(string)Value(r,"NextHop"),
                metric=Number(r,"RouteMetric"),published=Number(r,"Publish")!=0};
        },persistent?"PersistentStore":"ActiveStore");
    }
    internal static PathRow[] InProviderOrder(PathRow[] rows,PathRow[] ordered){
        var pool=rows.Where(r=>r.Default).ToList();
        var result=new List<PathRow>();
        foreach(var item in ordered){
            var match=pool.First(r=>r.index==item.index&&r.hop==item.hop&&r.metric==item.metric&&r.published==item.published);
            result.Add(match);pool.Remove(match);
        }
        Require(pool.Count==0);
        return result.Concat(rows.Where(r=>!r.Default)).ToArray();
    }
    internal static State Read(int index){
        if(IntPtr.Size!=8||!BitConverter.IsLittleEndian)throw new PlatformNotSupportedException();
        var rows=Table<ForwardRow>(GetIpForwardTable2,0).Select(Decode).Where(x=>x!=null).ToArray();
        var defaults=rows.Where(r=>r.Default).ToArray();
        if(index==0&&defaults.Length==0)throw new NoRoute();
        using(var session=CimSession.Create(null)){
            // Preserve provider order for equal-cost routes and for output arrays.
            if(defaults.Length>1)rows=InProviderOrder(rows,Defaults(session,false));
            if(index==0)foreach(var group in defaults.GroupBy(r=>r.index)){
                var cost=Metric(group.Key);
                foreach(var item in group)item.cost=cost;
            }
            index=SelectIndex(index,rows);
            string where=" WHERE InterfaceIndex="+index.ToString(CultureInfo.InvariantCulture);
            var adapter=Query(session,"MSFT_NetAdapter"+where,r=>new {
                id=new Guid((string)Value(r,"InterfaceGuid")),name=(string)Value(r,"Name"),
                hardware=(bool)Value(r,"HardwareInterface"),synthetic=(bool)Value(r,"Virtual")
            }).Single();
            var info=FindAdapter(index,adapter.id);
            var ips=Table<UnicastRow>(GetUnicastIpAddressTable,V4).Where(r=>r.index==index&&r.family==V4).ToArray();
            Require(ips.Length>0);
            var ip=ips[0];
            if(ips.Length>1){
                var order=Query(session,"MSFT_NetIPAddress"+where+" AND AddressFamily=2",r=>(string)Value(r,"IPAddress"));
                Require(order.Length==ips.Length);
                ip=ips.Single(i=>new IPAddress(i.address).ToString()==order[0]);
            }
            var state=new State{index=index};
            Adapter(state,adapter.id,adapter.name,adapter.hardware,adapter.synthetic,info.status==1,
                (info.flags&4)!=0,ips.Length,new IPAddress(ip.address).ToString(),ip.length,ip.origin==1);
            var registration=Query(session,"MSFT_DNSClient"+where,r=>new {
                register=(bool)Value(r,"RegisterThisConnectionsAddress"),suffix=(bool)Value(r,"UseSuffixWhenRegistering")
            }).Single();
            var dns=Query(session,"MSFT_DNSClientServerAddress"+where,r=>new {
                family=Number(r,"AddressFamily"),addresses=(string[])r.CimInstanceProperties["ServerAddresses"].Value??new string[0]
            });
            Require(dns.Count(d=>d.family==V4)==1&&dns.Count(d=>d.family==V6)<=1);
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\"+adapter.id.ToString("B"),false)){
                Require(key!=null);
                Dns(state,(string)key.GetValue("NameServer",""),dns.Single(d=>d.family==V4).addresses,
                    dns.Where(d=>d.family==V6).SelectMany(d=>d.addresses).ToArray(),registration.register,registration.suffix);
            }
            Routes(state,rows,Defaults(session,true));
            return state;
        }
    }
}
}
