using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed class LinuxStatus:ScreenBase {
    internal LinuxSnapshot LastResult {get;private set;}
    internal DateTime CheckedAt {get;private set;}
    readonly TextBox address,port,user,identity;
    readonly Button query,save,forget,browse;
    readonly Label notice,kernel,uptime,when;
    readonly Label[] values=new Label[4];
    readonly State link;
    readonly string key;
    readonly bool fixture;
    readonly bool fromAsset;
    bool pending;

    internal LinuxStatus(State s,string suggested,bool sample,LinuxProfile asset=null):base("枢径 RouteDeck Live    /    小主机状态",738,574){
        StartPosition=FormStartPosition.CenterParent;
        link=s;fixture=sample;fromAsset=asset!=null;
        key="linux-"+new Guid(s.guid).ToString("N");
        LabelAt("小主机状态",26,18,238,38,17,White,true);
        var badge=LabelAt(sample?"离线样本  /  未连接":"SSH  /  只读查询",473,18,237,38,10,Amber,true);
        badge.TextAlign=ContentAlignment.MiddleRight;
        LabelAt("仅连接本子网的一台 Linux 主机。需要已验证的主机指纹和可用的公钥身份。",26,58,686,25,10,Dim);
        LabelAt("主机 IPv4",26,101,245,23,10,White);
        LabelAt("端口",287,101,100,23,10,White);
        LabelAt("登录用户",409,101,302,23,10,White);
        address=Input("小主机地址",26,131,244);
        port=Input("SSH 端口",287,131,104);
        port.MaxLength=5;
        user=Input("SSH 用户名",409,131,302);
        user.MaxLength=64;
        LabelAt("本地密钥路径    /    可选，留空使用已有身份。不要输入密码或私钥内容。",26,175,685,25,10,Dim);
        identity=Input("本地密钥文件路径",26,207,577);
        identity.MaxLength=250;identity.ReadOnly=true;
        browse=ActionAt("选择…",617,206,94,32,PanelColor);
        query=ActionAt("查询一次",26,259,149,38,Amber);
        save=ActionAt("加密保存连接",189,259,149,38,PanelColor);
        forget=ActionAt("清除记录",352,259,128,38,PanelColor);
        var clear=ActionAt("取消指定密钥",564,259,147,38,PanelColor);
        notice=LabelAt("核对地址后手动查询。保存连接不会发起请求。",26,305,685,44,10,Dim);
        when=LabelAt("",26,351,685,25,10,Dim,true);
        kernel=LabelAt("",26,383,423,29,11,White,true);
        uptime=LabelAt("",461,383,250,29,11,White,true);
        for(int i=0;i<values.Length;i++){
            int x=26+(i%2)*352,y=423+(i/2)*45;
            var name=LabelAt("   "+LinuxSnapshot.Units[i],x,y,193,39,10,White,true);
            name.BackColor=PanelColor;
            values[i]=LabelAt("",x+193,y,140,39,10,Dim,true);
            values[i].TextAlign=ContentAlignment.MiddleCenter;
            values[i].BackColor=PanelColor;
        }
        LabelAt("状态来自同名 systemd 服务。服务运行中不代表代理可用或流量经过该主机。",26,522,686,32,9,Dim);
        foreach(var input in new[]{address,user,port,identity})input.TextChanged+=delegate{
            ResetResults();Report("核对地址后手动查询。保存连接不会发起请求。",Dim);
        };
        address.Text=Addr.InLan(link.ip,link.prefix,suggested)?suggested:"";
        port.Text="22";
        if(fromAsset){
            if(asset.address!=suggested||address.Text!=suggested)throw new InvalidOperationException("设备不在当前子网。");
            port.Text=asset.port.ToString();user.Text=asset.user;identity.Text=asset.identity;
            save.Visible=forget.Visible=false;
            Report("设备台账的独立连接。请核对地址后查询，临时调整不会保存。",Amber);
        }else if(sample)user.Text="operator";
        else {
            try{
                var p=Vault.Load<LinuxProfile>(key);
                if(p!=null){
                    if(Addr.InLan(s.ip,s.prefix,p.address)){
                        address.Text=p.address;port.Text=p.port.ToString();user.Text=p.user;identity.Text=p.identity;
                        Report("已载入此网卡的连接记录。请核实当前局域网与目标身份。",Amber);
                    }else Report("已存地址不在当前子网，未载入连接记录。",Amber);
                }
            }catch(Exception){Report("无法解密保存的连接。可重新填写或清除记录。",Red);}
        }
        browse.Click+=delegate{
            using(var f=new OpenFileDialog{Title="选择本地 OpenSSH 密钥文件",CheckFileExists=true,RestoreDirectory=true}){
                if(f.ShowDialog(this)==DialogResult.OK)identity.Text=f.FileName;
            }
        };
        clear.Click+=delegate{identity.Clear();};
        save.Click+=delegate{
            if(fixture||pending||fromAsset)return;
            try{Vault.Save(key,Fields());Report("已为当前网卡加密保存连接信息。没有复制密钥。",Green);}
            catch(InvalidOperationException ex){Report(ex.Message,Red);}
            catch(Exception){Report("无法保存，请检查本地目录权限。",Red);}
        };
        forget.Click+=delegate{
            if(fixture||pending||fromAsset)return;
            if(MessageBox.Show(this,"清除该网卡保存的连接信息？密钥文件会保留。","清除记录",MessageBoxButtons.YesNo,
              MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{
                if(Vault.Exists(key))Vault.Clear(key);
                address.Clear();port.Text="22";user.Clear();identity.Clear();
                Report("已清除本地连接信息。",Dim);
            }catch(Exception){Report("无法清除本地连接记录，请检查目录权限。",Red);}
        };
        query.Click+=async delegate{
            if(fixture||pending)return;
            ResetResults();
            pending=true;clear.Enabled=false;
            Available(false);
            try{
                var p=Fields();
                Report("正在复核网卡与主机身份，等待只读结果…",Amber);
                var snapshot=await Task.Run(()=>HostProbe.Read(link,p));
                Display(snapshot);
            }catch(InvalidOperationException ex){Report(ex.Message,Red);}
            catch(TimeoutException ex){Report(ex.Message,Red);}
            catch(Exception){Report("无法完成查询，请检查 OpenSSH 和本地网卡。",Red);}
            finally{pending=false;clear.Enabled=true;Available(true);}
        };
        FormClosing+=delegate(object o,FormClosingEventArgs e){
            if(pending&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Report("正在等待当前查询结束，请稍候关闭。",Amber);}
        };
        Available(!fixture);clear.Enabled=!fixture;
        if(!fixture&&HostProbe.Client()==null)Report("未找到系统或 Git 自带的 OpenSSH。当前仅可保存连接。",Amber);
        KeyPreview=true;
        KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
    }
    void Available(bool enabled){
        save.Enabled=forget.Enabled=enabled&&!fromAsset;
        browse.Enabled=enabled;
        query.Enabled=enabled&&HostProbe.Client()!=null;
        address.ReadOnly=!enabled||fromAsset;
        port.ReadOnly=user.ReadOnly=!enabled;
    }
    LinuxProfile Fields(){
        int number;
        Int32.TryParse(port.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out number);
        var profile=new LinuxProfile{address=address.Text.Trim(),user=user.Text.Trim(),port=number,identity=identity.Text};
        profile.Validate(link);
        return profile;
    }
    void Report(string text,Color color){notice.Text=text;notice.ForeColor=color;}
    void ResetResults(){
        LastResult=null;
        when.Text="尚无本次查询结果";kernel.Text="Linux 内核    —";uptime.Text="运行时间    —";
        foreach(var value in values){value.Text="—";value.ForeColor=Dim;}
    }
    internal void Display(LinuxSnapshot result){
        LastResult=result;CheckedAt=DateTime.UtcNow;
        Report(fixture?"离线样本，未发送任何 SSH 请求。":"已收到 Linux 状态。再次查询可刷新下方快照。",fixture?Amber:Green);
        when.Text=fixture?"示例快照":"快照时间    "+DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss")+"   ·   本机时间";
        kernel.Text="Linux   "+result.kernel;
        var duration=TimeSpan.FromSeconds(result.seconds);
        uptime.Text=String.Format("运行   {0} 天 {1} 小时 {2} 分",duration.Days,duration.Hours,duration.Minutes);
        for(int i=0;i<values.Length;i++){
            var state=result.states[i];
            values[i].Text=LinuxSnapshot.States[state];
            values[i].ForeColor=state=="active"?Green:state=="failed"?Red:state=="unknown"||state=="missing"?Dim:Amber;
        }
    }
}
}
