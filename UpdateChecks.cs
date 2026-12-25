#if TEST
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SkaffaCast {
internal partial class Checks {
    sealed class FakeGitHub:HttpMessageHandler {
        internal Func<Uri,HttpResponseMessage> Reply;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult(Reply(req.RequestUri));
        }
    }
    static Release ParseTest(string json){
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
            return Release.Parse(stream,Release.Installed);
    }
    static void Reject(Action action,string name){
        bool failed=false;
        try{action();}catch(InvalidDataException){failed=true;}
        Check(failed,name);
    }
    static void TestUpdates(){
        var v=new Version(2,10,0);
        var expected=new Release{Version=v};
        byte[] bytes=Encoding.UTF8.GetBytes("test zip");
        string digest;
        using(var hash=SHA256.Create())digest=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        string json=@"{'body':'## Added\n- A test item\n## Fixed\n- B','draft':false,'prerelease':false,'tag_name':'v2.10.0','assets':[{'name':'"+expected.FileName+"','size':8,'state':'uploaded','digest':'sha256:"+digest+"','browser_download_url':'"+expected.Url+"'}]}";
        json=json.Replace('\'','"');
        var release=ParseTest(json);
        Check(release.Notes.Contains("## Fixed")&&release.Notes.Contains("A test item"),"read complete release notes from mock GitHub");
        Check(release.Version==v&&release.Digest==digest,"numeric update ordering and GitHub asset metadata");
        Check(ParseTest(json.Replace("2.10.0",Release.Installed.ToString()))==null&&ParseTest(json.Replace("2.10.0","1.5.0"))==null,"no offer for same or older version");
        Check(ParseTest(json.Replace("false","true"))==null,"exclude drafts and prereleases");
        Reject(()=>ParseTest(json.Replace("sha256:","")),"require SHA-256");
        Reject(()=>ParseTest(json.Replace("github.com","example.org")),"reject wrong repo URL");
        Reject(()=>ParseTest(json.Replace("Windows-x64","Windows-arm64")),"reject wrong build");
        var tmp=Path.GetFullPath("test-update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var handler=new FakeGitHub();
        using(var http=new HttpClient(handler)){
            handler.Reply=url=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)};
            var result=Release.Query(http,new Version(1,5,0),CancellationToken.None).GetAwaiter().GetResult();
            Check(result.Version==v,"public releases response");
            handler.Reply=url=>{
                if(url.Host=="github.com"){
                    var redirect=new HttpResponseMessage(HttpStatusCode.Found);
                    redirect.Headers.Location=new Uri("https://release-assets.githubusercontent.com/check.zip");
                    return redirect;
                }
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
            };
            var file=Path.Combine(tmp,"verified.zip");
            release.Download(http,file,null,CancellationToken.None).GetAwaiter().GetResult();
            Check(File.ReadAllBytes(file).SequenceEqual(bytes),"approved HTTPS asset redirect and verified download");
            File.Delete(file);
            bytes[0]++;
            Reject(()=>release.Download(http,file,null,CancellationToken.None).GetAwaiter().GetResult(),"reject changed bytes of same length");
            File.Delete(file);
            handler.Reply=url=>{
                var redirect=new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location=new Uri("http://release-assets.githubusercontent.com/check.zip");
                return redirect;
            };
            Reject(()=>release.Download(http,file,null,CancellationToken.None).GetAwaiter().GetResult(),"refuse insecure redirect");
            using(var cancel=new CancellationTokenSource()){
                cancel.Cancel();bool cancelled=false;
                try{release.Download(http,file,null,cancel.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&!File.Exists(file),"cancel before writing");
            }
        }
        var original=Path.Combine(tmp,"Read me.txt");
        var stage=Installer.Stage(tmp,Guid.NewGuid());
        var files=new[]{@"FFmpeg-info\GPL-3.txt",@"FFmpeg-info\README.txt","Read me.txt","Lees mij.txt","ffmpeg.exe","ffprobe.exe","SkaffaCast.exe"};
        Directory.CreateDirectory(Path.Combine(stage,"new","FFmpeg-info"));
        File.WriteAllText(original,"original");
        foreach(var name in files)File.WriteAllText(Path.Combine(stage,"new",name),"new");
        bool aborted=false;
        try{Installer.Swap(tmp,stage,()=>{throw new IOException();});}catch(IOException){aborted=true;}
        Check(aborted&&File.ReadAllText(original)=="original"&&files.Count(n=>File.Exists(Path.Combine(tmp,n)))==1,"failed restart restores previous files");
        Check(Installer.Clean(stage),"only temporary install files removed");
        File.Delete(original);Directory.Delete(Path.Combine(tmp,"FFmpeg-info"));Directory.Delete(tmp);

        var ui=new Interface(true);
        var box=ui.Find<CheckBox>("Startup");var overlay=ui.Find<Grid>("Overlay");
        int writes=0,queries=0;string saved=null;
        ui.startup.Get=()=>saved;ui.startup.Put=value=>{writes++;saved=value;};
        ui.checkSource=token=>{queries++;return Task.FromResult(release);};
        ui.OnLaunch(new string[0]);
        Check(queries==1&&ui.Find<StackPanel>("Intro").Visibility==Visibility.Visible&&ui.Find<StackPanel>("UpdatePanel").Visibility!=Visibility.Visible,"startup check respects first run");
        Check(!box.IsChecked.Value&&writes==0,"Windows startup off by default");
        box.IsChecked=true;Click(ui,"Apply");
        Until(()=>ui.Find<StackPanel>("UpdatePanel").Visibility==Visibility.Visible,"show update after onboarding");
        Check(saved==Startup.Command(Installer.Exe)&&writes==1&&saved.EndsWith("\" --startup"),"startup quotes the current app path");
        Check(ui.Find<Button>("Apply").IsEnabled&&ui.Find<TextBlock>("UpdateTitle").Text.Contains("2.10.0"),"offer new release for explicit installation");
        Click(ui,"Back");Click(ui,"Settings");box.IsChecked=false;Click(ui,"Back");
        Check(ui.startup.Enabled&&writes==1,"cancel startup change");
        Click(ui,"Settings");box.IsChecked=false;Click(ui,"Apply");
        Check(!ui.startup.Enabled&&writes==2,"turn off Windows startup");
        ui.startup.Put=value=>{throw new UnauthorizedAccessException();};
        Click(ui,"Settings");box.IsChecked=true;Click(ui,"Apply");
        Check(overlay.Visibility==Visibility.Visible&&ui.Find<TextBlock>("StartError").Visibility==Visibility.Visible,"startup permission error stays in dialog");
        Click(ui,"Back");Click(ui,"Updates");Click(ui,"Back");
        ui.checkSource=token=>{throw new HttpRequestException();};
        ui.CheckUpdates(true);
        Check(ui.nextRelease==null&&overlay.Visibility!=Visibility.Visible,"offline startup leaves library usable");
        Click(ui,"Updates");
        Check(ui.Find<TextBlock>("UpdateTitle").Text==L.T("offline"),"offline status in updates");
        ui.checkSource=token=>Task.FromResult<Release>(null);
        Click(ui,"Apply");
        Check(ui.Find<TextBlock>("UpdateTitle").Text==L.T("current"),"manual recheck");
        ui.Find<TextBlock>("Address").Text="Ethernet";
        Snap(ui,"preview-updates",1084,689);
        Click(ui,"Back");
        var lan=new Lan{Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        using(var server=new Server(lan,null,ui.lib.Uuid,false,Interface.Logo(),msg=>{})){
            ui.UseLocalServer(server);
            ui.checkSource=token=>Task.FromResult(release);ui.CheckUpdates(true);Click(ui,"Updates");
            Check(!ui.Find<Button>("Apply").IsEnabled&&ui.Find<TextBlock>("UpdateInfo").Text==L.T("stopFirst"),"do not interrupt streaming");
            ui.UseLocalServer(null);Click(ui,"Back");
        }
        for(int i=6;i>=0;i--){
            Click(ui,"Settings");ui.Find<ComboBox>("UiLang").SelectedIndex=i;Click(ui,"Apply");
            Click(ui,"Updates");ui.Find<TextBlock>("Address").Text="Ethernet";
            Snap(ui,"update-"+L.Code,930,578);
            Check(ui.Find<TextBlock>("UpdateTitle").Text==L.F("available",v),"localized update "+L.Code);
            Click(ui,"Back");
        }
    }
}
}
#endif
