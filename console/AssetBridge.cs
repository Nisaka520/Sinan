using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
internal sealed class IdentityEditor:ScreenBase {
    internal LinuxProfile Result;
    internal IdentityEditor(Asset device,LinuxProfile current):base("司南    /    SSH 凭据",608,415){
        StartPosition=FormStartPosition.CenterParent;
        LabelAt("SSH 登录身份",24,14,314,39,16,White,true);
        LabelAt("仅限本机  /  当前用户加密",352,17,235,35,10,Green,true);
        LabelAt(device.name+"    /    "+device.host,24,59,558,32,11,White,true);
        LabelAt("登录用户",24,106,380,22,10,Dim);
        LabelAt("SSH 端口",436,106,146,22,10,Dim);
        var user=Input("登录用户",24,135,394);user.MaxLength=64;
        var port=Input("SSH 端口",436,135,146);port.MaxLength=5;
        user.Text=current==null?"":current.user;
        port.Text=current==null?"22":current.port.ToString(CultureInfo.InvariantCulture);
        LabelAt("密钥文件位置    /    可选，留空使用 OpenSSH 已有身份",24,183,556,27,10,Dim);
        var path=Input("本地密钥路径",24,216,386);
        path.MaxLength=250;path.ReadOnly=true;
        path.Text=current==null?"":current.identity;
        var browse=ActionAt("选择…",421,215,78,32,PanelColor);
        var reset=ActionAt("清空",509,215,73,32,PanelColor);
        browse.Click+=delegate{
            using(var picker=new OpenFileDialog{Title="选择已有本机密钥文件",CheckFileExists=true,RestoreDirectory=true}){
                if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.FileName;
            }
        };
        reset.Click+=delegate{path.Clear();};
        var hint=LabelAt("只保存用户名、端口与文件位置。不读取私钥正文，也不会向网页传递登录信息。保存不会连接目标。",24,258,558,60,10,Dim);
        var remove=ActionAt("解除绑定",24,344,124,40,PanelColor);
        remove.Visible=current!=null;remove.ForeColor=Red;
        remove.Click+=delegate{
            if(MessageBox.Show(this,"从本机移除该设备的连接记录？原密钥文件将保留。","司南",MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes){Result=null;DialogResult=DialogResult.OK;}
        };
        var cancel=ActionAt("取消",300,344,118,40,PanelColor);
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        var save=ActionAt("加密保存",431,344,151,40,Amber);
        save.Enabled=!device.archived;
        if(device.archived)hint.Text="已归档设备只能解除绑定。编辑身份前请还原设备。";
        save.Click+=delegate{
            try{
                int n;Int32.TryParse(port.Text,NumberStyles.None,CultureInfo.InvariantCulture,out n);
                var p=new LinuxProfile{address=device.host,user=user.Text.Trim(),port=n,identity=path.Text};
                p.ValidateIdentity();
                Result=p;DialogResult=DialogResult.OK;
            }catch(InvalidOperationException e){hint.ForeColor=Red;hint.Text=e.Message;}
             catch{hint.ForeColor=Red;hint.Text="无法确认身份信息。请检查密钥文件位置。";}
        };
    }
}
internal sealed partial class ConsoleHost {
#if DECKTEST
    readonly string catalogFile=Path.GetFullPath(Path.Combine("work","catalog-"+Guid.NewGuid().ToString("N")+".db"));
#else
    readonly string catalogFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                            "RouteDeck","Console","assets.db");
#endif
    static Asset ReadDraft(string text){
        var body=new JavaScriptSerializer{RecursionLimit=5,MaxJsonLength=8192}.DeserializeObject(text) as Dictionary<string,object>;
        var fields=new[]{"id","name","kind","group","host","parent","tags","links","note"};
        Catalog.Check(body!=null&&body.Count==fields.Length&&fields.All(k=>body.ContainsKey(k)),"只接受规定的设备字段。");
        foreach(var k in fields){
            if(k=="tags"||k=="links"){
                var list=body[k] as object[];
                Catalog.Check(list!=null&&list.All(x=>x is string),"标签或连接必须是列表。");
            }else Catalog.Check(body[k] is string,"设备字段类型无效。");
        }
        return new Asset{id=(string)body["id"],name=(string)body["name"],group=(string)body["group"],
            kind=(string)body["kind"],host=(string)body["host"],parent=(string)body["parent"],
            tags=((object[])body["tags"]).Cast<string>().ToArray(),links=((object[])body["links"]).Cast<string>().ToArray(),note=(string)body["note"]};
    }
    static object View(Book b,string message,string selected){
        // Explicit projection: never serialize LinuxProfile, decrypted identities, database paths or command lines.
        return new{kind="inventory",version=b.revision,message,selected,devices=b.records.Values.Select(a=>
            new{a.id,a.name,a.kind,a.host,a.group,a.parent,a.note,a.tags,a.links,a.archived,a.modified,bound=b.credentials.Contains(a.id)}).ToArray()};
    }
    void Inventory(string command){
        if(inDialog)return;
        inDialog=true;
        bool initial=command=="inv:read";
        try{
            using(var catalog=new Catalog(catalogFile)){
                if(initial){EmitInventory(catalog.Read(),"","");return;}
                var action=command.Substring(4).Split(new[]{'|'},3);
                int version;
                if(action.Length!=3||!Int32.TryParse(action[1],NumberStyles.None,CultureInfo.InvariantCulture,out version))return;
                if(action[0]=="backup"||action[0]=="merge"){
#if !DECKTEST
                    if(action[2]=="")Transfer(catalog,version,action[0]=="backup");
#endif
                    return;
                }
                string id=action[2],message="";
                if(action[0]=="put"){
                    var draft=ReadDraft(action[2]);
                    bool isNew=draft.id=="";
                    id=catalog.Put(version,draft);
                    message=isNew?"已添加设备":"已更新设备";
                }else{
                    if(!Catalog.IsId(id))return;
                    Book b=catalog.Read();
                    Catalog.Check(b.revision==version,"设备库已更新，请先重新加载。");
                    var a=b.Require(id);
                    switch(action[0]){
                        case "archive":case "restore":
                            catalog.Archive(version,id,action[0]=="archive");
                            message=action[0]=="archive"?"已归档设备":"已还原设备";
                            break;
                        case "purge":
#if !DECKTEST
                            if(!a.archived||!Ask("永久删除已归档的「"+a.name+"」？此操作无法撤销。","司南  /  本机设备库"))return;
                            catalog.Remove(version,id);message="已永久删除设备";id="";break;
#else
                            return;
#endif
                        case "identity":
#if !DECKTEST
                            using(var form=new IdentityEditor(a,catalog.Identity(a))){
                                if(form.ShowDialog(this)!=DialogResult.OK)return;
                                catalog.Bind(version,id,form.Result);
                                message=form.Result==null?"已解除 SSH 凭据绑定":"已加密保存 SSH 身份";
                            }
                            break;
#else
                            return;
#endif
                        case "query":
#if !DECKTEST
                            Catalog.Check(!a.archived&&a.kind=="linux"&&state!=null&&!loading&&
                                Addr.InLan(state.ip,state.prefix,a.host),"仅能手动查询当前网段内的 Linux IPv4 设备。");
                            var profile=catalog.Identity(a)??new LinuxProfile{address=a.host,user="",port=22,identity=""};
                            using(var form=new LinuxStatus(state,a.host,false,profile)){
                                form.ShowDialog(this);
                                var result=form.LastResult;
                                if(result==null)return;
                                Emit(new{kind="deviceStatus",id,version,when=Ms(form.CheckedAt),result.kernel,result.seconds,
                                    states=result.states.Select(k=>LinuxSnapshot.States[k]).ToArray()});
                            }
#endif
                            return;
                        case "cloud":
#if !DECKTEST
                            QueryCloud(a,version,b.credentials.Contains(id),catalog);
#endif
                            return;
                        default:return;
                    }
                }
                EmitInventory(catalog.Read(),message,id);
                GatewayCapability();
            }
        }catch(InventoryIssue issue){Emit(new{kind="inventoryError",initial,text=issue.Message});}
         catch(Exception){Emit(new{kind="inventoryError",initial,text="设备库读写失败。请核对当前 Windows 用户、数据库文件和系统 SQLite 组件。"});}
        finally{inDialog=false;}
    }
#if !DECKTEST
    void QueryCloud(Asset asset,int version,bool bound,Catalog catalog){
        var selected=state;
        int requested=revision;
        CloudStatus result=null;
        string error="";
        try{
            CloudStatus.Target(asset,bound);
            Catalog.Check(!loading&&!probing&&!observing&&selected!=null&&CloudStatus.PathMatches(ReferenceFile,selected),
                "请先核对当前网卡并匹配本机保护路径基准。");
            var login=catalog.Identity(asset);
            Catalog.Check(login!=null,"请先为此设备绑定 OpenSSH 身份。");
            string reference=ReferenceFile;
            using(var form=new CloudWindow(asset,login.port,()=>{
                using(var current=new Catalog(catalogFile)){
                    var book=current.Read();
                    Catalog.Check(book.revision==version,"设备库已更新，请关闭窗口并重新核对。");
                    var device=book.Require(asset.id);
                    CloudStatus.Target(device,book.credentials.Contains(asset.id));
                    var identity=current.Identity(device);
                    Catalog.Check(identity!=null&&identity.address==login.address&&identity.user==login.user&&
                        identity.port==login.port&&identity.identity==login.identity,"SSH 绑定已变化，请重新核对。");
                }
                return CloudStatus.Query(selected,reference,login);
            })){
                if(form.ShowDialog(this)==DialogResult.OK)result=form.Result;
            }
            if(result!=null){
                using(var current=new Catalog(catalogFile)){
                    Catalog.Check(current.Read().revision==version,"查询期间设备库已更新，结果已丢弃。");
                }
            }
        }catch(InventoryIssue issue){error=issue.Message;result=null;}
         catch(Exception){error="未能确认云资产或登录身份。";result=null;}
        Emit(new{kind="cloudStatus",id=asset.id,version,revision=requested,error,result=result==null?null:new{
            when=Ms(DateTime.UtcNow),result.kernel,result.seconds,result.load,result.memoryKiB,result.availableKiB,
            result.diskKiB,result.diskAvailableKiB}});
    }
#endif
}
}
