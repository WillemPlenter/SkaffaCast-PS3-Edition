using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SkaffaCast {
internal sealed class Caption {
    public string Source="",Codec="",Label="",CacheId="";
    public int Index=-1,Size=1,Delay;
    internal int EnglishRank=-1,Rank=-1;
    internal string TrackCode="";
    public bool Embedded {get{return Index>=0;}}
    public bool Bitmap {get{return Codec=="hdmv_pgs_subtitle"||Codec=="dvd_subtitle"||Codec=="dvb_subtitle";}}
    public bool Enabled {get{return Embedded||Source!="";}}
    public string Name {get{return Enabled?(Embedded?Languages.TranslateLabel(Label):Label):L.T("off");}}
    public string Type {get{
        if(!Enabled)return L.T("noSubs");
        if(!Embedded)return L.T("external")+"  ·  "+Codec.ToUpperInvariant();
        return L.T("track")+" "+(Index+1)+"  ·  "+(Codec=="hdmv_pgs_subtitle"?"Blu-ray PGS":Codec=="dvd_subtitle"?"VobSub":Codec=="subrip"?"SRT":Codec.ToUpperInvariant());
    }}
    public string Hint {get{return Embedded?Type+"  ·  "+Name:Source;}}
    public string Id {get{return Embedded?"embedded:"+Index+":"+Codec:Source;}}
    public Caption Clone(){return (Caption)MemberwiseClone();}
    static readonly string[] Formats={"srt","vtt","ass","ssa"};
    static readonly string[] TextCodecs={"subrip","ass","ssa","webvtt","mov_text","text","srt"};
    public static string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkaffaCastPS3","Ondertitels");
    public bool Ready {get{return !Enabled||Bitmap||(!String.IsNullOrEmpty(CacheId)&&CacheId.Length==33&&CacheId[0]=='t'&&CacheId.Skip(1).All(Uri.IsHexDigit)&&File.Exists(Path.Combine(Cache,CacheId+".ass")));}}
    public static bool IsTextFile(string path){return Formats.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());}
    public static Caption External(string path){
        if(!IsTextFile(path)||!File.Exists(path)||!Library.Safe(path))throw new IOException(L.T("localSub"));
        return new Caption{Source=path,Label=Path.GetFileName(path),Codec=Path.GetExtension(path).TrimStart('.').ToLowerInvariant()};
    }
    public static IEnumerable<Caption> Neighbours(Track movie){
        string prefix=movie.Title+".";
        var list=new List<Caption>();
        try{
            foreach(string path in Directory.EnumerateFiles(movie.Location)){
                if(!IsTextFile(path)||!Path.GetFileName(path).StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                try{list.Add(External(path));}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return list.OrderBy(x=>x.Name);
    }
    internal static string Tag(XElement s,string k){
        var tag=s.Descendants("tag").FirstOrDefault(t=>String.Equals((string)t.Attribute("key"),k,StringComparison.OrdinalIgnoreCase));
        return tag==null?"":((string)tag.Attribute("value")??"").Replace('\r',' ').Replace('\n',' ').Trim();
    }
    internal static string Language(string s){
        switch(s.ToLowerInvariant()){
            case "nld":case "dut":case "nl":return L.T("nld");
            case "eng":case "en":case "english":return L.T("eng");
            case "fra":case "fre":case "fr":return L.T("fra");
            case "deu":case "ger":case "de":return L.T("deu");
            case "spa":case "es":return L.T("spa");
            case "ita":case "it":return L.T("ita");
            case "zh":case "zho":case "chi":return L.T("zho");
            case "ja":case "jpn":return L.T("jpn");
            case "und":case "":return "";
            default:return s.ToUpperInvariant();
        }
    }
    static string Run(string exe,string args,CancellationToken cancel,int timeout){
        cancel.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        using(var p=new Process{StartInfo=info}){
            p.Start();
            using(cancel.Register(()=>{try{p.Kill();}catch{}})){
                var result=p.StandardOutput.ReadToEndAsync();
                var err=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(timeout)){
                    try{p.Kill();}catch{}
                    p.WaitForExit();
                    throw new IOException(L.T("timeout"));
                }
                cancel.ThrowIfCancellationRequested();
                if(p.ExitCode!=0){
                    string msg=err.Result.Split('\n')[0].Trim();
                    throw new IOException(L.T("unreadable")+" "+msg.Substring(0,Math.Min(125,msg.Length)));
                }
                return result.Result;
            }
        }
    }
    internal static List<Caption> Probe(Track movie,CancellationToken cancel){
        return ParseStreams(ProbeXml(movie,cancel));
    }
    internal static string ProbeXml(Track movie,CancellationToken cancel){
        string bin=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffprobe.exe");
        if(!File.Exists(bin))throw new IOException(L.T("needProbe"));
        if(!Library.Safe(movie.FileName))throw new IOException(L.T("needVideo"));
        return Run(bin,"-v error -show_entries stream=index,codec_type,codec_name,channels:stream_tags=title,language:stream_disposition=default,forced,hearing_impaired,visual_impaired,descriptions,comment -of xml"+Converter.Input+"\""+movie.FileName+"\"",cancel,25000);
    }
    internal static List<Caption> ParseStreams(string xml){
        var list=new List<Caption>();int index=0;
        foreach(var s in XElement.Parse(xml).Elements("streams").Elements("stream").Where(x=>((string)x.Attribute("codec_type")??"subtitle")=="subtitle")){
            var option=new Caption{Index=index++,Codec=(string)s.Attribute("codec_name")??""};
            if(!option.Bitmap&&!TextCodecs.Contains(option.Codec))continue;
            string language=Tag(s,"language").ToLowerInvariant().Split('-','_')[0];
            string title=Tag(s,"title");
            option.TrackCode=Languages.Resolve(language,title);
            string lang=Languages.CanonicalLabel(option.TrackCode);
            string label=lang==""?title:title==""||title.Equals(lang,StringComparison.OrdinalIgnoreCase)?lang:lang+"  ·  "+title;
            if(label=="")label="Taal onbekend";
            XElement d=s.Element("disposition");
            bool forced=d!=null&&(string)d.Attribute("forced")=="1";
            bool sdh=d!=null&&(string)d.Attribute("hearing_impaired")=="1";
            string words=title.ToLowerInvariant().Replace('_',' ');
            bool english=option.TrackCode=="eng";
            bool comment=(d!=null&&(string)d.Attribute("comment")=="1")||Regex.IsMatch(words,@"\b(commentary|commentaar|comments?|kommentar|commentaire|comentarios?)\b|コメンタリー|评论音轨");
            if(!comment){
                bool partial=forced||Regex.IsMatch(words,@"\b(forced|signs?|songs?|foreign parts|alleen vertalingen)\b");
                bool captions=sdh||Regex.IsMatch(words,@"\b(sdh|cc|hi|hearing[ -]impaired|closed captions?|hard of hearing)\b");
                option.Rank=partial?2:captions?1:0;
                if(english)option.EnglishRank=option.Rank;
            }
            if(forced)label+="  ·  Alleen vertalingen";
            if(sdh&&!Regex.IsMatch(words,@"\bsdh\b"))label+="  ·  SDH";
            option.Label=label;list.Add(option);
        }
        return list;
    }
    public void Prepare(Track movie,CancellationToken cancel){
        if(!Enabled)return;
        if(!Converter.Available)throw new IOException(L.T("needFF"));
        if(movie.Music||movie.Missing||!Library.Safe(movie.FileName))throw new IOException(L.T("needVideo"));
        if(Bitmap){if(!Embedded)throw new IOException(L.T("unreadable"));return;}
        string input=Embedded?movie.FileName:Source;
        if(!Library.Safe(input)||(!Embedded&&!IsTextFile(input)))throw new IOException(L.T("localSub"));
        var file=new FileInfo(input);
        if(!Embedded&&file.Length>33554432)throw new IOException(L.T("limit"));
        CacheId=Library.Key(input+"\n"+file.Length+"\n"+file.LastWriteTimeUtc.Ticks+"\n"+Id);
        if(Ready)return;
        Directory.CreateDirectory(Cache);
        string dest=Path.Combine(Cache,CacheId+".ass"),tmp=Path.Combine(Cache,Guid.NewGuid().ToString("N")+".ass");
        string inputOptions=Converter.Input;
        if(!Embedded){
            string fmt=Codec=="vtt"?"webvtt":Codec=="srt"?"srt":"ass";
            string enc="";
            byte[] raw=File.ReadAllBytes(input);
            if(raw.Length>=2&&!((raw[0]==255&&raw[1]==254)||(raw[0]==254&&raw[1]==255))){
                try{new UTF8Encoding(false,true).GetCharCount(raw);}
                catch(DecoderFallbackException){enc=" -sub_charenc CP1252";}
            }
            inputOptions=" -protocol_whitelist file"+enc+" -f "+fmt+" -i ";
        }
        try{
            Run(Converter.FFmpeg(),"-nostdin -hide_banner -v error -xerror -n"+inputOptions+"\""+input+"\" -map 0:s:"+Math.Max(0,Index)+" -c:s ass -f ass \""+tmp+"\"",cancel,Embedded?1800000:30000);
            if(!File.ReadLines(tmp).Any(x=>x.StartsWith("Dialogue:",StringComparison.OrdinalIgnoreCase)))throw new IOException(L.T("emptyTrack"));
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp,dest);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public string Filter(){
        if(!Ready)throw new IOException(L.T("reselect"));
        string offset=(Delay/1000.0).ToString("0.###",CultureInfo.InvariantCulture);
        string style="";
        if(Size!=1||!(Codec=="ass"||Codec=="ssa")){
            int height=288;
            foreach(string line in File.ReadLines(Path.Combine(Cache,CacheId+".ass")).Take(40)){
                int val;
                if(line.StartsWith("PlayResY:",StringComparison.OrdinalIgnoreCase)&&int.TryParse(line.Substring(9),out val)&&val>0&&val<20000)height=val;
            }
            int size=(int)Math.Round(height*(Size==0?.048:Size==2?.077:.061));
            style=":force_style='FontSize="+Math.Max(1,size)+",Outline="+Math.Max(1,size/12)+",Shadow=0'";
        }
        string filter="subtitles=filename="+CacheId+".ass"+style;
        return Delay==0?filter:"setpts=PTS-("+offset+")/TB,"+filter+",setpts=PTS+("+offset+")/TB";
    }
    public XElement Save(){
        if(!Enabled)return null;
        return new XElement("subtitle",new XAttribute("source",Source),new XAttribute("index",Index),new XAttribute("codec",Codec),new XAttribute("label",Label),new XAttribute("cache",CacheId),new XAttribute("size",Size),new XAttribute("delay",Delay));
    }
    public static Caption Load(XElement e){
        if(e==null)return new Caption();
        var item=new Caption{Source=(string)e.Attribute("source")??"",Index=(int?)e.Attribute("index")??-1,Codec=(string)e.Attribute("codec")??"",Label=(string)e.Attribute("label")??"",CacheId=(string)e.Attribute("cache")??"",Size=(int?)e.Attribute("size")??1,Delay=(int?)e.Attribute("delay")??0};
        if(item.Delay < -30000||item.Delay>30000)item.Delay=0;
        if(item.Size<0||item.Size>2)item.Size=1;
        if(item.Bitmap&&!item.Embedded)return new Caption();
        return item;
    }
}
}
