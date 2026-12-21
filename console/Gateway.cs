using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RouteDeckLive {
// Bound to both the adapter and the protected next hop. Never part of a WebView message.
internal sealed class GatewayApi {
    public string adapter,gateway,secret;
    public int port;
    internal static GatewayApi Default(State s){
        Guid id;
        Catalog.Check(Guid.TryParse(s.guid,out id)&&id!=Guid.Empty&&s.active.Length==1&&
            Addr.Valid(s.active[0].gateway),"控制口需要有效的保护网关。");
        return new GatewayApi{adapter=id.ToString("N"),gateway=s.active[0].gateway,port=9090,secret=""};
    }
    string Key {get{return "gateway-api-"+adapter+"-"+gateway;}}
    internal void Validate(){
        Catalog.Check(port>=1&&port<=65535,"控制口端口应在 1 到 65535 之间。");
        const string invalid="控制口密钥不得包含控制字符或换行，最多 256 个 UTF-8 字节。";
        try{
            Catalog.Check(secret!=null&&secret.Length<=256&&!secret.Any(c=>Char.IsControl(c)||c=='\u2028'||c=='\u2029')&&
                new UTF8Encoding(false,true).GetByteCount(secret)<=256,invalid);
        }catch(EncoderFallbackException){throw new InventoryIssue(invalid);}
    }
    internal void CheckRoute(State s){
        var expected=Default(s);
        Catalog.Check(adapter==expected.adapter&&gateway==expected.gateway,"控制口与当前保护网关不匹配。");
        Validate();
    }
    internal static GatewayApi Read(State s,Func<string,GatewayApi> load=null){
        var fallback=Default(s);
#if !DECKTEST
        if(load==null)load=Vault.Load<GatewayApi>;
#endif
        try{
            var value=load==null?null:load(fallback.Key);
            if(value!=null){value.CheckRoute(s);return value;}
        }catch(Exception){ /* Never carry credentials across paths or corrupt records. */ }
        return fallback;
    }
    internal GatewayApi Edit(string text,string input,bool clear){
        int value;
        Catalog.Check(Int32.TryParse(text,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out value),"请输入有效的控制口端口。");
        Catalog.Check(value==port||clear||input.Length!=0||secret.Length==0,"更换端口请重新输入密钥或勾选清除。");
        var updated=new GatewayApi{adapter=adapter,gateway=gateway,port=value,
            secret=clear?"":input.Length==0?secret:input};
        updated.Validate();
        return updated;
    }
    internal string Summary(){
        return "127.0.0.1:"+port+(secret.Length==0?" · 无密钥":" · 已配置密钥");
    }
    internal void Save(State s){
        CheckRoute(s);
#if !DECKTEST
        Vault.Save(Key,this);
#endif
    }
}

internal sealed class GatewayReadingData {
    public string status,kernel;
    public int size,skipped;
    public int[] counts,udp;
    public int?[] stats;
    public int? cpu;
    public ProxySnapshot proxy;
    public AppRoute[] apps;
    internal string[] AppNames;
    public long seconds;
    public string[] states;
}

internal sealed partial class ConsoleHost {
    static string Collector(string name){
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
            return reader.ReadToEnd().Replace("\r","");
    }
    // No WebView value, address or process name can become part of the SSH script.
    internal static string GatewayScript(string pairs,out int size,GatewayApi api=null){
        var keys=pairs.Length==0?new string[0]:pairs.Split(',');
        size=keys.Length;
        Catalog.Check(size<=64&&keys.Distinct().Count()==size,"重复或过多的连接。");
        foreach(var key in keys){
            var ports=key.Split(':');
            Catalog.Check(ports.Length==2&&ports.All(p=>NumberField(p,65535)>0),"端口无效。");
        }
        api=api??new GatewayApi{port=9090,secret=""};
        api.Validate();
        var raw=Encoding.UTF8.GetBytes(api.secret);
        string encoded;
        try{encoded=Convert.ToBase64String(raw);}finally{Array.Clear(raw,0,raw.Length);}
        return HostProbe.Script()+
            "if command -v python3 >/dev/null 2>&1; then\npython3 -I -B - <<'RD_COLLECT'\n"+
            Collector("ProbeGateway.py").Replace("__RD_PAIRS__",pairs)
                .Replace("__RD_API_PORT__",api.port.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("__RD_API_TOKEN__",encoded)+
            "\nRD_COLLECT\nelse\nprintf 'metrics=-|-|-|-|-|-\\naudit=missing\\nproxy=-\\napps=\\nbytes=\\nudp=-\\n'\nfi\n";
    }
    internal static GatewayReadingData GatewayResult(string raw,int size,int skipped,string owners=null,bool requireTraffic=false,int appCount=3){
        const string error="小主机数据格式无效，未保留结果。";
        Catalog.Check(!String.IsNullOrEmpty(raw)&&Encoding.UTF8.GetByteCount(raw)<=8192,error);
        var lines=raw.Replace("\r\n","\n").TrimEnd('\n').Split('\n');
        bool hasTraffic=owners!=null&&(lines.Length==12||lines.Length==13);
        Catalog.Check(size>=0&&size<=64&&skipped>=0&&(hasTraffic||!requireTraffic&&lines.Length==(owners==null?8:10))&&
            lines[6].StartsWith("metrics=",StringComparison.Ordinal)&&lines[7].StartsWith("audit=",StringComparison.Ordinal),error);
        var sys=LinuxSnapshot.Parse(String.Join("\n",lines.Take(6)));
        var limits=new[]{1,1,100000000,100000,100,100};
        var fields=lines[6].Substring(8).Split('|');
        Catalog.Check(fields.Length==6||fields.Length==7,error);
        var stats=fields.Take(6).Select((v,i)=>v=="-"?(int?)null:NumberField(v,limits[i])).ToArray();
        int? cpu=fields.Length==6||fields[6]=="-"?(int?)null:NumberField(fields[6],100);
        var tokens=lines[7].Substring(6).Split('|');
        var status=tokens[0];
        int[] counts=null;
        if(status=="ok"||status=="partial"){
            Catalog.Check(size>0&&tokens.Length==11,error);
            counts=tokens.Skip(1).Select(t=>NumberField(t,size)).ToArray();
            // First five buckets are exclusive. The following counts overlap.
            int matched=size-counts[4],classified=matched-counts[3];
            int related=counts[5],relatedProxy=counts[8],relatedDirect=counts[9];
            Catalog.Check(counts.Take(5).Sum()==size&&counts[6]<=counts[0]&&counts[7]<=matched&&
                related<=matched&&relatedProxy<=counts[0]&&relatedDirect<=counts[1]&&
                relatedProxy+relatedDirect<=related&&related-relatedProxy-relatedDirect<=counts[2]+counts[3]&&
                (status!="partial"||classified==0),error);
        }else Catalog.Check(tokens.Length==1&&new[]{"auth","unavailable","invalid","missing","empty"}.Contains(status)&&
            (status!="empty"||size==0),error);
        ProxySnapshot proxy=null;
        AppRoute[] apps=null;
        int[] udp=null;
        if(owners!=null){
            ValidateAppRouteOwners(owners,size,appCount);
            proxy=ParseProxySnapshot(lines[8]);
            if(lines.Length==13)ParseLabels(proxy,lines[12]);
            apps=ParseAppRoutes(owners,lines[9],counts,hasTraffic?lines[10]:null,proxy==null?-1:proxy.groups.Length,appCount);
            Catalog.Check(status!="ok"||proxy!=null,error);
            Catalog.Check(status!="partial"||proxy==null,error);
        }
        if(hasTraffic){
            Catalog.Check(lines[11].StartsWith("udp=",StringComparison.Ordinal),error);
            string value=lines[11].Substring(4);
            if(counts==null)Catalog.Check(value=="-",error);
            else{
                const int responseLimit=4*1024*1024;
                var fieldsUdp=value.Split(',');
                Catalog.Check(fieldsUdp.Length==4,error);
                udp=fieldsUdp.Select(v=>NumberField(v,responseLimit)).ToArray();
                Catalog.Check(udp.Sum()<=responseLimit&&(status!="partial"||udp.Take(3).Sum()==0),error);
            }
        }
        return new GatewayReadingData{status=status,size=size,skipped=skipped,counts=counts,udp=udp,stats=stats,cpu=cpu,proxy=proxy,apps=apps,
            kernel=sys.kernel,seconds=sys.seconds,
            states=sys.states.Select(x=>LinuxSnapshot.States[x]).ToArray()};
    }
    static string SessionError(int code,string ignored){
        switch(code){
            case 51:return "本机系统 Python 未安装 Paramiko。可留空密码使用 OpenSSH 公钥。";
            case 52:return "主机身份未知或变更。请先通过可信渠道核对 known_hosts 和指纹。";
            case 53:return "登录失败，请核对普通账户和密码。未自动重试。";
            case 54:return "未取得完整状态，请核对 Linux 登录权限。";
            default:return "连接失败或超时，请核对端口和本机 Python 环境。";
        }
    }
    internal static ProcessStartInfo SessionStart(){
        var root=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var python=new[]{"312","313","314","311","310"}.Select(v=>Path.Combine(root,"Python"+v,"python.exe")).FirstOrDefault(File.Exists);
        Catalog.Check(python!=null,"未找到系统安装的 Python。可留空密码使用 OpenSSH 公钥。");
        string code=Collector("GatewaySession.py");
        Catalog.Check(!code.Contains("\""),"内置会话不可用。");
        return new ProcessStartInfo(python,"-I -B -c \""+code+"\"");
    }
    internal static GatewayReadingData QueryGateway(State original,string file,LinuxProfile login,string password,
        GatewayWatchSession watch=null,GatewayApi api=null,string[] extraApps=null){
        login.Validate(original);
        var current=GatewayPath(original,file,login,watch,"保护路径已变化，请刷新后核对。");
        var names=WatchedApps.Names(extraApps);
        var data=ConnectionText(current,true,extraApps).Split('|');
        Catalog.Check(data.Length==3,"未取得本机连接。");
        int skipped=NumberField(data[0],1000000),size;
        api=api??GatewayApi.Read(current);
        api.CheckRoute(current);
        string body=GatewayScript(data[1],out size,api);
        ValidateAppRouteOwners(data[2],size,names.Length);
        Catalog.Check(body.Length<=32768,"内置采样器超出长度限制。");
        ProcessStartInfo start;
        Func<int,string,string> error;
        bool withPassword=watch==null?!String.IsNullOrEmpty(password):watch.UsesPassword;
        if(!withPassword){
            var client=HostProbe.Client();
            if(watch!=null&&client==null)throw new GatewayWatchError("unsupported","未找到 OpenSSH。");
            Catalog.Check(client!=null,"未找到 OpenSSH。");
            start=new ProcessStartInfo(client,HostProbe.Arguments(current,login));
            error=HostProbe.Failure;
        }else{
            try{start=SessionStart();}
            catch(InventoryIssue e){if(watch==null)throw;throw new GatewayWatchError("unsupported",e.Message);}
            if(watch==null)
                body=new JavaScriptSerializer().Serialize(new{source=current.ip,login.address,login.port,login.user,password})+"\n"+body;
            error=SessionError;
        }
        string reason="connection";
        var bytes=watch!=null&&withPassword?watch.Input(current.ip,login,body):Encoding.UTF8.GetBytes(body);
        string raw;
        try{
            if(watch==null)raw=HostProbe.ExchangeText(start,20000,bytes,error);
            else raw=HostProbe.ExchangeText(start,20000,bytes,(code,stderr)=>{
                reason=GatewayTransportReason(withPassword,code,stderr);
                return error(code,stderr);
            },watch.Launch,withPassword);
        }catch(InvalidOperationException e){if(watch==null)throw;throw new GatewayWatchError(reason,e.Message);}
        finally{Array.Clear(bytes,0,bytes.Length);}
        GatewayPath(original,file,login,watch,"采样期间配置已变化，结果已丢弃。请刷新网卡。");
        try{
            var result=GatewayResult(raw,size,skipped,data[2],true,names.Length);
            result.AppNames=names;
            return result;
        }
        catch{if(watch==null)throw;throw new GatewayWatchError("data","网关返回无效数据，已丢弃本次结果。");}
    }
    static State GatewayPath(State original,string file,LinuxProfile login,GatewayWatchSession watch,string error){
        try{
            var current=ReadOnlyProbe.Read(0);
            Catalog.Check(original.Same(current)&&login.address==current.active[0].gateway&&
                PathReference.Inspect(file,current,new Plan[2])[0]=="match",error);
            return current;
        }catch{if(watch==null)throw;throw new GatewayWatchError("path",error);}
    }
    internal static string GatewayTransportReason(bool withPassword,int code,string stderr){
        if(withPassword){
            switch(code){
                case 51:return "unsupported";
                case 52:return "identity";
                case 53:return "auth";
                case 54:return "data";
                default:return "connection";
            }
        }
        string message=(stderr??"").ToLowerInvariant();
        if(message.Contains("identification has changed")||message.Contains("host key verification failed")||message.Contains("strict checking"))return "identity";
        if(message.Contains("permission denied")||message.Contains("load key")||message.Contains("bad permissions"))return "auth";
        if(message.Contains("timed out"))return "timeout";
        return code==42||code==43?"data":"connection";
    }
    internal static LinuxProfile SavedGatewayLogin(State current,string catalogPath,Func<string,LinuxProfile> loadVault){
        if(current==null||current.active==null||current.active.Length!=1||current.active[0]==null)return null;
        string gateway=current.active[0].gateway;
        if(!Addr.Valid(gateway))return null;
        Guid adapter;
        if(Guid.TryParse(current.guid,out adapter)&&adapter!=Guid.Empty){
            try{
                var saved=MatchingLogin(current,loadVault("linux-"+adapter.ToString("N")));
                if(saved!=null)return saved;
            }catch(Exception){ /* A missing or unreadable profile must not block manual login. */ }
        }
        try{return MatchingLogin(current,Catalog.GatewayIdentity(catalogPath,gateway));}
        catch(Exception){return null;}
    }
    internal static LinuxProfile MatchingLogin(State current,LinuxProfile profile){
        if(profile==null||current==null||current.active==null||current.active.Length!=1||
            current.active[0]==null||profile.address!=current.active[0].gateway)return null;
        try{profile.Validate(current);}
        catch(Exception){return null;}
        return new LinuxProfile{address=profile.address,user=profile.user,port=profile.port,identity=profile.identity};
    }
    LinuxProfile SavedGatewayLogin(State current){
#if DECKTEST
        if(MockLogin!=null)return MatchingLogin(current,MockLogin());
        return SavedGatewayLogin(current,catalogFile,k=>null);
#else
        return SavedGatewayLogin(current,catalogFile,Vault.Load<LinuxProfile>);
#endif
    }
#if DECKTEST
    Func<LinuxProfile> MockLogin {get;set;}
    Func<State,string,LinuxProfile,string,GatewayReadingData> MockQuick {get;set;}
#endif
    bool CanQuickGateway(){
        return PathReference.Inspect(ReferenceFile,state,plans)[0]=="match"&&SavedGatewayLogin(state)!=null;
    }
    void GatewayCapability(){
        Emit(new{kind="gatewayCapability",canQuickGateway=CanQuickGateway()});
    }
    async Task QuickGateway(){
        int requested=revision;
        var selected=state;
        var file=ReferenceFile;
        if(loading||observing||probing||inDialog||GatewayWatching||GatewayReading||
            PathReference.Inspect(file,selected,plans)[0]!="match"){
            Emit(GatewayMessage(requested,null,"当前路径未匹配或正在采样，请刷新后重试。"));
            return;
        }
        var login=SavedGatewayLogin(selected);
        if(login==null){
            // Let the UI apply the privacy mask before opening the native account dialog.
            Emit(GatewayMessage(requested,null,"请在联查设置中核对登录身份。",true));
            return;
        }
        GatewayReading=true;
        GatewayReadingData result=null;
        string error="";
        try{
#if DECKTEST
            result=await Task.Run(()=>MockQuick(selected,file,login,""));
#else
            var extra=extraApps;
            result=await Task.Run(()=>QueryGateway(selected,file,login,"",extraApps:extra));
#endif
            if(result.status=="auth"||result.status=="unavailable")
                error="控制口未连接或认证失败，请点「联查设置…」核对端口和密钥。";
        }catch(TimeoutException){error="联查超时，请点「联查设置…」核对端口。";}
         catch(Exception){error="联查失败，请刷新路径，或点「联查设置…」核对 SSH 公钥、主机指纹和端口。";}
        finally{GatewayReading=false;}
        if(!IsDisposed&&!exiting&&revision==requested&&selected==state)
            Emit(GatewayMessage(requested,result,error));
    }
    static object GatewayMessage(int requested,GatewayReadingData result,string error="",bool fallback=false){
        return new{kind="gateway",revision=requested,result,labels=DisplayLabels(result),appNames=result==null?null:result.AppNames,error,fallback};
    }
    void OpenGateway(){
        int requested=revision;
        GatewayReadingData result=null;
        inDialog=true;
        try{
            if(loading||observing||probing||PathReference.Inspect(ReferenceFile,state,plans)[0]!="match")return;
#if DECKTEST
            result=GatewayResult("kernel=6.1\nuptime=1728\nmihomo=active\nsing-box=missing\nAdGuardHome=active\nhostapd=inactive\nmetrics=1|0|45|4|32|45\naudit=ok|2|0|0|0|1|1|2|2|1|0\nproxy=1,2|selector,n1,2,n1,n2|hysteria2,1,32,60;trojan,1,111,180\napps=Ppm|1,1,0\nbytes=2048,4194304;0,8192;-\nudp=1,2,0,1\nlabels=UFJPWFk,SlAtTm9kZS1B,SlAtTm9kZS1C|8,3",3,1,"012",true,extraApps.Length+3);
            result.AppNames=WatchedApps.Names(extraApps);
#else
            using(var dialog=new GatewayWindow(state,ReferenceFile,SavedGatewayLogin(state),extraApps)){
                if(dialog.ShowDialog(this)==DialogResult.OK)result=dialog.Result;
            }
#endif
        }finally{
            inDialog=false;
            Emit(GatewayMessage(requested,result));
        }
    }
}
// Both dialogs keep identity data inside native controls. No password is read for prefill.
internal sealed class GatewayLoginFields {
    readonly TextBox user,port,secret;
    readonly LinuxProfile saved;
    readonly string originalPort;
    readonly State route;
    internal GatewayLoginFields(State route,LinuxProfile profile,TextBox user,TextBox port,TextBox secret,
                                Label notice,Button action,string hint){
        this.route=route;this.user=user;this.port=port;this.secret=secret;
        saved=ConsoleHost.MatchingLogin(route,profile);
        if(saved==null)return;
        user.Text=saved.user;
        originalPort=port.Text=saved.port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string standard=notice.Text;
        notice.Text=hint;
        EventHandler edited=delegate{notice.Text=UseSavedKey()?hint:standard;};
        user.TextChanged+=edited;port.TextChanged+=edited;secret.TextChanged+=edited;
        action.FindForm().ActiveControl=action;
    }
    bool UseSavedKey(){
        return saved!=null&&secret.TextLength==0&&user.Text==saved.user&&port.Text==originalPort&&
               route.active.Length==1&&route.active[0].gateway==saved.address;
    }
    internal LinuxProfile Login(){
        int value;
        if(!Int32.TryParse(port.Text,out value))value=0;
        return new LinuxProfile{user=user.Text.Trim(),port=value,address=route.active[0].gateway,
            identity=UseSavedKey()?saved.identity:null};
    }
}
internal sealed class GatewayWindow:ScreenBase {
    internal GatewayReadingData Result {get;private set;}
#if DECKTEST
    internal Func<LinuxProfile,string,GatewayReadingData> MockQuery {get;set;}
#endif
    readonly TextBox user,port,secret;
    readonly Label notice;
    readonly Button query,cancel;
    readonly State selected;
    readonly string reference;
    bool busy;
    readonly GatewayLoginFields fields;
    GatewayApi api;
    readonly TextBox apiPort,apiToken;
    readonly CheckBox clear=new CheckBox{Text="清除已保存密钥"};
    readonly Button save;
    readonly Label summary;
    readonly string[] extraApps;
    internal GatewayWindow(State s,string file,LinuxProfile saved=null,string[] extraApps=null):base("司南 Sinan    /    网关联查",658,552){
        StartPosition=FormStartPosition.CenterParent;
        selected=s;reference=file;this.extraApps=extraApps;
        LabelAt("核对保护网关    "+s.active[0].gateway,24,17,610,38,16,White,true);
        LabelAt("只读 SSH · 发送固定查询和最多 64 组端口号。节点名称仅在本机显示。",24,57,610,28,10,Dim);
        LabelAt("Linux 普通账户",24,100,370,24,10,White);
        LabelAt("SSH 端口",489,100,130,24,10,White);
        user=Input("普通账户",24,129,445);user.MaxLength=64;
        port=Input("SSH 端口",489,129,145);port.Text="22";port.MaxLength=5;
        LabelAt("本次登录密码    /    留空使用 OpenSSH 公钥或代理",24,178,610,24,10,White);
        secret=Input("仅本次登录密码",24,208,610);
        secret.UseSystemPasswordChar=true;secret.MaxLength=256;
        notice=LabelAt("只接受 known_hosts 已验证的主机。密码模式需系统 Python 和 Paramiko，密码不保存，也不传入网页。",24,247,610,57,10,Dim);
        api=GatewayApi.Read(s);
        LabelAt("本机 Mihomo 控制口（可选）",24,310,254,28,11,White,true);
        summary=LabelAt(api.Summary(),284,310,350,28,10,Green);
        LabelAt("回环端口",24,346,105,24,10,Dim);
        LabelAt("Bearer Secret    /    留空沿用原密钥",150,346,465,24,10,Dim);
        apiPort=Input("控制口端口",24,374,105);apiPort.MaxLength=5;apiPort.Text=api.port.ToString();
        apiToken=Input("控制口密钥",150,374,484);apiToken.UseSystemPasswordChar=true;apiToken.MaxLength=256;
        Place(clear,24,416,170,32);
        clear.CheckedChanged+=delegate{apiToken.Clear();apiToken.ClearUndo();apiToken.Enabled=!clear.Checked;};
        LabelAt("查询成功后加密保存控制口设置，仅限此网卡和网关。",202,416,432,32,10,Dim);
        query=ActionAt("查询一次",24,485,150,40,Amber);
        save=ActionAt("仅保存控制口",188,485,154,40,PanelColor);
        save.Click+=delegate{
            try{SaveApi(api.Edit(apiPort.Text,apiToken.Text,clear.Checked));}
            catch(InventoryIssue e){notice.Text=e.Message;}
            catch{notice.Text="控制口保存失败，请检查当前用户的本地存储。";}
        };
        cancel=ActionAt("取消",501,485,133,40,PanelColor);
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        fields=new GatewayLoginFields(s,saved,user,port,secret,notice,query,
            "已载入该网关保存的 SSH 身份，核对后点「查询一次」即可。仅接受已核实的主机。");
        query.Click+=async delegate{await Submit();};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;else ClearPassword();};
    }
    void SaveApi(GatewayApi updated){
        updated.Save(selected);
        api=updated;
        apiToken.Clear();apiToken.ClearUndo();clear.Checked=false;
        summary.Text="已保存 · "+api.Summary();
    }
    void ClearPassword(){
        secret.Clear();secret.ClearUndo();apiToken.Clear();apiToken.ClearUndo();
    }
    internal async Task Submit(){
        if(busy)return;
        var login=fields.Login();
        GatewayApi updated;
        try{updated=api.Edit(apiPort.Text,apiToken.Text,clear.Checked);}
        catch(InventoryIssue e){notice.ForeColor=Amber;notice.Text=e.Message;return;}
        string password=secret.Text;
        ClearPassword();
        busy=true;save.Enabled=apiPort.Enabled=apiToken.Enabled=clear.Enabled=query.Enabled=cancel.Enabled=user.Enabled=port.Enabled=secret.Enabled=false;
        try{
            notice.ForeColor=Dim;notice.Text="正在核对网卡、主机身份和连接样本，请稍候…";
#if DECKTEST
            Result=await Task.FromResult(MockQuery(login,password));
#else
            Result=await Task.Run(()=>ConsoleHost.QueryGateway(selected,reference,login,password,null,updated,extraApps));
#endif
            if(Result.status=="ok"||Result.status=="empty"){
                if(updated.secret!=api.secret||updated.port!=api.port){
                    try{SaveApi(updated);}
                    catch{Result=null;notice.Text="查询成功，但控制口保存失败。请检查本地存储。";}
                }
            }
        }catch(InventoryIssue e){notice.Text=e.Message;}
         catch(InvalidOperationException e){notice.Text=e.Message;}
         catch(TimeoutException){notice.Text="查询超时，已结束本次连接。";}
         catch{notice.Text="无法完成核对，请刷新网卡后再试。";}
        finally{
            password=null;busy=false;notice.ForeColor=Amber;
            save.Enabled=apiPort.Enabled=clear.Enabled=true;apiToken.Enabled=!clear.Checked;
            query.Enabled=cancel.Enabled=user.Enabled=port.Enabled=secret.Enabled=true;
        }
        if(Result!=null)DialogResult=DialogResult.OK;
    }
}
}
