using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace SkaffaCast {
internal static class GpuOptions {
    internal const string Auto="auto";
    internal static readonly string[] All={"h264_nvenc","h264_qsv","h264_amf"};
    internal static int Index(string encoder){return Array.IndexOf(All,encoder)+1;}
    internal static string Valid(string value){return Index(value)>0?value:Auto;}
    internal static string Name(string encoder){
        return Index(encoder)>0?encoder.Substring(5).ToUpperInvariant():"GPU";
    }
    internal static string[] Candidates(string choice,string[] available){
        // A preference changes priority only. Try every other GPU before software.
        return available.OrderByDescending(x=>x==choice).ThenBy(x=>x=="h264_nvenc"?0:x=="h264_amf"?1:2).ToArray();
    }
    internal static string Test(string choice,bool hd,CancellationToken cancel){
        string exe=Converter.FFmpeg();
        if(exe==null)return L.T("needFF");
        bool needsDriver=false;
        foreach(string encoder in Candidates(choice,All)){
            cancel.ThrowIfCancellationRequested();
            string size=hd?"1920x1080":"1280x720";
            // No media library or audio device needed. Discard eight black video frames.
            var start=new ProcessStartInfo(exe,"-nostdin -hide_banner -loglevel error -f lavfi -i color=black:s="+size+
                ":r=25 -frames:v 8 -an "+Converter.VideoEncoder(encoder,hd)+" -f null -"){
                WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            using(var p=new Process{StartInfo=start}){
                bool driver=false;
                p.ErrorDataReceived+=(s,e)=>{
                    if(e.Data!=null&&e.Data.IndexOf("minimum required Nvidia driver",StringComparison.OrdinalIgnoreCase)>=0)driver=true;
                };
                p.Start();
                using(Usage.Watch(p))
                using(cancel.Register(()=>{try{p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
                    p.BeginErrorReadLine();
                    if(!p.WaitForExit(8000)){
                        try{p.Kill();}catch(InvalidOperationException){}
                        continue;
                    }
                    p.WaitForExit();cancel.ThrowIfCancellationRequested();
                    if(p.ExitCode==0)return L.F("gpuReady",choice==Auto||choice==encoder?Name(encoder):Name(choice)+" → "+Name(encoder));
                    if(driver)needsDriver=true;
                }
            }
        }
        return L.F("cpuFallback","GPU")+(needsDriver?"  "+L.T("gpuDriver"):"");
    }
}
internal partial class Interface {
    CancellationTokenSource gpuCheck;
    internal bool TestingGpu {get{return gpuCheck!=null;}}
    string ChosenGpu(){
        int selected=Find<ComboBox>("GpuChoice").SelectedIndex;
        return selected<1?GpuOptions.Auto:GpuOptions.All[selected-1];
    }
    void SetupGpu(){
        var toggle=Find<CheckBox>("Gpu");
        toggle.Checked+=(s,e)=>UpdateGpuPanel();
        toggle.Unchecked+=(s,e)=>UpdateGpuPanel();
        Find<ComboBox>("GpuChoice").SelectionChanged+=(s,e)=>UpdateGpuPanel();
        res.SelectionChanged+=(s,e)=>UpdateGpuPanel();
        B("GpuTest").Click+=(s,e)=>TestGpu();
    }
    void CancelGpuCheck(){
        if(gpuCheck!=null){gpuCheck.Cancel();gpuCheck=null;}
        B("GpuTest").IsEnabled=true;
    }
    void UpdateGpuPanel(){
        CancelGpuCheck();
        Show("GpuPanel",Find<CheckBox>("Gpu").IsChecked==true);
        T("GpuResult").SetResourceReference(TextBlock.TextProperty,"gpuHint");
    }
    async void TestGpu(){
        if(TestingGpu||!editingSettings||server!=null)return;
        string choice=ChosenGpu();bool hd=res.SelectedIndex==1;
        B("GpuTest").IsEnabled=false;T("GpuResult").Text=L.T("gpuTesting");
        using(var job=new CancellationTokenSource()){
            gpuCheck=job;
            try{
                var result=await Task.Run(()=>GpuOptions.Test(choice,hd,job.Token));
                if(gpuCheck==job)T("GpuResult").Text=result;
            }catch(OperationCanceledException){}
            catch(Exception e){if(gpuCheck==job)T("GpuResult").Text=e.Message;}
            finally{if(gpuCheck==job){gpuCheck=null;B("GpuTest").IsEnabled=true;}}
        }
    }
}
}
