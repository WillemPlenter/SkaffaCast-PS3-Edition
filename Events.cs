using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace SkaffaCast {
internal partial class Server {
    class Subscriber {
        public IPAddress Address;
        public Uri Target;
        public string Sid,Path;
        public DateTime Until;
        public uint Sequence;
    }
    readonly Dictionary<string,Subscriber> subs=new Dictionary<string,Subscriber>();
    void Subscribe(NetworkStream stream,IPAddress ip,string path,string verb,Dictionary<string,string> h){
        Subscriber sub=null;
        string id=Value(h,"SID");
        bool initial=id=="";
        lock(subs){
            foreach(var key in subs.Where(x=>x.Value.Until<=DateTime.UtcNow).Select(x=>x.Key).ToList())subs.Remove(key);
            if(!initial&&subs.TryGetValue(id,out sub)&&sub.Address.Equals(ip)&&sub.Path==path){
                if(verb=="UNSUBSCRIBE"){subs.Remove(id);Reply(stream,200,"",true);return;}
            }else if(initial&&verb=="SUBSCRIBE"&&subs.Count<24){
                Uri cb;
                string value=Value(h,"CALLBACK").Trim('<','>');
                if(!Uri.TryCreate(value,UriKind.Absolute,out cb)||cb.Scheme!="http"||cb.Host!=ip.ToString()||cb.Port<1024||cb.Port==51923||cb.UserInfo!=""||cb.Fragment!=""){Reply(stream,412,"",true);return;}
                sub=new Subscriber{Sid="uuid:"+Guid.NewGuid(),Address=ip,Path=path,Target=cb};
                subs.Add(sub.Sid,sub);
            }else{Reply(stream,412,"",true);return;}
            sub.Until=DateTime.UtcNow.AddMinutes(30);
        }
        Headers(stream,200,"text/plain",0,"SID: "+sub.Sid+"\r\nTIMEOUT: Second-1800\r\n");
        if(initial)Task.Run(()=>Notify(sub));
    }
    void NotifyAll(){
        lock(subs)foreach(var sub in subs.Values.Where(v=>v.Path=="/event/content"&&v.Until>DateTime.UtcNow))Task.Run(()=>Notify(sub));
    }
    void Notify(Subscriber sub){
        lock(sub)try{
            if(stopped)return;
            XNamespace e="urn:schemas-upnp-org:event-1-0";
            var set=new XElement(e+"propertyset",new XAttribute(XNamespace.Xmlns+"e",e));
            if(sub.Path=="/event/content")set.Add(new XElement(e+"property",new XElement("SystemUpdateID",catalog.Version)));
            else foreach(var pair in new[]{new[]{"SourceProtocolInfo",Catalog.Sources},new[]{"SinkProtocolInfo",""},new[]{"CurrentConnectionIDs","0"}})
                set.Add(new XElement(e+"property",new XElement(pair[0],pair[1])));
            byte[] body=Encoding.UTF8.GetBytes(Catalog.Xml(set));
            using(var client=new TcpClient(new IPEndPoint(lan.Address,0))){
                client.SendTimeout=3000;
                if(!client.ConnectAsync(sub.Address,sub.Target.Port).Wait(2500)||stopped)return;
                using(var stream=client.GetStream()){
                    Write(stream,"NOTIFY "+sub.Target.PathAndQuery+" HTTP/1.1\r\nHOST: "+sub.Target.Authority+"\r\nCONTENT-TYPE: text/xml; charset=\"utf-8\"\r\nCONTENT-LENGTH: "+body.Length+"\r\nNT: upnp:event\r\nNTS: upnp:propchange\r\nSID: "+sub.Sid+"\r\nSEQ: "+(sub.Sequence++)+"\r\nConnection: close\r\n\r\n");
                    stream.Write(body,0,body.Length);
                }
            }
        }catch(Exception){}
    }
}
}
