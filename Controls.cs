using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace SkaffaCast {
internal partial class Interface {
    bool showHost,showPs;
    string rawMessage="";
    static readonly Regex IpText=new Regex(@"(?<!\d)(?:\d{1,3}\.){3}\d{1,3}(?!\d)");
    internal string Masked(string txt){
        var host=networks.SelectedItem as Lan;
        string peer=traffic.Active.Select(t=>t.Client).LastOrDefault()??lib.Client;
        return IpText.Replace(txt??"",m=>{
            if(host!=null&&m.Value==host.Address.ToString())return showHost?m.Value:L.T("hiddenIp");
            return showPs&&peer==m.Value?m.Value:L.T("hiddenIp");
        });
    }
    void DrawMessage(){
        var view=Masked(rawMessage);
        T("Message").Text=view;T("Message").ToolTip=view;
    }
    void HideAddresses(){
        showHost=showPs=false;
        DrawAddresses();
    }
    void DrawAddresses(){
        foreach(var name in new[]{"HostEye","EditHost","PsEye","EditPs"}){
            bool host=name.Contains("Host"),visible=host?showHost:showPs;
            T(name+"Icon").Text=visible?"\uE7B3":"\uE890";
            B(name).Foreground=(Brush)window.FindResource(visible?"mint":"soft");
            B(name).ToolTip=L.T(host?"hostEye":"psEye")+"   ·   "+L.T(visible?"on":"off");
            System.Windows.Automation.AutomationProperties.SetName(B(name),B(name).ToolTip.ToString());
        }
        var lan=networks.SelectedItem as Lan;
        foreach(var item in networks.Items.OfType<Lan>())item.Reveal=showHost;
        networks.Items.Refresh();
        T("Address").Text=lan==null?L.T("noNet"):lan.Label;
        T("Scope").Text=lib.Client==""?L.T("scope"):L.F("only",showPs?lib.Client:L.T("hiddenIp"));
        Show("Client",showPs);Show("MaskClient",!showPs);
        B("MaskClient").Content=client.Text==""?L.T("scope"):L.T("hiddenIp");
        T("PairInfo").Text=server!=null&&lib.Options.Remote?
            (showHost?server.Host+"remote    ·    "+server.PairCode:L.T("hostEye")+"   ·   "+L.T("hiddenIp")):"";
        DrawMessage();
    }
    void ToggleAddress(bool host){
        if(host)showHost=!showHost;else showPs=!showPs;
        DrawAddresses();Observe();
        if(showPs&&editingSettings&&client.IsVisible)client.Focus();
    }
    ComboBox Combo(string id){return Find<ComboBox>(id);}
    bool Flag(string id){return Find<CheckBox>(id).IsChecked==true;}
    void SetupV2(){
        traffic.Completed=Finished;
        foreach(var name in new[]{"HostEye","EditHost"})B(name).Click+=(s,e)=>ToggleAddress(true);
        foreach(var name in new[]{"PsEye","EditPs","MaskClient"})B(name).Click+=(s,e)=>ToggleAddress(false);
        B("Creator").Click+=(s,e)=>{try{Process.Start(new ProcessStartInfo("https://skaffawilly.nl/"){UseShellExecute=true});}catch(Exception ex){Message(ex.Message);}};
        B("Star").Click+=(s,e)=>{var t=rows.SelectedItem as Track;if(t!=null)ChangeFlag(t.Id,true);};
        B("Done").Click+=(s,e)=>{var t=rows.SelectedItem as Track;if(t!=null)ChangeFlag(t.Id,false);};
        B("AdvancedTab").Click+=(s,e)=>{
            PersonalPage(false);Show("Prefs",false);Show("AutoPanel",false);Show("Advanced",true);
            B("GeneralTab").SetResourceReference(Control.ForegroundProperty,"soft");
            B("AdvancedTab").SetResourceReference(Control.ForegroundProperty,"mint");
        };
        Combo("Prebuffer").ItemsSource=Enumerable.Range(0,13).Select(i=>5*i+" s").ToArray();
        Combo("Minutes").ItemsSource=Enumerable.Range(1,6).Select(i=>5*i+" min").ToArray();
        Combo("Mbps").ItemsSource=Enumerable.Range(2,29).Select(i=>i+" Mbps").ToArray();
        Combo("Profile").SelectionChanged+=(s,e)=>Combo("Mbps").IsEnabled=Combo("Profile").SelectedIndex==4;
        var roots=Find<ListBox>("Roots");
        B("RootAdd").Click+=(s,e)=>{
            using(var dlg=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false,Description=L.T("monitorTip")}){
                if(dlg.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                try{
                    if(!Library.Safe(dlg.SelectedPath)||roots.Items.Cast<string>().Contains(dlg.SelectedPath,StringComparer.OrdinalIgnoreCase))return;
                    roots.Items.Add(dlg.SelectedPath);Find<CheckBox>("MonitorFolders").IsChecked=true;
                }catch(Exception ex){Message(ex.Message);}
            }
        };
        B("RootDrop").Click+=(s,e)=>{if(roots.SelectedIndex>=0)roots.Items.RemoveAt(roots.SelectedIndex);};
        var news=Find<Expander>("News");
        news.Expanded+=(s,e)=>Show("Snippet",false);
        news.Collapsed+=(s,e)=>Show("Snippet",true);
    }
    void ReadV2(bool settings){
        DrawAddresses();if(!settings)return;
        var o=lib.Options;
        Show("AdvLock",server!=null);Find<StackPanel>("AdvOptions").IsEnabled=server==null;
        Combo("Profile").SelectedIndex=o.Profile;Combo("Prebuffer").SelectedIndex=o.Buffer/5;
        Combo("Minutes").SelectedIndex=o.Interval/5-1;Combo("Mbps").SelectedIndex=o.Custom-2;
        Combo("Mbps").IsEnabled=o.Profile==4;
        var roots=Find<ListBox>("Roots");roots.Items.Clear();foreach(var dir in o.Roots)roots.Items.Add(dir);
        Find<CheckBox>("SmartView").IsChecked=o.Smart;Find<CheckBox>("Tidy").IsChecked=o.Clean;
        Find<CheckBox>("MonitorFolders").IsChecked=o.Watch;Find<CheckBox>("Web").IsChecked=o.Remote;
        Find<CheckBox>("Artwork").IsChecked=o.Covers;Find<CheckBox>("Journal").IsChecked=o.History;
        Find<CheckBox>("NativeFps").IsChecked=o.Native;Find<CheckBox>("FastWrap").IsChecked=o.Remux;
        Find<CheckBox>("AccelRead").IsChecked=o.Decode;Find<CheckBox>("Awake").IsChecked=o.Awake;
        Find<CheckBox>("Marks").IsChecked=o.Chapters;Find<CheckBox>("OnConsole").IsChecked=o.Menu;
    }
    void SaveV2(){
        if(server!=null)return;
        var o=new Preferences{
            Menu=Flag("OnConsole"),Chapters=Flag("Marks"),Remote=Flag("Web"),Watch=Flag("MonitorFolders"),
            Native=Flag("NativeFps"),Remux=Flag("FastWrap"),Decode=Flag("AccelRead"),Awake=Flag("Awake"),
            History=Flag("Journal"),Smart=Flag("SmartView"),Clean=Flag("Tidy"),Covers=Flag("Artwork"),
            Profile=Combo("Profile").SelectedIndex,Custom=Combo("Mbps").SelectedIndex+2,
            Interval=(Combo("Minutes").SelectedIndex+1)*5,Buffer=Combo("Prebuffer").SelectedIndex*5
        };
        o.Roots.AddRange(Find<ListBox>("Roots").Items.Cast<string>());
        o.Ignore.UnionWith(lib.Options.Ignore);
        lib.Options=o;nextWatch=DateTime.MinValue;checkedArt.Clear();
        foreach(var t in lib.Items){t.Pretty=o.Clean;if(!o.Covers)t.Art=null;t.Notify();}
        DrawAddresses();
    }
    void SelectionFlags(Track t,int n){
        Show("Star",n==1&&t!=null);
        Show("Done",n==1&&t!=null&&lib.Options.History&&!t.Music);
        if(t!=null){
            B("Star").Content=t.Favorite?"★":"☆";B("Done").Content=t.Watched?"☑":"☐";
            B("Star").Foreground=(Brush)window.FindResource(t.Favorite?"mint":"soft");
        }
    }
    void LiveInfo(Traffic.Transfer play){
        DrawMessage();
        Show("Health",play!=null&&lib.ShowUsage&&!play.Item.Music);
        bool timed=play!=null&&play.Duration>0;
        Show("Timeline",timed);
        if(play==null){T("PlayClock").Text="";T("Health").Text="";return;}
        string time=timed?(play.Position>0?"≈ "+MediaInfo.Clock(play.Position)+" / ":"")+MediaInfo.Clock(play.Duration):"";
        T("PlayClock").Text=play.Filling?L.T("prebuffer")+"  "+Math.Min(play.Buffered,play.Goal).ToString("0.#")+" / "+play.Goal+" s":time;
        var bar=Find<ProgressBar>("Timeline");
        bar.Value=play.Filling&&play.Goal>0?Math.Min(1,play.Buffered/play.Goal):timed?play.Position/play.Duration:0;
        bool direct=play.Item.Direct;
        double fps=play.Item.Info==null?0:play.Item.Info.Fps;
        var details=new List<string>();
        details.Add(L.T("health")+"   ·   "+(play.Filling?L.T("prebuffer"):direct?L.T("direct"):play.Mode));
        if(play.Speed>0)details.Add(play.Speed.ToString("0.00")+"×");
        if(fps>0)details.Add(fps.ToString("0.###")+(play.OutputFps>0?" → "+play.OutputFps.ToString("0.###"):"")+" fps");
        if(play.VideoMbps>0)details.Add(L.T("targetRate")+" "+play.VideoMbps.ToString("0.#")+" Mbps");
        if(play.Goal>0)details.Add(L.T("queue")+" "+play.Buffered.ToString("0.0")+" s");
        if(play.Goal>0&&!direct)details.Add(L.T("stalls")+" "+play.Stalls);
        T("Health").Text=String.Join("    ·    ",details);
    }
}
}
