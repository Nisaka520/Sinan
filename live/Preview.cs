using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace RouteDeckLive {
// Only the model and RAM are reachable through this adapter. A separate fake in tests
// provides an independent implementation of the same interface.
internal sealed class Rehearsal:IAdapter {
    sealed class Interruption:Exception{}
    internal readonly List<string> forward=new List<string>(),back=new List<string>();
    internal bool interrupted,restored;
    State state;
    readonly int breakAt;
    readonly bool separate;
    bool returning;
    static State Copy(State value){
        var json=new JavaScriptSerializer();
        return json.Deserialize<State>(json.Serialize(value));
    }
    internal Rehearsal(State initial,Plan target,int failAt,bool twoStores){
        state=Copy(initial);breakAt=failAt;separate=twoStores;
        var job=new Change{before=initial,target=target};
        var tx=new SwitchTransaction(job,this);
        try{tx.Apply();}
        catch(Interruption){interrupted=true;}
        returning=true;
        tx.Revert();
        restored=initial.Same(Read(initial.index));
        if(!restored)throw new InvalidOperationException("模拟回退与原配置不一致。");
    }
    void Check(int index){
        if(state.index!=index)throw new InvalidOperationException("演练中接口标识发生变化。");
    }
    public State Read(int index){Check(index);return Copy(state);}
    void Log(string text){
        var list=returning?back:forward;
        list.Add(text);
        if(!returning&&breakAt==forward.Count)throw new Interruption();
    }
    public void Add(int i,string gateway,int metric,bool activeOnly){
        Check(i);
        var route=new Route{gateway=gateway,metric=metric};
        if(!activeOnly)state.saved=state.saved.Concat(new[]{route}).ToArray();
        if(activeOnly||!separate)state.active=state.active.Concat(new[]{route}).ToArray();
        Log((activeOnly?"激活路由":separate?"添加持久路由":"添加默认路由")+"    "+gateway+"    跃点数 "+metric);
    }
    public void Remove(int i,string gateway){
        Check(i);
        state.active=state.active.Where(r=>r.gateway!=gateway).ToArray();
        state.saved=state.saved.Where(r=>r.gateway!=gateway).ToArray();
        if(state.active.Length==0||state.saved.Length==0)throw new InvalidOperationException("演练检测到丢失默认路由。");
        Log("移除旧路由    "+gateway);
    }
    public void SetDns(int i,string address,string registration){
        Check(i);
        state.dns=new[]{address};state.registration=registration;
        Log("设置首选 DNS    "+address);
    }
    public void AppendDns(int i,string address,int position){
        Check(i);
        if(position!=state.dns.Length+1)throw new InvalidOperationException("演练检测到 DNS 顺序错误。");
        state.dns=state.dns.Concat(new[]{address}).ToArray();
        Log("追加 DNS    "+address+"    第 "+position+" 位");
    }
}
internal sealed class Preview:ScreenBase {
    readonly State original;
    readonly Plan[] options;
    readonly Button[] paths=new Button[2];
    readonly Label outcome,compare;
    readonly CheckBox split;
    readonly ComboBox failure;
    readonly Label[] sections=new Label[2],details=new Label[2];
    bool rendering;
    int selected;
    internal Preview(State source,Plan direct,Plan proxy):base("枢径 RouteDeck Live    /    只读预检与切换演练",806,620){
        original=source;options=new[]{direct,proxy};
        StartPosition=FormStartPosition.CenterParent;
        LabelAt("只读预检与切换演练",25,15,370,35,16,White,true);
        var badge=LabelAt("内存副本   /   不改网，不发起连接",398,19,381,29,10,Amber,true);
        badge.TextAlign=ContentAlignment.MiddleRight;
        LabelAt(original.name+"    ·    "+source.ip+"/"+source.prefix+"    ·    接口 "+source.index+"    ·    "+source.guid,25,58,755,28,10,Dim);
        string info=(source.hardware?"物理接口":"虚拟接口")+"   /   "+(source.manual?"手动 IPv4":"自动或其他")+" × "+source.addressCount+
          "   /   "+(source.staticDns?"静态 DNS":"自动或其他 DNS")+"   /   活动路由 "+source.active.Length+"，持久路由 "+source.saved.Length+
          "，其他接口 "+source.otherRoutes+"   /   IPv6 网关 "+source.v6Gateway.Length;
        LabelAt(info,25,88,754,27,10,Dim);
        paths[0]=ActionAt("主路由直连",25,129,158,37,PanelColor);
        paths[1]=ActionAt("小主机分流",193,129,158,37,PanelColor);
        split=new CheckBox{Text="模拟持久表与活动表分步生效",ForeColor=White,AutoSize=false};
        Place(split,516,129,265,37);
        compare=LabelAt("",25,175,756,59,10,White);
        LabelAt("模拟中断点",25,246,113,32,10,Dim);
        failure=new ComboBox{AccessibleName="模拟中断点",DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
            BackColor=PanelColor,ForeColor=White,IntegralHeight=true,Font=Face(10,false)};
        failure.DrawMode=DrawMode.OwnerDrawFixed;failure.ItemHeight=S(25);
        failure.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0)return;
            var bg=(e.State&DrawItemState.Selected)!=0?Color.FromArgb(65,59,48):PanelColor;
            using(var brush=new SolidBrush(bg))e.Graphics.FillRectangle(brush,e.Bounds);
            TextRenderer.DrawText(e.Graphics,"  "+failure.Items[e.Index],e.Font,e.Bounds,White,
                TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        Place(failure,139,249,641,34);
        outcome=LabelAt("",25,291,756,33,10,Green,true);
        for(int i=0;i<2;i++){
            int x=25+i*385;
            sections[i]=LabelAt("",x,331,370,37,11,i==0?Amber:Green,true);
            details[i]=LabelAt("",x,368,370,181,10,White);
            details[i].TextAlign=ContentAlignment.TopLeft;
            details[i].AccessibleName=i==0?"模拟切换步骤":"模拟恢复步骤";
            sections[i].BackColor=details[i].BackColor=PanelColor;
            sections[i].Padding=details[i].Padding=new Padding(S(12),0,S(6),0);
        }
        LabelAt("使用最近读取的网卡快照。演练不能判断目标是否可达，也不能验证系统写入。",25,561,626,37,9,Dim);
        var close=ActionAt("关闭",664,561,116,37,PanelColor);
        close.DialogResult=DialogResult.Cancel;CancelButton=close;
        paths[0].Click+=delegate{Choose(0);};
        paths[1].Click+=delegate{Choose(1);};
        split.CheckedChanged+=delegate{Choose(selected);};
        failure.SelectedIndexChanged+=delegate{if(!rendering)Run();};
        bool useProxy=false;
        try{source.Verify(proxy);useProxy=source.active.Length!=1||!proxy.Same(source.Current());}catch(InvalidOperationException){}
        Choose(useProxy?1:0);
    }
    void Choose(int next){
        selected=next;
        for(int i=0;i<2;i++){
            paths[i].BackColor=next==i?(i==0?Green:Amber):PanelColor;
            paths[i].ForeColor=next==i?Canvas:White;
        }
        rendering=true;
        failure.Items.Clear();
        failure.Items.Add("完整切换后模拟撤销");
        failure.SelectedIndex=0;
        rendering=false;
        Run();
    }
    void Section(int i,string title,List<string> list){
        sections[i].Text=title+"    ·    "+list.Count+" 步";
        details[i].Text=String.Join("\n",list.Select((line,n)=>(n+1).ToString("00")+"    "+line));
    }
    void Run(){
        var target=options[selected];
        failure.Enabled=false;
        sections[0].Text="切换";sections[1].Text="恢复";
        details[0].Text="";details[1].Text="没有执行任何写入。";
        compare.Text="当前    "+String.Join("、",original.active.Select(r=>r.gateway))+"    /    "+String.Join(" → ",original.dns)+
            "\n目标    "+target.gateway+"    /    "+String.Join(" → ",target.dns);
        outcome.ForeColor=Amber;
        try{
            original.Verify(target);
            var reason=original.Problem();
            if(reason!=null)throw new InvalidOperationException(reason);
            if(target.Same(original.Current())){
                outcome.Text="当前网关与 DNS 已匹配该方案。";
                details[0].Text="无需变更。可切换到另一条路径查看演练步骤。";
                return;
            }
            int step=failure.SelectedIndex;
            var trial=new Rehearsal(original,target,step,split.Checked);
            if(failure.Items.Count==1){
                for(int i=0;i<trial.forward.Count;i++)failure.Items.Add("第 "+(i+1)+" 步后中断    /    "+trial.forward[i]);
            }
            failure.Enabled=true;
            outcome.ForeColor=trial.interrupted?Amber:Green;
            outcome.Text=(trial.interrupted?"已模拟第 "+step+" 步后中断":"模拟切换完成")+"    /    已恢复原网关、DNS 顺序与跃点数";
            Section(0,"切换",trial.forward);
            Section(1,"恢复",trial.back);
        }catch(InvalidOperationException ex){
            outcome.Text="无法演练    /    "+ex.Message;
            details[0].Text="请核对方案和接口条件。修改表单后重新打开预检，或先按 Ctrl+R 刷新网卡。";
            if(original.Problem()!=null)details[0].Text+="\n\n当前接口    /    "+original.Problem();
        }
    }
}
}
