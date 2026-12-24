#if TEST
using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Text;
using System.Threading;
using System.Xml.Linq;

namespace SkaffaCast {
internal partial class Checks {
    static int PacketCount(string file){
        var info=new ProcessStartInfo(Path.GetFullPath("ffprobe.exe"),"-v error -select_streams a -count_packets -show_entries stream=codec_name,nb_read_packets,channels,sample_rate,bit_rate -of xml "+file){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
        };
        using(var p=Process.Start(info)){
            var audio=XElement.Parse(p.StandardOutput.ReadToEnd()).Element("streams").Elements("stream").Single();
            p.WaitForExit();
            Check(p.ExitCode==0&&(string)audio.Attribute("codec_name")=="ac3"&&(int)audio.Attribute("channels")==2&&
                    (int)audio.Attribute("sample_rate")==48000&&(int)audio.Attribute("bit_rate")==192000,"48 kHz stereo AC-3 stream in "+file);
            return (int)audio.Attribute("nb_read_packets");
        }
    }
    static void TestPreferences(){
        var movie=Path.GetFullPath("multiaudio.mkv");
        var file=Path.GetFullPath("test-ui.xml");
        File.Copy("sample.mkv","No tracks.mkv",true);
        var ui=new Interface(true);ui.lib.Add(new[]{movie,"No tracks.mkv","single.mp4","Test & résumé.mp3"});ui.Refresh();
        var film=ui.lib.Items.Single(t=>t.FileName==movie);
        var rows=ui.Find<ListBox>("Items");
        var autoSub=ui.Find<CheckBox>("AutoEnglish");var autoAudio=ui.Find<CheckBox>("AutoAudio");
        var lang=ui.Find<ComboBox>("UiLang");
        var audio=ui.Find<ComboBox>("AudioLang");var sub=ui.Find<ComboBox>("SubLang");
        ui.InitializeEnglish();
        Check(lang.Items.Count==7&&L.Code=="en"&&autoAudio.IsChecked==false&&autoSub.IsChecked==false,"initial language and independent switches");
        audio.SelectedValue="jpn";sub.SelectedValue="nld";
        Check(autoSub.IsChecked==true&&autoAudio.IsChecked==true,"choosing languages enables the respective options");
        for(int i=6;i>=0;i--){
            lang.SelectedIndex=i;
            ui.Find<TextBlock>("Address").Text="Ethernet";
            Snap(ui,"first-"+L.Code,930,578);
            Check(L.Code==L.Codes[i]&&ui.Find<TextBlock>("DialogTitle").Text==L.T("welcome")&&
                (string)ui.Find<RadioButton>("Films").Content==L.T("movies")&&
                (string)audio.SelectedValue=="jpn"&&(string)sub.SelectedValue=="nld","first run in "+L.Code);
        }
        lang.SelectedIndex=1;Click(ui,"Apply");
        Until(()=>!ui.Scanning,"preferred languages on multiple movies");
        Check(film.AudioLanguage=="eng"&&film.AudioIndex==1&&film.AudioScanned&&film.Sub.Enabled&&film.Sub.Index==1&&film.Sub.Name=="Nederlands","missing Japanese audio falls back to English, Dutch captions retained");
        var single=ui.lib.Items.Single(x=>x.Title=="single");
        Check(single.AudioIndex==0&&single.AudioLanguage=="eng"&&single.Direct,"single English track does not require transcoding MP4");
        var empty=ui.lib.Items.Single(x=>x.Title=="No tracks");
        Check(empty.AudioScanned&&empty.AudioIndex==-1&&empty.Scanned&&!empty.Sub.Enabled,"no suitable audio or captions keeps original and subtitles off");
        Check(!ui.lib.Items.Single(x=>x.Music).AudioScanned,"never scan music for audio language");
        var restored=new Library();restored.Load(file);
        Check(restored.Items.Single(x=>x.Title=="single").Direct,"single track still direct after reload");
        var entry=restored.Items.Single(x=>x.FileName==movie);
        Check(restored.AutoAudio==true&&restored.AutoEnglish==true&&restored.Locale=="nl"&&restored.PreferredAudio=="jpn"&&restored.PreferredSubs=="nld"&&entry.AudioIndex==1&&entry.AudioScanned&&entry.Sub.Index==1,"independent choices persisted with file");
        var lan=new Lan{Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        using(var srv=new Server(lan,null,ui.lib.Uuid,false,Interface.Logo(),msg=>{}))
        using(var client=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Start(new[]{film});
            var url=Browse(client,srv.Host,film.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value;
            client.DownloadFile(url,"audio-live.mpg");
        }
        int count=PacketCount("audio-live.mpg");
        Check(count>=31&&count<=33,"live stream uses the one-second English audio track");
        Click(ui,"Settings");lang.SelectedIndex=3;audio.SelectedValue="spa";Click(ui,"Back");
        Check(ui.lib.PreferredAudio=="jpn"&&L.Code=="nl","cancel restores saved UI language and keeps audio preference");
        Click(ui,"Settings");lang.SelectedIndex=0;audio.SelectedValue="nld";sub.SelectedValue="fra";Click(ui,"Apply");
        Until(()=>!ui.Scanning,"new preferences rescan");
        Check(film.AudioIndex==0&&film.AudioLanguage=="nld"&&film.Sub.Index==0&&film.Sub.Name=="English","Dutch audio and English subtitle fallback");
        var tmp=Path.GetFullPath(Guid.NewGuid()+".mpg");
        Converter.Copy(film,tmp,false,CancellationToken.None,x=>{});File.Copy(tmp,"audio-copy.mpg",true);File.Delete(tmp);
        count=PacketCount("audio-copy.mpg");
        Check(count>=62&&count<=64,"copy uses the two-second Dutch audio track");
        rows.SelectedItem=film;Click(ui,"Sound");
        var list=ui.Find<ListBox>("AudioList");
        Until(()=>list.Items.Count==3,"two audio tracks and file default available");
        ui.Find<TextBlock>("Address").Text="Ethernet";ui.Find<TextBlock>("AudioTitle").Text="Track test.mkv";
        film.FileName=@"D:\Testfilm\Track test.mkv";ui.Find<TextBox>("Search").Text="Track test";Snap(ui,"preview-audio",1084,689);film.FileName=movie;ui.Find<TextBox>("Search").Clear();rows.SelectedItem=film;
        Check(list.SelectedIndex==1,"auto-selected audio shown in picker");
        list.SelectedIndex=2;Click(ui,"Apply");
        Check(film.ManualAudio&&film.AudioIndex==1&&film.Sub.Index==0,"manual audio independent of subtitle");
        Click(ui,"Settings");autoAudio.IsChecked=false;sub.SelectedValue="nld";Click(ui,"Apply");
        Until(()=>!ui.Scanning,"subtitles-only scan");
        Check(film.AudioIndex==1&&film.Sub.Index==1,"manual audio unaffected when automatic audio disabled");
        var after=new Library();after.Load(file);
        Check(after.Items.Single(t=>t.FileName==movie).ManualAudio&&after.Items.Single(t=>t.FileName==movie).AudioIndex==1,"manual audio survives restart");
        Click(ui,"Settings");autoAudio.IsChecked=true;autoSub.IsChecked=false;Click(ui,"Apply");
        Until(()=>!ui.Scanning,"audio-only scan");
        rows.SelectedItem=film;Click(ui,"Sound");Click(ui,"AudioReset");
        Until(()=>!ui.Scanning,"restore automatic audio");
        Check(film.AudioIndex==0&&film.AudioScanned&&!film.ManualAudio&&!film.Sub.Enabled,"restored preferred Dutch audio without captions");
        Click(ui,"Settings");autoAudio.IsChecked=false;Click(ui,"Apply");
        Check(film.AudioIndex==-1&&!film.AudioScanned,"disabling auto audio restores file default");
        ui.lib.Add(new[]{"sample.mpg"});ui.Refresh();
        for(int i=6;i>=0;i--){
            Click(ui,"Settings");lang.SelectedIndex=i;
            var networks=ui.Find<ComboBox>("Networks");
            networks.ItemsSource=new[]{new Lan{Name="Ethernet",Address=IPAddress.Parse("192.168.1.10")}};networks.SelectedIndex=0;
            ui.Find<TextBlock>("Address").Text="Ethernet";
            Snap(ui,"settings-"+L.Code,930,578);
            Click(ui,"Apply");rows.SelectedItem=ui.lib.Items.Single(x=>x.Ext==".mpg");
            Snap(ui,"compact-"+L.Code,930,578);
            Check(L.Code==L.Codes[i]&&ui.lib.Locale==L.Code&&ui.Find<TextBlock>("Heading").Text==L.T("library"),"language applied "+L.Code);
        }
        var a=AudioTrack.Parse(@"<ffprobe><streams>
          <stream codec_type='audio'><tag key='language' value='ger'/><disposition comment='1'/></stream>
          <stream codec_type='audio'><tag key='language' value='de-DE'/><disposition visual_impaired='1'/></stream>
          <stream codec_type='audio'><tag key='title' value='Deutsch 5.1'/></stream>
          <stream codec_type='audio'><tag key='language' value='eng'/></stream>
          <stream codec_type='audio'><tag key='language' value='dut'/></stream>
        </streams></ffprobe>");
        Check(AudioTrack.Best(a,"deu").Index==2&&AudioTrack.Best(a,"nld").Index==4&&AudioTrack.Best(a,"zho").Index==3,"audio tags, aliases, titles and commentary ranking");
        var legacy=XElement.Load(file);legacy.Attribute("autoAudio").Remove();legacy.SetAttributeValue("autoEnglish",true);legacy.Save(file);
        var upgrade=new Interface(true);upgrade.lib.Load(file);upgrade.InitializeEnglish();
        Check(upgrade.Find<StackPanel>("Intro").Visibility==Visibility.Visible&&upgrade.Find<CheckBox>("AutoEnglish").IsChecked==true&&upgrade.Find<CheckBox>("AutoAudio").IsChecked==false,"v1.3 upgrade asks once and keeps subtitles switch");
    }
}
}
#endif
