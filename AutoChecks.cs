#if TEST
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace SkaffaCast {
internal partial class Interface {
    internal void UseLocalServer(Server local){server=local;State();}
}
internal partial class Checks {
    static void TestAutoEnglish(){
        var choice=Caption.ParseStreams(@"<ffprobe><streams>
          <stream codec_name='subrip'><tags><tag key='language' value='und'/><tag key='title' value='English (SDH)'/></tags></stream>
          <stream codec_name='subrip'><tags><tag key='language' value='en-US'/></tags></stream>
          <stream codec_name='subrip'><tags><tag key='language' value='eng'/><tag key='title' value='Forced'/></tags></stream>
          <stream codec_name='subrip'><tags><tag key='language' value='eng'/><tag key='title' value='Director commentary'/></tags></stream>
          <stream codec_name='subrip'><tags><tag key='language' value='nld'/><tag key='title' value='English translation'/></tags></stream>
          <stream codec_name='subrip'><disposition forced='1'/><tags><tag key='language' value='eng'/></tags></stream>
        </streams></ffprobe>");
        Check(choice.Select(x=>x.EnglishRank).SequenceEqual(new[]{1,0,2,-1,-1,2}),"language tags, title, SDH, forced and commentary ranking");
        var demo=Path.GetFullPath(@"Testfilm\SkaffaCast - Ondertiteltest.mkv");
        var file=Path.GetFullPath("test-ui.xml");
        var pgs=Path.GetFullPath("english-pgs.mkv");
        var auto=new Interface(true);
        auto.Find<TextBlock>("Address").Text="Ethernet";
        auto.InitializeEnglish();Snap(auto,"preview-intro",1084,689);
        Check(auto.Find<StackPanel>("Intro").Visibility==Visibility.Visible&&!auto.lib.AutoEnglish.HasValue,"one-time question on clean install");
        Click(auto,"Apply");
        var off=new Interface(true);
        off.lib.Load(file);off.InitializeEnglish();
        Check(off.lib.AutoEnglish==false&&!off.Scanning&&off.Find<Grid>("Overlay").Visibility!=Visibility.Visible,"No persists and suppresses prompt");
        off.Add(new[]{pgs});
        Until(()=>off.lib.Items.Count==1,"add while off");
        Check(!off.Scanning&&!off.lib.Items[0].Sub.Enabled,"no automatic selection when off");
        var legacy=new Library();
        legacy.Add(new[]{pgs,"pgstest.mkv","Avond aan zee.mkv","sample.mkv","Test & résumé.mp3"});
        var own=legacy.Items.Single(t=>t.Title=="Avond aan zee");
        own.Sub=Caption.Probe(own,CancellationToken.None).Last();
        own.Sub.Prepare(own,CancellationToken.None);
        legacy.Save(file);
        var xml=XElement.Load(file);xml.Elements("file").Attributes("manualSub").Remove();xml.Save(file);
        var app=new Interface(true);app.lib.Load(file);app.Refresh();app.InitializeEnglish();
        Check(!app.lib.AutoEnglish.HasValue&&app.Find<Grid>("Overlay").Visibility==Visibility.Visible,"v1.2 upgrade shows first-run question");
        app.Find<CheckBox>("AutoEnglish").IsChecked=true;Click(app,"Apply");
        Until(()=>!app.Scanning,"initial automatic scan completes");
        var picked=app.lib.Items.Single(t=>t.FileName==pgs);
        Check(picked.Sub.Bitmap&&picked.Sub.Index==1&&picked.Sub.Name=="English"&&!picked.ManualSub&&picked.Scanned,"English PGS wins over first default English SDH");
        Check(app.lib.Items.Single(t=>t.Title=="Avond aan zee").ManualSub&&app.lib.Items.Single(t=>t.Title=="Avond aan zee").Sub.Name=="Dutch","v1.2 Dutch choice preserved");
        Check(app.lib.Items.Single(t=>t.Title=="pgstest").Scanned&&!app.lib.Items.Single(t=>t.Title=="pgstest").Sub.Enabled,"other languages never selected");
        Check(!app.lib.Items.Single(t=>t.Music).Scanned&&app.lib.Items.Single(t=>t.Title=="sample").Sub.Source.EndsWith("sample.en.srt"),"skip music and use language-tagged adjacent SRT");
        var resumed=new Interface(true);resumed.lib.Load(file);resumed.Refresh();resumed.InitializeEnglish();
        Check(resumed.lib.AutoEnglish==true&&!resumed.Scanning&&resumed.Find<Grid>("Overlay").Visibility!=Visibility.Visible&&resumed.lib.Items.Single(t=>t.FileName==pgs).Sub.Index==1,"Yes persists, no repeat scan");
        resumed.Add(new[]{demo});
        Until(()=>resumed.lib.Items.Count==6&&!resumed.Scanning,"auto-select on import");
        var title=resumed.lib.Items.Single(t=>t.FileName==demo);
        Check(title.Sub.Index==1&&title.Sub.Ready&&File.ReadAllText(Path.Combine(Caption.Cache,title.Sub.CacheId+".ass")).Contains("English subtitles are working"),"prepared embedded English not adjacent SRT");
        var lan=new Lan{Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        using(var srv=new Server(lan,null,resumed.lib.Uuid,false,Interface.Logo(),msg=>{}))
        using(var client=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Start(new[]{title,picked});
            foreach(var t in new[]{title,picked}){
                string url=Browse(client,srv.Host,t.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value;
                string output=t==title?"auto-english.mpg":"auto-pgs.mpg";
                client.DownloadFile(url,output);
                Check(new FileInfo(output).Length>120000,"English stream "+output);
            }
        }
        picked=resumed.lib.Items.Single(t=>t.FileName==pgs);
        var rows=resumed.Find<ListBox>("Items");
        rows.SelectedItem=picked;Click(resumed,"Subs");
        var list=resumed.Find<ListBox>("SubList");
        Until(()=>list.Items.Count==4,"English PGS options loaded");
        Check(((Caption)list.SelectedItem).Index==1,"English shown as selected");
        list.SelectedIndex=0;Click(resumed,"Apply");
        Until(()=>resumed.Find<Grid>("Overlay").Visibility!=Visibility.Visible,"manual Off saved");
        Click(resumed,"Settings");
        var switcher=resumed.Find<CheckBox>("AutoEnglish");
        Check(switcher.IsChecked==true,"switch on");
        switcher.IsChecked=false;Click(resumed,"Back");
        Check(resumed.lib.AutoEnglish==true,"cancel leaves original setting");
        Click(resumed,"Settings");switcher.IsChecked=false;Click(resumed,"Apply");
        Check(!title.Sub.Enabled&&resumed.lib.Items.Single(t=>t.Title=="Avond aan zee").Sub.Name=="Dutch","switch off removes only automatic choices");
        Click(resumed,"Settings");switcher.IsChecked=true;Click(resumed,"Apply");
        Until(()=>!resumed.Scanning,"switch on scans existing library");
        Check(title.Sub.Enabled&&resumed.lib.Items.Single(t=>t.FileName==pgs).ManualSub&&!resumed.lib.Items.Single(t=>t.FileName==pgs).Sub.Enabled,"manual Off wins after reactivation");
        var after=new Interface(true);after.lib.Load(file);after.Refresh();after.InitializeEnglish();
        var film=after.lib.Items.Single(t=>t.FileName==pgs);
        Check(film.ManualSub&&!film.Sub.Enabled&&!after.Scanning,"manual Off survives restart");
        after.Find<ListBox>("Items").SelectedItem=film;
        Click(after,"Subs");Click(after,"AutoReset");
        Until(()=>!after.Scanning&&film.Sub.Enabled,"restore automatic control per film");
        var settings=new Interface(true);
        settings.lib.AutoEnglish=true;settings.lib.AutoAudio=true;settings.lib.PreferredSubs="nld";
        settings.Find<TextBlock>("Address").Text="Ethernet";
        Click(settings,"Settings");
        var networks=settings.Find<ComboBox>("Networks");
        networks.ItemsSource=new[]{new Lan{Name="Ethernet",Address=IPAddress.Parse("192.168.1.10")}};networks.SelectedIndex=0;
        Snap(settings,"preview-switch",1084,689);
        Snap(settings,"settings-small",930,578);
        settings.Find<CheckBox>("Gpu").IsChecked=true;
        settings.Find<ComboBox>("GpuChoice").SelectedIndex=1;
        Snap(settings,"preview-gpu",1084,689);
        Click(settings,"Back");
        var online=new Interface(true);
        online.lib.Add(new[]{demo,pgs});online.Refresh();
        using(var srv=new Server(lan,null,online.lib.Uuid,false,Interface.Logo(),msg=>{})){
            srv.Start(online.lib.Items);online.UseLocalServer(srv);
            online.InitializeEnglish();online.Find<CheckBox>("AutoEnglish").IsChecked=true;Click(online,"Apply");
            Click(online,"Settings");
            Check(online.Find<CheckBox>("AutoEnglish").IsEnabled&&!online.Find<StackPanel>("Prefs").IsEnabled,"live server switch enabled without changing network");
            online.Find<CheckBox>("AutoEnglish").IsChecked=false;
            Click(online,"Apply");
            Until(()=>!online.Scanning,"cancel an active scan");
            Check(online.lib.Items.All(x=>!x.Sub.Enabled),"cancelled scan cannot restore subtitles");
            Click(online,"Settings");online.Find<CheckBox>("AutoEnglish").IsChecked=true;Click(online,"Apply");
            online.Find<ListBox>("Items").SelectedItem=online.lib.Items.First(t=>t.FileName==pgs);
            Click(online,"Subs");
            var liveList=online.Find<ListBox>("SubList");
            Until(()=>liveList.Items.Count==4,"caption picker during auto scan");
            Check(((Caption)liveList.SelectedItem).Index==1,"preselection during import");
            Click(online,"Back");
            Until(()=>!online.Scanning,"scan resumes after picker closed");
            Check(online.lib.Items.All(t=>t.Scanned&&t.Sub.Enabled),"automatic on during streaming");
            online.UseLocalServer(null);
        }
    }
}
}
#endif
