using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Collections.Generic;

namespace SkaffaCast {
internal partial class Server {
    internal Action<string,bool> Control;
    internal readonly string PairCode=Pair();
    static string Pair(){
        var data=new byte[8];
        using(var random=RandomNumberGenerator.Create())random.GetBytes(data);
        return BitConverter.ToString(data).Replace("-","");
    }
    static string Escape(string value){return WebUtility.HtmlEncode(value);}
    void ServeArt(Catalog cat,string path,Stream s,bool head){
        Track t;
        if(!Options.Covers||!path.EndsWith(".jpg",StringComparison.Ordinal)||path.Length!=42||
            !cat.Tracks.TryGetValue(path.Substring(5,33),out t)||t.Art==null||!File.Exists(t.Art)||!Library.Safe(t.Art)||
            !t.Art.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase)||new FileInfo(t.Art).Length>1048576){
            Reply(s,404,"",head);return;
        }
        byte[] bytes=File.ReadAllBytes(t.Art);
        Headers(s,200,"image/jpeg",bytes.Length,"Cache-Control: private, max-age=600\r\n");
        if(!head)s.Write(bytes,0,bytes.Length);
    }
    // Opt-in mobile companion on the same restricted listener. No files, paths or arbitrary commands.
    void Remote(NetworkStream s,string verb,Dictionary<string,string> h){
        string origin=Host.TrimEnd('/');
        if(!String.Equals(Value(h,"Host"),new Uri(Host).Authority,StringComparison.OrdinalIgnoreCase)||
            (h.ContainsKey("Origin")&&Value(h,"Origin")!=origin)||verb!="GET"&&verb!="POST"){Reply(s,400,"",true);return;}
        string css="body{font:16px system-ui;color:#f5f6fb;background:#10141e;margin:24px auto;padding:0 16px;max-width:740px}h1{font-size:24px}b,small{color:#61e7fa}button,input{font:inherit;padding:10px;border:none;border-radius:8px;background:#283347;color:white}button{cursor:pointer}form{margin:12px 0}article{display:flex;align-items:center;gap:8px;border-top:1px solid #354359;padding:12px 0}span{flex:1;overflow-wrap:anywhere}input{width:60%}";
        var html=new StringBuilder("<!doctype html><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>SkaffaCast</title><style>"+css+"</style><h1>SkaffaCast <small>PS3 Edition</small></h1><form action='/remote' method='post'>");
        var fields=new Dictionary<string,string>();
        if(verb=="POST"){
            int count;
            if(!Value(h,"Content-Type").StartsWith("application/x-www-form-urlencoded",StringComparison.OrdinalIgnoreCase)||
               !Int32.TryParse(Value(h,"Content-Length"),out count)||count<1||count>512){Reply(s,400,"",true);return;}
            var bytes=new byte[count];int pos=0;
            while(pos<count){int n=s.Read(bytes,pos,count-pos);if(n==0)return;pos+=n;}
            foreach(var pair in Encoding.UTF8.GetString(bytes).Split('&')){
                int at=pair.IndexOf('=');if(at>0)fields[pair.Substring(0,at)]=WebUtility.UrlDecode(pair.Substring(at+1));
            }
        }
        if(verb=="GET"&&Value(h,"Cookie").Split(';').Any(v=>v.Trim()=="sc="+PairCode))fields["pin"]=PairCode;
        if(!String.Equals(Value(fields,"pin").Trim(),PairCode,StringComparison.OrdinalIgnoreCase)){
            html.Append("<p>"+Escape(L.T("pair"))+"</p><input type=password name=pin autocomplete=off required maxlength=16> <button>OK</button>");
        }else{
            string action=Value(fields,"cmd");
            var list=catalog.Originals;
            if(action.Length==34&&(action[0]=='f'||action[0]=='w')&&Control!=null&&
               list.Any(t=>t.Id==action.Substring(1)&&(action[0]=='f'||Options.History&&!t.Music))){
                Control(action.Substring(1),action[0]=='f');
                // Avoid repeating a toggle when the user reloads the result.
                Write(s,"HTTP/1.1 303 See Other\r\nLocation: /remote\r\nConnection: close\r\nContent-Length: 0\r\nCache-Control: no-store\r\nSet-Cookie: sc="+PairCode+"; Path=/remote; SameSite=Strict; HttpOnly\r\n\r\n");
                return;
            }
            foreach(var t in Meter.Active)html.Append("<p><b>"+Escape(L.T("streaming"))+"</b> · "+Escape(t.Title)+" ≈ "+MediaInfo.Clock(t.Position)+" / "+MediaInfo.Clock(t.Duration)+"</p>");
            string query=Value(fields,"q");
            html.Append("<input type=hidden name=pin value='"+PairCode+"'><input name=q value='"+Escape(query)+"' placeholder='"+Escape(L.T("find"))+"'> <button>↻</button>");
            foreach(var t in list.Where(t=>t.DisplayTitle.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)){
                html.Append("<article><span>"+Escape(t.DisplayTitle)+"</span><button aria-label='"+Escape(L.T("favorites"))+"' name=cmd value=f"+t.Id+">"+(t.Favorite?"★":"☆")+"</button>");
                if(Options.History&&!t.Music)html.Append("<button aria-label='"+Escape(L.T("watched"))+"' name=cmd value=w"+t.Id+">"+(t.Watched?"☑":"☐")+"</button>");
                html.Append("</article>");
            }
        }
        var body=Encoding.UTF8.GetBytes(html.Append("</form>").ToString());
        Headers(s,200,"text/html; charset=utf-8",body.Length,"Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; form-action 'self'\r\n");
        s.Write(body,0,body.Length);
    }
}
}
