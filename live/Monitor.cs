using System;
using System.Linq;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;

namespace RouteDeckLive {
internal class Reading {
    internal double Seconds;
    internal long Received,Sent;
}
internal class Rates {
    Reading prior;
    internal readonly List<double> Down=new List<double>(),Up=new List<double>();
    internal void Accept(Reading current){
        if(prior!=null){
            double elapsed=current.Seconds-prior.Seconds;
            if(elapsed>0&&elapsed<5&&current.Received>=prior.Received&&current.Sent>=prior.Sent){
                Down.Add((current.Received-prior.Received)/elapsed);
                Up.Add((current.Sent-prior.Sent)/elapsed);
                if(Down.Count>60){Down.RemoveAt(0);Up.RemoveAt(0);}
            }else{Down.Clear();Up.Clear();}
        }
        prior=current;
    }
    internal static Reading Read(string guid,double t){
        Guid id=Guid.Parse(guid);
        var found=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>{
            Guid current;return Guid.TryParse(n.Id,out current)&&current==id;
        });
        if(found==null||found.OperationalStatus!=OperationalStatus.Up)throw new InvalidOperationException("网卡已离线");
        var counters=found.GetIPStatistics();
        return new Reading{Seconds=t,Received=counters.BytesReceived,Sent=counters.BytesSent};
    }
    internal static string Format(double n){
        var units=new[]{"B","KiB","MiB","GiB","TiB"};
        int i=0;
        while(n>=1024&&i<units.Length-1){n/=1024;i++;}
        return n.ToString(i==0?"F0":"F2")+" "+units[i];
    }
}
internal sealed class Traffic : ScreenBase {
    readonly Timer timer=new Timer();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Label down,up,all,foot;
    readonly Panel plot=new Panel();
    readonly Rates stats=new Rates();
    readonly State state;
    readonly bool sample;
    internal Traffic(State source,bool simulation):base("枢径  /  本机流量 · 只读",710,436){
        state=source;sample=simulation;
        LabelAt("网卡流量    /    "+state.name,24,13,655,36,14,White,true);
        down=LabelAt("↓ 下载     等待采样",24,57,326,38,14,Amber,true);
        up=LabelAt("↑ 上传     等待采样",374,57,311,38,14,Green,true);
        plot.BackColor=PanelColor;
        Place(plot,24,108,661,194);
        plot.Paint+=Draw;
        all=LabelAt("等待网卡计数器",24,317,660,29,10,White);
        foot=LabelAt("每秒采样 · 最近 60 个有效间隔 · 无主动测速，不上传数据。",24,351,677,30,10,Dim);
        LabelAt("网卡收发计数包含多个应用，累计值由系统维护，重连或重启后可能清零。",24,383,665,30,9,Dim);
        timer.Interval=1000;
        timer.Tick+=delegate{Tick();};
        Shown+=delegate{
            if(sample){
                for(int i=0;i<60;i++){
                    stats.Down.Add(2000000+650000*Math.Cos(i*.21)+520000*Math.Sin(i*.48));
                    stats.Up.Add(600000+310000*Math.Sin(i*.38));
                }
                down.Text="↓ 下载   "+Rates.Format(stats.Down.Last())+"/s";
                up.Text="↑ 上传   "+Rates.Format(stats.Up.Last())+"/s";
                all.Text="仅绘制离线样本 · 没有读取真实流量";plot.Invalidate();
            }else{Tick();timer.Start();}
        };
        FormClosed+=delegate{timer.Dispose();};
    }
    void Tick(){
        try{
            var data=Rates.Read(state.guid,clock.Elapsed.TotalSeconds);
            stats.Accept(data);
            down.Text="↓ 下载    "+(stats.Down.Count==0?"采样中":Rates.Format(stats.Down.Last())+"/s");
            up.Text="↑ 上传    "+(stats.Up.Count==0?"采样中":Rates.Format(stats.Up.Last())+"/s");
            all.Text="累计接收   "+Rates.Format(data.Received)+"        累计发送   "+Rates.Format(data.Sent);
            foot.Text="每秒采样 · 最近 60 个有效间隔 · 无主动测速，不上传数据。";
        }catch{
            foot.Text="读取中断，等待原网卡恢复。";
            down.Text="↓ 下载    未知";up.Text="↑ 上传    未知";
        }
        plot.Invalidate();
    }
    void Draw(object sender,PaintEventArgs e){
        var g=e.Graphics;
        int left=S(97),right=plot.Width-S(18),bottom=plot.Height-S(26),height=bottom-S(17);
        double max=Math.Max(1024,stats.Down.Concat(stats.Up).DefaultIfEmpty(0).Max()*1.1);
        using(var stroke=new Pen(Color.FromArgb(65,71,82)))
        using(var brush=new SolidBrush(Dim))
        using(var font=Face(8,false)){
            for(int i=0;i<=4;i++){
                int y=bottom-height*i/4;
                g.DrawLine(stroke,left,y,right,y);
                g.DrawString(Rates.Format(max*i/4)+"/s",font,brush,4,y-S(7));
            }
            g.DrawString("较早",font,brush,left,bottom+S(4));
            g.DrawString("当前",font,brush,right-S(30),bottom+S(4));
        }
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        foreach(var values in new[]{stats.Down,stats.Up}){
            using(var pen=new Pen(values==stats.Down?Amber:Green,2)){
                for(int i=1;i<values.Count;i++){
                    float x=right-(right-left)*(values.Count-i-1)/59f;
                    g.DrawLine(pen,x-(right-left)/59f,bottom-(float)(values[i-1]*height/max),x,bottom-(float)(values[i]*height/max));
                }
            }
        }
    }
}
}
