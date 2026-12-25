using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
namespace SkaffaCast {
internal partial class Catalog {
    readonly Preferences options;
    internal readonly List<Track> Originals=new List<Track>();
    string Folder(string parent,string name,string key=null){
        return Insert("d"+Library.Key(parent+"/"+(key??name)),parent,name,null).Id;
    }
    void Item(string parent,string label,Track source,double offset=0){
        var t=source.Snapshot();
        t.OriginalId=source.OriginalId??source.Id;
        t.Offset=offset;
        if(offset>0)t.ForceLive=true;
        t.Id=Library.Key(parent+"|"+label+"|"+t.OriginalId+"|"+t.AudioIndex+"|"+t.Sub.Id+"|"+offset.ToString(CultureInfo.InvariantCulture));
        Tracks[t.Id]=t;
        Insert(t.Id,parent,label,t);
    }
    void Subs(string parent,Track t){
        var folder=Folder(parent,L.T("subs"),"cc");
        var copy=t.Snapshot();copy.Sub=new Caption();
        Item(folder,"00   "+L.T("noSubs"),copy);
        int n=0;
        var choices=t.Info==null?new List<Caption>():t.Info.Captions.ToList();
        if(t.Sub.Enabled&&!choices.Any(a=>a.Id==t.Sub.Id))choices.Add(t.Sub);
        foreach(var c in choices.GroupBy(a=>a.Id).Select(g=>g.First())){
            copy.Sub=(t.Sub.Enabled&&t.Sub.Id==c.Id?t.Sub:c).Clone();
            Item(folder,(++n).ToString("00")+"   "+c.Name+" · "+c.Type,copy);
        }
    }
    bool CanResume(Track t){return options.History&&t.Resume>=5&&!t.Watched&&(t.Info==null||t.Info.Duration==0||t.Resume<t.Info.Duration);}
    void Movie(string parent,string label,Track t){
        if(!options.Menu&&!options.Chapters){Insert(t.Id,parent,label,t);return;}
        string folder=Folder(parent,label,"movie"+t.Id);
        Item(folder,"01   "+L.T("playNow"),t);
        if(CanResume(t))Item(folder,"02   "+L.T("resumeAt")+" ≈ "+MediaInfo.Clock(t.Resume),t,t.Resume);
        if(options.Menu){
            if(t.Info!=null&&t.Info.Sounds.Count>0){
                string audio=Folder(folder,"03   "+L.T("audio"),"audio");
                foreach(var a in t.Info.Sounds){
                    string group=Folder(audio,(a.Index+1).ToString("00")+"   "+a.Name+" · "+a.Format,"a"+a.Index);
                    var selected=t.Snapshot();selected.ManualAudio=true;selected.AudioIndex=a.Index;selected.AudioLanguage=a.Code;
                    Item(group,"01   "+L.T("playNow"),selected);
                    Subs(group,selected);
                }
            }
            Subs(folder,t);
        }
        if(options.Chapters&&t.Info!=null&&t.Info.Duration>0){
            string chapters=Folder(folder,"05   "+L.T("chapters"),"chapters");
            for(int n=0;n<t.Info.Duration&&n<86400;n+=options.Interval*60)Item(chapters,MediaInfo.Clock(n),t,n);
        }
    }
    void Organize(List<Track> all){
        Originals.AddRange(all);
        foreach(var t in all){t.Pretty=options.Clean;Tracks[t.Id]=t;}
        var ordered=all.OrderBy(t=>t.DisplayTitle,StringComparer.CurrentCultureIgnoreCase);
        foreach(var t in ordered){
            string parent=t.Music?"1":"2";
            var title=t.DisplayTitle;
            if(!options.Smart){
                foreach(string part in t.Group.Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries))parent=Folder(parent,part);
            }else if(!t.Music){
                string name;int season,episode;
                if(MediaNames.Series(t,out name,out season,out episode)){
                    string shows=Folder("0",L.T("shows"),"shows");
                    parent=Folder(Folder(shows,name,MediaNames.Words(name)),L.T("season")+" "+season.ToString("00"));
                    title="E"+episode.ToString("00")+"   "+(options.Clean?MediaNames.Clean(MediaNames.AfterEpisode(t.Title).Trim(' ','.','_','-')):title);
                    if(options.Clean&&(title.Trim()=="E"+episode.ToString("00")||System.Text.RegularExpressions.Regex.IsMatch(title,@"(?i)^E\d+\s+\d{3,4}[ip]")))title="E"+episode.ToString("00")+"   "+name;
                }
            }else{
                parent=Folder("1",L.T("all"),"all");
                var f=t.Info;
                if(f!=null){
                    if(f.Name!="")title=f.Name;
                    if(f.Artist!="")Item(Folder(Folder("1",L.T("artists"),"artists"),f.Artist),title,t);
                    if(f.Album!="")Item(Folder(Folder("1",L.T("albums"),"albums"),f.Album),title,t);
                }
            }
            if(options.History&&t.Watched)title="✓  "+title;
            if(t.Music)Insert(t.Id,parent,title,t);else Movie(parent,title,t);
            if(t.Favorite)Item(Folder("0",L.T("favorites"),"fav"),t.DisplayTitle,t);
        }
        foreach(var node in nodes.Values.Where(n=>n.Children.Count>1&&n.Id!="0"))
            node.Children=node.Children.OrderBy(n=>n.File!=null).ThenBy(n=>n.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
        if(options.Smart){
            foreach(var t in all.OrderByDescending(t=>t.Added).Take(40))Item(Folder("0",L.T("recentAdd"),"new"),t.DisplayTitle,t);
            Playlists(all.Where(t=>t.Music));
        }
        if(options.History){
            foreach(var t in all.Where(t=>t.Played>0).OrderByDescending(t=>t.Played).Take(40))
                Item(Folder("0",L.T("recentPlay"),"recent"),t.DisplayTitle,t);
            foreach(var t in all.Where(CanResume).OrderByDescending(t=>t.Played))
                Item(Folder("0",L.T("watchNext"),"next"),t.DisplayTitle+"   ≈ "+MediaInfo.Clock(t.Resume),t,t.Resume);
            foreach(var t in ordered.Where(t=>t.Watched&&!t.Music))
                Item(Folder("0",L.T("watched"),"done"),t.DisplayTitle,t);
        }
    }
    void Playlists(IEnumerable<Track> songs){
        // A playlist may only reference tracks explicitly shared by the user.
        var files=songs.GroupBy(t=>t.FileName,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        foreach(var dir in songs.Select(t=>t.Location).Distinct(StringComparer.OrdinalIgnoreCase))try{
            foreach(var file in Directory.EnumerateFiles(dir,"*.m3u*").Where(f=>new[]{".m3u",".m3u8"}.Contains(Path.GetExtension(f).ToLowerInvariant())).Take(128)){
                if(!Library.Safe(file)||new FileInfo(file).Length>1048576)continue;
                int index=0;
                foreach(var line in File.ReadLines(file).Take(5000)){
                    string entry=line.Trim();Track t;
                    if(entry==""||entry.StartsWith("#")||entry.Contains("://")||entry.StartsWith(@"\\"))continue;
                    if(!files.TryGetValue(Path.GetFullPath(Path.Combine(dir,entry)),out t))continue;
                    string group=Folder(Folder("1",L.T("playlists"),"lists"),Path.GetFileNameWithoutExtension(file),file);
                    Item(group,(++index).ToString("000")+"   "+t.DisplayTitle,t);
                }
            }
        }catch(Exception){}
    }
}
}
