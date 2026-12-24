using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace SkaffaCast {
internal sealed class AudioTrack {
    internal int Index=-1,Rank=-1;
    internal string Code="",Title="",Format="";
    public string Name { get {
        if(Index<0)return L.T("fileAudio");
        var lang=Caption.Language(Code);
        if(lang=="")lang=Title==""?L.T("unknown"):Title;
        return lang+(Title==""||Title.Equals(lang,StringComparison.OrdinalIgnoreCase)?"":"  ·  "+Title);
    }}
    public string Type {get{return Index<0?"":L.T("track")+" "+(Index+1)+"  ·  "+Format;}}
    internal static List<AudioTrack> Parse(string xml){
        var result=new List<AudioTrack>();
        foreach(var s in XElement.Parse(xml).Elements("streams").Elements("stream").Where(x=>(string)x.Attribute("codec_type")=="audio")){
            var code=Caption.Tag(s,"language").ToLowerInvariant().Split('-','_')[0];
            string title=Caption.Tag(s,"title"),words=title.ToLowerInvariant().Replace('_',' ');
            var flags=s.Element("disposition");
            Func<string,bool> has=name=>flags!=null&&(string)flags.Attribute(name)=="1";
            code=Languages.Resolve(code,title);
            bool commentary=has("comment")||Regex.IsMatch(words,@"\b(commentary|commentaar|comments?|kommentar|commentaire|comentarios?)\b|コメンタリー|评论音轨");
            bool described=has("visual_impaired")||has("descriptions")||Regex.IsMatch(words,@"\b(audio[ -]?description|descriptive|described|visually impaired|ad|audiodescriptie|hörfilm)\b");
            int rank=code!=""&&!commentary?(described?4:0)+(has("default")?0:1):-1;
            var channels=(int?)s.Attribute("channels")??0;
            result.Add(new AudioTrack{Index=result.Count,Rank=rank,Code=code,Title=title,Format=((string)s.Attribute("codec_name")??"").ToUpperInvariant()+(channels>0?"  ·  "+channels+" ch":"")});
        }
        return result;
    }
    internal static AudioTrack Best(List<AudioTrack> list,string preferred){
        return list.Where(x=>x.Rank>=0&&(x.Code==preferred||x.Code=="eng")).OrderBy(x=>x.Code!=preferred).ThenBy(x=>x.Rank).ThenBy(x=>x.Index).FirstOrDefault();
    }
}
internal partial class Interface {
    bool audioOpen;
    async void OpenAudio(){
        var movie=rows.SelectedItem as Track;
        if(movie==null||movie.Music||movie.Missing||busy||DialogOpen())return;
        subMovie=movie;audioOpen=true;
        if(scanningMovie==movie&&scanJob!=null)scanJob.Cancel();
        Dialog(false);Show("AudioPanel",true);Show("Guide",false);Show("Back",true);
        T("DialogTitle").Text=L.T("soundtrack");T("AudioTitle").Text=Path.GetFileName(movie.FileName);
        T("AudioNotice").Text=L.T("readingTracks");
        B("Apply").Content=L.T("save");B("Apply").IsEnabled=false;
        var list=Find<ListBox>("AudioList");list.Items.Clear();
        Show("AudioReset",movie.ManualAudio&&lib.AutoAudio==true);
        using(var job=new CancellationTokenSource()){
            subJob=job;
            try{
                var tracks=await Task.Run(()=>AudioTrack.Parse(Caption.ProbeXml(movie,job.Token)));
                if(subJob!=job||job.IsCancellationRequested)return;
                list.Items.Add(new AudioTrack());
                foreach(var track in tracks)list.Items.Add(track);
                var preferred=movie.AudioIndex>=0?tracks.FirstOrDefault(x=>x.Index==movie.AudioIndex):
                    lib.AutoAudio==true&&!movie.ManualAudio?AudioTrack.Best(tracks,lib.PreferredAudio):null;
                list.SelectedIndex=preferred==null?0:preferred.Index+1;
                list.ScrollIntoView(list.SelectedItem);
                T("AudioNotice").Text=tracks.Count==0?L.T("noAudio"):L.T("audioHelp");
                B("Apply").IsEnabled=tracks.Count>0||movie.ManualAudio;
            }catch(OperationCanceledException){}
            catch(Exception e){if(subJob==job)T("AudioNotice").Text=e.Message;}
            finally{if(subJob==job)subJob=null;}
        }
    }
    void ApplyAudio(bool reset){
        if(!audioOpen||subMovie==null)return;
        var current=subMovie;
        var selected=Find<ListBox>("AudioList").SelectedItem as AudioTrack;
        if(!reset&&selected==null)return;
        current.ManualAudio=!reset;current.AudioScanned=false;
        current.AudioIndex=reset?-1:selected.Index;
        current.AudioLanguage=reset?"":selected.Code;
        current.Notify();Selection();Save();
        if(server!=null)server.Refresh(lib.Items);
        Message(L.T("audioSaved"));CloseDialog();
    }
}
}
