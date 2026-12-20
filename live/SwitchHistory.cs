using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace RouteDeckLive {
internal enum SwitchAction:byte { Direct,Split,Restore,Emergency }
internal enum SwitchOutcome:byte { Kept,AutoKept,Undone,RolledBack,Offline,Cancelled,Rescue }
internal sealed class HistoryEntry {
    internal DateTime Utc;
    internal SwitchAction Action;
    internal SwitchOutcome Outcome;
    internal int Milliseconds;
    // Derive display strings from closed sets. No caller-supplied text enters history.
    internal string ActionText {get{return new[]{"直连","分流","恢复","应急直连"}[(int)Action];}}
    internal string ResultText {get{return new[]{"已保留","自动保留","已撤销","自动回退","离线拒切","取消","异常需救援"}[(int)Outcome];}}
    internal string Summary {get{return new[]{"配置回读通过","最终复核通过","用户撤销并恢复","已回读原配置","切前检测未通过","未提交","请核对恢复快照"}[(int)Outcome];}}
}
internal sealed class SwitchHistory {
    static readonly byte[] Scope=Encoding.ASCII.GetBytes("Sinan/History/1");
    readonly string file;
    internal SwitchHistory(string folder=null){file=Path.Combine(folder??SwitchFiles.Root,"history.bin");}
    internal bool Damaged {get;private set;}
    internal List<HistoryEntry> Read(){
        Damaged=false;
        try{
            var bytes=ProtectedData.Unprotect(SwitchFiles.Read(file,8192),Scope,DataProtectionScope.CurrentUser);
            using(var r=new BinaryReader(new MemoryStream(bytes))){
                if(r.ReadByte()!=1)throw new InvalidDataException();
                int count=r.ReadByte();
                if(count>50||bytes.Length!=2+14*count)throw new InvalidDataException();
                var rows=new List<HistoryEntry>();
                for(int i=0;i<count;i++){
                    var row=new HistoryEntry{Utc=new DateTime(r.ReadInt64(),DateTimeKind.Utc),
                        Action=(SwitchAction)r.ReadByte(),Outcome=(SwitchOutcome)r.ReadByte(),Milliseconds=r.ReadInt32()};
                    if(!Enum.IsDefined(typeof(SwitchAction),row.Action)||!Enum.IsDefined(typeof(SwitchOutcome),row.Outcome)||
                        row.Milliseconds<0)throw new InvalidDataException();
                    rows.Add(row);
                }
                return rows;
            }
        }catch(FileNotFoundException){return new List<HistoryEntry>();}
        catch(DirectoryNotFoundException){return new List<HistoryEntry>();}
        catch{Damaged=true;return new List<HistoryEntry>();}
    }
    internal bool Add(SwitchAction action,SwitchOutcome outcome,long elapsed){
        try{
            var rows=Read();
            if(Damaged||elapsed<0||!Enum.IsDefined(typeof(SwitchAction),action)||!Enum.IsDefined(typeof(SwitchOutcome),outcome))return false;
            rows.Insert(0,new HistoryEntry{Utc=DateTime.UtcNow,Action=action,Outcome=outcome,Milliseconds=(int)Math.Min(Int32.MaxValue,elapsed)});
            using(var m=new MemoryStream())
            using(var w=new BinaryWriter(m)){
                w.Write((byte)1);w.Write((byte)Math.Min(50,rows.Count));
                foreach(var row in rows.Take(50)){
                    w.Write(row.Utc.Ticks);w.Write((byte)row.Action);w.Write((byte)row.Outcome);w.Write(row.Milliseconds);
                }
                SwitchFiles.Write(file,ProtectedData.Protect(m.ToArray(),Scope,DataProtectionScope.CurrentUser));
            }
            return true;
        }catch{return false;}
    }
    internal void Clear(){File.Delete(file);Damaged=false;}
}
internal sealed class HistoryWindow:ScreenBase {
    internal HistoryWindow(SwitchHistory history):base("司南  /  切换历史",760,465){
        var heading=LabelAt("最近 50 条   /   仅当前用户可读",24,16,560,36,12,White,true);
        var list=new ListView{View=View.Details,FullRowSelect=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,
            BackColor=PanelColor,ForeColor=White,BorderStyle=BorderStyle.None,MultiSelect=false};
        Place(list,24,70,710,369);
        list.Columns.Add("本地时间",S(170));list.Columns.Add("操作",S(95));list.Columns.Add("结果",S(113));
        list.Columns.Add("耗时 (ms)",S(100));list.Columns.Add("摘要",S(195));
        foreach(var r in history.Read().OrderByDescending(x=>x.Utc))
            list.Items.Add(new ListViewItem(new[]{r.Utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),r.ActionText,r.ResultText,r.Milliseconds.ToString(),r.Summary}));
        if(history.Damaged)heading.Text="历史文件损坏，已保留。清空后可重新记录。";
        else if(list.Items.Count==0)heading.Text="暂无切换记录";
        var clear=ActionAt("清空历史…",602,16,132,36,PanelColor);
        clear.Click+=delegate{
            if(MessageBox.Show(this,"永久清空本机切换历史？恢复快照不受影响。","司南",MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{history.Clear();list.Items.Clear();heading.Text="暂无切换记录";}
            catch{heading.Text="清空失败，请检查文件权限。";}
        };
    }
}
}
