using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.Security.Cryptography;

namespace SkaffaCast {
internal class Track : System.ComponentModel.INotifyPropertyChanged {
    public string FileName, Group, Id;
    public MediaInfo Info;
    public bool Favorite,Watched;
    public long Added=DateTime.UtcNow.Ticks,Played;
    public double Resume,Offset,Limit;
    public bool Seeked;
    public string OriginalId,Art;
    public string DisplayTitle {get{return Pretty?MediaNames.Clean(Title):Title;}}
    public bool Pretty;
    public string Badge {get{return (Favorite?"★  ":"")+(Watched?"✓  ":"");}}
    public string ImageFile {get{return Art;}}
    public void Carry(Track old){
        Favorite=old.Favorite;Added=old.Added;
        if(Stamp==old.Stamp&&Bytes==old.Bytes){Watched=old.Watched;Played=old.Played;Resume=old.Resume;Info=old.Info;Art=old.Art;}
    }
    public string Ext { get {return Path.GetExtension(FileName).ToLowerInvariant();} }
    public string Format { get {return Ext.TrimStart('.').ToUpperInvariant();} }
    public string Title { get {return Path.GetFileNameWithoutExtension(FileName);} }
    public string Location { get {return Path.GetDirectoryName(FileName);} }
    public bool Music { get {return Library.Audio.Contains(Ext);} }
    public string Kind { get {return Music?L.T("music"):L.T("movies");} }
    public string Glyph { get {return Music?"\uE8D6":"\uE8B2";} }
    public string Color { get {return Music?"#57E3C0":"#AEABFF";} }
    public string Size { get {return Missing?"—":Library.Human(Bytes);} }
    public bool ManualSub, Scanned;
    public string SidecarStamp="";
    public bool ManualAudio, AudioScanned, SingleAudio;
    public bool RequiresAudioMap{get{return AudioIndex>=0&&(!SingleAudio||ManualAudio);}}
    public int AudioIndex=-1;
    public string AudioLanguage="";
    public string AudioInfo {get{return AudioIndex<0?"":L.T("audio")+"  ·  "+(AudioLanguage==""?L.T("track")+" "+(AudioIndex+1):Caption.Language(AudioLanguage)+(ManualAudio?" #"+(AudioIndex+1):""));}}
    public void Notify(){
        var changed=PropertyChanged;
        if(changed!=null)foreach(string key in new[]{"Status","SubInfo","Ink","AudioInfo","DisplayTitle","Badge","ImageFile"})
            changed(this,new System.ComponentModel.PropertyChangedEventArgs(key));
    }
    Caption sub=new Caption();
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    public Caption Sub {
        get{return sub;}
        set{
            sub=value;
            Notify();
        }
    }
    public Track Snapshot(){
        var copy=(Track)MemberwiseClone();
        copy.PropertyChanged=null;
        return copy;
    }
    public string Status { get {return Missing?L.T("missing"):!Sub.Ready?L.T("chooseAgain"):Direct?L.T("direct"):!Converter.Available?L.T("needsFF"):Sub.Enabled?L.T("liveSub"):L.T("live");} }
    public string SubInfo { get {return !Sub.Enabled?"":!ManualSub&&Scanned?Sub.Name.Split('·')[0].Trim()+"  ·  "+L.T("autoLabel"):Sub.Name+"  •  "+Sub.Type;} }
    public string Ink { get {return Missing||!Sub.Ready?"#FF969B":Sub.Enabled?"#68E7C3":Direct?"#AAC1D1":"#FFCA7D";} }
    public bool ForceLive;
    public bool Direct { get {return !RequiresAudioMap&&!Sub.Enabled&&!ForceLive&&Library.Mimes.ContainsKey(Ext);} }
    public bool Shareable {get{return !Missing&&(Direct||(Converter.Available&&Sub.Ready));}}
    public bool Missing;
    public long Bytes, Stamp;
    public string OutExt {get{return Direct?Ext:Music?".mp3":".mpg";}}
    public string Mime { get {return Library.Mimes[OutExt];} }
    public string Features {get{return (OutExt==".mp3"?"DLNA.ORG_PN=MP3;":"")+(Direct?"DLNA.ORG_OP=01;DLNA.ORG_CI=0;":"DLNA.ORG_OP=10;DLNA.ORG_CI=1;")+"DLNA.ORG_FLAGS=01700000000000000000000000000000";}}
    public Track(string file,string group){
        FileName=file; Group=group??""; Id=Library.Key(file);
        try{
            var f=new FileInfo(file);
            Missing=!f.Exists||!Library.Safe(file)||f.Length==0;
            if(!Missing){ Bytes=f.Length; Stamp=f.LastWriteTimeUtc.Ticks; }
        }catch{Missing=true;}
    }
}
internal class Library {
    internal static readonly string[] Audio=".mp3 .wav .m4a .wma .flac .ogg .opus .aac .aiff .aif .alac .m4b .weba".Split(' ');
    internal static readonly string[] Video=".mp4 .m4v .mpg .mpeg .mpe .avi .wmv .vob .divx .m2ts .mts .ts .mkv .webm .mov .flv .3gp .ogv .mxf .asf".Split(' ');
    public static string Filter {get{return String.Join(";",Audio.Concat(Video).Select(x=>"*"+x));}}
    public static readonly Dictionary<string,string> Mimes=new Dictionary<string,string>{
        {".mp3","audio/mpeg"},{".wav","audio/wav"},{".m4a","audio/mp4"},{".wma","audio/x-ms-wma"},
        {".mp4","video/mp4"},{".m4v","video/mp4"},{".mpg","video/mpeg"},{".mpeg","video/mpeg"},{".mpe","video/mpeg"},{".avi","video/x-msvideo"},{".divx","video/divx"},{".wmv","video/x-ms-wmv"},{".vob","video/mpeg"},{".ts","video/mpeg"},{".mts","video/vnd.dlna.mpeg-tts"},{".m2ts","video/vnd.dlna.mpeg-tts"}
    };
    public static string Key(string p){
        using(var h=SHA256.Create())return "t"+BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(p))).Replace("-","").Substring(0,32);
    }
    public static string Human(long n){
        string[] units={"B","KB","MB","GB","TB"}; int i=0;double d=n;
        while(d>=1024&&i<4){i++;d/=1024;}
        return d.ToString("0.#",L.Culture)+" "+units[i];
    }
    public static bool Safe(string p){
        if(p.Length<3||p[1]!=':'||p[2]!='\\'||p.IndexOf(':',2)>=0)return false;
        for(string q=p;q!=null;q=Path.GetDirectoryName(q)){
            var a=File.GetAttributes(q);
            if((a&FileAttributes.ReparsePoint)!=0)return false;
        }
        return true;
    }
    internal Preferences Options=new Preferences();
    public string Uuid=Guid.NewGuid().ToString(), Network="", Client="";
    public bool HD,AutoServer,StartInTray,ShowUsage,NotifyMissing,Accelerate;
    public string GpuEncoder=GpuOptions.Auto;
    public string Accent="#61E7FA";
    public bool? AutoEnglish;
    public bool? AutoAudio;
    public string Locale="en",PreferredAudio="eng",PreferredSubs="eng";
    public List<Track> Items=new List<Track>();
    public int Skipped;
    public void Add(IEnumerable<string> paths){
        var seen=new HashSet<string>(Items.Select(i=>i.FileName),StringComparer.OrdinalIgnoreCase);
        Skipped=0;
        foreach(string p in paths)Import(p,"",seen);
    }
    void Import(string path,string group,HashSet<string> seen){
        try {
            string p=Path.GetFullPath(path);
            if(!Safe(p)||(File.GetAttributes(p)&(FileAttributes.Hidden|FileAttributes.System))!=0){Skipped++;return;}
            if(Directory.Exists(p)){
                string name=new DirectoryInfo(p).Name.TrimEnd('\\',':');
                string sub=group.Length==0?name:group+"/"+name;
                foreach(string file in Directory.GetFiles(p))Import(file,sub,seen);
                foreach(string dir in Directory.GetDirectories(p))Import(dir,sub,seen);
            }else if(seen.Add(p)){
                string e=Path.GetExtension(p).ToLowerInvariant();
                if(Audio.Contains(e)||Video.Contains(e))Items.Add(new Track(p,group));else Skipped++;
            }
        }catch{Skipped++;}
    }
    public void Save(string path){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var root=new XElement("SkaffaCast",new XAttribute("uuid",Uuid),new XAttribute("net",Network),new XAttribute("client",Client),
            Items.Select(i=>new XElement("file",new XAttribute("added",i.Added),new XAttribute("played",i.Played),new XAttribute("favorite",i.Favorite),new XAttribute("watched",i.Watched),new XAttribute("resume",i.Resume),new XAttribute("modified",i.Stamp),new XAttribute("group",i.Group),new XAttribute("live",i.ForceLive),new XAttribute("path",i.FileName),
                new XAttribute("manualSub",i.ManualSub||(!i.Scanned&&i.Sub.Enabled)),
                i.ManualAudio||i.AudioScanned?new XAttribute("audioStamp",i.Stamp):null,
                i.SingleAudio?new XAttribute("singleAudio",true):null,
                i.ManualAudio?new XAttribute("manualAudio",true):null,
                i.AudioIndex>=0?new XAttribute("audioIndex",i.AudioIndex):null,
                i.AudioIndex>=0?new XAttribute("audioLanguage",i.AudioLanguage):null,
                i.Scanned?new XAttribute("scanned",i.Stamp):null,
                i.Scanned&&i.SidecarStamp!=""?new XAttribute("sidecars",i.SidecarStamp):null,i.Sub.Save())));
        root.Add(new XAttribute("hd",HD),new XAttribute("autoServer",AutoServer),new XAttribute("tray",StartInTray),new XAttribute("gpu",Accelerate),new XAttribute("gpuEncoder",GpuOptions.Valid(GpuEncoder)),new XAttribute("notifyMissing",NotifyMissing),new XAttribute("showUsage",ShowUsage),new XAttribute("accent",Accent));
        if(AutoEnglish.HasValue)root.Add(new XAttribute("autoEnglish",AutoEnglish.Value));
        if(AutoAudio.HasValue)root.Add(new XAttribute("autoAudio",AutoAudio.Value));
        root.Add(new XAttribute("locale",Locale));
        root.Add(new XAttribute("preferredAudio",PreferredAudio),new XAttribute("preferredSubs",PreferredSubs));
        root.Add(Options.Xml());
        root.Save(path+".tmp");
        if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
    }
    public void Load(string path){
        if(!File.Exists(path))return;
        var root=XElement.Load(path);
        Options=Preferences.Read(root.Element("options"));
        HD=(bool?)root.Attribute("hd")??false;
        AutoServer=(bool?)root.Attribute("autoServer")??false;
        StartInTray=(bool?)root.Attribute("tray")??false;
        // The original GPU profile used AAC. Require explicit opt-in after migration.
        var requested=(string)root.Attribute("gpuEncoder");
        GpuEncoder=GpuOptions.Valid(requested);
        Accelerate=requested==GpuEncoder&&((bool?)root.Attribute("gpu")??false);
        NotifyMissing=(bool?)root.Attribute("notifyMissing")??false;
        ShowUsage=(bool?)root.Attribute("showUsage")??false;
        Accent=(string)root.Attribute("accent")??"#61E7FA";
        var sidecars=new Sidecars();
        AutoEnglish=(bool?)root.Attribute("autoEnglish");
        AutoAudio=(bool?)root.Attribute("autoAudio");
        Locale=L.Valid((string)root.Attribute("locale"));
        PreferredAudio=Languages.Valid((string)root.Attribute("preferredAudio"));
        PreferredSubs=Languages.Valid((string)root.Attribute("preferredSubs"));
        Uuid=Guid.Parse((string)root.Attribute("uuid")).ToString();
        Network=(string)root.Attribute("net")??""; Client=(string)root.Attribute("client")??"";
        Items=root.Elements("file").Select(e=>{
            var t=new Track((string)e.Attribute("path")??e.Value,(string)e.Attribute("group")){ForceLive=(bool?)e.Attribute("live")??false,Sub=Caption.Load(e.Element("subtitle"))};
            t.Pretty=Options.Clean;
            t.Added=(long?)e.Attribute("added")??t.Stamp;
            t.Favorite=(bool?)e.Attribute("favorite")??false;
            if(t.Stamp==(long?)e.Attribute("modified")){
                t.Watched=(bool?)e.Attribute("watched")??false;t.Played=(long?)e.Attribute("played")??0;
                t.Resume=Math.Max(0,(double?)e.Attribute("resume")??0);
            }
            // Version 1.2 stored only explicit subtitle selections.
            t.ManualSub=(bool?)e.Attribute("manualSub")??t.Sub.Enabled;
            t.Scanned=!t.ManualSub&&AutoEnglish==true&&!t.Missing&&(long?)e.Attribute("scanned")==t.Stamp&&t.Sub.Ready;
            if(t.Scanned){
                t.SidecarStamp=(string)e.Attribute("sidecars")??"";
                if(t.SidecarStamp!=Sidecars.Stamp(sidecars.Find(t)))t.Scanned=false;
            }
            if(!t.ManualSub&&!t.Scanned)t.Sub=new Caption();
            if(!t.Music&&!t.Missing&&(long?)e.Attribute("audioStamp")==t.Stamp){
                t.SingleAudio=(bool?)e.Attribute("singleAudio")??false;
                t.ManualAudio=(bool?)e.Attribute("manualAudio")??false;
                t.AudioScanned=!t.ManualAudio&&AutoAudio==true;
                if(t.ManualAudio||t.AudioScanned){
                    t.AudioIndex=(int?)e.Attribute("audioIndex")??-1;
                    t.AudioLanguage=(string)e.Attribute("audioLanguage")??"";
                }
            }
            return t;
        }).ToList();
    }
}
internal class Converter {
    public const string Input=" -protocol_whitelist file -format_whitelist aac,aiff,asf,avi,flac,flv,matroska,webm,mov,mp4,m4a,3gp,3g2,mj2,mp3,mpeg,mpegts,mpegvideo,mxf,ogg,wav -i ";
    public static bool Available=FFmpeg()!=null;
    internal static string VideoEncoder(string encoder,bool hd,int target=0,int peak=0){
        string rate=hd?"-b:v 14500k -maxrate 22000k -bufsize 6000k":"-b:v 6500k -maxrate 9000k -bufsize 1835k";
        if(target>0)rate="-b:v "+target+"k -maxrate "+peak+"k -bufsize "+Math.Min(target,hd?6000:1835)+"k";
        if(encoder==null)return "-c:v mpeg2video -g 15 -bf 2 "+rate;
        return "-c:v "+encoder+" -profile:v high -level:v 4.1 -g 25 -bf 0 "+rate;
    }
    public static string Options(Track t,bool hd,string encoder=null,Preferences prefs=null,double observed=0){
        if(t.Music)return "-map 0:a:0 -vn -ac 2 -ar 44100 -c:a libmp3lame -b:a 256k -f mp3";
        int kbps=prefs==null?0:prefs.Rate(hd,observed);
        int peak=prefs==null?0:prefs.Peak(hd,kbps);
        string fps=prefs!=null&&prefs.Native&&t.Info!=null&&t.Info.Frame!=""?t.Info.Frame:"25";
        string scale=hd?"1920:1080":"1280:720";
        string vf="scale="+scale+":force_original_aspect_ratio=decrease:force_divisible_by=2,pad="+scale+":(ow-iw)/2:(oh-ih)/2,setsar=1,fps="+fps+",format=yuv420p";
        string map;
        if(t.Sub.Bitmap){
            map="-filter_complex \"[0:V:0]"+vf+"[base];[0:s:"+t.Sub.Index+"]scale="+scale+":flags=bilinear,format=yuva420p[bitmap];[base][bitmap]overlay=eof_action=pass:repeatlast=0[outv]\" -map \"[outv]\"";
        }else{
            if(t.Sub.Enabled){
                string at=t.Offset.ToString("0.###",CultureInfo.InvariantCulture);
                vf+=t.Offset==0?","+t.Sub.Filter():",setpts=PTS+"+at+"/TB,"+t.Sub.Filter()+",setpts=PTS-"+at+"/TB";
            }
            map="-map 0:V:0 -vf \""+vf+"\"";
        }
        string audio=t.AudioIndex<0?"0:a:0?":"0:a:"+t.AudioIndex.ToString(CultureInfo.InvariantCulture);
        // Keep the PS3 audio track identical for software and hardware encoding.
        if(encoder=="remux")map="-map 0:V:0";
        return map+" -map "+audio+" -dn "+(encoder=="remux"?"-c:v copy -bsf:v h264_mp4toannexb":VideoEncoder(encoder,hd,kbps,peak))+
            " -c:a ac3 -ac 2 -ar 48000 -b:a 192k "+(encoder==null?"-f vob":"-mpegts_flags +resend_headers -f mpegts");
    }
    public static string Folder(Track t){return t.Sub.Enabled&&!t.Sub.Bitmap?Caption.Cache:AppDomain.CurrentDomain.BaseDirectory;}
    public static string FFmpeg(){
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
        return File.Exists(exe)?exe:null;
    }
    public static void Copy(Track t,string dest,bool hd,CancellationToken cancel,Action<string> progress){
        string exe=FFmpeg();
        if(exe==null)throw new Exception(L.T("needFF"));
        if(!Library.Safe(t.FileName)||File.Exists(dest))throw new Exception(L.T("checkSource"));
        string tmp=Path.Combine(Path.GetDirectoryName(dest),"SkaffaCast-"+Guid.NewGuid().ToString("N")+".tmp");
        string options=Options(t,hd);
        var start=new ProcessStartInfo(exe,"-nostdin -hide_banner -loglevel error -nostats -progress pipe:1 -n -xerror"+Input+"\""+t.FileName+"\" "+options+" \""+tmp+"\""){
            WorkingDirectory=Folder(t),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        try{
            using(var p=new Process{StartInfo=start}){
                string error=null;
                p.ErrorDataReceived+=(s,a)=>{if(!String.IsNullOrEmpty(a.Data)&&error==null)error=a.Data;};
                p.OutputDataReceived+=(s,a)=>{if(a.Data!=null&&a.Data.StartsWith("out_time=")&&a.Data.Length>=17)progress(a.Data.Substring(9,8));};
                p.Start();p.BeginErrorReadLine();p.BeginOutputReadLine();
                using(Usage.Watch(p))
                using(cancel.Register(()=>{try{p.Kill();}catch{}}))p.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if(p.ExitCode!=0||!File.Exists(tmp)||new FileInfo(tmp).Length==0)throw new Exception(L.T("convertFail")+" "+error);
            }
            File.Move(tmp,dest);
        }finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
    }
}
}
