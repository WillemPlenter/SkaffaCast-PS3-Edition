using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using System.Threading;
using System.Threading.Tasks;

namespace SkaffaCast {
internal partial class Interface {
    Track subMovie;
    ListBox subtitles;
    ComboBox size;
    TextBox delay;
    CancellationTokenSource subJob;
    bool preparing;
    void SetupCaptions(){
        subtitles=Find<ListBox>("SubList");size=Find<ComboBox>("SubSize");delay=Find<TextBox>("SubDelay");
        B("Subs").Click+=(s,e)=>OpenCaptions(null);
        B("AutoReset").Click+=(s,e)=>{
            if(subMovie==null||preparing||lib.AutoEnglish!=true)return;
            subMovie.ManualSub=false;subMovie.Scanned=false;subMovie.Sub=new Caption();
            if(server!=null)server.Refresh(lib.Items);
            Save();Selection();CloseDialog();
        };
        B("SubFile").Click+=(s,e)=>{
            var d=new OpenFileDialog{Title=L.T("pickCaption"),Filter=L.T("subs")+"|*.srt;*.vtt;*.ass;*.ssa",InitialDirectory=subMovie.Location};
            if(d.ShowDialog(window)==true)AddCaption(d.FileName);
        };
        B("Sooner").Click+=(s,e)=>Shift(-100);
        B("Later").Click+=(s,e)=>Shift(100);
        subtitles.SelectionChanged+=(s,e)=>{
            var c=subtitles.SelectedItem as Caption;
            if(c==null)return;
            Find<Grid>("SubTweaks").IsEnabled=c.Enabled&&!c.Bitmap;
            T("SubTip").Text=!c.Enabled?L.T("subHelp"):
                c.Bitmap?L.T("bitmap"):
                L.T("textHelp");
        };
    }
    int Offset(){
        decimal n;
        if(!Decimal.TryParse(delay.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n)||n < -30||n>30)
            throw new ArgumentException(L.T("offsetError"));
        return (int)Math.Round(n*1000);
    }
    void Shift(int delta){
        int n=0;try{n=Offset();}catch(ArgumentException){}
        delay.Text=(Math.Max(-30000,Math.Min(30000,n+delta))/1000m).ToString("0.0##",L.Culture);
    }
    void AddCaption(string path){
        try{
            var sub=Caption.External(path);
            var match=subtitles.Items.Cast<Caption>().FirstOrDefault(c=>String.Equals(c.Source,sub.Source,StringComparison.OrdinalIgnoreCase));
            if(match==null)subtitles.Items.Insert(1,sub);
            subtitles.SelectedItem=match??sub;
            subtitles.ScrollIntoView(subtitles.SelectedItem);
            T("SubNotice").Text="";
        }catch(Exception e){T("SubNotice").Text=e.Message;}
    }
    async void OpenCaptions(string external){
        var movie=rows.SelectedItem as Track;
        if(movie==null||movie.Music||movie.Missing||busy||DialogOpen())return;
        subMovie=movie;
        if(scanningMovie==movie&&scanJob!=null)scanJob.Cancel();
        Show("AutoReset",lib.AutoEnglish==true&&movie.ManualSub);
        Dialog(false);Show("SubPanel",true);Show("Guide",false);Show("Back",true);
        T("DialogTitle").Text=L.T("subs");T("SubTitle").Text=Path.GetFileName(movie.FileName);T("SubTitle").ToolTip=movie.FileName;
        B("Apply").Content=L.T("save");B("Back").Content=L.T("back");
        subtitles.Items.Clear();subtitles.Items.Add(new Caption());
        size.SelectedIndex=movie.Sub.Size;delay.Text=(movie.Sub.Delay/1000m).ToString("0.0##",L.Culture);
        foreach(var c in Caption.Neighbours(movie))subtitles.Items.Add(c);
        var saved=subtitles.Items.Cast<Caption>().FirstOrDefault(c=>c.Id==movie.Sub.Id);
        if(saved==null){saved=movie.Sub.Clone();subtitles.Items.Add(saved);}
        subtitles.SelectedItem=saved;
        if(external!=null)AddCaption(external);
        T("SubNotice").Text=L.T("readingTracks");
        using(var job=new CancellationTokenSource()){
            subJob=job;
            try{
                var found=await Task.Run(()=>Caption.Probe(movie,job.Token));
                if(subJob!=job||job.IsCancellationRequested)return;
                foreach(var c in found)
                    if(!subtitles.Items.Cast<Caption>().Any(x=>x.Id==c.Id))subtitles.Items.Add(c);
                if(lib.AutoEnglish==true&&!movie.ManualSub&&!movie.Scanned&&external==null&&subtitles.SelectedItem==saved){
                    var best=Languages.BestCaptions(subtitles.Items.Cast<Caption>(),lib.PreferredSubs).FirstOrDefault();
                    if(best!=null)subtitles.SelectedItem=best;
                }
                if(subtitles.SelectedItem!=null)subtitles.ScrollIntoView(subtitles.SelectedItem);
                T("SubNotice").Text=found.Count==0?L.T("noEmbedded"):"";
            }catch(OperationCanceledException){}
            catch(Exception e){if(subJob==job)T("SubNotice").Text=e.Message;}
            finally{if(subJob==job)subJob=null;}
        }
    }
    async void ApplyCaptions(){
        var choice=subtitles.SelectedItem as Caption;
        if(preparing||choice==null)return;
        if(subJob!=null)subJob.Cancel();
        var movie=subMovie;var c=choice.Clone();
        if(c.Enabled&&!c.Bitmap){
            try{c.Size=size.SelectedIndex;c.Delay=Offset();}
            catch(ArgumentException e){T("SubNotice").Text=e.Message;return;}
        }
        preparing=true;
        Find<StackPanel>("SubPanel").IsEnabled=false;B("Apply").IsEnabled=false;B("Back").Content=L.T("cancel");
        T("SubNotice").Text=c.Embedded&&!c.Bitmap?L.T("extract"):L.T("saving");
        bool done=false;
        using(var job=new CancellationTokenSource()){
            subJob=job;
            try{
                await Task.Run(()=>c.Prepare(movie,job.Token));
                job.Token.ThrowIfCancellationRequested();
                var t=new Track(movie.FileName,movie.Group){ForceLive=movie.ForceLive,ManualSub=true,Sub=c,SingleAudio=movie.SingleAudio,ManualAudio=movie.ManualAudio,AudioScanned=movie.AudioScanned,AudioIndex=movie.AudioIndex,AudioLanguage=movie.AudioLanguage};
                if(t.Missing||t.Stamp!=movie.Stamp||t.Bytes!=movie.Bytes)throw new IOException(L.T("changed"));
                lib.Items[lib.Items.IndexOf(movie)]=t;Update();rows.SelectedItem=t;
                Message((c.Enabled?L.T("subSaved"):L.T("subOff"))+(server!=null?" "+L.T("reopen"):""));
                done=true;
            }catch(OperationCanceledException){T("SubNotice").Text=L.T("subCancel");}
            catch(Exception e){T("SubNotice").Text=e.Message;}
            finally{
                subJob=null;preparing=false;Find<StackPanel>("SubPanel").IsEnabled=true;
                B("Apply").IsEnabled=true;B("Back").Content=L.T("back");
            }
        }
        if(done)CloseDialog();
    }
}
}
