using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Globalization;
using System.Threading;

namespace SkaffaCast {
internal sealed class Preferences {
    internal bool Menu,Smart,Clean,Covers,History,Chapters,Remux,Remote,Watch,Native=true,Awake=true,Decode;
    internal int Buffer,Profile=2,Custom=12,Interval=10;
    internal readonly List<string> Roots=new List<string>();
    internal readonly HashSet<string> Ignore=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal XElement Xml(){
        return new XElement("options",new XAttribute("menu",Menu),new XAttribute("smart",Smart),new XAttribute("clean",Clean),
            new XAttribute("covers",Covers),new XAttribute("history",History),new XAttribute("chapters",Chapters),new XAttribute("interval",Interval),
            new XAttribute("remux",Remux),new XAttribute("remote",Remote),new XAttribute("watch",Watch),new XAttribute("native",Native),
            new XAttribute("awake",Awake),new XAttribute("decode",Decode),new XAttribute("buffer",Buffer),new XAttribute("profile",Profile),
            new XAttribute("custom",Custom),Roots.Select(r=>new XElement("root",r)),Ignore.Select(i=>new XElement("ignore",i)));
    }
    internal static Preferences Read(XElement x){
        if(x==null)return new Preferences();
        var p=new Preferences{Menu=(bool?)x.Attribute("menu")??false,Smart=(bool?)x.Attribute("smart")??false,Clean=(bool?)x.Attribute("clean")??false,
            Covers=(bool?)x.Attribute("covers")??false,History=(bool?)x.Attribute("history")??false,Chapters=(bool?)x.Attribute("chapters")??false,
            Remux=(bool?)x.Attribute("remux")??false,Remote=(bool?)x.Attribute("remote")??false,Watch=(bool?)x.Attribute("watch")??false,
            Native=(bool?)x.Attribute("native")??true,Awake=(bool?)x.Attribute("awake")??true,Decode=(bool?)x.Attribute("decode")??false};
        p.Buffer=Math.Min(60,Math.Max(0,(int?)x.Attribute("buffer")??0))/5*5;
        p.Profile=Math.Min(4,Math.Max(0,(int?)x.Attribute("profile")??2));
        p.Custom=Math.Min(30,Math.Max(2,(int?)x.Attribute("custom")??12));
        p.Interval=Math.Min(30,Math.Max(5,(int?)x.Attribute("interval")??10))/5*5;
        p.Roots.AddRange(x.Elements("root").Select(e=>e.Value).Where(v=>v.Length>2&&v[1]==':'&&v[2]=='\\').Distinct(StringComparer.OrdinalIgnoreCase));
        p.Ignore.UnionWith(x.Elements("ignore").Select(e=>e.Value));return p;
    }
    internal int Rate(bool hd,double observed){
        switch(Profile){
        case 0: return (int)(1000*(observed>0?Math.Max(2,Math.Min(hd?18:9,observed*.68)):(hd?9:5)));
        case 1:return hd?8500:4500;
        case 3:return hd?20500:9500;
        case 4:return Custom*1000;
        default:return hd?14500:6500;
        }
    }
    internal int Peak(bool hd,int kbps){return Profile==2?(hd?22000:9000):Profile==4?kbps:kbps*11/10;}
}
internal sealed class MediaInfo {
    internal double Duration,Fps,Bitrate;
    internal string Codec="",Pixel="",Scan="",Artist="",Album="",Name="",Frame="";
    internal int Level,Width,Height,Refs;
    internal List<AudioTrack> Sounds=new List<AudioTrack>();
    internal List<Caption> Captions=new List<Caption>();
    internal static double Number(string s){
        double v;return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&v>0&&v<1e12?v:0;
    }
    internal static string Clock(double seconds){
        int n=(int)Math.Max(0,Math.Min(seconds,35999999));
        return String.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",n/3600,n/60%60,n%60);
    }
    internal static MediaInfo Read(Track t,string xml){
        var media=new MediaInfo();
        var root=XElement.Parse(xml);
        var format=root.Element("format");
        if(format!=null){
            media.Duration=Number((string)format.Attribute("duration"));
            media.Bitrate=Number((string)format.Attribute("bit_rate"))/1000000.0;
            media.Artist=Caption.Tag(format,"artist");media.Album=Caption.Tag(format,"album");media.Name=Caption.Tag(format,"title");
        }
        var v=root.Descendants("stream").FirstOrDefault(e=>(string)e.Attribute("codec_type")=="video");
        if(v!=null){
            media.Codec=(string)v.Attribute("codec_name");media.Pixel=(string)v.Attribute("pix_fmt");
            media.Width=(int)Number((string)v.Attribute("width"));media.Height=(int)Number((string)v.Attribute("height"));
            media.Level=(int)Number((string)v.Attribute("level"));media.Refs=(int)Number((string)v.Attribute("refs"));
            media.Scan=(string)v.Attribute("field_order");
            foreach(string k in new[]{"avg_frame_rate","r_frame_rate"}){
                string[] f=((string)v.Attribute(k)??"").Split('/');
                if(f.Length!=2||Number(f[1])==0)continue;
                double rate=Number(f[0])/Number(f[1]);
                if(rate<1||rate>240)continue;
                media.Fps=rate;
                foreach(string allowed in new[]{"24000/1001","24/1","25/1","30000/1001","30/1"}){
                    var a=allowed.Split('/');
                    if(Math.Abs(rate-Number(a[0])/Number(a[1]))<.005)media.Frame=allowed;
                }
                break;
            }
        }
        media.Sounds=AudioTrack.Parse(xml);
        if(!t.Music){
            media.Captions=Caption.ParseStreams(xml);
            media.Captions.AddRange(new Sidecars().Find(t));
            if(t.Sub.Enabled&&!media.Captions.Any(c=>c.Id==t.Sub.Id))media.Captions.Add(t.Sub.Clone());
        }
        return media;
    }
    internal static MediaInfo Probe(Track t,CancellationToken cancel){
        try{return Read(t,Caption.ProbeXml(t,cancel));}
        catch(OperationCanceledException){throw;}
        catch(Exception){return new MediaInfo();}
    }
    internal bool Compatible(Track t,bool hd,int maxRate){
        return !t.Music&&!t.Sub.Enabled&&!t.ForceLive&&Codec=="h264"&&Pixel=="yuv420p"&&Level>0&&Level<=41
            &&Width>0&&Height>0&&Width<=(hd?1920:1280)&&Height<=(hd?1080:720)&&Refs<=4&&Scan=="progressive"
            &&Frame!=""&&Bitrate>0&&Bitrate*1000<=maxRate;
    }
}
}
