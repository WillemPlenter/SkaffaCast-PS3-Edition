using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

[assembly: AssemblyTitle("SkaffaCast – PS3 Edition")]
[assembly: AssemblyProduct("SkaffaCast")]
[assembly: AssemblyCompany("SkaffaWilly")]
[assembly: AssemblyDescription("Made By SkaffaWilly")]
[assembly: AssemblyVersion("2.0.0.0")]
namespace SkaffaCast {
internal class Program {
    [STAThread] public static int Main(string[] args){
        bool test=args.Contains("--test");
        try{
            if(args.Length>0&&args[0]=="--apply-release")return Installer.Apply(args);
            Taskbar.IdentifyProcess();
            var app=new Application();
#if TEST
            if(test){if(args.Contains("--only-v2"))Checks.V2();else Checks.Run();return 0;}
#else
            if(test)return 1;
#endif
            bool created;
            using(var mutex=new Mutex(true,@"Local\SkaffaCastPS3-8a3574dc",out created)){
                if(!created){if(!args.Contains("--startup")&&!Interface.SignalOpen())MessageBox.Show(L.T("running"),"SkaffaCast");return 0;}
                var ui=new Interface(false);
                ui.RunDesktop(app,()=>ui.OnLaunch(args));
            }
            return 0;
        }catch(Exception ex){
            if(test)File.WriteAllText("failure.txt",ex.ToString());else MessageBox.Show(ex.Message,"SkaffaCast",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }
}
internal partial class Interface {
    internal Window window;
    internal Library lib=new Library();
    readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkaffaCastPS3","bibliotheek.xml");
    Server server;
    CancellationTokenSource cancel;
    bool busy;
    ListBox rows;
    TextBox search,client;
    ComboBox networks,res;
    internal static byte[] Logo(){
        // Keep the 1.6.0 DLNA artwork at its original size. The PS3 otherwise
        // puts its silver text on a white menu tile.
        using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
        using(var original=new System.Drawing.Bitmap(source))
        using(var tile=new System.Drawing.Bitmap(original.Width,original.Height))
        using(var ms=new MemoryStream()){
            using(var g=System.Drawing.Graphics.FromImage(tile)){
                g.Clear(System.Drawing.Color.FromArgb(9,15,29));
                // Explicit pixel coordinates avoid DPI scaling of the 120x120 resource.
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                var area=new System.Drawing.Rectangle(0,0,original.Width,original.Height);
                g.DrawImage(original,area,area,System.Drawing.GraphicsUnit.Pixel);
            }
            tile.Save(ms,System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
    }
    internal T Find<T>(string id)where T:class{return window.FindName(id) as T;}
    TextBlock T(string id){return Find<TextBlock>(id);}
    Button B(string id){return Find<Button>(id);}
    RadioButton R(string id){return Find<RadioButton>(id);}
    void Show(string id,bool yes){Find<UIElement>(id).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
    internal void Message(string txt){rawMessage=txt;DrawMessage();}
    void Later(string txt){window.Dispatcher.BeginInvoke(new Action(()=>{if(!busy&&server!=null)Message(txt);}));}
    public Interface(bool test){
        if(test){path=Path.GetFullPath("test-ui.xml");Caption.Cache=Path.GetFullPath("test-cache");}
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))window=(Window)XamlReader.Load(s);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width);
        window.Height=Math.Min(window.Height,SystemParameters.WorkArea.Height);
        using(var artwork=Assembly.GetExecutingAssembly().GetManifestResourceStream("SkaffaCast.png"))
            Find<Image>("Logo").Source=BitmapFrame.Create(artwork,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        var waves=Find<Canvas>("Waves");
        for(int i=0;i<21;i++){
            var line=new System.Windows.Shapes.Polyline{StrokeThickness=1.15,Opacity=.62,Stroke=new LinearGradientBrush(Color.FromArgb(0,0,228,255),Color.FromRgb(196,74,255),0.0)};
            ((LinearGradientBrush)line.Stroke).GradientStops.Add(new GradientStop(Color.FromRgb(42,220,251),.29));
            ((LinearGradientBrush)line.Stroke).GradientStops.Add(new GradientStop(Color.FromRgb(74,114,255),.58));
            for(int x=0;x<=520;x+=2){
                double y=61+Math.Sin(x*.018+i*.09)*Math.Sin(x*.0085)*45+(i-10)*1.6*Math.Cos(x*.015);
                line.Points.Add(new Point(x,y));
            }
            waves.Children.Add(line);
        }
        rows=Find<ListBox>("Items");search=Find<TextBox>("Search");client=Find<TextBox>("Client");
        networks=Find<ComboBox>("Networks");res=Find<ComboBox>("Resolution");
        if(!test){
            var oldPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumenPS3","bibliotheek.xml");
            lib.Load(!File.Exists(path)&&File.Exists(oldPath)?oldPath:path);
        }
        SetupLanguages();SetupCaptions();SetupUpdates(test);SetupAppearance();SetupMonitor(test);SetupMissing();SetupGpu();SetupV2();
        B("Sound").Click+=(s,e)=>OpenAudio();
        B("AudioReset").Click+=(s,e)=>ApplyAudio(true);
        ReloadNetworks();
        B("Start").Click+=(s,e)=>Toggle();
        B("Files").Click+=(s,e)=>{
            var d=new OpenFileDialog{Multiselect=true,Title=L.T("chooseMedia"),Filter=L.T("media")+"|"+Library.Filter+"|"+L.T("allFiles")+"|*.*"};
            if(d.ShowDialog(window)==true)Add(d.FileNames);
        };
        B("Folder").Click+=(s,e)=>{
            using(var d=new System.Windows.Forms.FolderBrowserDialog{Description=L.T("chooseFolder"),ShowNewFolderButton=false}){
                if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK)Add(new[]{d.SelectedPath});
            }
        };
        window.PreviewDragOver+=(s,e)=>{e.Effects=!busy&&!DialogOpen()&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        window.Drop+=(s,e)=>{
            if(busy||DialogOpen()||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            string[] paths=(string[])e.Data.GetData(DataFormats.FileDrop);
            if(paths.Length==1&&Caption.IsTextFile(paths[0])){
                if(rows.SelectedItems.Count==1&&!((Track)rows.SelectedItem).Music)OpenCaptions(paths[0]);
                else Message(L.T("dragSub"));
            }else Add(paths);
        };
        foreach(string name in new[]{"All","Films","Music"})R(name).Checked+=(s,e)=>Refresh();
        rows.SelectionChanged+=(s,e)=>Selection();
        search.TextChanged+=(s,e)=>Refresh();
        B("Remove").Click+=(s,e)=>Remove();
        B("Mode").Click+=(s,e)=>{
            var old=rows.SelectedItem as Track;
            if(old==null||busy||old.Sub.Enabled||old.RequiresAudioMap)return;
            var t=old.Snapshot();t.ForceLive=!old.ForceLive;
            lib.Items[lib.Items.IndexOf(old)]=t;Update();rows.SelectedItem=t;QueueEnglish();
            Message((t.Direct?L.T("playOriginal"):L.T("transcoding"))+" "+L.T("reopen"));
        };
        B("Convert").Click+=(s,e)=>MakeCopy();
        B("Cancel").Click+=(s,e)=>{if(cancel!=null)cancel.Cancel();};
        B("Settings").Click+=(s,e)=>Dialog(true);
        B("Help").Click+=(s,e)=>Dialog(false);
        B("Back").Click+=(s,e)=>{if(askingEnglish)AnswerEnglish(false);else CloseDialog();};
        B("Apply").Click+=(s,e)=>Apply();
        window.PreviewKeyDown+=(s,e)=>{
            if(e.Key==System.Windows.Input.Key.Escape&&!askingEnglish){if(DialogOpen())CloseDialog();else rows.UnselectAll();}
            if(!DialogOpen()&&e.Key==System.Windows.Input.Key.Delete&&rows.IsKeyboardFocusWithin&&!busy)Remove();
        };
        window.Closing+=(s,e)=>{
            if(installing){e.Cancel=true;CancelDownload();return;}
            if(subJob!=null)subJob.Cancel();
            if(busy){e.Cancel=true;if(cancel!=null){cancel.Cancel();Message(L.T("stopping"));}return;}
            closing=true;CancelGpuCheck();checkCancel.Cancel();if(scanJob!=null)scanJob.Cancel();
            if(lib.Options.History)foreach(var play in traffic.Active)SavePosition(play);
            if(scanDirty||lib.Options.History&&dirtyIndex)Save();
            if(server!=null)server.Dispose();
            ShutdownDesktop();
        };
        Taskbar.Attach(window);SetupDesktop(test);
        State();Refresh();Message(L.T("privacy"));
    }
    void ReloadNetworks(){
        var list=NetworkSource();foreach(var entry in list)entry.Reveal=showHost;networks.ItemsSource=list;networks.SelectedItem=list.FirstOrDefault(x=>x.Name==lib.Network)??list.FirstOrDefault();
    }
    void Save(){
        try{lib.Save(path);}catch(Exception e){MessageBox.Show(window,L.T("saveFail")+"\n"+e.Message,"SkaffaCast");}
    }
    bool DialogOpen(){return Find<Grid>("Overlay").Visibility==Visibility.Visible;}
    void CloseDialog(){
        if(installing){CancelDownload();return;}
        B("Apply").MinWidth=92;
        CancelGpuCheck();updatesOpen=false;Show("UpdatePanel",false);
        if(subJob!=null)subJob.Cancel();
        if(preparing)return;
        if(editingSettings){PickHex(lib.Accent,true);editingSettings=false;}
        missingOpen=false;Show("MissingPanel",false);
        if(L.Code!=lib.Locale){SetLanguage(lib.Locale,lib.PreferredAudio,lib.PreferredSubs);State();Refresh();Message(L.T("privacy"));}
        audioOpen=false;Show("AudioPanel",false);B("Apply").IsEnabled=true;
        bool wasMovie=subMovie!=null;
        subJob=null;subMovie=null;Show("SubPanel",false);Show("Intro",false);
        B("Back").Content=L.T("back");
        Show("Overlay",false);
        foreach(var el in ((Grid)Find<Grid>("Overlay").Parent).Children.OfType<FrameworkElement>().Take(2))el.IsEnabled=true;
        if(wasMovie)QueueEnglish();
        UpdateMissingBadge();if(missingPending)window.Dispatcher.BeginInvoke(new Action(PromptMissing));
        if(showUpdate)window.Dispatcher.BeginInvoke(new Action(PromptUpdate));
    }
    void Dialog(bool settings){
        if(settings&&server==null)ReloadNetworks();
        T("DialogTitle").Text=settings?L.T("settings"):L.T("guideTitle");
        Show("Prefs",settings);Show("Back",settings);Show("Guide",!settings);
        Show("AutoPanel",settings);LoadPersonal(settings);Find<ScrollViewer>("DialogScroll").ScrollToTop();
        if(settings||askingEnglish){SetLanguage(lib.Locale,lib.PreferredAudio,lib.PreferredSubs);ReadStartup();}
        Find<CheckBox>("AutoEnglish").IsChecked=lib.AutoEnglish==true;
        Find<CheckBox>("AutoAudio").IsChecked=lib.AutoAudio==true;
        Find<CheckBox>("Gpu").IsChecked=lib.Accelerate;
        Find<ComboBox>("GpuChoice").SelectedIndex=GpuOptions.Index(lib.GpuEncoder);
        UpdateGpuPanel();
        client.Text=lib.Client;ReadV2(settings);res.SelectedIndex=lib.HD?1:0;
        Find<StackPanel>("Prefs").IsEnabled=server==null;
        T("Lock").Text=server!=null?L.T("lock"):"";
        B("Apply").Content=settings?L.T("save"):L.T("close");
        T("Guide").Text=L.T("guide");
        foreach(var el in ((Grid)Find<Grid>("Overlay").Parent).Children.OfType<FrameworkElement>().Take(2))el.IsEnabled=false;
        Show("Overlay",true);B("Apply").Focus();
    }
    void Apply(){
        if(missingOpen){PickMissing();return;}
        if(updatesOpen){if(nextRelease!=null)InstallRelease();else CheckUpdates(false);return;}
        if(askingEnglish){AnswerEnglish(Find<CheckBox>("AutoEnglish").IsChecked==true);return;}
        if(audioOpen){ApplyAudio(false);return;}
        if(subMovie!=null){ApplyCaptions();return;}
        if(editingSettings&&server==null){
            var n=networks.SelectedItem as Lan;IPAddress a;
            if(client.Text.Trim()!=""&&(!IPAddress.TryParse(client.Text.Trim(),out a)||n==null||!n.Local(a)||a.Equals(n.Address))){
                PersonalPage(false);T("Lock").Text=L.T("badIp");return;
            }
            if(!SaveStartup()){PersonalPage(true);return;}
            lib.Accelerate=Find<CheckBox>("Gpu").IsChecked==true;
            lib.GpuEncoder=ChosenGpu();
            lib.Client=client.Text.Trim();lib.Network=n==null?"":n.Name;lib.HD=res.SelectedIndex==1;
            State();
        }
        if(editingSettings){
            AnswerEnglish(Find<CheckBox>("AutoEnglish").IsChecked==true);return;
        }
        CloseDialog();
    }
    void State(){
        bool on=server!=null;var lan=networks.SelectedItem as Lan;
        T("State").Text=on?L.T("active"):L.T("inactive");
        T("ActionText").Text=on?L.T("stop"):L.T("start");
        T("Play").Text=on?"\uE71A":"\uE768";
        Find<System.Windows.Shapes.Ellipse>("Lamp").Fill=new SolidColorBrush(on?Color.FromRgb(104,231,195):Color.FromRgb(156,174,197));
        DrawAddresses();
        T("Quality").Text=L.T("video")+"   •   "+(lib.HD?"1080p":"720p");
    }
    internal void Refresh(){
        string q=search.Text.Trim();var matches=MediaNames.Query(q);UpdateMissingBadge();
        bool m=R("Music").IsChecked==true,f=R("Films").IsChecked==true;
        T("Heading").Text=m?L.T("music"):f?L.T("movies"):L.T("library");
        var view=lib.Items.Where(x=>(!m||x.Music)&&(!f||!x.Music)&&matches(x)).OrderBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
        R("All").ToolTip=lib.Items.Count.ToString();R("Music").ToolTip=lib.Items.Count(x=>x.Music).ToString();R("Films").ToolTip=lib.Items.Count(x=>!x.Music).ToString();
        rows.ItemsSource=view;
        T("Summary").Text=L.F(view.Count==1?"item":"items",view.Count)+"   ·   "+Library.Human(view.Sum(x=>x.Bytes));
        Show("Hint",search.Text.Length==0);Show("Results",view.Count>0);Show("Empty",view.Count==0);
        T("EmptyTitle").Text=q!=""?L.T("none"):f?L.T("emptyFilm"):m?L.T("emptyMusic"):L.T("empty");
        T("EmptyInfo").Text=q!=""?L.T("retry"):L.T("drop");
        Selection();
    }
    void Selection(){
        int n=rows.SelectedItems.Count;
        Show("Commands",n>0&&!busy);
        T("Selected").Text=n>1?L.F("selected",n):"";
        var t=rows.SelectedItem as Track;
        SelectionFlags(t,n);
        B("Convert").IsEnabled=n==1&&t!=null&&Converter.Available&&t.Shareable&&!(NeedsScan(t)&&(scanningMovie==t||pending.Contains(t)));
        Show("Subs",n==1&&t!=null&&!t.Music&&!t.Missing);
        Show("Sound",n==1&&t!=null&&!t.Music&&!t.Missing);
        Show("Mode",n==1&&t!=null&&!t.Sub.Enabled&&!t.RequiresAudioMap&&Library.Mimes.ContainsKey(t.Ext)&&!t.Missing&&(Converter.Available||t.ForceLive));
        B("Mode").Content=t!=null&&t.ForceLive?L.T("originalMode"):L.T("mode");
    }
    void Busy(bool value){
        busy=value;B("Updates").IsEnabled=!value;if(!value){PromptUpdate();window.Dispatcher.BeginInvoke(new Action(PromptMissing));}B("Folder").IsEnabled=B("Files").IsEnabled=B("Settings").IsEnabled=!value;
        B("Start").IsEnabled=!value||server!=null;Selection();
    }
    void Update(){
        if(server!=null)server.Refresh(lib.Items);
        Save();Refresh();
    }
    internal async void Add(string[] paths){
        if(busy)return;
        Busy(true);Message(L.T("loading"));
        try{
            var batch=new Library();bool auto=lib.AutoEnglish==true;
            await Task.Run(()=>{
                batch.Add(paths);
                if(!auto)return;
                var sides=new Sidecars();
                foreach(var t in batch.Items.Where(x=>!x.Music))t.SidecarStamp=Sidecars.Stamp(sides.Find(t));
            });
            var map=lib.Items.ToDictionary(x=>x.FileName,StringComparer.OrdinalIgnoreCase);
            int added=0;
            foreach(var t in batch.Items){
                t.Pretty=lib.Options.Clean;lib.Options.Ignore.Remove(t.Id);
                Track old;
                if(map.TryGetValue(t.FileName,out old)){
                    if(old.Stamp==t.Stamp&&old.Bytes==t.Bytes&&old.Sub.Ready&&(!old.Scanned||t.SidecarStamp==old.SidecarStamp))continue;
                    t.Carry(old);t.Info=null;t.Group=old.Group;t.ForceLive=old.ForceLive;
                    if(old.Stamp==t.Stamp&&old.Bytes==t.Bytes){
                        if(old.ManualSub){t.ManualSub=true;t.Sub=old.Sub;}
                        t.SingleAudio=old.SingleAudio;t.ManualAudio=old.ManualAudio;t.AudioScanned=old.AudioScanned;t.AudioIndex=old.AudioIndex;t.AudioLanguage=old.AudioLanguage;
                    }
                }else added++;
                map[t.FileName]=t;
            }
            lib.Items=map.Values.ToList();search.Clear();R("All").IsChecked=true;Update();
            Message(L.F("added",added,batch.Items.Count-added,batch.Skipped));
        }catch(Exception e){Message(e.Message);}finally{Busy(false);QueueEnglish();}
    }
    void Remove(){
        var remove=new HashSet<Track>(rows.SelectedItems.Cast<Track>());
        if(remove.Count==0||busy)return;
        foreach(var t in remove)if(lib.Options.Watch)lib.Options.Ignore.Add(t.Id);
        lib.Items.RemoveAll(remove.Contains);Update();Message(L.T("removed"));QueueEnglish();
    }
    async void MakeCopy(){
        Track t=rows.SelectedItem as Track;if(t==null||busy)return;
        string ext=t.Music?".mp3":".mpg";
        var d=new SaveFileDialog{Title=L.T("copyName"),FileName=t.Title+" (PS3)"+ext,DefaultExt=ext,Filter=t.Music?"MP3|*.mp3":"MPEG-2|*.mpg",InitialDirectory=t.Location,OverwritePrompt=false};
        if(d.ShowDialog(window)!=true)return;
        if(File.Exists(d.FileName)||!d.FileName.EndsWith(ext,StringComparison.OrdinalIgnoreCase)){Message(L.F("newName",ext));return;}
        var output=d.FileName;
        cancel=new CancellationTokenSource();Busy(true);Show("Cancel",true);Message(L.T("copying"));
        try{
            var snapshot=t.Snapshot();
            await Task.Run(()=>Converter.Copy(snapshot,output,lib.HD,cancel.Token,x=>window.Dispatcher.BeginInvoke(new Action(()=>{if(cancel!=null)Message(L.T("copying")+"   •   "+x);}))));
            lib.Add(new[]{output});Update();Message(L.T("copied"));
        }catch(OperationCanceledException){Message(L.T("cancelled"));}catch(Exception e){MessageBox.Show(window,e.Message,L.T("copy"));Message(L.T("copyFailed"));}
        finally{Show("Cancel",false);cancel.Dispose();cancel=null;Busy(false);}
    }
}
}
