#if TEST
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using System.Collections.Specialized;
using System.Collections.Generic;

namespace SkaffaCast {
internal partial class Checks {
    static string IdOf(XElement listing,string label){
        var node=listing.Elements().FirstOrDefault(n=>n.Element(Catalog.Dc+"title").Value.Contains(label));
        if(node==null)throw new Exception(label+" missing in "+String.Join(", ",listing.Descendants(Catalog.Dc+"title").Select(e=>e.Value)));
        return (string)node.Attribute("id");
    }
    static string MediaUrl(XElement list){return list.Descendants(Catalog.Didl+"res").First().Value;}
    static HttpWebRequest ConsoleRequest(string url,string seek,bool head=false){
        var req=Request(url,head?"HEAD":"GET");
        req.UserAgent="PLAYSTATION 3";req.Timeout=60000;req.ReadWriteTimeout=65000;
        req.Headers["transferMode.dlna.org"]="Streaming";
        if(seek!=null)req.Headers["TimeSeekRange.dlna.org"]="npt="+seek;
        return req;
    }
    static void CheckSeeking(Track hd){
        var lan=new Lan{Name="Loop",Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        var clone=hd.Snapshot();clone.Offset=5;
        string times;
        Check(TimeSeek.Apply(clone,"npt=00:00:02.500-00:00:04.500",out times)&&clone.Offset==7.5&&clone.Limit==2&&times.Contains("2.500-4.500/13."),"seek relative to chapter or resume point");
        foreach(string bad in new[]{"npt=NaN-","npt=-1-","npt=99:00:00-","npt=1-0","npt=00:60:00-","npt=4-5,6-7"})
            Check(!TimeSeek.Apply(hd.Snapshot(),bad,out times),"reject invalid time "+bad);
        using(var srv=new Server(lan,null,Guid.NewGuid().ToString(),true,Interface.Logo(),msg=>{}){Options=new Preferences{Buffer=5,Decode=true},Accelerate=true})
        using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Start(new[]{hd});
            var listing=Browse(web,srv.Host,"2",0,0,false);
            string url=MediaUrl(listing);
            Check(listing.ToString().Contains("DLNA.ORG_OP=10")&&listing.ToString().Contains("duration="),"transcoding advertises time seeking with duration");
            using(var meta=ConsoleRequest(url,"0.000-",true).GetResponse())
                Check(meta.Headers["TimeSeekRange.dlna.org"].Contains("npt=0.000-18.")&&meta.Headers["contentFeatures.dlna.org"].Contains("DLNA.ORG_OP=10"),"PS3 HEAD time range and capabilities");
            try{ConsoleRequest(url,"95-").GetResponse();throw new Exception("accepted bad time");}
            catch(WebException ex){Check(((HttpWebResponse)ex.Response).StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable,"out of bounds time returns 416");ex.Response.Close();}
            using(var first=ConsoleRequest(url,"0.000-").GetResponse()){
                var input=first.GetResponseStream();
                Check(input.ReadByte()>=0,"start timed DLNA playback");
                if(File.Exists("pause-test.flag")){
                    Thread.Sleep(50000);
                    Check(srv.Meter.Active.Length==1&&input.ReadByte()>=0,"50 second receiver pause and resume beyond the old timeout");
                }
                using(var skip=ConsoleRequest(url,"00:00:12.000-").GetResponse()){
                    Check(skip.Headers["TimeSeekRange.dlna.org"].StartsWith("npt=12.000-18."),"seek replaces a paused transfer");
                    using(var file=File.Create("v2-skip.mpg"))skip.GetResponseStream().CopyTo(file);
                }
            }
            using(var back=ConsoleRequest(url,"2.000-5.000").GetResponse()){
                Check(back.Headers["TimeSeekRange.dlna.org"].StartsWith("npt=2.000-5.000/18."),"return exact rewind interval");
                using(var file=File.Create("v2-rewind.mpg"))back.GetResponseStream().CopyTo(file);
            }
            foreach(string name in new[]{"v2-skip.mpg","v2-rewind.mpg"}){
                var output=new Track(Path.GetFullPath(name),"");
                output.Info=MediaInfo.Probe(output,CancellationToken.None);
                Check(output.Info.Sounds.Count==1&&output.Info.Height==1080&&Math.Abs(output.Info.Duration-(name.Contains("skip")?6:3))<.5,"actual video and audio after "+name);
            }
        }
    }
    internal static void V2(){
        var view=new Interface(true);
        var lan=new Lan{Name="Ethernet",Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        var client=IPAddress.Parse("127.0.0.2");
        view.NetworkSource=()=>new List<Lan>{lan};
        view.lib.AutoAudio=view.lib.AutoEnglish=false;
        var root=Path.GetFullPath("V2-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var file=Path.Combine(root,"Ocean.Lights.S03E12.1080p.BluRay.mkv");
        File.Copy("multiaudio.mkv",file);
        var movie=new Track(file,"");movie.Info=MediaInfo.Probe(movie,CancellationToken.None);
        Check(movie.Info.Duration>=1.9&&movie.Info.Frame=="24000/1001"&&movie.Info.Sounds.Count==2&&movie.Info.Captions.Count==2,"FFprobe reads frame rate, duration and tracks");
        view.lib.Items.Add(movie);view.Refresh();view.lib.Client=client.ToString();
        Click(view,"Settings");Click(view,"AdvancedTab");
        Check(view.Find<ComboBox>("Prebuffer").Items.Count==13&&view.Find<ComboBox>("Profile").Items.Count==5,"buffer steps and profiles");
        view.Find<ComboBox>("Prebuffer").SelectedIndex=12;
        view.Find<ComboBox>("Profile").SelectedIndex=4;
        view.Find<ComboBox>("Mbps").SelectedIndex=14;
        foreach(var id in new[]{"OnConsole","SmartView","Tidy","Artwork","Journal","MonitorFolders","Marks","FastWrap","Web","AccelRead"})view.Find<CheckBox>(id).IsChecked=true;
        view.Find<ListBox>("Roots").Items.Add(root);
        Snap(view,"v2-advanced",1100,744);Click(view,"Apply");
        var lib=new Library();lib.Load(Path.GetFullPath("test-ui.xml"));
        var opts=lib.Options;
        Check(opts.Watch&&opts.Menu&&opts.Remote&&opts.History&&opts.Covers&&opts.Decode&&opts.Smart&&opts.Roots.Single()==root&&opts.Buffer==60&&opts.Rate(true,0)==16000,"all feature switches persist with preferred bitrate");
        var legacy=XElement.Load("test-ui.xml");legacy.Element("options").Remove();legacy.Save("old-options.xml");
        var migrated=new Library();migrated.Load(Path.GetFullPath("old-options.xml"));
        Check(!migrated.Options.Remote&&!migrated.Options.Watch&&!migrated.Options.Menu&&migrated.Options.Buffer==0&&migrated.Client==view.lib.Client&&migrated.Items.Single().FileName==file,"safe migration from 1.6.1");
        Click(view,"UsageButton");view.Find<ListBox>("Items").SelectedItem=movie;
        Click(view,"Star");Check(movie.Favorite,"add to favorites");
        Click(view,"Done");Check(movie.Watched,"mark watched");Click(view,"Done");
        var mock=movie.Snapshot();mock.Info=new MediaInfo{Duration=2871,Fps=23.976};mock.FileName=@"D:\Series\Ocean Lights\Ocean.Lights.S03E12.mkv";
        view.lib.Items=new List<Track>{mock};view.lib.HD=true;view.Refresh();view.Toggle();
        var clientText=client.ToString();var hostText=lan.Address.ToString();
        using(var transfer=view.traffic.Begin(mock,client,"GPU · NVENC")){
            transfer.Sent(1048576);transfer.Parse("out_time_us=721500000");transfer.Parse("speed=1.42x");
            transfer.MediaSent=710;transfer.RunTime=645;transfer.Goal=15;transfer.Buffered=11.5;
            transfer.VideoMbps=14.5;transfer.OutputFps=23.976;
            view.Observe();view.Message(L.F("opened",clientText));
            Func<string,string> label=id=>view.Find<TextBlock>(id).Text;
            Check(label("Address").Contains("HIDDEN")&&label("NowLabel").Contains("HIDDEN")&&label("Message").Contains("HIDDEN")&&label("Scope").Contains("HIDDEN"),"IP addresses hidden across banner, access filter and log");
            Check(!view.Find<StackPanel>("Playing").ToolTip.ToString().Contains(clientText)&&!view.Find<TextBlock>("Message").ToolTip.ToString().Contains(clientText),"IP tooltips masked");
            Check(label("Health").Contains("fps")&&label("PlayClock").Contains("≈ 00:10:45")&&label("PlayClock").Contains("00:47:51"),"clock, progress and stream health");
            Snap(view,"v2-hidden",1100,744);
            Click(view,"HostEye");
            Check(label("Address").Contains(hostText)&&!label("Message").Contains(clientText)&&!label("NowLabel").Contains(clientText),"host only");
            Click(view,"PsEye");Check(label("Address").Contains(hostText)&&label("NowLabel").Contains(clientText)&&label("Message").Contains(clientText),"both visible");
            Click(view,"HostEye");Check(!label("Address").Contains(hostText)&&label("NowLabel").Contains(clientText),"PS3 only");
            view.Message(L.F("opened","127.0.0.3"));Check(label("Message").Contains("HIDDEN"),"unrelated visiting client stays hidden");
            Click(view,"PsEye");Click(view,"Settings");
            Check(view.Find<TextBox>("Client").Visibility==Visibility.Collapsed&&!view.Find<ComboBox>("Networks").SelectedItem.ToString().Contains(hostText),"private settings");
            Click(view,"Back");
            Check(transfer.Encoded==721.5&&transfer.Speed>1.41,"parse actual FFmpeg progress units");
        }
        Until(()=>mock.Resume>600,"estimated resume position recorded on disconnect");
        view.Observe();view.Toggle();Click(view,"Updates");
        Check(view.Find<TextBlock>("Notes").Text.Contains("PS3"),"offline change log");
        view.Find<Expander>("News").IsExpanded=true;
        Snap(view,"v2-updates",1100,744);Click(view,"Back");
        var options=new Preferences{Smart=true,Clean=true,History=true,Covers=true,Menu=true,Chapters=true,Interval=5,Remote=true,Buffer=5,Remux=true};
        Check(movie.DisplayTitle=="Ocean Lights S03E12","clean title without renaming");
        movie.Art=Covers.Create(movie,root,CancellationToken.None);
        Check(movie.Art!=null&&File.Exists(movie.Art),"local generated JPEG cover");
        movie.Played=DateTime.UtcNow.Ticks;movie.Resume=1;
        Check(movie.Info.Compatible(movie,true,22000),"eligible H.264 source");
        var sub=movie.Snapshot();sub.Sub=sub.Info.Captions.First();
        Check(!sub.Info.Compatible(sub,true,22000),"subtitles require encoding");
        string mode="";bool remote=false;
        using(var srv=new Server(lan,null,lib.Uuid,true,Interface.Logo(),msg=>mode=msg){Options=options})
        using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Control=(id,fav)=>remote=id==movie.Id&&fav;
            srv.Start(new[]{movie});
            Func<string,XElement> open=id=>Browse(web,srv.Host,id,0,0,false);
            var menu=open("0");string shows=IdOf(menu,"TV shows");
            var series=open(shows);var seasons=open(IdOf(series,"Ocean Lights"));
            var episodes=open(IdOf(seasons,"Season 03"));
            var actions=open(IdOf(episodes,"E12"));
            Check(IdOf(menu,"Favorites")!=""&&IdOf(menu,"Recently")!=""&&IdOf(actions,"Chapters")!="","TV, favorites, chapters and recents via SOAP");
            string artwork=actions.Descendants(Catalog.Up+"albumArtURI").First().Value;
            Check(web.DownloadData(artwork).SequenceEqual(File.ReadAllBytes(movie.Art)),"exact shared cover");
            var sound=open(IdOf(actions,"Audio"));
            var combination=open((string)sound.Elements().Last().Attribute("id"));
            var tracks=open(IdOf(combination,"Subtitles"));
            Check(tracks.Elements().Count()==3,"all audio and subtitle combinations including off");
            var selected=tracks.Elements().Last().Element(Catalog.Didl+"res").Value;
            web.DownloadFile(selected,"v2-combined.mpg");
            Check(mode.Contains("CPU")&&new FileInfo("v2-combined.mpg").Length>2048,"short buffered stream with selected tracks");
            web.DownloadFile(MediaUrl(actions),"v2-remux.mpg");
            Check(mode.Contains("Remux"),"remux from PS3 with selected audio and no burn-in");
            string url=srv.Host+"remote";
            Check(!web.DownloadString(url).Contains("Ocean"),"mobile UI requires pairing");
            var html=Encoding.UTF8.GetString(web.UploadValues(url,new NameValueCollection{{"pin",srv.PairCode}}));
            Check(html.Contains("Ocean Lights")&&!html.Contains(root),"mobile UI displays titles only after pairing");
            web.UploadValues(url,new NameValueCollection{{"pin",srv.PairCode},{"cmd","f"+movie.Id}});
            Check(remote,"paired favorite control");
            var history=mock.Snapshot();history.FileName=file;history.Id=movie.Id;history.Resume=645;
            srv.Refresh(new[]{history});
            var again=open("0");
            Check(open(IdOf(again,"Continue watching")).Value.Contains("00:10:45"),"resume folder offset");
            var list=open(IdOf(open(IdOf(open(IdOf(open(IdOf(open(IdOf(again,"TV shows")),"Ocean Lights")),"Season 03")),"E12")),"Chapters"));
            Check(list.Elements().Count()==10&&list.Value.Contains("00:05:00"),"chapter interval");
        }
        var batch=new Library();batch.Add(new[]{root});
        Check(Interface.MergeFolder(new Library(),batch,new[]{root}),"watched folder imports new episode");
        var dir=new Library();dir.Options.Ignore.Add(movie.Id);
        Check(!Interface.MergeFolder(dir,batch,new[]{root}),"manual removal excluded from folder scan");
        var profile=new Preferences{Profile=0};
        Check(profile.Rate(true,6)<profile.Rate(true,18),"automatic bitrate adapts to LAN samples");
        var direct=new Track(Path.GetFullPath("single.mp4"),"");
        using(var web=new WebClient{Proxy=null})
        using(var srv=new Server(lan,null,lib.Uuid,false,Interface.Logo(),msg=>{}){Options=new Preferences{Buffer=60}}){
            srv.Start(new[]{direct});
            Check(web.DownloadData(srv.Host+"media/"+direct.Id+direct.OutExt).SequenceEqual(File.ReadAllBytes(direct.FileName)),"direct play with 60 second buffer retains all bytes");
            try{web.DownloadData(srv.Host+"remote");throw new Exception("web default");}
            catch(WebException ex){Check(((HttpWebResponse)ex.Response).StatusCode==HttpStatusCode.NotFound,"phone controls off by default");ex.Response.Close();}
            var clip=new Track(Path.GetFullPath("buffer.mkv"),"");
            if(!clip.Missing){
                clip.Info=MediaInfo.Probe(clip,CancellationToken.None);
                srv.Options.Buffer=5;srv.Refresh(new[]{clip});
                var run=web.DownloadDataTaskAsync(srv.Host+"media/"+clip.Id+clip.OutExt);
                Until(()=>srv.Meter.Active.Any(t=>t.Filling||t.Buffered>0),"buffer visible before playback");
                Until(()=>run.IsCompleted,"buffered clip finishes");
                File.WriteAllBytes("v2-buffer.mpg",run.Result);
                Check(run.Result.Length>10000,"buffered conversion produces video");
            }
        }
        var large=new Track(Path.GetFullPath("buffer.mkv"),"");
        if(!large.Missing){
            large.Info=MediaInfo.Probe(large,CancellationToken.None);
            large.Resume=5;large.Played=DateTime.UtcNow.Ticks;
            using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8})
            using(var srv=new Server(lan,null,lib.Uuid,false,Interface.Logo(),msg=>mode=msg){Options=new Preferences{History=true,Buffer=60,Decode=true},Accelerate=true}){
                srv.Start(new[]{large});
                var folder=IdOf(Browse(web,srv.Host,"0",0,0,false),"Continue watching");
                var links=Browse(web,srv.Host,folder,0,0,false);
                web.DownloadFile(MediaUrl(links),"v2-resume.mpg");
                var result=new Track(Path.GetFullPath("v2-resume.mpg"),"");
                result.Info=MediaInfo.Probe(result,CancellationToken.None);
                Check(result.Info.Duration>2.7&&result.Info.Duration<3.6,"real FFmpeg resume at 5s, short clip with 60s buffer via "+mode);
                srv.Options.Buffer=5;srv.Options.Profile=1;
                srv.Refresh(new[]{large});
                web.DownloadFile(srv.Host+"media/"+large.Id+large.OutExt,"v2-gpu.mpg");
                Check(new FileInfo("v2-gpu.mpg").Length>2048,"hardware decoding preference with fallback and 5s buffer via "+mode);
            }
        }
        var hd=new Track(Path.GetFullPath("buffer-hd.mkv"),"");
        if(!hd.Missing){
            hd.Info=MediaInfo.Probe(hd,CancellationToken.None);
            hd.Sub=hd.Info.Captions.First();
            hd.Sub.Prepare(hd,CancellationToken.None);
            CheckSeeking(hd);
            var watched=new Preferences{Remux=true,Buffer=15,Decode=true};
            using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8})
            using(var srv=new Server(lan,null,lib.Uuid,true,Interface.Logo(),msg=>mode=msg){Options=watched,Accelerate=true}){
                srv.Start(new[]{hd});
                double position=0;int stalls=-1;
                srv.Meter.Completed=t=>{position=t.Position;stalls=t.Stalls;};
                web.DownloadFile(srv.Host+"media/"+hd.Id+hd.OutExt,"v2-1080.mpg");
                Until(()=>stalls>=0,"full HD transfer closed");
                var output=new Track(Path.GetFullPath("v2-1080.mpg"),"");
                output.Info=MediaInfo.Probe(output,CancellationToken.None);
                Check(output.Info.Height==1080&&output.Info.Duration>17&&output.Info.Sounds.Count==1&&output.Info.Frame=="24000/1001"&&position>10,
                    "15s buffered 1080p with audio, captions and original rate, queue gaps "+stalls+" via "+mode);
            }
        }
        var audioPath=Path.Combine(root,"Wave.mp3");
        File.WriteAllBytes(audioPath,new byte[256]);
        File.WriteAllText(Path.Combine(root,"Shared.m3u"),"#EXTM3U\nWave.mp3\nunshared.mp3\nhttps://example.invalid/item.mp3\n");
        var music=new Track(audioPath,""){Info=new MediaInfo{Artist="Test",Album="Sample",Name="Wave"}};
        using(var srv=new Server(lan,null,lib.Uuid,false,Interface.Logo(),msg=>{}){Options=new Preferences{Smart=true}})
        using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Start(new[]{music});
            var albums=Browse(web,srv.Host,"1",0,0,false);
            var groups=Browse(web,srv.Host,IdOf(albums,"Playlists"),0,0,false);
            var songs=Browse(web,srv.Host,IdOf(groups,"Shared"),0,0,false);
            Check(IdOf(albums,"Artists")!=""&&IdOf(albums,"Albums")!=""&&songs.Elements().Count()==1,"group music and exclude unshared playlist paths");
        }
        foreach(string lang in L.Codes)Check(L.For(lang,"hiddenIp").Length>0&&L.For(lang,"changes").Length>40,"v2 language "+lang);
    }
}
}
#endif
