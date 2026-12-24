#if TEST
using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace SkaffaCast {
internal partial class Checks {
    static void TestSix(){
        var root=Directory.CreateDirectory("Season-"+Guid.NewGuid().ToString("N")).FullName;
        string first="Blue.Shores.S03E01.1080p",second="Blue_Shores-S03E02-720p";
        string film="Dans la nuit (2024)";
        string[] names={first,second,film,"Blue Shores S03E10","Manual","Lost Moon"};
        foreach(var name in names)File.Copy("sample.mkv",Path.Combine(root,name+".mkv"));
        Action<string,string> side=(path,lang)=>{
            var target=Path.Combine(root,path);
            Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy("sample."+lang+".srt",target);
        };
        side(@"Subs\"+first+@"\2_English.srt","en");
        side(@"Subs\"+first+@"\3_English.srt","en");
        side(@"Subs\"+first+@"\1_English_SDH.srt","en");
        side(@"Subtitles\Blue Shores 3x02\5_nl.srt","nl");
        side(@"Subtitles\Blue Shores 3x02\1_en.srt","en");
        side(@"Captions\Dans_la_nuit_2024\1_English.srt","en");
        side(@"Subs\Other.Series.S03E10\English.srt","en");
        side(@"Subs\Blue.Shores.S04E10\English.srt","en");
        side(@"Subs\Blue.Shores.S03E100\English.srt","en");
        side(@"Subs\Blue.Shores.S03E10.A\English.srt","en");
        side(@"Subs\Blue.Shores.S03E10.B\English.srt","en");
        side(@"Lost Moon 2.en.srt","en");
        var extra=Directory.CreateDirectory(Path.Combine(root,"Extra")).FullName;
        var a=Path.Combine(extra,"North.S01E01.mkv");File.Copy("sample.mkv",a);
        side(@"Extra\Subs\S01E01\English.srt","en");
        Check(Caption.Neighbours(new Track(a,"")).Count()==1,"unique episode number alone");
        File.Copy("sample.mkv",Path.Combine(extra,"West S01E01.mkv"));
        Check(!Caption.Neighbours(new Track(a,"")).Any(),"ambiguous bare episode folders ignored");
        var ui=new Interface(true);
        var lan=new Lan{Name="Ethernet",Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        ui.NetworkSource=()=>new List<Lan>{lan};
        Check(!ui.lib.AutoServer&&!ui.lib.StartInTray&&!ui.lib.NotifyMissing&&!ui.lib.ShowUsage&&!ui.lib.Accelerate,"new switches opt-in");
        ui.lib.Add(names.Select(n=>Path.Combine(root,n+".mkv")).Concat(new[]{Path.GetFullPath("Test & résumé.mp3")}));
        Func<string,Track> item=name=>ui.lib.Items.Single(t=>t.Title==name);
        item("Manual").ManualSub=true;
        ui.lib.AutoEnglish=true;ui.lib.AutoAudio=false;ui.lib.PreferredSubs="nld";ui.lib.NotifyMissing=true;
        ui.Refresh();
        var list=ui.Find<ListBox>("Items");
        var search=ui.Find<TextBox>("Search");
        search.Text="BlUE  shores";Check(list.Items.Count==3,"search across spaces, dots, underscores");
        search.Text="shores—blue s03e02";Check(list.Items.Count==1,"reordered punctuation-separated search");
        search.Text="test résumé";Check(list.Items.Count==1,"music and accented search");search.Clear();
        Check(MediaNames.Related("春の旅 S02E03","春の旅 Season 2 Episode 3")&&!MediaNames.Related("A.S01E01","B.S01E01"),"Unicode and explicit season/episode, no cross-series matches");
        ui.InitializeEnglish();
        Until(()=>!ui.Scanning,"nested subtitles scanned");
        Check(item(first).Sub.Source.EndsWith("2_English.srt")&&item(first).Sub.Ready,"ordinary English before SDH and stable numeric order");
        Check(Caption.Neighbours(item(first)).Count()==3,"all alternate subtitle files available");
        Check(item(second).Sub.Source.EndsWith("5_nl.srt"),"language preference and matching 3x02 folder");
        Check(item(film).Sub.Source.EndsWith("1_English.srt"),"film in normalized title folder");
        Check(!item(names[3]).Sub.Enabled,"ambiguous folders, episode boundaries, other series and other season excluded");
        var missing=ui.Find<ListBox>("MissingList");
        Check(ui.Find<StackPanel>("MissingPanel").Visibility==Visibility.Visible&&missing.Items.Count==2&&
            missing.Items.Cast<Track>().All(t=>t.Title==names[3]||t.Title==names[5]),"one report, no music or manually disabled titles");
        Click(ui,"Back");Click(ui,"MissingBadge");missing.SelectedItem=item(names[5]);Click(ui,"Apply");
        Check(ui.Find<StackPanel>("SubPanel").Visibility==Visibility.Visible&&list.SelectedItem==item(names[5]),"report opens the right subtitle picker");
        Click(ui,"Back");
        side(@"Lost Moon.nl.srt","nl");
        var reloaded=new Library();reloaded.Load(Path.GetFullPath("test-ui.xml"));
        Check(!reloaded.Items.Single(x=>x.Title==names[5]).Scanned&&reloaded.Items.Single(x=>x.Title==first).Scanned,"new subtitles invalidate just their movie");
        ui.lib.NotifyMissing=false;
        ui.Add(new[]{Path.Combine(root,"Lost Moon.mkv")});
        Until(()=>!ui.Scanning&&item(names[5]).Sub.Enabled,"rescan on adding the same title with new subtitles");
        Check(ui.Find<Grid>("Overlay").Visibility!=Visibility.Visible&&ui.Find<Button>("MissingBadge").Visibility!=Visibility.Visible,"report hidden when disabled");

        var app=new Interface(true);
        app.NetworkSource=ui.NetworkSource;
        app.lib.AutoEnglish=true;app.lib.AutoAudio=false;
        app.Find<TextBlock>("Address").Text="Ethernet";
        Click(app,"Settings");Click(app,"PersonalTab");
        var color=app.Find<TextBox>("ColorCode");color.Text="#FF7C52";
        Check(((SolidColorBrush)app.window.Resources["accent"]).Color.R==255,"color preview");
        Click(app,"Back");
        Check(((SolidColorBrush)app.window.Resources["accent"]).Color.R==97,"cancel restores accent");
        Click(app,"Settings");
        app.Find<CheckBox>("Gpu").IsChecked=true;
        var gpuChoice=app.Find<ComboBox>("GpuChoice");gpuChoice.SelectedIndex=1;
        Check(app.Find<StackPanel>("GpuPanel").Visibility==Visibility.Visible,"GPU encoder selector appears");
        Click(app,"GpuTest");Until(()=>!app.TestingGpu,"silent encoder test finishes");
        Check(app.Find<TextBlock>("GpuResult").Text.Contains("NVENC"),"GPU test reports the selected encoder");
        Click(app,"PersonalTab");
        foreach(string name in new[]{"AutoServe","TraySwitch","WarnSubs"})app.Find<CheckBox>(name).IsChecked=true;
        color.Text="#AF92FF";Snap(app,"preview-personal",1084,689);
        Click(app,"Apply");Click(app,"UsageButton");
        var again=new Library();again.Load(Path.GetFullPath("test-ui.xml"));
        Check(again.NotifyMissing&&again.StartInTray&&again.AutoServer&&again.ShowUsage&&again.Accelerate&&again.Accent=="#AF92FF","save both tabs, resources and accent color");
        Check(again.GpuEncoder=="h264_nvenc"&&again.Accelerate,"NVIDIA preference persists");
        var old=System.Xml.Linq.XElement.Load("test-ui.xml");
        old.Attribute("gpuEncoder").Remove();old.Save("test-160.xml");
        var migrated=new Library();migrated.Load(Path.GetFullPath("test-160.xml"));
        Check(!migrated.Accelerate&&migrated.AutoServer&&migrated.StartInTray&&migrated.Accent==again.Accent,"reset old AAC GPU toggle only");
        Check(GpuOptions.Candidates("h264_nvenc",GpuOptions.All).SequenceEqual(new[]{"h264_nvenc","h264_amf","h264_qsv"}),"NVIDIA first, then AMD and Intel before CPU");
        Check(GpuOptions.Candidates("auto",GpuOptions.All).First()=="h264_nvenc","NVIDIA first on every automatic attempt");
        var example=item(first).Snapshot();example.FileName=@"D:\Movies\Blue Shores S03E01.mkv";
        app.lib.Items.Add(example);app.Refresh();
        var report=new Interface(true);
        report.lib.NotifyMissing=true;report.lib.AutoEnglish=true;report.lib.AutoAudio=false;
        report.Find<TextBlock>("Address").Text="Ethernet";
        foreach(string name in new[]{"Blue Shores S03E02","Blue Shores S03E03","Lost Moon"}){
            var video=item(names[5]).Snapshot();video.FileName=@"D:\Movies\"+name+".mkv";video.Sub=new Caption();
            report.lib.Items.Add(video);
        }
        report.Refresh();Click(report,"MissingBadge");
        Snap(report,"preview-report",1084,689);Click(report,"Back");
        app.lib.Network="not connected";
        app.StartDesktop();Check(app.inTray&&!app.Running,"tray start and no silent network switch");
        app.lib.Network=lan.Name;app.Toggle(true);
        Check(app.inTray&&app.Running,"server starts independently with saved LAN");
        app.Restore();Check(!app.inTray&&app.Running,"restore keeps server running");
        using(var transfer=app.traffic.Begin(item(first),IPAddress.Loopback,"GPU · NVENC")){
            Check(app.traffic.Active.Length==0,"no activity before first media bytes");
            transfer.Sent(8192);app.Observe();
            Snap(app,"preview-activity",1084,689);
            Check(app.Find<TextBlock>("NowTitle").Text==first&&app.Find<TextBlock>("NowLabel").Text.Contains("NVENC"),"active title, client and encoder");
            Check(app.Find<TextBlock>("Session").Text==Library.Human(8192)&&app.Find<TextBlock>("Ram").Text!="","live resource panel");
        }
        app.Observe();Check(app.Find<StackPanel>("Playing").Visibility!=Visibility.Visible,"stream clears on disconnect");
        app.Toggle();Check(!app.Running,"stop after automatic start");
        var totals=Path.Combine(root,"totals.txt");app.traffic.Save(totals);
        var fresh=new Traffic();fresh.Load(totals);
        Check(fresh.Total==8192&&fresh.Session==0,"lifetime traffic separate from session");
        var movie=new Track(Path.GetFullPath("multiaudio.mkv"),"");
        movie.Sub=Caption.Probe(movie,CancellationToken.None).First();movie.Sub.Prepare(movie,CancellationToken.None);
        movie.AudioIndex=1;
        foreach(var codec in GpuOptions.All){
            var args=Converter.Options(movie,true,codec);
            Check(args.Contains("-map 0:a:1 ")&&args.Contains("-c:a ac3 -ac 2 -ar 48000 -b:a 192k")&&!args.Contains("-c:a aac"),"selected stereo AC-3 track for "+codec);
        }
        string mode="";
        using(var gpu=new Server(lan,null,ui.lib.Uuid,false,Interface.Logo(),msg=>mode=msg){Accelerate=true})
        using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            gpu.Start(new[]{movie});
            var url=Browse(web,gpu.Host,movie.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value;
            web.DownloadFile(url,"auto-gpu.mpg");
            Check(new FileInfo("auto-gpu.mpg").Length>60000&&(mode.Contains("GPU")||mode.Contains("CPU")),"automatic video encoder with subtitles and audio");
            int count=PacketCount("auto-gpu.mpg");
            Check(count>=30&&count<35,"one second of selected AC-3 in live stream");
            gpu.GpuEncoder="h264_nvenc";gpu.Encoders=new[]{"h264_qsv","h264_amf"};
            web.DownloadFile(url,"alternate-gpu.mpg");
            Check(!mode.Contains("NVENC")&&PacketCount("alternate-gpu.mpg")>=30,
                "unavailable NVIDIA tried remaining GPUs with audio, used "+(mode.Contains("AMF")?"AMF":mode.Contains("QSV")?"QSV":"CPU"));
            gpu.Encoders=new string[0];
            web.DownloadFile(url,"cpu-retry.mpg");
            Check(new FileInfo("cpu-retry.mpg").Length>60000&&mode.Contains("CPU"),"only use software once all GPUs are unavailable");
            count=PacketCount("cpu-retry.mpg");
            Check(count>=30&&count<35,"matched AC-3 audio on CPU fallback");
            gpu.GpuEncoder="auto";gpu.Encoders=new[]{"invalid_hardware_encoder"};
            web.DownloadFile(url,"auto-retry.mpg");
            Check(mode.Contains("CPU")&&PacketCount("auto-retry.mpg")>=30,"failed encoder startup retries with audio before headers");
        }
        var surround=new Track(Path.GetFullPath("test-surround.mkv"),"");
        surround.Sub=Caption.Probe(surround,CancellationToken.None).Single();surround.AudioIndex=0;
        using(var fixedGpu=new Server(lan,null,ui.lib.Uuid,true,Interface.Logo(),msg=>mode=msg){Accelerate=true,GpuEncoder="h264_nvenc"})
        using(var web=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            fixedGpu.Start(new[]{surround});
            var url=Browse(web,fixedGpu.Host,surround.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value;
            web.DownloadFile(url,"fixed-1080.mpg");
            Check((mode.Contains("CPU")||mode.Contains("GPU"))&&PacketCount("fixed-1080.mpg")>=60,
                "1080p with PGS and 5.1 source, stereo output via "+(mode.Contains("NVENC")?"NVENC":mode.Contains("AMF")?"AMF":mode.Contains("QSV")?"QSV":"CPU fallback"));
        }
        foreach(string language in L.Codes){
            L.Set(language,app.window);
            Check(L.T("warnMissing").Length>0&&L.T("gpuLive").Length>0&&L.T("streaming").Length>0,"new labels "+language);
        }
        L.Set("en",app.window);
    }
}
}
#endif
