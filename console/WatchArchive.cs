using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace RouteDeckLive {
internal sealed partial class ConsoleHost {
    // The archive stores only native state transitions. No titles, samples or web-supplied content.
    static readonly string[] WatchCodes=("started stopped cancelled expired read other v6other v6 scope empty same drift "+
        "domain direct reject forward service disk memory cpu udpDirect audit incomplete proxy path timeout "+
        "connection unsupported identity auth data").Split(' ');
    static readonly string[] WatchLevels={"idle","ok","warn","bad"};
    static readonly byte[] WatchPurpose=Encoding.ASCII.GetBytes("RouteDeck.Watch.1");
    readonly List<long[]> transitions=new List<long[]>();
    readonly long runId=BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(),0);
    byte[] archiveVersion;
    bool archiveLocked;
    string WatchFile { get {return catalogFile+".watch";} }
    static byte[] ArchiveBytes(string file){
        if(!File.Exists(file))return null;
        var info=new FileInfo(file);
        if(info.Length>32768||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        return File.ReadAllBytes(file);
    }
    void OpenWatchArchive(){
        try{
            archiveVersion=ArchiveBytes(WatchFile);
            if(archiveVersion!=null){
                byte[] raw=ProtectedData.Unprotect(archiveVersion,WatchPurpose,DataProtectionScope.CurrentUser);
                if(raw.Length%40!=0||raw.Length>12000)throw new InvalidDataException();
                using(var reader=new BinaryReader(new MemoryStream(raw))){
                    for(int i=0;i<raw.Length;i+=40){
                        long[] r=Enumerable.Range(0,5).Select(n=>reader.ReadInt64()).ToArray();
                        if(r[0]<0||r[0]>UInt32.MaxValue||r[1]<1||r[1]>253402300799999L||
                           r[2]<0||r[2]>1||r[3]<0||r[3]>=WatchCodes.Length||r[4]<0||r[4]>=4)
                            throw new InvalidDataException();
                        transitions.Add(r);
                    }
                }
            }
        }catch{archiveLocked=true;transitions.Clear();}
        ArchiveState();
    }
    void ArchiveState(){
        Emit(new{kind="watchArchive",enabled=archiveVersion!=null,locked=archiveLocked,
          rows=transitions.Where(r=>r[0]!=runId).Reverse().Select(r=>new{
             run=r[0],when=r[1],source=r[2]==0?"local":"gateway",code=WatchCodes[r[3]],level=WatchLevels[r[4]]}).ToArray()});
    }
    void CommitArchive(bool keep){
        using(var gate=new Mutex(false,@"Local\RouteDeck.Watch.1")){
            bool acquired;
            try{acquired=gate.WaitOne(1000);}catch(AbandonedMutexException){acquired=true;}
            if(!acquired)throw new IOException();
            try{
                var old=ArchiveBytes(WatchFile);
                if(old==null?archiveVersion!=null:archiveVersion==null||!old.SequenceEqual(archiveVersion))throw new IOException();
                if(!keep){File.Delete(WatchFile);archiveVersion=null;transitions.Clear();return;}
                byte[] data;
                using(var stream=new MemoryStream()){
                    using(var writer=new BinaryWriter(stream))
                        foreach(var row in transitions)foreach(long n in row)writer.Write(n);
                    data=ProtectedData.Protect(stream.ToArray(),WatchPurpose,DataProtectionScope.CurrentUser);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(WatchFile));
                string temp=WatchFile+"."+Guid.NewGuid().ToString("N");
                NewLocalFile(temp,data);
                try{
                    if(old==null)File.Move(temp,WatchFile);
                    else File.Replace(temp,WatchFile,null);
                    archiveVersion=data;
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }finally{gate.ReleaseMutex();}
        }
    }
    void SetWatchArchive(bool keep){
        if(archiveLocked||keep==(archiveVersion!=null))return;
        inDialog=true;
        try{
#if !DECKTEST
            if(!Ask(keep?"从现在起在本机加密保存最近 300 条监测变化？包含时间、来源、状态编号和会话标记。":
                "关闭保存并删除本机监测历史？本次会话的时间线仍保留。","司南  /  监测历史"))return;
#endif
            CommitArchive(keep);
        }catch{archiveLocked=true;}
        finally{inDialog=false;ArchiveState();}
    }
    void RecordWatch(string source,string code,string level,long when){
        if(archiveLocked||archiveVersion==null)return;
        int index=Array.IndexOf(WatchCodes,code),severity=Array.IndexOf(WatchLevels,level);
        if(index<0||severity<0)return;
        transitions.Add(new long[]{runId,when,source=="local"?0:1,index,severity});
        if(transitions.Count>300)transitions.RemoveAt(0);
        try{CommitArchive(true);}
        catch{archiveLocked=true;ArchiveState();}
    }
}
}
