using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Diagnostics;

namespace SkaffaCast {
internal static class TimeSeek {
    internal static string Seconds(double value){return value.ToString("0.000",CultureInfo.InvariantCulture);}
    static bool Time(string text,out double v){
        v=0;
        var parts=text.Trim().Split(':');
        if(parts.Length!=1&&parts.Length!=3)return false;
        for(int i=0;i<parts.Length;i++){
            string part=parts[i];double n;
            if(!Regex.IsMatch(part,i<parts.Length-1?@"^[0-9]{1,6}$":@"^[0-9]{1,8}(?:\.[0-9]{1,9})?$")||
                !Double.TryParse(part,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)||i>0&&n>=60)return false;
            v=v*60+n;
        }
        return v<36000000;
    }
    // Normal play time is relative to the selected DLNA item, including resume and chapter entries.
    internal static bool Apply(Track item,string request,out string reply){
        double duration=Math.Max(0,item.Info.Duration-item.Offset),from=0,to=duration;
        reply="";
        if(request!=""){
            var match=Regex.Match(request,@"^\s*npt\s*=\s*([0-9:.]+)\s*-\s*([0-9:.]*)\s*(?:/\s*(?:[0-9:.]+|\*))?\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(!match.Success||!Time(match.Groups[1].Value,out from)||duration>0&&from>=duration)return false;
            string tail=match.Groups[2].Value;
            if(tail.Length>0){
                if(!Time(tail,out to)||to<=from)return false;
                if(duration>0)to=Math.Min(to,duration);
                if(duration<=0||to<duration)item.Limit=to-from;
            }
        }
        string total=duration>0?Seconds(duration):"*";
        reply="TimeSeekRange.dlna.org: npt="+Seconds(from)+"-"+(to>0?Seconds(to):"")+"/"+total+"\r\n";
        if(duration>0)reply+="availableSeekRange.dlna.org: 1 npt=0.000-"+total+"\r\n";
        item.Offset+=from;item.Seeked=from>0;
        return true;
    }
}
internal partial class Server {
    sealed class Playback {
        internal NetworkStream Output;
        internal Process Process;
        internal volatile bool Replaced;
    }
    readonly Dictionary<string,Playback> playing=new Dictionary<string,Playback>();
    void StartPlayback(NetworkStream s,IPAddress ip,Track item,string extra,bool timeRequested){
        var key=ip+"|"+(item.OriginalId??item.Id);
        var current=new Playback{Output=s};
        lock(gate){
            if(stopped)return;
            Playback old;
            if(timeRequested&&playing.TryGetValue(key,out old)){
                // A seek can arrive while a paused socket still occupies the GPU.
                old.Replaced=true;item.Seeked=true;
                try{old.Output.Close();}catch(IOException){}
                if(old.Process!=null){
                    encoders.Remove(old.Process);
                    try{old.Process.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                }
            }
            playing[key]=current;
        }
        try{Live(s,ip,item,extra,current);}
        finally{
            lock(gate){
                Playback last;
                if(playing.TryGetValue(key,out last)&&last==current)playing.Remove(key);
            }
        }
    }
}
}
