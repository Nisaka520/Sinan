using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed class InventoryIssue:Exception {
    internal InventoryIssue(string message):base(message){}
}
// The only SQL used by the catalog is literal application code. Bind all values separately.
internal sealed class LocalDb:IDisposable {
    const string Lib="winsqlite3.dll";
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string path,out IntPtr db);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern int sqlite3_close(IntPtr db);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int size,out IntPtr statement,IntPtr tail);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr statement,int index,string value,int length,IntPtr destructor);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern int sqlite3_step(IntPtr statement);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern int sqlite3_column_count(IntPtr statement);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern IntPtr sqlite3_column_text16(IntPtr statement,int index);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Lib,ExactSpelling=true)] static extern int sqlite3_finalize(IntPtr statement);
    IntPtr handle;
    static void Ok(int code){
        if(code!=0)throw new IOException("SQLite "+code);
    }
    internal LocalDb(string path,bool readOnly=false){
        try{
            if(readOnly){
                const int SQLITE_OPEN_READONLY=1;
                Ok(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out handle,SQLITE_OPEN_READONLY,IntPtr.Zero));
                Run("PRAGMA trusted_schema=OFF");
                if(Run("PRAGMA user_version")[0][0]!="1")throw new InventoryIssue("设备库版本不兼容。");
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Ok(sqlite3_open16(path,out handle));
            Ok(sqlite3_busy_timeout(handle,1400));
            Run("PRAGMA trusted_schema=OFF");
            Run("PRAGMA foreign_keys=ON");
            Run("PRAGMA secure_delete=ON");
            Run("PRAGMA synchronous=FULL");
            string version=Run("PRAGMA user_version")[0][0];
            if(version=="0"){
                Run("BEGIN IMMEDIATE");
                Run("CREATE TABLE asset(id TEXT PRIMARY KEY, body TEXT NOT NULL)");
                Run("CREATE TABLE access_ref(id TEXT PRIMARY KEY REFERENCES asset(id) ON DELETE RESTRICT, body TEXT NOT NULL)");
                Run("CREATE TABLE stamp(singleton INTEGER PRIMARY KEY CHECK(singleton=1), revision INTEGER NOT NULL)");
                Run("INSERT INTO stamp VALUES(1,0)");
                Run("PRAGMA user_version=1");
                Run("COMMIT");
            }else if(version!="1")throw new InventoryIssue("设备库版本不兼容，已停止读写。");
        }catch{Dispose();throw;}
    }
    internal List<string[]> Run(string sql,params string[] values){
        IntPtr stmt;
        Ok(sqlite3_prepare16_v2(handle,sql,-1,out stmt,IntPtr.Zero));
        try{
            for(int i=0;i<values.Length;i++)
                Ok(sqlite3_bind_text16(stmt,i+1,values[i],values[i].Length*2,new IntPtr(-1)));
            var rows=new List<string[]>();
            int code;
            while((code=sqlite3_step(stmt))==100){
                var row=new string[sqlite3_column_count(stmt)];
                for(int j=0;j<row.Length;j++)row[j]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,j));
                rows.Add(row);
                if(rows.Count>Catalog.Max)throw new InventoryIssue("设备数量超出此版本的容量。");
            }
            if(code!=101)Ok(code);
            return rows;
        }finally{sqlite3_finalize(stmt);}
    }
    public void Dispose(){
        if(handle!=IntPtr.Zero){sqlite3_close(handle);handle=IntPtr.Zero;}
    }
}
internal sealed class Asset {
    public string id,name,kind,host,group,parent,note;
    public string[] tags,links;
    public bool archived;
    public long modified;
}
internal sealed class Book {
    internal int revision;
    internal readonly Dictionary<string,Asset> records=new Dictionary<string,Asset>();
    internal readonly HashSet<string> credentials=new HashSet<string>();
    internal Asset Require(string id){
        Asset a;
        if(id==null||!records.TryGetValue(id,out a))throw new InventoryIssue("设备已不存在，请重新加载设备库。");
        return a;
    }
}
internal sealed partial class Catalog:IDisposable {
    internal const int Max=256;
    readonly LocalDb db;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=9};
    static readonly string[] kinds={"windows","linux","router","cloud","switch","nas","mobile","other"};
    static readonly Regex dnsName=new Regex(@"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex secrets=new Regex(@"PRIVATE KEY-----|(?:password|passwd|secret|token|api[_-]?key|密码|私钥)\s*[:=：]|://|Bearer\s+[\w-]{8,}",RegexOptions.IgnoreCase);
    internal Catalog(string path){db=new LocalDb(path);}
    Catalog(LocalDb reader){db=reader;}
    internal static LinuxProfile GatewayIdentity(string path,string gateway){
        if(!File.Exists(path))return null;
        using(var catalog=new Catalog(new LocalDb(path,true))){
            // Keep the asset, binding and identity in the same read transaction.
            catalog.db.Run("BEGIN");
            try{
                var b=catalog.Load();
                var matches=b.records.Values.Where(a=>!a.archived&&a.host==gateway).ToArray();
                if(matches.Length!=1||!b.credentials.Contains(matches[0].id))return null;
                return catalog.Identity(matches[0]);
            }finally{catalog.db.Run("ROLLBACK");}
        }
    }
    internal static void Check(bool ok,string why){if(!ok)throw new InventoryIssue(why);}
    internal static bool IsId(string id){Guid g;return Guid.TryParseExact(id,"N",out g)&&g.ToString("N")==id;}
    internal static string Address(string value){
        string addr=(value??"").Trim().ToLowerInvariant();
        Check(addr.Length>0&&addr.Length<=160,"请填写 IPv4、IPv6 或主机名。");
        if(Addr.Valid(addr))return addr;
        IPAddress ip;
        if(IPAddress.TryParse(addr,out ip)){
            Check(ip.AddressFamily==AddressFamily.InterNetworkV6&&addr.Contains(":")&&Regex.IsMatch(addr,@"\A[0-9a-f:.]+\z")&&
                !ip.IsIPv6Multicast&&!ip.IsIPv4MappedToIPv6&&!IPAddress.IsLoopback(ip)&&!ip.Equals(IPAddress.IPv6Any),
                "请输入规范的单播主机地址。");
            return ip.ToString().ToLowerInvariant();
        }
        Check(!Regex.IsMatch(addr,@"\A[0-9.]+\z")&&dnsName.IsMatch(addr),"地址不接受协议、端口、用户信息或路径。");
        return addr;
    }
    static string Field(string raw,int limit,bool required){
        string s=(raw??"").Trim();
        Check(!required||s.Length>0,"设备名称、地址和分组不能为空。");
        Check(s.Length<=limit&&!s.Any(c=>Char.IsControl(c)&&c!='\n')&&!Regex.IsMatch(s,@"[\u202a-\u202e\u2066-\u2069]"),"字段过长或包含不可显示字符。");
        Check(!secrets.IsMatch(s),"请勿在设备资料里填写令牌、密码、私钥或连接链接。");
        return s;
    }
    static void Normalize(Asset a){
        Check(a!=null&&IsId(a.id)&&kinds.Contains(a.kind),"设备标识或类型无效。");
        a.name=Field(a.name,48,true);a.host=Address(a.host);a.group=Field(a.group,28,true);
        a.note=Field((a.note??"").Replace("\r\n","\n"),400,false);
        Check(!a.name.Contains('\n')&&!a.group.Contains('\n'),"设备名称和分组应为单行。");
        Check(a.tags!=null&&a.tags.Length<=8,"最多可添加 8 个标签。");
        a.tags=a.tags.Select(t=>Field(t,20,true)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Check(a.tags.All(t=>!Regex.IsMatch(t,@"[\s,，]")),"标签内不支持空格或逗号。");
        Check(a.parent!=null&&(a.parent==""||IsId(a.parent))&&a.links!=null&&a.links.Length<=16&&
            a.links.All(IsId)&&a.links.Length==a.links.Distinct().Count(),"关联设备无效或超过 16 台。");
    }
    static void Validate(Book b){
        Check(b.records.Count<=Max,"本版设备库最多保存 256 台设备，含归档。");
        var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var a in b.records.Values){
            Normalize(a);
            if(a.archived){
                Check(a.parent==""&&a.links.Length==0,"归档设备不能保留拓扑关系。");
                continue;
            }
            Check(unique.Add(a.group+"\0"+a.host),"该分组已存在相同地址。");
            var cur=a;
            var chain=new HashSet<string>{a.id};
            while(cur.parent!=""){
                cur=b.Require(cur.parent);
                Check(!cur.archived&&chain.Add(cur.id),"上级设备已归档或形成循环，请重新选择。");
            }
            foreach(string peer in a.links){
                var remote=b.Require(peer);
                Check(peer!=a.id&&peer!=a.parent&&remote.parent!=a.id&&!remote.archived&&remote.links.Contains(a.id),
                    "额外连接应与上下级关系分开，且不能连接自己或已归档设备。");
            }
        }
    }
    string Seal(string scope,string id,object data){
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(data)),
               Encoding.UTF8.GetBytes("RouteDeck/1/"+scope+"/"+id),DataProtectionScope.CurrentUser));
    }
    T Open<T>(string scope,string id,string value){
        if(value==null||value.Length>90000)throw new InvalidDataException();
        var plain=ProtectedData.Unprotect(Convert.FromBase64String(value),Encoding.UTF8.GetBytes("RouteDeck/1/"+scope+"/"+id),DataProtectionScope.CurrentUser);
        return json.Deserialize<T>(Encoding.UTF8.GetString(plain));
    }
    Book Load(){
        var b=new Book{revision=Int32.Parse(db.Run("SELECT revision FROM stamp WHERE singleton=1").Single()[0],CultureInfo.InvariantCulture)};
        foreach(var row in db.Run("SELECT id,body FROM asset ORDER BY rowid")){
            var a=Open<Asset>("device",row[0],row[1]);
            Check(a!=null&&a.id==row[0],"设备记录未通过核对。");
            b.records.Add(a.id,a);
        }
        foreach(var row in db.Run("SELECT id FROM access_ref")){
            b.Require(row[0]);b.credentials.Add(row[0]);
        }
        Validate(b);return b;
    }
    internal Book Read(){
        db.Run("BEGIN");
        try{var b=Load();db.Run("COMMIT");return b;}
        catch{db.Run("ROLLBACK");throw;}
    }
    void Change(int rev,Action<Book> action){
        db.Run("BEGIN IMMEDIATE");
        try{
            var b=Load();
            Check(rev==b.revision,"设备库已更新，请刷新后重试。");
            action(b);Validate(b);
            db.Run("UPDATE stamp SET revision=revision+1 WHERE singleton=1");
            db.Run("COMMIT");
        }catch{db.Run("ROLLBACK");throw;}
    }
    void Save(Asset a,bool fresh){
        a.modified=(DateTime.UtcNow.Ticks-621355968000000000L)/10000;
        if(fresh)db.Run("INSERT INTO asset(id,body) VALUES(?,?)",a.id,Seal("device",a.id,a));
        else db.Run("UPDATE asset SET body=? WHERE id=?",Seal("device",a.id,a),a.id);
    }
    void SetPeers(Book b,Asset next){
        foreach(var peer in b.records.Values){
            if(peer.id==next.id)continue;
            bool connect=next.links.Contains(peer.id);
            if(connect==peer.links.Contains(next.id))continue;
            peer.links=connect?peer.links.Concat(new[]{next.id}).ToArray():peer.links.Where(x=>x!=next.id).ToArray();
            Save(peer,false);
        }
    }
    internal string Put(int rev,Asset a){
        bool fresh=a!=null&&a.id=="";
        if(fresh)a.id=Guid.NewGuid().ToString("N");
        Normalize(a);
        Change(rev,b=>{
            if(!fresh){
                var old=b.Require(a.id);
                Check(!old.archived,"请先还原归档设备。");
                Check(!b.credentials.Contains(a.id)||(old.host==a.host&&old.kind==a.kind&&old.group==a.group),
                    "更改地址、类型或分组前，请先在凭据管理中解除绑定。");
            }
            a.archived=false;b.records[a.id]=a;
            SetPeers(b,a);Save(a,fresh);
        });
        return a.id;
    }
    internal void Archive(int rev,string id,bool archive){
        Change(rev,b=>{
            var a=b.Require(id);
            Check(a.archived!=archive,"设备状态已改变。");
            Check(!b.records.Values.Any(other=>other.parent==a.id),"请先调整下级设备的上级关系。");
            a.archived=archive;a.parent="";a.links=new string[0];
            SetPeers(b,a);Save(a,false);
        });
    }
    internal void Remove(int rev,string id){
        Change(rev,b=>{
            Check(b.Require(id).archived&&!b.credentials.Contains(id),"请先归档设备并解除凭据绑定。");
            db.Run("DELETE FROM asset WHERE id=?",id);b.records.Remove(id);
        });
    }
    internal void Bind(int rev,string id,LinuxProfile p){
        Change(rev,b=>{
            Asset a=b.Require(id);
            if(p==null){
                Check(b.credentials.Contains(id),"没有凭据可解除。");
                db.Run("DELETE FROM access_ref WHERE id=?",id);
            }else{
                Check(!a.archived&&p.address==a.host,"设备地址已变化或设备已归档。");
                p.ValidateIdentity();
                db.Run("INSERT OR REPLACE INTO access_ref(id,body) VALUES(?,?)",id,Seal("ssh",id,p));
            }
        });
    }
    internal LinuxProfile Identity(Asset a){
        var rows=db.Run("SELECT body FROM access_ref WHERE id=?",a.id);
        if(rows.Count==0)return null;
        var p=Open<LinuxProfile>("ssh",a.id,rows[0][0]);
        Check(a.host==p.address,"凭据目标与资产地址不一致。");
        return p;
    }
    public void Dispose(){db.Dispose();}
}
}
