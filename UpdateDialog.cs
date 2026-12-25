using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace SkaffaCast {
internal sealed class Startup {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run",Name="SkaffaCastPS3Edition";
    internal static string Command(string exe){return "\""+exe+"\" --startup";}
    static string Read(){
        using(var key=Registry.CurrentUser.OpenSubKey(Key))
            return key==null?null:key.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }
    static void Write(string command){
        using(var key=Registry.CurrentUser.CreateSubKey(Key)){
            if(command==null)key.DeleteValue(Name,false);
            else key.SetValue(Name,command,RegistryValueKind.String);
        }
    }
    internal Func<string> Get=Read;
    internal Action<string> Put=Write;
    internal bool Enabled {get{return String.Equals(Get(),Command(Installer.Exe),StringComparison.OrdinalIgnoreCase);}}
    internal void Set(bool enabled){
        var command=Command(Installer.Exe);
        if(enabled&&command.Length>260)throw new IOException();
        if(enabled!=Enabled)Put(enabled?command:null);
        if(Enabled!=enabled)throw new IOException();
    }
}
internal partial class Interface {
    internal Startup startup=new Startup();
    bool wasStartup,checkRunning,showUpdate,updatesOpen,installing,handingOff;
    internal Release nextRelease;
    internal Func<CancellationToken,Task<Release>> checkSource=Release.LatestAsync;
    readonly CancellationTokenSource checkCancel=new CancellationTokenSource();
    CancellationTokenSource downloadCancel;
    string resultKey="autoCheck",installError;
    void SetupUpdates(bool test){
        if(test){
            string value=null;
            startup.Get=()=>value;startup.Put=x=>value=x;
            checkSource=token=>Task.FromResult<Release>(null);
        }
        B("Updates").Click+=(s,e)=>OpenUpdates();
        T("Version").Text="SkaffaCast PS3 Edition    ·    v"+Release.Installed;
    }
    void ReadStartup(){
        var box=Find<CheckBox>("Startup");
        try{wasStartup=startup.Enabled;box.IsEnabled=true;}
        catch(Exception){wasStartup=false;box.IsEnabled=false;}
        box.IsChecked=wasStartup;
        Show("StartError",!box.IsEnabled);
    }
    bool SaveStartup(){
        var box=Find<CheckBox>("Startup");
        bool enabled=box.IsChecked==true;
        if(!box.IsEnabled||enabled==wasStartup)return true;
        try{startup.Set(enabled);wasStartup=enabled;Show("StartError",false);return true;}
        catch(Exception){Show("StartError",true);return false;}
    }
    internal void OnLaunch(string[] args){
        InitializeEnglish();
        Guid id;
        if(args.Length==2&&(args[0]=="--updated"||args[0]=="--update-failed")&&Guid.TryParseExact(args[1],"N",out id)){
            Task.Run(()=>Installer.Finish(id));
            if(args[0]=="--update-failed")MessageBox.Show(window,L.T("rolledBack"),"SkaffaCast",MessageBoxButton.OK,MessageBoxImage.Warning);
            else Message(L.F("updated",Release.Installed));
        }
        StartDesktop();CheckUpdates(true);
    }
    internal async void CheckUpdates(bool automatic){
        if(checkRunning||closing||installing)return;
        checkRunning=true;installError=null;resultKey="checking";RefreshUpdates();
        try{
            nextRelease=await checkSource(checkCancel.Token);
            if(closing)return;
            resultKey=nextRelease==null?"current":"available";
            showUpdate=automatic&&nextRelease!=null&&!updatesOpen;
        }catch(Exception e){
            if(closing)return;
            resultKey=e is InvalidDataException?"badRelease":"offline";
            nextRelease=null;showUpdate=false;
        }finally{
            checkRunning=false;
            if(!closing){RefreshUpdates();PromptUpdate();}
        }
    }
    void PromptUpdate(){
        if(showUpdate&&!inTray&&!closing&&!busy&&!DialogOpen()&&server==null)OpenUpdates();
    }
    void OpenUpdates(){
        if(busy||DialogOpen())return;
        showUpdate=false;updatesOpen=true;
        Dialog(false);Show("Guide",false);Show("UpdatePanel",true);Show("Back",true);
        T("DialogTitle").Text=L.T("updates");RefreshUpdates();B("Back").Focus();
    }
    void RefreshUpdates(){
        bool available=nextRelease!=null;
        Show("UpdateDot",available);
        if(!updatesOpen)return;
        var headline=available?nextRelease.Version:Release.Installed;
        Find<Expander>("News").Header=L.T("news")+"   ·   v"+headline;
        T("Notes").Text=available?(String.IsNullOrWhiteSpace(nextRelease.Notes)?L.T("noNotes"):nextRelease.Notes):L.T("changes");
        T("Snippet").Text=T("Notes").Text.Split('\n')[0].TrimStart('#',' ');
        bool blocked=server!=null||Scanning;
        string caption=installing?(handingOff?"restarting":"downloading"):resultKey;
        Show("UpdateInfo",installError!=null||caption!="autoCheck");
        T("UpdateTitle").Text=caption=="available"?L.F(caption,nextRelease.Version):L.T(caption);
        T("UpdateInfo").Text=installError!=null?L.T(installError):
            installing?L.T("verifying"):available?L.T(blocked?"stopFirst":"restartHelp"):L.T("autoCheck");
        T("UpdateInfo").Foreground=installError!=null||available&&blocked?
            System.Windows.Media.Brushes.SandyBrown:(System.Windows.Media.Brush)window.FindResource("soft");
        Show("DownloadBar",installing);
        B("Back").Content=L.T(installing?"cancel":available?"laterUpdate":"close");
        B("Back").IsEnabled=!handingOff;
        B("Apply").MinWidth=205;
        B("Apply").Content=L.T(available?"install":"checkNow");
        B("Apply").IsEnabled=!checkRunning&&!installing&&(!available||!blocked);
    }
    void CancelDownload(){
        if(!handingOff&&downloadCancel!=null)downloadCancel.Cancel();
    }
    async void InstallRelease(){
        if(installing||busy||Scanning||server!=null||checkRunning||nextRelease==null)return;
        var release=nextRelease;
        Guid id=Guid.NewGuid();
        string stage=Installer.Stage(Installer.Home,id);
        var progressBar=Find<ProgressBar>("DownloadBar");progressBar.Value=0;
        var progress=new Progress<int>(p=>progressBar.Value=p);
        installing=true;installError=null;
        using(var job=new CancellationTokenSource()){
            downloadCancel=job;RefreshUpdates();
            bool prepared=false;
            try{
                Installer.CheckWritable();
                Directory.CreateDirectory(stage);
                prepared=true;
                await Task.Run(async ()=>{
                    await release.Fetch(Path.Combine(stage,Installer.Archive),progress,job.Token).ConfigureAwait(false);
                    Installer.Extract(stage,release.Version,job.Token);
                });
                job.Token.ThrowIfCancellationRequested();
                handingOff=true;RefreshUpdates();
                string language=lib.Locale;
                await Task.Run(()=>Installer.Handoff(id,release.Version,language));
                prepared=false;installing=false;
                window.Close();
            }catch(Exception e){
                if(prepared)Installer.Clean(stage);
                if(!job.IsCancellationRequested)
                    installError=e is InvalidDataException?"badRelease":!prepared||e is UnauthorizedAccessException?"folderError":"installFailed";
            }finally{
                installing=false;handingOff=false;downloadCancel=null;
                if(!closing)RefreshUpdates();
            }
        }
    }
}
}
