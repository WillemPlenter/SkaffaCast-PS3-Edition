using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace SkaffaCast {
internal static class Covers {
    internal static string Create(Track file,string cache,CancellationToken cancel){
        try{
            if(!Library.Safe(file.FileName)||!Converter.Available)return null;
            var art=new[]{Path.ChangeExtension(file.FileName,".jpg"),Path.ChangeExtension(file.FileName,".png"),
                Path.Combine(file.Location,"poster.jpg"),Path.Combine(file.Location,"folder.jpg"),Path.Combine(file.Location,"cover.jpg")}
                .FirstOrDefault(f=>File.Exists(f)&&Library.Safe(f)&&new FileInfo(f).Length<=16777216);
            var src=art??file.FileName;
            Directory.CreateDirectory(cache);
            string dest=Path.Combine(cache,Library.Key(src+File.GetLastWriteTimeUtc(src).Ticks)+".jpg");
            if(File.Exists(dest))return dest;
            string temp=dest+"."+Guid.NewGuid().ToString("N")+".jpg";
            try{
                string prefix=art==null?((!file.Music&&file.Info.Duration>12?" -ss 8":"")+Converter.Input):" -protocol_whitelist file -f image2 -pattern_type none -i ";
                var si=new ProcessStartInfo(Converter.FFmpeg(),"-nostdin -loglevel error"+prefix+"\""+src+"\" -map 0:v:0 -an -sn -frames:v 1 -vf scale=192:224:force_original_aspect_ratio=decrease -q:v 3 -f image2 -update 1 \""+temp+"\""){UseShellExecute=false,CreateNoWindow=true};
                using(var p=Process.Start(si))
                using(Usage.Watch(p))
                using(cancel.Register(()=>{try{p.Kill();}catch{}})){
                    if(!p.WaitForExit(9000)){try{p.Kill();}catch{}return null;}
                    if(p.ExitCode!=0||!File.Exists(temp)||new FileInfo(temp).Length==0)return null;
                }
                File.Move(temp,dest);return dest;
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }catch(Exception){return null;}
    }
}
internal partial class Interface {
    readonly CancellationTokenSource lifetime=new CancellationTokenSource();
    bool indexing,watching,dirtyIndex;
    DateTime nextWatch=DateTime.MinValue,lastPublish=DateTime.MinValue;
    readonly HashSet<string> checkedArt=new HashSet<string>();
    string ArtCache{get{return Path.Combine(Path.GetDirectoryName(path),"Covers");}}
    void BackgroundTick(){
        var o=lib.Options;
        if(!testing)Power.Awake(o.Awake&&traffic.Active.Length>0);
        if(closing||busy||Scanning||DialogOpen()||installing)return;
        if(dirtyIndex&&(DateTime.UtcNow-lastPublish).TotalSeconds>3){
            dirtyIndex=false;lastPublish=DateTime.UtcNow;if(server!=null)server.Refresh(lib.Items);
        }
        if(o.Watch&&o.Roots.Count>0&&DateTime.UtcNow>=nextWatch&&!watching){
            nextWatch=DateTime.UtcNow.AddSeconds(30);WatchFolders();
        }
        if(!indexing&&Converter.Available&&traffic.Active.Length==0)IndexNext();
    }
    async void IndexNext(){
        var o=lib.Options;
        var item=lib.Items.FirstOrDefault(t=>!t.Missing&&(t.Info==null||o.Covers&&t.Art==null&&!checkedArt.Contains(t.Id+":"+t.Stamp)));
        if(item==null)return;
        indexing=true;
        try{
            var copy=item.Snapshot();var token=lifetime.Token;
            await Task.Run(()=>{
                if(copy.Info==null)copy.Info=MediaInfo.Probe(copy,token);
                if(o.Covers)copy.Art=Covers.Create(copy,ArtCache,token);
            },token);
            if(!closing&&lib.Items.Contains(item)){
                if(o.Covers)checkedArt.Add(item.Id+":"+item.Stamp);
                item.Info=copy.Info;item.Art=lib.Options.Covers?copy.Art:null;item.Notify();dirtyIndex=true;
            }
        }catch(OperationCanceledException){}catch(Exception e){if(!closing)Message(e.Message);}
        finally{indexing=false;}
    }
    // Scan only explicit roots. Merge changes after a stable, readable snapshot; never delete from disk.
    internal static bool MergeFolder(Library target,Library batch,string[] roots){
        var map=target.Items.ToDictionary(t=>t.FileName,StringComparer.OrdinalIgnoreCase);
        var present=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool changed=false;
        foreach(var file in batch.Items){
            present.Add(file.FileName);
            if(file.Missing||target.Options.Ignore.Contains(file.Id))continue;
            Track prior;
            if(map.TryGetValue(file.FileName,out prior)){
                if(prior.Stamp==file.Stamp&&prior.Bytes==file.Bytes&&!prior.Missing&&(!prior.Scanned||prior.SidecarStamp==file.SidecarStamp)){
                    if(target.Options.Menu&&prior.Info!=null&&prior.SidecarStamp!=file.SidecarStamp){prior.Info=null;prior.SidecarStamp=file.SidecarStamp;changed=true;}
                    continue;
                }
                file.Carry(prior);file.Group=prior.Group;file.ForceLive=prior.ForceLive;
                if(file.Stamp==prior.Stamp&&file.Bytes==prior.Bytes){
                    file.Info=null;
                    if(prior.ManualSub){file.ManualSub=true;file.Sub=prior.Sub;}
                    file.SingleAudio=prior.SingleAudio;file.ManualAudio=prior.ManualAudio;file.AudioScanned=prior.AudioScanned;
                    file.AudioIndex=prior.AudioIndex;file.AudioLanguage=prior.AudioLanguage;
                }
            }
            file.Pretty=target.Options.Clean;map[file.FileName]=file;changed=true;
        }
        foreach(var t in map.Values){
            if(!t.Missing&&!present.Contains(t.FileName)&&roots.Any(r=>t.FileName.StartsWith(r.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))&&!File.Exists(t.FileName)){
                t.Missing=true;changed=true;
            }
        }
        if(changed)target.Items=map.Values.ToList();
        return changed;
    }
    async void WatchFolders(){
        watching=true;var prefs=lib.Options;string[] roots=prefs.Roots.ToArray();
        try{
            var batch=await Task.Run(()=>{
                var scanned=new Library();scanned.Add(roots);
                var sides=new Sidecars();
                foreach(var t in scanned.Items.Where(f=>!f.Music))t.SidecarStamp=Sidecars.Stamp(sides.Find(t));
                return scanned;
            });
            if(closing||prefs!=lib.Options||busy||Scanning||DialogOpen())return;
            if(MergeFolder(lib,batch,roots)){Update();QueueEnglish();}
        }catch(Exception e){if(!closing)Message(e.Message);}
        finally{watching=false;}
    }
    void SavePosition(Traffic.Transfer play){
        var file=lib.Items.FirstOrDefault(t=>t.Id==(play.Item.OriginalId??play.Item.Id)&&t.Stamp==play.Item.Stamp);
        if(file==null||play.Written==0)return;
        file.Played=DateTime.UtcNow.Ticks;
        if(!file.Music&&play.Duration>0&&play.RunTime>5&&play.Position>=5){
            file.Watched=play.Position>=play.Duration*.95;
            file.Resume=file.Watched?0:Math.Max(5,play.Position-5);
        }
        file.Notify();dirtyIndex=true;
    }
    void Finished(Traffic.Transfer play){
        if(closing||!lib.Options.History||play.Written==0)return;
        window.Dispatcher.BeginInvoke(new Action(()=>{
            if(closing||!lib.Options.History)return;
            SavePosition(play);Save();
        }));
    }
    void ChangeFlag(string id,bool favorite){
        var t=lib.Items.FirstOrDefault(i=>i.Id==id);if(t==null)return;
        if(favorite)t.Favorite=!t.Favorite;
        else{t.Watched=!t.Watched;t.Resume=0;t.Played=DateTime.UtcNow.Ticks;}
        t.Notify();Selection();Save();if(server!=null)server.Refresh(lib.Items);
    }
}
}
