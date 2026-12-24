using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Collections.Generic;

namespace SkaffaCast {
internal class Catalog {
    internal const string CD="urn:schemas-upnp-org:service:ContentDirectory:1", CM="urn:schemas-upnp-org:service:ConnectionManager:1", Device="urn:schemas-upnp-org:device:MediaServer:1";
    internal static readonly XNamespace D="urn:schemas-upnp-org:device-1-0", S="http://schemas.xmlsoap.org/soap/envelope/", P="urn:schemas-upnp-org:service-1-0", Didl="urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/", Dc="http://purl.org/dc/elements/1.1/", Up="urn:schemas-upnp-org:metadata-1-0/upnp/", Dlna="urn:schemas-dlna-org:device-1-0";
    internal static readonly string Sources=String.Join(",",Library.Mimes.Values.Distinct().Select(m=>"http-get:*:"+m+":*"));
    internal readonly Dictionary<string,Track> Tracks=new Dictionary<string,Track>();
    class Node {
        public string Id,Parent,Title;
        public List<Node> Children=new List<Node>();
        public Track File;
    }
    readonly Dictionary<string,Node> nodes=new Dictionary<string,Node>();
    internal readonly uint Version;
    readonly string host;
    Node Insert(string id,string parent,string title,Track t){
        Node n;
        if(!nodes.TryGetValue(id,out n)){
            n=new Node{Id=id,Parent=parent,Title=title,File=t};
            nodes.Add(id,n);
            if(parent!="-1")nodes[parent].Children.Add(n);
        }
        return n;
    }
    internal Catalog(IEnumerable<Track> tracks,string url,uint version){
        Version=version;host=url;
        Insert("0","-1","SkaffaCast",null);
        Insert("1","0",L.T("music"),null); Insert("2","0",L.T("movies"),null);
        foreach(var t in tracks.Where(x=>x.Shareable).Select(x=>x.Snapshot())){
            string parent=t.Music?"1":"2";
            foreach(string part in t.Group.Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries))
                parent=Insert("d"+Library.Key(parent+"/"+part),parent,part,null).Id;
            Insert(t.Id,parent,t.Title,t); Tracks[t.Id]=t;
        }
        foreach(var n in nodes.Values.Where(x=>x.Children.Count>1&&x.Id!="0"))
            n.Children=n.Children.OrderBy(x=>x.File!=null).ThenBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    internal static string Xml(XElement root){return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n"+root.ToString(SaveOptions.DisableFormatting);}
    static XElement Service(string name,string urn,string path){
        return new XElement(D+"service",new XElement(D+"serviceType",urn),new XElement(D+"serviceId","urn:upnp-org:serviceId:"+name),
            new XElement(D+"SCPDURL","/"+path+".xml"),new XElement(D+"controlURL","/control/"+path),new XElement(D+"eventSubURL","/event/"+path));
    }
    static XElement Spec(XNamespace ns){return new XElement(ns+"specVersion",new XElement(ns+"major",1),new XElement(ns+"minor",0));}
    internal const string IconPath="/icon-ps3-edition-161.png";
    internal string Description(string uuid){
        return Xml(new XElement(D+"root",new XAttribute(XNamespace.Xmlns+"dlna",Dlna),Spec(D),new XElement(D+"URLBase",host),
            new XElement(D+"device",new XElement(D+"deviceType",Device),new XElement(D+"friendlyName","SkaffaCast PS3 Edition"),
                new XElement(D+"manufacturer","SkaffaWilly"),new XElement(D+"modelDescription","DLNA Media Server"),
                new XElement(D+"modelName","SkaffaCast PS3 Edition"),new XElement(D+"modelNumber","1.6.1"),new XElement(D+"serialNumber",uuid),
                new XElement(D+"UDN","uuid:"+uuid),new XElement(Dlna+"X_DLNADOC","DMS-1.50"),
                new XElement(D+"iconList",new XElement(D+"icon",new XElement(D+"mimetype","image/png"),new XElement(D+"width",120),new XElement(D+"height",120),new XElement(D+"depth",32),new XElement(D+"url",IconPath))),
                new XElement(D+"serviceList",Service("ContentDirectory",CD,"content"),Service("ConnectionManager",CM,"connection")))));
    }
    static XElement ActionSpec(string name,string ins,string outs){
        var list=new XElement(P+"argumentList");
        foreach(var pair in new[]{new[]{ins,"in"},new[]{outs,"out"}})
            foreach(string a in pair[0].Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)){
                var bits=a.Split('=');
                list.Add(new XElement(P+"argument",new XElement(P+"name",bits[0]),new XElement(P+"direction",pair[1]),new XElement(P+"relatedStateVariable",bits[1])));
            }
        return new XElement(P+"action",new XElement(P+"name",name),list);
    }
    internal static string Scpd(bool dir){
        var actions=new XElement(P+"actionList");var table=new XElement(P+"serviceStateTable");
        string vars;
        if(dir){
            actions.Add(ActionSpec("Browse","ObjectID=A_ARG_TYPE_ObjectID BrowseFlag=A_ARG_TYPE_BrowseFlag Filter=A_ARG_TYPE_Filter StartingIndex=A_ARG_TYPE_Index RequestedCount=A_ARG_TYPE_Count SortCriteria=A_ARG_TYPE_SortCriteria","Result=A_ARG_TYPE_Result NumberReturned=A_ARG_TYPE_Count TotalMatches=A_ARG_TYPE_Count UpdateID=A_ARG_TYPE_UpdateID"),
                ActionSpec("GetSearchCapabilities","","SearchCaps=SearchCapabilities"),ActionSpec("GetSortCapabilities","","SortCaps=SortCapabilities"),ActionSpec("GetSystemUpdateID","","Id=SystemUpdateID"));
            vars="A_ARG_TYPE_ObjectID A_ARG_TYPE_BrowseFlag A_ARG_TYPE_Filter A_ARG_TYPE_Index:ui4 A_ARG_TYPE_Count:ui4 A_ARG_TYPE_SortCriteria A_ARG_TYPE_Result A_ARG_TYPE_UpdateID:ui4 SearchCapabilities SortCapabilities *SystemUpdateID:ui4";
        }else{
            actions.Add(ActionSpec("GetProtocolInfo","","Source=SourceProtocolInfo Sink=SinkProtocolInfo"),ActionSpec("GetCurrentConnectionIDs","","ConnectionIDs=CurrentConnectionIDs"),ActionSpec("GetCurrentConnectionInfo","ConnectionID=A_ARG_TYPE_ConnectionID","RcsID=A_ARG_TYPE_RcsID AVTransportID=A_ARG_TYPE_AVTransportID ProtocolInfo=A_ARG_TYPE_ProtocolInfo PeerConnectionManager=A_ARG_TYPE_ConnectionManager PeerConnectionID=A_ARG_TYPE_ConnectionID Direction=A_ARG_TYPE_Direction Status=A_ARG_TYPE_ConnectionStatus"));
            vars="*SourceProtocolInfo *SinkProtocolInfo *CurrentConnectionIDs A_ARG_TYPE_ConnectionID:i4 A_ARG_TYPE_RcsID:i4 A_ARG_TYPE_AVTransportID:i4 A_ARG_TYPE_ProtocolInfo A_ARG_TYPE_ConnectionManager A_ARG_TYPE_Direction A_ARG_TYPE_ConnectionStatus";
        }
        foreach(string v in vars.Split(' ')){
            string[] bits=v.TrimStart('*').Split(':');
            var state=new XElement(P+"stateVariable",new XAttribute("sendEvents",v.StartsWith("*")?"yes":"no"),new XElement(P+"name",bits[0]),new XElement(P+"dataType",bits.Length>1?bits[1]:"string"));
            string options=bits[0].EndsWith("_BrowseFlag")?"BrowseMetadata BrowseDirectChildren":bits[0].EndsWith("_Direction")?"Input Output":bits[0].EndsWith("_ConnectionStatus")?"OK ContentFormatMismatch InsufficientBandwidth UnreliableChannel Unknown":"";
            if(options!="")state.Add(new XElement(P+"allowedValueList",options.Split(' ').Select(x=>new XElement(P+"allowedValue",x))));
            table.Add(state);
        }
        return Xml(new XElement(P+"scpd",Spec(P),actions,table));
    }
    XElement Describe(Node n){
        bool dir=n.File==null;
        var x=new XElement(Didl+(dir?"container":"item"),new XAttribute("id",n.Id),new XAttribute("parentID",n.Parent),new XAttribute("restricted","1"));
        if(dir)x.Add(new XAttribute("childCount",n.Children.Count),new XAttribute("searchable","0"));
        x.Add(new XElement(Dc+"title",n.Title),new XElement(Up+"class",dir?"object.container.storageFolder":n.File.Music?"object.item.audioItem.musicTrack":"object.item.videoItem"));
        if(!dir){
            var t=n.File;
            x.Add(new XElement(Didl+"res",new XAttribute("protocolInfo","http-get:*:"+t.Mime+":"+t.Features),t.Direct?new XAttribute("size",t.Bytes):null,host+"media/"+t.Id+t.OutExt));
        }
        return x;
    }
    static string Arg(XElement x,string name){return (string)x.Elements().FirstOrDefault(e=>e.Name.LocalName==name)??"";}
    static string Envelope(XElement x){
        return Xml(new XElement(S+"Envelope",new XAttribute(XNamespace.Xmlns+"s",S),new XAttribute(S+"encodingStyle","http://schemas.xmlsoap.org/soap/encoding/"),new XElement(S+"Body",x)));
    }
    static string Fault(int code,string message){
        XNamespace err="urn:schemas-upnp-org:control-1-0";
        return Envelope(new XElement(S+"Fault",new XElement("faultcode","s:Client"),new XElement("faultstring","UPnPError"),new XElement("detail",new XElement(err+"UPnPError",new XElement(err+"errorCode",code),new XElement(err+"errorDescription",message)))));
    }
    internal string Soap(bool dir,string body,out int status){
        status=500;
        XNamespace ns=dir?CD:CM;
        XElement action;
        try{
            using(var reader=XmlReader.Create(new StringReader(body),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=65536})){
                action=XElement.Load(reader).Element(S+"Body").Elements().First();
            }
        }catch{return Fault(402,"Invalid Args");}
        string op=action.Name.LocalName;
        var r=new XElement(ns+(op+"Response"),new XAttribute(XNamespace.Xmlns+"u",ns));
        if(dir&&op=="Browse"){
            Node n; if(!nodes.TryGetValue(Arg(action,"ObjectID"),out n))return Fault(701,"No Such Object");
            bool meta=Arg(action,"BrowseFlag")=="BrowseMetadata";
            if(!meta&&Arg(action,"BrowseFlag")!="BrowseDirectChildren")return Fault(402,"Invalid Args");
            uint start,count;
            if(!UInt32.TryParse(Arg(action,"StartingIndex"),out start)||!UInt32.TryParse(Arg(action,"RequestedCount"),out count))return Fault(402,"Invalid Args");
            var list=meta?new List<Node>{n}:n.Children;
            IEnumerable<Node> page=list;
            if(Arg(action,"SortCriteria")=="-dc:title")page=page.OrderByDescending(x=>x.Title);
            if(!meta)page=page.Skip((int)Math.Min(Int32.MaxValue,start)).Take(count==0?Int32.MaxValue:(int)Math.Min(Int32.MaxValue,count));
            var items=new XElement(Didl+"DIDL-Lite",new XAttribute(XNamespace.Xmlns+"dc",Dc),new XAttribute(XNamespace.Xmlns+"upnp",Up),page.Select(Describe));
            r.Add(new XElement("Result",items.ToString(SaveOptions.DisableFormatting)),new XElement("NumberReturned",items.Elements().Count()),new XElement("TotalMatches",list.Count),new XElement("UpdateID",Version));
        }else if(dir&&op=="GetSearchCapabilities")r.Add(new XElement("SearchCaps",""));
        else if(dir&&op=="GetSortCapabilities")r.Add(new XElement("SortCaps","dc:title"));
        else if(dir&&op=="GetSystemUpdateID")r.Add(new XElement("Id",Version));
        else if(!dir&&op=="GetProtocolInfo")r.Add(new XElement("Source",Sources),new XElement("Sink",""));
        else if(!dir&&op=="GetCurrentConnectionIDs")r.Add(new XElement("ConnectionIDs","0"));
        else if(!dir&&op=="GetCurrentConnectionInfo")r.Add(new XElement("RcsID",-1),new XElement("AVTransportID",-1),new XElement("ProtocolInfo","http-get:*:*:*"),new XElement("PeerConnectionManager",""),new XElement("PeerConnectionID",-1),new XElement("Direction","Output"),new XElement("Status","OK"));
        else return Fault(401,"Invalid Action");
        status=200;
        return Envelope(r);
    }
}
}
