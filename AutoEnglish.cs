using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SkaffaCast {
internal partial class Interface {
    bool askingEnglish,closing,scanDirty;
    CancellationTokenSource scanJob;
    Track scanningMovie;
    readonly Queue<Track> pending=new Queue<Track>();
    internal bool Scanning {get{return scanJob!=null||pending.Count>0;}}

    internal void InitializeEnglish(){
        if(lib.AutoEnglish.HasValue&&lib.AutoAudio.HasValue){QueueEnglish();return;}
        askingEnglish=true;
        Dialog(false);
        Show("Guide",false);Show("Back",false);Show("Intro",true);Show("AutoPanel",true);
        PreferenceLabels();B("Apply").Focus();
    }
    void AnswerEnglish(bool enabled){
        if(!SaveStartup()){if(editingSettings)PersonalPage(true);return;}
        if(editingSettings){SavePersonal();SaveV2();}
        bool audio=Find<CheckBox>("AutoAudio").IsChecked==true;
        var prefAudio=Preferred("AudioLang");var prefSubs=Preferred("SubLang");
        bool newAudio=prefAudio!=lib.PreferredAudio,newSubs=prefSubs!=lib.PreferredSubs;
        bool changed=lib.AutoEnglish!=enabled||lib.AutoAudio!=audio||lib.Locale!=L.Code||newAudio||newSubs;
        lib.PreferredAudio=prefAudio;lib.PreferredSubs=prefSubs;
        lib.Locale=L.Code;
        lib.AutoAudio=audio;
        lib.AutoEnglish=enabled;
        askingEnglish=false;
        if(changed){
            pending.Clear();
            if(scanJob!=null)scanJob.Cancel();
            foreach(var t in lib.Items){
                if((!enabled||newSubs)&&!t.ManualSub&&t.Scanned){t.Scanned=false;t.Sub=new Caption();}
                if((!audio||newAudio)&&!t.ManualAudio&&t.AudioScanned){
                    t.AudioScanned=false;t.AudioIndex=-1;t.AudioLanguage="";t.Notify();
                }
            }
            if(server!=null)server.Refresh(lib.Items);
        }
        Save();CloseDialog();Selection();
        Message(L.T("saved")+(server==null?"":" "+L.T("reopen")));
        QueueEnglish();
    }
    bool NeedSubs(Track t){return lib.AutoEnglish==true&&!t.ManualSub&&!t.Scanned;}
    bool NeedAudio(Track t){return lib.AutoAudio==true&&!t.ManualAudio&&!t.AudioScanned;}
    bool NeedsScan(Track t){
        return !t.Missing&&!t.Music&&(NeedSubs(t)||NeedAudio(t));
    }
    void QueueEnglish(){
        if((lib.AutoEnglish!=true&&lib.AutoAudio!=true)||closing)return;
        pending.Clear();
        if(scanningMovie!=null&&!lib.Items.Contains(scanningMovie)&&scanJob!=null)scanJob.Cancel();
        foreach(var t in lib.Items){
            if(t==subMovie||!NeedsScan(t))continue;
            if(t==scanningMovie&&scanJob!=null&&!scanJob.IsCancellationRequested)continue;
            pending.Enqueue(t);
        }
        if(rows.SelectedItem!=null)Selection();
        if(scanJob==null&&pending.Count>0)ScanEnglish();
    }
    static Caption ChooseEnglish(Track movie,string xml,string preferred,List<Caption> external,CancellationToken cancel){
        var candidates=Languages.BestCaptions(Caption.ParseStreams(xml).Concat(external),preferred);
        Exception last=null;
        foreach(var sub in candidates){
            cancel.ThrowIfCancellationRequested();
            try{ sub.Prepare(movie,cancel);return sub; }
            catch(OperationCanceledException){throw;}
            catch(IOException e){last=e;}
        }
        if(last!=null)throw last;
        return new Caption();
    }
    async void ScanEnglish(){
        int done=0,selected=0,errors=0;
        var sidecars=new Sidecars();bool evaluated=false;
        string lastError="";
        var saved=DateTime.UtcNow;
        try{
            while(!closing&&pending.Count>0){
                var movie=pending.Dequeue();
                if(movie==subMovie||!NeedsScan(movie))continue;
                using(var job=new CancellationTokenSource()){
                    scanningMovie=movie;scanJob=job;
                    if(!busy)Message(L.T("scanning")+"   •   "+(done+1)+" / "+(done+pending.Count+1)+"   •   "+movie.Title);
                    try{
                        var xml=await Task.Run(()=>Caption.ProbeXml(movie,job.Token));
                        job.Token.ThrowIfCancellationRequested();
                        movie.Info=MediaInfo.Read(movie,xml);
                        var tracks=NeedAudio(movie)?movie.Info.Sounds:null;
                        var sound=tracks==null?null:AudioTrack.Best(tracks,lib.PreferredAudio);
                        Caption choice=null;string sidecarStamp="";
                        if(NeedSubs(movie)){
                            var preferred=lib.PreferredSubs;
                            try{choice=await Task.Run(()=>{
                                var external=sidecars.Find(movie);
                                sidecarStamp=Sidecars.Stamp(external);
                                return ChooseEnglish(movie,xml,preferred,external,job.Token);
                            });}
                            catch(IOException ex){errors++;lastError=movie.Title+" — "+ex.Message;}
                        }
                        if(closing||job.IsCancellationRequested||movie==subMovie||!NeedsScan(movie))continue;
                        var info=new FileInfo(movie.FileName);
                        if(!info.Exists||info.Length!=movie.Bytes||info.LastWriteTimeUtc.Ticks!=movie.Stamp)continue;
                        if(NeedAudio(movie)){
                            movie.AudioScanned=true;movie.SingleAudio=tracks.Count==1;
                            movie.AudioIndex=sound==null?-1:sound.Index;movie.AudioLanguage=sound==null?"":sound.Code;
                            movie.Notify();
                        }
                        if(choice!=null){evaluated=true;movie.SidecarStamp=sidecarStamp;movie.Scanned=true;movie.Sub=choice;}
                        if((choice!=null&&choice.Enabled)||sound!=null)selected++;
                        done++;scanDirty=true;
                        if((DateTime.UtcNow-saved).TotalSeconds>1.5){
                            FlushScan();saved=DateTime.UtcNow;
                        }
                    }catch(OperationCanceledException){}
                    catch(Exception e){
                        if(!job.IsCancellationRequested){errors++;done++;lastError=movie.Title+" — "+e.Message;}
                    }finally{scanJob=null;scanningMovie=null;if(!closing&&rows.SelectedItem==movie)Selection();}
                }
            }
            if(!closing&&(lib.AutoEnglish==true||lib.AutoAudio==true)){
                FlushScan();
                if(!busy&&done>0){
                    Message(L.F("scanDone",selected,done)+(errors>0?"   •   "+L.T("errors")+" "+errors+" — "+lastError:server!=null&&selected>0?" "+L.T("reopen"):""));
                }
            }
        }catch(Exception e){if(!closing)Message(L.T("errors")+" "+e.Message);}
        finally{
            if(!closing){
                if(updatesOpen)RefreshUpdates();
                if(evaluated&&lib.NotifyMissing&&lib.AutoEnglish==true)missingPending=true;
                UpdateMissingBadge();PromptMissing();
            }
        }
    }
    void FlushScan(){
        if(!scanDirty)return;
        scanDirty=false;
        if(server!=null)server.Refresh(lib.Items);
        Save();
    }
}
}
