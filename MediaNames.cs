using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Globalization;

namespace SkaffaCast {
internal static class MediaNames {
    static readonly Regex Breaks=new Regex(@"[^\p{L}\p{N}]+",RegexOptions.Compiled);
    static readonly Regex Episode=new Regex(@"(?<![\p{L}\p{N}])(?:(?:season|seizoen|s)[ ._-]*(?<s>\d{1,3})[ ._-]*(?:episode|aflevering|ep|e)[ ._-]*|(?<s>\d{1,3})x)(?<e>\d{1,4})(?!\d|e\d)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    static readonly Regex Technical=new Regex(@"(?i)(?:^|[\s\[\(\-])(?:\d{3,4}[ip]\b|[248]k\b|blu[ -]?ray|web[ .-]?(?:dl|rip)|hdtv|b[dr]rip|dvdrip|x26[45]|h[ .]?26[45]|hevc|hdr10?|dts|aac|ac3|remux)\b.*");
    internal static string Clean(string name){
        var nice=Technical.Replace(Regex.Replace(name,@"[._\s]+"," "),"").Trim(' ','-','[');
        return nice.Length==0?name:nice;
    }
    internal static bool Series(Track file,out string name,out int season,out int episode){
        var m=Episode.Match(file.Title);season=episode=0;name="";
        if(!m.Success||!Int32.TryParse(m.Groups["s"].Value,out season)||!Int32.TryParse(m.Groups["e"].Value,out episode))return false;
        name=Clean(file.Title.Substring(0,m.Index).Trim(' ','.','_','-'));
        if(name.Length==0){
            var dir=new DirectoryInfo(file.Location);
            if(dir.Parent!=null&&Regex.IsMatch(dir.Name,@"(?i)^(season|seizoen|s)[ ._-]*\d+$"))dir=dir.Parent;
            name=Clean(dir.Name);
        }
        return name.Length>0;
    }
    internal static string Words(string text){
        return Breaks.Replace(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant()," ").Trim();
    }
    internal static Func<Track,bool> Query(string value){
        string query=Words(value);
        if(query.Length==0)return x=>value.Length==0||x.FileName.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0;
        var terms=query.Split(' ');
        return x=>{
            string path=Words(x.FileName);
            return terms.All(term=>path.Contains(term));
        };
    }
    internal static bool Related(string title,string candidate){
        var a=Episode.Match(title);var b=Episode.Match(candidate);
        if(!a.Success||!b.Success||a.NextMatch().Success||b.NextMatch().Success)return false;
        if(a.Groups["s"].Value.TrimStart('0')!=b.Groups["s"].Value.TrimStart('0')||
           a.Groups["e"].Value.TrimStart('0')!=b.Groups["e"].Value.TrimStart('0'))return false;
        var prefix=Words(candidate.Substring(0,b.Index));
        return prefix==""||prefix==Words(title.Substring(0,a.Index));
    }
    internal static bool EpisodeName(string name){return Episode.IsMatch(name);}
    internal static string AfterEpisode(string name){
        var m=Episode.Match(name);
        return m.Success?name.Substring(m.Index+m.Length):name;
    }
    internal static bool BareEpisode(string name){
        var m=Episode.Match(name);
        return m.Success&&Words(name.Substring(0,m.Index))=="";
    }
}
internal sealed class Sidecars {
    readonly Dictionary<string,string[]> files=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string[]> folders=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    static readonly string[] Roots={"Subs","Sub","SRT","Subtitles","Subtitle","Captions","Ondertitels","Ondertiteling","Untertitel","Sous-titres","Subtítulos","字幕"};
    static readonly Regex Flags=new Regex(@"\b(sdh|cc|hi|forced|signs|commentary|commentaar)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    string[] Read(string dir,bool dirs){
        var cache=dirs?folders:files;
        string[] entries;
        if(cache.TryGetValue(dir,out entries))return entries;
        entries=new string[0];
        try{
            if(Directory.Exists(dir)&&Library.Safe(dir))
                entries=dirs?Directory.GetDirectories(dir):Directory.EnumerateFiles(dir).Where(Caption.IsTextFile).ToArray();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return cache[dir]=entries;
    }
    // A folder labelled only by episode is safe only when it identifies one movie.
    readonly Dictionary<string,string[]> videos=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    bool MatchEpisode(Track movie,string candidate){
        if(!MediaNames.Related(movie.Title,candidate))return false;
        if(!MediaNames.BareEpisode(candidate))return true;
        string[] titles;
        if(!videos.TryGetValue(movie.Location,out titles)){
            try{
                titles=Directory.EnumerateFiles(movie.Location).Where(p=>Library.Video.Contains(Path.GetExtension(p).ToLowerInvariant()))
                    .Select(Path.GetFileNameWithoutExtension).ToArray();
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
            videos[movie.Location]=titles;
        }
        return titles.Count(t=>MediaNames.Related(t,candidate))==1;
    }
    static Caption Make(string path,string suffix){
        var sub=Caption.External(path);
        string words=MediaNames.Words(suffix);
        foreach(var word in words.Split(' ')){
            string code=Languages.Resolve("",word);
            if(code.Length!=0){sub.TrackCode=code;break;}
        }
        sub.Rank=0;
        foreach(Match flag in Flags.Matches(words)){
            string key=flag.Value;
            if(key.StartsWith("comment")){sub.Rank=-1;break;}
            sub.Rank=Math.Max(sub.Rank,key=="forced"||key=="signs"?2:1);
        }
        var number=Regex.Match(Path.GetFileName(path),@"^\d{1,6}");
        sub.Index=-1;
        sub.SortOrder=number.Success?Int32.Parse(number.Value,CultureInfo.InvariantCulture):0;
        return sub;
    }
    void Collect(List<Caption> result,Track movie,string dir,bool linked){
        foreach(string path in Read(dir,false)){
            string name=Path.GetFileNameWithoutExtension(path);
            string stem=MediaNames.Words(name),title=MediaNames.Words(movie.Title);
            bool same=title!=""&&(stem==title||stem.StartsWith(title+" ",StringComparison.Ordinal));
            string suffix=same?stem.Substring(title.Length).Trim():name;
            if(!same&&MediaNames.EpisodeName(name)){
                if(!MatchEpisode(movie,name))continue;
                suffix=MediaNames.AfterEpisode(name);
            }else if(!linked){
                if(!same)continue;
                // Don't silently treat "Film 2.en" or "Film Returns.en" as "Film".
                if(suffix!=""){
                    var first=suffix.Split(' ')[0];
                    if(!Flags.IsMatch(first)&&Languages.Resolve("",first)=="")continue;
                }
            }
            try{result.Add(Make(path,suffix));}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal List<Caption> Find(Track movie){
        var result=new List<Caption>();
        Collect(result,movie,movie.Location,false);
        foreach(string label in Roots){
            string dir=Path.Combine(movie.Location,label);
            Collect(result,movie,dir,false);
            var all=Read(dir,true);
            string title=MediaNames.Words(movie.Title);
            var linked=all.Where(p=>MediaNames.Words(Path.GetFileName(p))==title).ToArray();
            if(linked.Length==0)linked=all.Where(p=>MatchEpisode(movie,Path.GetFileName(p))).ToArray();
            if(title!=""&&linked.Length==1)Collect(result,movie,linked[0],true);
        }
        return result.OrderBy(x=>x.SortOrder).ThenBy(x=>x.Source,StringComparer.OrdinalIgnoreCase).ToList();
    }
    internal static string Stamp(IEnumerable<Caption> matches){
        var text=new StringBuilder();
        foreach(var sub in matches){
            try{
                var info=new FileInfo(sub.Source);
                if(info.Exists)text.AppendLine(sub.Source).Append(info.Length).Append('/').AppendLine(info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return text.Length==0?"":Library.Key(text.ToString());
    }
}
}
