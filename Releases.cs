using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8",FrameworkDisplayName=".NET Framework 4.8")]
namespace SkaffaCast {
internal sealed class Release {
    internal const string Repository="WillemPlenter/SkaffaCast-PS3-Edition";
    internal const string Latest="https://api.github.com/repos/"+Repository+"/releases/latest";
    internal static readonly Version Installed=Three(Assembly.GetExecutingAssembly().GetName().Version);
    internal static Version Three(Version v){return new Version(v.Major,v.Minor,v.Build);}
    internal Version Version;
    internal string Digest,Notes;
    internal long Bytes;
    internal string FileName {get{return "SkaffaCast-PS3-Edition-v"+Version+"-Windows-x64.zip";}}
    internal string Url {get{return "https://github.com/"+Repository+"/releases/download/v"+Version+"/"+FileName;}}

    [DataContract] sealed class Info {
        [DataMember(IsRequired=true)] public string tag_name {get;set;}
        [DataMember(IsRequired=true)] public bool draft {get;set;}
        [DataMember(IsRequired=true)] public bool prerelease {get;set;}
        [DataMember] public string body {get;set;}
        [DataMember] public Asset[] assets {get;set;}
    }
    [DataContract] sealed class Asset {
        [DataMember] public string name {get;set;}
        [DataMember] public string browser_download_url {get;set;}
        [DataMember] public string digest {get;set;}
        [DataMember] public string state {get;set;}
        [DataMember] public long size {get;set;}
    }
    internal static Release Parse(Stream json,Version installed){
        var info=(Info)new DataContractJsonSerializer(typeof(Info)).ReadObject(json);
        if(info==null)throw new InvalidDataException();
        if(info.draft||info.prerelease)return null;
        Version v;
        if(!Regex.IsMatch(info.tag_name??"",@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")||
           !Version.TryParse(info.tag_name.Substring(1),out v)||info.tag_name!="v"+v)throw new InvalidDataException();
        if(v<=Three(installed))return null;
        var next=new Release{Version=v,Notes=(info.body??"").Trim()};
        var a=(info.assets??new Asset[0]).SingleOrDefault(x=>x!=null&&x.name==next.FileName);
        if(a==null||a.state!="uploaded"||a.browser_download_url!=next.Url||a.size<=0||a.size>536870912||
            !Regex.IsMatch(a.digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))throw new InvalidDataException();
        next.Bytes=a.size;next.Digest=a.digest.Substring(7).ToLowerInvariant();
        return next;
    }
    static HttpClient NewClient(){
        var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false};
        var client=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SkaffaCast-PS3-Edition/"+Installed);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
    internal static async Task<Release> LatestAsync(CancellationToken cancel){
        using(var client=NewClient())
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            return await Query(client,Installed,deadline.Token).ConfigureAwait(false);
        }
    }
    internal static async Task<Release> Query(HttpClient client,Version installed,CancellationToken cancel){
        using(var response=await client.GetAsync(Latest,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false)){
            response.EnsureSuccessStatusCode();
            using(var buffer=new MemoryStream()){
                await Transfer(response,buffer,1024*1024,null,cancel).ConfigureAwait(false);
                buffer.Position=0;
                return Parse(buffer,installed);
            }
        }
    }
    static async Task Transfer(HttpResponseMessage response,Stream target,long limit,IProgress<int> progress,CancellationToken cancel){
        if(response.Content.Headers.ContentLength>limit)throw new InvalidDataException();
        using(cancel.Register(response.Dispose))
        using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false)){
            var buffer=new byte[81920];long received=0;int last=-1;
            while(true){
                int n=await input.ReadAsync(buffer,0,buffer.Length,cancel).ConfigureAwait(false);
                if(n==0)break;
                received+=n;
                if(received>limit)throw new InvalidDataException();
                await target.WriteAsync(buffer,0,n,cancel).ConfigureAwait(false);
                int percent=(int)(100L*received/limit);
                if(progress!=null&&percent!=last){progress.Report(percent);last=percent;}
            }
            cancel.ThrowIfCancellationRequested();
        }
    }
    static bool Allowed(Uri uri){
        return uri!=null&&uri.IsAbsoluteUri&&uri.Scheme==Uri.UriSchemeHttps&&uri.IsDefaultPort&&uri.UserInfo==""&&
            (uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
    }
    internal async Task Download(HttpClient client,string path,IProgress<int> progress,CancellationToken cancel){
        Uri uri=new Uri(Url);
        for(int i=0;i<4;i++){
            using(var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false)){
                int code=(int)response.StatusCode;
                if(code==301||code==302||code==303||code==307||code==308){
                    uri=response.Headers.Location;
                    if(!Allowed(uri))throw new InvalidDataException();
                    continue;
                }
                if(response.StatusCode!=HttpStatusCode.OK)throw new HttpRequestException();
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,true)){
                    await Transfer(response,file,Bytes,progress,cancel).ConfigureAwait(false);
                    if(file.Length!=Bytes)throw new InvalidDataException();
                    file.Position=0;
                    using(var sha=SHA256.Create()){
                        var hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
                        if(hash!=Digest)throw new InvalidDataException();
                    }
                }
                return;
            }
        }
        throw new InvalidDataException();
    }
    internal async Task Fetch(string path,IProgress<int> progress,CancellationToken cancel){
        using(var client=NewClient())
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            await Download(client,path,progress,deadline.Token).ConfigureAwait(false);
        }
    }
}
}
