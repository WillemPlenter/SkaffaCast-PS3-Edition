using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Globalization;

namespace SkaffaCast {
internal sealed class Traffic {
    readonly object gate=new object();
    readonly List<Transfer> active=new List<Transfer>();
    long session,previous,stored;
    internal long Session {get{return Interlocked.Read(ref session);}}
    internal long Total {get{return previous+Session;}}
    internal sealed class Transfer:IDisposable {
        internal readonly string Title,Client,Mode;
        readonly Traffic owner;
        bool started;
        internal Transfer(Traffic meter,string title,string ip,string mode){Mode=mode;Title=title;Client=ip;owner=meter;}
        internal void Sent(int count){
            if(count<=0)return;
            Interlocked.Add(ref owner.session,count);
            if(!started){lock(owner.gate)owner.active.Add(this);started=true;}
        }
        public void Dispose(){if(started)lock(owner.gate)owner.active.Remove(this);}
    }
    internal Transfer Begin(Track t,IPAddress ip,string mode=""){return new Transfer(this,t.Title,ip.ToString(),mode);}
    internal Transfer[] Active {get{lock(gate)return active.ToArray();}}
    internal void Load(string file){
        try{
            long amount;
            if(File.Exists(file)&&Int64.TryParse(File.ReadAllText(file),NumberStyles.None,CultureInfo.InvariantCulture,out amount))
                previous=amount;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal void Save(string file){
        long current=Session;
        if(stored==current)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file+".tmp",(previous+current).ToString(CultureInfo.InvariantCulture));
            if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
            stored=current;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
// Include only encoders and probes started by this instance.
internal sealed class Usage:IDisposable {
    static readonly HashSet<Process> processes=new HashSet<Process>{Process.GetCurrentProcess()};
    static readonly Dictionary<Process,TimeSpan> last=new Dictionary<Process,TimeSpan>();
    readonly Process process;
    Usage(Process p){process=p;lock(processes)processes.Add(p);}
    internal static Usage Watch(Process p){return new Usage(p);}
    public void Dispose(){lock(processes){processes.Remove(process);last.Remove(process);}}
    internal static void Read(double elapsed,out double cpu,out long ram){
        double seconds=0;ram=0;
        lock(processes){
            foreach(var p in processes){
                try{
                    p.Refresh();
                    var used=p.TotalProcessorTime;
                    TimeSpan before;
                    if(last.TryGetValue(p,out before))seconds+=(used-before).TotalSeconds;
                    last[p]=used;
                    ram+=p.WorkingSet64;
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}
            }
        }
        cpu=Math.Min(100,Math.Max(0,100*seconds/Math.Max(.001,elapsed)/Environment.ProcessorCount));
    }
}
internal partial class Interface {
    internal readonly Traffic traffic=new Traffic();
    readonly DispatcherTimer monitor=new DispatcherTimer(DispatcherPriority.Background);
    readonly Stopwatch clock=Stopwatch.StartNew();
    double sampled,persisted;long measured;
    string TotalsPath {get{return Path.Combine(Path.GetDirectoryName(path),"traffic.txt");}}
    void SetupMonitor(bool test){
        B("UsageButton").Click+=(s,e)=>{lib.ShowUsage=!lib.ShowUsage;DisplayUsage();Save();};
        if(!test){
            traffic.Load(TotalsPath);
            monitor.Interval=TimeSpan.FromSeconds(1);
            monitor.Tick+=(s,e)=>Observe();monitor.Start();
        }
        DisplayUsage();
    }
    void DisplayUsage(){
        Show("Stats",lib.ShowUsage);
        Show("UsageCheck",lib.ShowUsage);
        if(lib.ShowUsage)Observe();
    }
    internal void Observe(){
        double now=clock.Elapsed.TotalSeconds;
        if(now-persisted>=15){traffic.Save(TotalsPath);persisted=now;}
        if(inTray)return;
        var active=traffic.Active;
        var current=active.LastOrDefault();
        Show("Idle",current==null);Show("Playing",current!=null);
        Find<FrameworkElement>("WaveView").Opacity=current==null?1:.24;
        if(current!=null){
            T("NowTitle").Text=current.Title;
            T("NowLabel").Text=L.T("streaming")+"   ·   "+current.Client+(current.Mode==""?"":"   ·   "+current.Mode)+(active.Length==1?"":"   +"+(active.Length-1));
            Find<FrameworkElement>("Playing").ToolTip=String.Join("\n",active.Select(a=>a.Title+"   ·   "+a.Client));
        }else{
            T("NowTitle").Text=T("NowLabel").Text="";
            Find<FrameworkElement>("Playing").ToolTip=null;
        }
        long bytes=traffic.Session;
        double elapsed=now-sampled;
        if(lib.ShowUsage){
            double cpu;long ram;
            Usage.Read(elapsed,out cpu,out ram);
            T("Cpu").Text=cpu.ToString("0.#",L.Culture)+" %";
            T("Ram").Text=Library.Human(ram);
            T("Rate").Text=(elapsed<=0?0:8*(bytes-measured)/elapsed/1000000.0).ToString("0.00",L.Culture)+" Mbps";
            T("Session").Text=Library.Human(bytes);
            T("Total").Text=Library.Human(traffic.Total);
        }
        sampled=now;measured=bytes;
    }
}
}
