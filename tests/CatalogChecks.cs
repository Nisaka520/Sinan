using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    static void RequireTest(bool ok,string what){if(!ok)throw new Exception("catalog: "+what);}
    static void Reject(Action action){
        try{action();}catch(InventoryIssue){return;}
        throw new Exception("catalog accepted invalid input");
    }
    static Asset Example(string host,string parent="",params string[] links){
        return new Asset{id="",kind="linux",name="临时 · 检查",group="Lab",tags=new[]{"测试","NAS","nas"},
            note="synthetic-note-6128\n' | <example>",host=host,parent=parent,links=links};
    }
    static void TestCatalog(){
        string file=Path.GetFullPath(Path.Combine("work","检查-"+Guid.NewGuid().ToString("N")+".db"));
        try{
            string one,two,three;
            foreach(var invalid in new[]{"192.0.2.999","127.0.0.1","ssh://test","[2001:db8::1]:22","user@host","host:22","a/b","::1","0","::","1.2.3"})
                try{Reject(()=>Catalog.Address(invalid));}catch{throw new Exception("address "+invalid);}
            RequireTest(Catalog.Address("SAMPLE.EXAMPLE")=="sample.example"&&Catalog.Address("2001:db8:0::8")=="2001:db8::8","canonical");
            Reject(()=>ReadDraft("{\"user\":\"unexpected\"}"));
            using(var c=new Catalog(file)){
                one=c.Put(0,Example("192.0.2.1"));
                two=c.Put(1,Example("192.0.2.2",one));
                three=c.Put(2,Example("192.0.2.3","",two));
                var b=c.Read();
                RequireTest(b.Require(two).links.Single()==three&&b.Require(one).tags.Length==2,"peers");
                var loop=b.Require(one);loop.parent=two;loop.links=new[]{three};
                Reject(()=>c.Put(3,loop));
                RequireTest(c.Read().Require(three).links.Single()==two,"rollback");
                Reject(()=>c.Archive(3,one,true));
                Reject(()=>c.Put(3,Example("192.0.2.4",one,one)));
                Reject(()=>c.Put(3,Example("192.0.2.3")));
                var secret=Example("192.0.2.5");secret.note="密码：不应留存";
                Reject(()=>c.Put(3,secret));
                var profile=new LinuxProfile{address="192.0.2.2",user="fake_user_71482",port=50231,identity=""};
                Reject(()=>c.Bind(3,one,profile));
                using(var editor=new IdentityEditor(b.Require(two),profile))RequireTest(editor.Result==null,"editor default");
                using(var window=new LinuxStatus(Fake.Fixture(),profile.address,true,profile)){
                    var boxes=window.Controls.OfType<TextBox>().ToDictionary(x=>x.AccessibleName);
                    RequireTest(boxes["小主机地址"].ReadOnly&&boxes["小主机地址"].Text==profile.address,"locked target");
                    RequireTest(boxes["SSH 用户名"].Text==profile.user&&boxes["SSH 端口"].Text=="50231","bound identity");
                    RequireTest(!window.Controls.OfType<Button>().Any(x=>x.Enabled&&
                        (x.Text=="加密保存连接"||x.Text=="清除记录"||x.Text=="查询一次")),"no global write or sample SSH");
                }
                c.Bind(3,two,profile);
                using(var other=new Catalog(file))Reject(()=>other.Put(3,Example("192.0.2.4")));
            }
            var bytes=File.ReadAllBytes(file);
            foreach(string s in new[]{"synthetic-note-6128","fake_user_71482","192.0.2.2","临时 · 检查"})
                RequireTest(!Encoding.UTF8.GetString(bytes).Contains(s)&&!Encoding.Unicode.GetString(bytes).Contains(s),"at rest");
            using(var c=new Catalog(file)){
                var b=c.Read();
                var payload=new JavaScriptSerializer().Serialize(View(b,"",""));
                RequireTest(b.revision==4&&b.credentials.Contains(two)&&c.Identity(b.Require(two)).user=="fake_user_71482","reopen");
                RequireTest(!payload.Contains("fake_user")&&!payload.Contains("\"port\"")&&!payload.Contains("\"identity\""),"boundary");
                var a=b.Require(two);a.host="192.0.2.5";Reject(()=>c.Put(4,a));
                a.host="192.0.2.2";a.group="Office";Reject(()=>c.Put(4,a));
                c.Archive(4,two,true);Reject(()=>c.Remove(5,two));
                RequireTest(c.Read().Require(three).links.Length==0,"detach");
                c.Bind(5,two,null);c.Archive(6,two,false);
                RequireTest(c.Read().Require(two).parent==""&&c.Identity(a)==null,"restore");
                Reject(()=>c.Remove(7,two));c.Archive(7,two,true);c.Remove(8,two);
                RequireTest(c.Read().records.Count==2,"purge");
            }
            using(var db=new LocalDb(file))db.Run("UPDATE asset SET body=(SELECT body FROM asset WHERE id=?) WHERE id=?",one,three);
            using(var c=new Catalog(file)){
                bool blocked=false;
                try{c.Read();}catch(CryptographicException){blocked=true;}
                RequireTest(blocked,"ciphertext binding");
            }
        }finally{if(File.Exists(file))File.Delete(file);}
    }
    async Task TestAssetPage(){
        var core=view.CoreWebView2;
        await Expect("book.version===0 && book.devices.length===0");
        await core.ExecuteScriptAsync("act('page7');act('asset:new');$('aName').value='测试库';$('aHost').value='192.0.2.17';$('aNote').value='one|two';act('asset:save')");
        await Expect("!$('modal').open && book.version===1 && book.devices[0].note==='one|two'");
        await core.ExecuteScriptAsync("act('asset:new');$('aName').value='重复';$('aHost').value='192.0.2.17';act('asset:save')");
        await Expect("$('modal').open&&$('feedback').innerText.includes('相同地址')");
        await core.ExecuteScriptAsync("act('dismiss');act('asset:edit');$('aTags').value='主机 备用';act('asset:save')");
        await Expect("book.version===2 && book.devices[0].tags.length===2");
        await core.ExecuteScriptAsync("act('asset:archive');act('asset:confirmArchive')");
        await Expect("book.version===3 && book.devices[0].archived");
        await core.ExecuteScriptAsync("act('asset:bin');act('asset:restore')");
        await Expect("book.version===4 && !book.devices[0].archived");
        await core.ExecuteScriptAsync("act('page0')");
    }
}
}
