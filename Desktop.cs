using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace SkaffaCast {
internal partial class Interface {
    internal Func<List<Lan>> NetworkSource=Lan.List;
    internal bool Running {get{return server!=null;}}
    internal bool inTray;
    bool testing,desktopStarted;
    Forms.NotifyIcon tray;
    System.Drawing.Icon trayIcon;
    Forms.ContextMenu trayMenu;
    EventWaitHandle open;
    RegisteredWaitHandle handler;
    const string Signal=@"Local\SkaffaCastPS3-8a3574dc-Open";
    DispatcherTimer retry;
    int attempts;
    internal static bool SignalOpen(){
        try{using(var signal=EventWaitHandle.OpenExisting(Signal))return signal.Set();}
        catch(WaitHandleCannotBeOpenedException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    internal bool HiddenStart {get{return lib.StartInTray&&lib.AutoEnglish.HasValue&&lib.AutoAudio.HasValue;}}
    internal void RunDesktop(Application app,Action launch){
        app.MainWindow=window;
        if(!HiddenStart)window.Show();
        window.Dispatcher.BeginInvoke(new Action(()=>{if(!closing)launch();}),DispatcherPriority.Loaded);
        app.Run();
    }
    void SetupDesktop(bool test){
        testing=test;if(test)return;
        try{
            open=new EventWaitHandle(false,EventResetMode.AutoReset,Signal);
            handler=ThreadPool.RegisterWaitForSingleObject(open,(s,e)=>window.Dispatcher.BeginInvoke(new Action(Restore)),null,Timeout.Infinite,false);
        }catch(UnauthorizedAccessException){}
        window.StateChanged+=(s,e)=>{
            if(desktopStarted&&lib.StartInTray&&window.WindowState==WindowState.Minimized&&!closing)ToTray();
        };
        if(HiddenStart){
            window.ShowActivated=false;window.ShowInTaskbar=false;
        }
    }
    internal void StartDesktop(){
        desktopStarted=true;
        if(askingEnglish)return;
        if(lib.StartInTray)ToTray();
        if(lib.AutoServer)Toggle(true);
    }
    void ToTray(){
        if(inTray||closing)return;
        if(testing){inTray=true;return;}
        try{
            if(tray==null){
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("SkaffaCast.ico"))
                    trayIcon=new System.Drawing.Icon(stream,32,32);
                trayMenu=new Forms.ContextMenu();
                trayMenu.MenuItems.Add("",(s,e)=>Restore());
                trayMenu.MenuItems.Add("",(s,e)=>{
                    if(server==null)Restore();
                    Toggle(false);
                });
                trayMenu.MenuItems.Add("-");
                trayMenu.MenuItems.Add("",(s,e)=>{if(busy||installing)Restore();window.Close();});
                trayMenu.Popup+=(s,e)=>{
                    trayMenu.MenuItems[0].Text=L.T("trayOpen");
                    trayMenu.MenuItems[1].Text=L.T(server==null?"start":"stop");
                    trayMenu.MenuItems[1].Enabled=!busy&&!DialogOpen()&&!installing;
                    trayMenu.MenuItems[3].Text=L.T("exitApp");
                };
                tray=new Forms.NotifyIcon{Icon=trayIcon,Text="SkaffaCast PS3 Edition",ContextMenu=trayMenu};
                tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Restore();};
                tray.BalloonTipClicked+=(s,e)=>Restore();
            }
            HideAddresses();Observe();tray.Visible=true;inTray=true;window.Hide();window.ShowInTaskbar=false;
        }catch(Exception){Restore();}
    }
    internal void Restore(){
        if(closing)return;
        inTray=false;
        if(!testing){
            window.ShowActivated=true;window.ShowInTaskbar=true;
            if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
            window.Show();window.Activate();
            if(tray!=null)tray.Visible=false;
        }
        Observe();PromptUpdate();PromptMissing();
    }
    void ShutdownDesktop(){
        lifetime.Cancel();if(!testing)Power.Awake(false);
        monitor.Stop();StopStartupRetry();
        if(!testing)traffic.Save(TotalsPath);
        if(handler!=null)handler.Unregister(null);
        if(open!=null)open.Dispose();
        if(tray!=null){tray.Visible=false;tray.Dispose();}
        if(trayMenu!=null)trayMenu.Dispose();
        if(trayIcon!=null)trayIcon.Dispose();
    }
    void StopStartupRetry(){
        if(retry!=null)retry.Stop();retry=null;attempts=0;
    }
    void StartupIssue(string message,bool temporary){
        Message(message);
        if(temporary&&++attempts<12&&!closing){
            if(retry==null){
                retry=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
                retry.Tick+=(s,e)=>{
                    if(closing||!lib.AutoServer||server!=null)StopStartupRetry();
                    else if(!busy&&!DialogOpen())Toggle(true);
                };
                retry.Start();
            }
            return;
        }
        StopStartupRetry();
        if(inTray&&tray!=null)tray.ShowBalloonTip(5000,"SkaffaCast PS3 Edition",Masked(message),Forms.ToolTipIcon.Warning);
    }
    internal void Toggle(bool automatic=false){
        if(!automatic)StopStartupRetry();
        if(server!=null){
            if(automatic)return;
            server.Dispose();server=null;HideAddresses();State();Observe();Message(L.T("stopped"));
            if(!testing)traffic.Save(TotalsPath);
            PromptUpdate();return;
        }
        ReloadNetworks();State();
        var lan=networks.SelectedItem as Lan;IPAddress ip=null;
        if(lan==null||(automatic&&lan.Name!=lib.Network)||
           (lib.Client!=""&&(!IPAddress.TryParse(lib.Client,out ip)||!lan.Local(ip)||ip.Equals(lan.Address)))){
            if(automatic){StartupIssue(L.T("checkNet"),true);return;}
            Dialog(true);T("Lock").Text=L.T("checkNet");return;
        }
        if(!lib.Items.Any(x=>x.Shareable)){StartupIssue(L.T("needFiles"),false);return;}
        try{
            var srv=new Server(lan,ip,lib.Uuid,lib.HD,Logo(),Later){Meter=traffic,Options=lib.Options,Accelerate=lib.Accelerate,GpuEncoder=lib.GpuEncoder};
            srv.Control=(id,favorite)=>window.Dispatcher.BeginInvoke(new Action(()=>{if(!closing&&server==srv&&!busy)ChangeFlag(id,favorite);}));
            srv.Start(lib.Items);server=srv;lib.Network=lan.Name;StopStartupRetry();Save();
            Message(L.T("openPS3"));
        }catch(Exception ex){
            if(automatic)StartupIssue(L.T("port"),false);
            else MessageBox.Show(window,L.T("port")+"\n\n"+Masked(ex.Message),L.T("failed"));
        }
        State();
    }
}
}
