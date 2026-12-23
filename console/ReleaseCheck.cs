using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RouteDeckLive {
internal sealed class ReleaseCheck {
    const int Limit=64*1024;
    const string Endpoint="https://api.github.com/repos/Nisaka520/Sinan/releases/latest";
    const string Page="https://github.com/Nisaka520/Sinan/releases/tag/";
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    [DataContract]
    sealed class Fields {
        [DataMember(IsRequired=true)] public string tag_name {get;set;}
        [DataMember(IsRequired=true)] public string html_url {get;set;}
        [DataMember] public string published_at {get;set;}
    }
    internal readonly string tag,date;
    internal readonly bool newer;
    ReleaseCheck(string tag,string date,bool newer){this.tag=tag;this.date=date;this.newer=newer;}
    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    internal static ReleaseCheck Parse(string json,Version current){
        Require(json!=null&&json.Length<=Limit&&Utf8.GetByteCount(json)<=Limit);
        Fields data;
        using(var stream=new MemoryStream(Utf8.GetBytes(json))){
            data=(Fields)new DataContractJsonSerializer(typeof(Fields)).ReadObject(stream);
        }
        const string number=@"(?:0|[1-9][0-9]{0,3})";
        Require(data!=null&&data.tag_name!=null&&Regex.IsMatch(data.tag_name,@"\Av"+number+@"\."+number+@"\."+number+@"\z"));
        Require(data.html_url==Page+data.tag_name);
        string day="";
        if(data.published_at!=null){
            var iso=data.published_at;
            Require(Regex.IsMatch(iso,@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}(?:T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?(?:Z|[+-][0-9]{2}:[0-9]{2}))?\z"));
            DateTimeOffset parsed;
            Require(DateTimeOffset.TryParse(iso,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out parsed));
            day=iso.Substring(0,10);
        }
        var version=new Version(data.tag_name.Substring(1));
        return new ReleaseCheck(data.tag_name,day,version.CompareTo(new Version(current.ToString(3)))>0);
    }
    internal string ReleasePage(){return newer?Page+tag:null;}
    internal static Task<ReleaseCheck> Latest(){
        return Fetch(new Uri(Endpoint),8000,Assembly.GetExecutingAssembly().GetName().Version);
    }
#if DECKTEST
    internal static Task<ReleaseCheck> LocalTest(int port,int timeout){
        return Fetch(new Uri("http://127.0.0.1:"+port+"/"),timeout,new Version(1,0,1));
    }
#endif
    static async Task<ReleaseCheck> Fetch(Uri endpoint,int timeout,Version current){
        using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,
            UseDefaultCredentials=false,SslProtocols=SslProtocols.Tls12})
        using(var client=new HttpClient(handler))
        using(var cancel=new CancellationTokenSource(timeout)){
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Sinan/1.0.1");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            try{
                using(var response=await client.GetAsync(endpoint,HttpCompletionOption.ResponseHeadersRead,cancel.Token).ConfigureAwait(false)){
                    if((int)response.StatusCode==403||(int)response.StatusCode==429)
                        throw new InventoryIssue("GitHub 暂时限制请求，请稍后再试。");
                    long? size=response.Content.Headers.ContentLength;
                    Require(response.StatusCode==HttpStatusCode.OK&&(!size.HasValue||size.Value<=Limit));
                    using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(cancel.Token.Register(input.Dispose)){
                        var bytes=new byte[Limit+1];
                        int offset=0,n;
                        while((n=await input.ReadAsync(bytes,offset,bytes.Length-offset,cancel.Token).ConfigureAwait(false))>0){
                            offset+=n;Require(offset<=Limit);
                        }
                        cancel.Token.ThrowIfCancellationRequested();
                        Require(!size.HasValue||offset==size.Value);
                        return Parse(Utf8.GetString(bytes,0,offset),current);
                    }
                }
            }catch(Exception){
                if(cancel.IsCancellationRequested)throw new TimeoutException();
                throw;
            }
        }
    }
}
#if !DECKTEST
internal sealed partial class ConsoleHost {
    bool checkingLatest;
    ReleaseCheck latest;
    async Task CheckLatest(){
        if(checkingLatest)return;
        checkingLatest=true;latest=null;
        try{
            latest=await ReleaseCheck.Latest();
            if(!IsDisposed)Emit(new{kind="latest",latest.newer,latest.tag,latest.date});
        }catch(Exception e){
            string text=e is InventoryIssue?e.Message:e is TimeoutException?"检查超时，请稍后重试。":
                "暂时无法核对 GitHub 版本，本机功能不受影响。";
            if(!IsDisposed)Emit(new{kind="latest",error=text});
        }finally{checkingLatest=false;}
    }
    void OpenLatest(){
        // The page cannot pass an address or shell argument to this command.
        if(checkingLatest||latest==null||!latest.newer)return;
        try{using(Process.Start(new ProcessStartInfo(latest.ReleasePage()){UseShellExecute=true})){}}
        catch{Emit(new{kind="settingsError",text="无法打开默认浏览器。"});}
    }
}
#endif
}
