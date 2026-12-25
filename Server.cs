using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Xml.Linq;
using System.Globalization;
using System.Threading.Tasks;

namespace SkaffaCast {
internal class Lan:System.ComponentModel.INotifyPropertyChanged {
    public IPAddress Address,Mask;
    public string Name;
    public bool Gateway;
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    bool reveal;
    internal bool Reveal {
        get{return reveal;}
        set{
            if(value==reveal)return;
            reveal=value;var h=PropertyChanged;
            if(h!=null)h(this,new System.ComponentModel.PropertyChangedEventArgs("Label"));
        }
    }
    public string Label {get{return Name+"   ·   "+(Reveal?Address.ToString():L.T("hiddenIp"));}}
    public override string ToString(){return Label;}
    static bool Private(IPAddress a){
        if(a.AddressFamily!=AddressFamily.InterNetwork)return false;
        byte[] b=a.GetAddressBytes();
        return b[0]==10||(b[0]==192&&b[1]==168)||(b[0]==172&&b[1]>=16&&b[1]<=31);
    }
    public bool Local(IPAddress a){
        if(a.AddressFamily!=AddressFamily.InterNetwork)return false;
        if(IPAddress.IsLoopback(Address))return IPAddress.IsLoopback(a);
        if(!Private(a))return false;
        var x=a.GetAddressBytes();var y=Address.GetAddressBytes();var m=Mask.GetAddressBytes();
        for(int i=0;i<4;i++)if((x[i]&m[i])!=(y[i]&m[i]))return false;
        return true;
    }
    public static List<Lan> List(){
        var result=new List<Lan>();
        foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
            if(n.OperationalStatus!=OperationalStatus.Up||!n.SupportsMulticast||n.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
            try{
                var p=n.GetIPProperties();
                foreach(var u in p.UnicastAddresses.Where(x=>Private(x.Address)&&x.IPv4Mask!=null))
                    result.Add(new Lan{Address=u.Address,Mask=u.IPv4Mask,Name=n.Name,Gateway=p.GatewayAddresses.Any(g=>Private(g.Address))});
            }catch(NetworkInformationException){}
        }
        return result.OrderByDescending(x=>x.Gateway).ToList();
    }
}
internal partial class Server : IDisposable {
    const string Agent="Windows/10.0 UPnP/1.0 SkaffaCast/2.0.0 DLNADOC/1.50";
    internal Preferences Options=new Preferences();
    readonly SemaphoreSlim prefetch=new SemaphoreSlim(2);
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,Lazy<MediaInfo>> probes=new System.Collections.Concurrent.ConcurrentDictionary<string,Lazy<MediaInfo>>();
    readonly CancellationTokenSource ending=new CancellationTokenSource();
    internal Traffic Meter=new Traffic();
    readonly Lan lan;
    readonly IPAddress only;
    readonly string uuid;
    readonly bool hd,test;
    public string Host;
    readonly Action<string> note;
    readonly byte[] icon;
    volatile Catalog catalog;
    readonly object gate=new object();
    readonly HashSet<TcpClient> clients=new HashSet<TcpClient>();
    readonly HashSet<Process> encoders=new HashSet<Process>();
    TcpListener http;
    UdpClient discover,sender;
    Timer timer;
    volatile bool stopped;
    uint version=(uint)(DateTime.UtcNow.Ticks/TimeSpan.TicksPerSecond);
    static readonly IPAddress Group=IPAddress.Parse("239.255.255.250");
    readonly string[] targets;
    public int SearchPort;
    public Server(Lan network,IPAddress ps3,string id,bool high,byte[] logo,Action<string> log){
        lan=network;only=ps3;uuid=id;hd=high;icon=logo;note=log;
        test=IPAddress.IsLoopback(lan.Address);
        targets=new[]{"upnp:rootdevice","uuid:"+uuid,Catalog.Device,Catalog.CD,Catalog.CM};
    }
    public void Start(IEnumerable<Track> files){
        try{
            http=new TcpListener(lan.Address,test?0:51923);
            http.Start(24);
            Host="http://"+lan.Address+":"+((IPEndPoint)http.LocalEndpoint).Port+"/";
            catalog=new Catalog(files,Host,version,Options);
            discover=new UdpClient(AddressFamily.InterNetwork);
            discover.ExclusiveAddressUse=false;
            discover.Client.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
            discover.Client.Bind(new IPEndPoint(IPAddress.Any,test?0:1900));
            SearchPort=((IPEndPoint)discover.Client.LocalEndPoint).Port;
            sender=new UdpClient(new IPEndPoint(lan.Address,0));
            discover.JoinMulticastGroup(Group,lan.Address);
            sender.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,lan.Address.GetAddressBytes());
            sender.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastTimeToLive,2);
            Task.Run((Action)Accept);Task.Run((Action)Listen);
            if(!test){
                Announce(true);
                timer=new Timer(x=>{if(!stopped)Announce(true);},null,1800,60000);
            }
        }catch{Dispose();throw;}
    }
    public void Refresh(IEnumerable<Track> files){
        catalog=new Catalog(files,Host,++version,Options);
        NotifyAll();
    }
    bool Allowed(IPAddress ip){return lan.Local(ip)&&(only==null||only.Equals(ip));}
    string Usn(string target){return "uuid:"+uuid+(target.StartsWith("uuid:")?"":"::"+target);}
    void Send(string msg,IPEndPoint to){
        try{byte[] data=Encoding.ASCII.GetBytes(msg);lock(sender)sender.Send(data,data.Length,to);}catch(SocketException){}catch(ObjectDisposedException){}
    }
    void Announce(bool alive){
        if(test||sender==null)return;
        foreach(var t in targets){
            if(alive&&stopped)return;
            Send("NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nNT: "+t+"\r\nNTS: ssdp:"+(alive?"alive":"byebye")+"\r\nUSN: "+Usn(t)+"\r\n"+
                (alive?"CACHE-CONTROL: max-age=1800\r\nLOCATION: "+Host+"device.xml\r\nSERVER: "+Agent+"\r\n":"")+"\r\n",new IPEndPoint(Group,1900));
        }
    }
    void Listen(){
        while(!stopped)try{
            IPEndPoint remote=null;
            var bytes=discover.Receive(ref remote);
            if(!Allowed(remote.Address)||bytes.Length>8192||remote.Port<1024)continue;
            string msg=Encoding.ASCII.GetString(bytes);
            if(!msg.StartsWith("M-SEARCH * HTTP/1.1",StringComparison.OrdinalIgnoreCase)||msg.IndexOf("ssdp:discover",StringComparison.OrdinalIgnoreCase)<0)continue;
            string st=msg.Split('\n').FirstOrDefault(x=>x.StartsWith("ST:",StringComparison.OrdinalIgnoreCase));
            if(st==null)continue;st=st.Substring(3).Trim();
            foreach(string t in targets.Where(x=>x.Equals(st,StringComparison.OrdinalIgnoreCase)||st=="ssdp:all"))
                Send("HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=1800\r\nDATE: "+DateTime.UtcNow.ToString("R")+"\r\nEXT:\r\nLOCATION: "+Host+"device.xml\r\nSERVER: "+Agent+"\r\nST: "+t+"\r\nUSN: "+Usn(t)+"\r\n\r\n",remote);
        }catch(ObjectDisposedException){break;}catch(SocketException){if(!stopped)Thread.Sleep(200);}
    }
    void Accept(){
        while(!stopped)try{
            TcpClient c=http.AcceptTcpClient();
            var ip=((IPEndPoint)c.Client.RemoteEndPoint).Address;
            lock(gate){
                if(stopped||clients.Count>=32||!Allowed(ip)){c.Close();continue;}
                clients.Add(c);
            }
            Task.Run(()=>{try{c.ReceiveTimeout=10000;c.SendTimeout=45000;c.NoDelay=true;Handle(c.GetStream(),ip);}
                catch(IOException){}catch(ObjectDisposedException){}catch(SocketException){}catch(Exception e){if(!stopped)note(L.T("networkError")+" • "+e.Message);}
                finally{lock(gate)clients.Remove(c);c.Close();}});
        }catch(ObjectDisposedException){break;}catch(SocketException){if(!stopped)Thread.Sleep(150);}catch(InvalidOperationException){break;}
    }
    public void Dispose(){
        if(stopped)return;
        stopped=true;ending.Cancel();if(timer!=null)timer.Dispose();
        Announce(false);
        if(discover!=null)discover.Close();if(sender!=null)sender.Close();if(http!=null)http.Stop();
        lock(gate){
            foreach(var c in clients)c.Close();
            foreach(var p in encoders)try{p.Kill();}catch{}
        }
    }
    static void Write(Stream s,string text){byte[] b=Encoding.ASCII.GetBytes(text);s.Write(b,0,b.Length);}
    static void Headers(Stream s,int code,string type,long size,string extra){
        string status=code==200?"OK":code==206?"Partial Content":code==400?"Bad Request":code==404?"Not Found":code==416?"Range Not Satisfiable":code==412?"Precondition Failed":code==503?"Service Unavailable":"Internal Server Error";
        Write(s,"HTTP/1.1 "+code+" "+status+"\r\nServer: "+Agent+"\r\nDate: "+DateTime.UtcNow.ToString("R")+"\r\nConnection: close\r\nContent-Type: "+type+"\r\n"+(size<0?"":"Content-Length: "+size+"\r\n")+extra+"\r\n");
    }
    static void Reply(Stream s,int code,string xml,bool head){
        var b=Encoding.UTF8.GetBytes(xml);
        Headers(s,code,"text/xml; charset=\"utf-8\"",b.Length,"EXT:\r\n");
        if(!head&&b.Length>0)s.Write(b,0,b.Length);
    }
    static string Value(Dictionary<string,string> h,string k){string v;return h.TryGetValue(k,out v)?v:"";}
    void Handle(NetworkStream s,IPAddress ip){
        var data=new byte[16384];int n=0;
        while(n<data.Length){
            int b=s.ReadByte();if(b==-1)return;data[n++]=(byte)b;
            if(n>=4&&data[n-4]==13&&data[n-3]==10&&data[n-2]==13&&data[n-1]==10)break;
        }
        if(n==data.Length)return;
        var lines=Encoding.ASCII.GetString(data,0,n).Split('\n');var req=lines[0].Trim().Split(' ');
        if(req.Length!=3)return;
        var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in lines.Skip(1)){int k=line.IndexOf(':');if(k>0)h[line.Substring(0,k).Trim()]=line.Substring(k+1).Trim();}
        string path=req[1].Split('?')[0];string verb=req[0];
        bool head=verb=="HEAD";var cat=catalog;
        if(path=="/remote"&&Options.Remote){Remote(s,verb,h);return;}
        if(verb=="GET"||head){
            if(path.StartsWith("/art/",StringComparison.Ordinal)){ServeArt(cat,path,s,head);return;}
            if(path=="/device.xml")Reply(s,200,cat.Description(uuid),head);
            else if(path=="/content.xml"||path=="/connection.xml")Reply(s,200,Catalog.Scpd(path=="/content.xml"),head);
            else if(path==Catalog.IconPath||path=="/icon-ps3-edition.png"||path=="/icon.png"){Headers(s,200,"image/png",icon.Length,"");if(!head)s.Write(icon,0,icon.Length);}
            else if(path.StartsWith("/media/",StringComparison.Ordinal)){
                Track t;
                if(!cat.Tracks.TryGetValue(path.Substring(7).Split('.')[0],out t)||path!="/media/"+t.Id+t.OutExt){Reply(s,404,"",head);return;}
                Media(s,ip,t.Snapshot(),head,Value(h,"Range"),Value(h,"TimeSeekRange.dlna.org"));
            }else Reply(s,404,"",head);
        }else if(verb=="POST"&&(path=="/control/content"||path=="/control/connection")){
            int len;
            if(!Int32.TryParse(Value(h,"Content-Length"),out len)||len<=0||len>65536){Reply(s,400,"",true);return;}
            if(Value(h,"Expect").ToLowerInvariant()=="100-continue")Write(s,"HTTP/1.1 100 Continue\r\n\r\n");
            var body=new byte[len];int pos=0;
            while(pos<len){int r=s.Read(body,pos,len-pos);if(r==0)return;pos+=r;}
            int code;
            string response=cat.Soap(path=="/control/content",Encoding.UTF8.GetString(body).TrimStart('\uFEFF'),out code);
            Reply(s,code,response,false);
            if(path=="/control/content"&&code==200)note(L.F("opened",ip));
        }else if((verb=="SUBSCRIBE"||verb=="UNSUBSCRIBE")&&(path=="/event/content"||path=="/event/connection"))Subscribe(s,ip,path,verb,h);
        else Reply(s,404,"",head);
    }
    static bool ParseRange(string range,long total,out long start,out long end){
        start=0;end=total-1;
        if(!range.StartsWith("bytes=",StringComparison.OrdinalIgnoreCase))return false;
        var r=range.Substring(6).Trim().Split('-');if(r.Length!=2)return false;
        if(r[0]==""){
            long amount;if(!long.TryParse(r[1],out amount)||amount<1)return false;
            start=Math.Max(0,total-amount);return true;
        }
        if(!long.TryParse(r[0],out start)||start<0||start>=total)return false;
        if(r[1]!=""&&!long.TryParse(r[1],out end))return false;
        end=Math.Min(end,total-1);return end>=start;
    }
    void Media(NetworkStream s,IPAddress ip,Track t,bool head,string range,string timeRange){
        try{
            var f=new FileInfo(t.FileName);
            if(!f.Exists||f.Length!=t.Bytes||f.LastWriteTimeUtc.Ticks!=t.Stamp||!Library.Safe(t.FileName)){Reply(s,404,"",true);return;}
        }catch{Reply(s,404,"",true);return;}
        string extra="transferMode.dlna.org: Streaming\r\ncontentFeatures.dlna.org: "+t.Features+"\r\n";
        if(!head)s.WriteTimeout=30*60*1000; // A paused renderer can leave its TCP window closed.
        if((!head||!t.Direct)&&t.Info==null){
            string key=(t.OriginalId??t.Id)+":"+t.Stamp;
            t.Info=probes.GetOrAdd(key,k=>new Lazy<MediaInfo>(()=>MediaInfo.Probe(t,ending.Token))).Value;
        }
        if(!t.Direct){
            string times;
            if(!TimeSeek.Apply(t,timeRange,out times)){Headers(s,416,t.Mime,0,extra);return;}
            extra+="Accept-Ranges: none\r\n"+times;
            if(head){Headers(s,200,t.Mime,-1,extra);return;}
            if(t.Sub.Enabled&&!t.Sub.Ready){
                try{t.Sub=t.Sub.Clone();t.Sub.Prepare(t,ending.Token);}
                catch(Exception){Reply(s,503,"",true);note(L.T("reselect"));return;}
            }
            StartPlayback(s,ip,t,extra,timeRange!="");return;
        }
        long start=0,end=t.Bytes-1;
        if(range!=""&&!ParseRange(range,t.Bytes,out start,out end)){Headers(s,416,t.Mime,0,"Content-Range: bytes */"+t.Bytes+"\r\n");return;}
        extra+="Accept-Ranges: bytes\r\n";
        if(range!="")extra+="Content-Range: bytes "+start+"-"+end+"/"+t.Bytes+"\r\n";
        long left=end-start+1;
        using(var file=new FileStream(t.FileName,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan)){
            Headers(s,range==""?200:206,t.Mime,left,extra);
            if(head)return;
            note(L.F("stream",ip)+"   •   "+t.Title);
            file.Position=start;var buf=new byte[131072];
            using(var transfer=Meter.Begin(t,ip))
            {
            transfer.BeginAt=t.Info.Duration*start/t.Bytes;
            if(start==0&&Options.Buffer>0&&!t.Music&&t.Info.Duration>0&&left>buf.Length&&prefetch.Wait(0)){
                try{
                transfer.Start();transfer.Filling=true;transfer.Goal=Options.Buffer;
                long bytes=Math.Min(160L*1024*1024,Math.Min(left,(long)(Options.Buffer*t.Bytes/t.Info.Duration)));
                var chunks=new List<byte[]>();
                while(bytes>0&&!stopped){
                    var part=new byte[(int)Math.Min(bytes,buf.Length)];
                    int n=file.Read(part,0,part.Length);if(n==0)break;
                    if(n!=part.Length)Array.Resize(ref part,n);
                    chunks.Add(part);bytes-=n;left-=n;transfer.Buffered+=n*t.Info.Duration/t.Bytes;
                }
                transfer.Filling=false;
                foreach(var part in chunks){if(stopped)return;transfer.Send(s,part,part.Length);transfer.Buffered=Math.Max(0,transfer.Buffered-part.Length*t.Info.Duration/t.Bytes);}
                chunks.Clear();
                }finally{prefetch.Release();}
            }
            while(left>0&&!stopped){int r=file.Read(buf,0,(int)Math.Min(left,buf.Length));if(r==0)break;transfer.Send(s,buf,r);left-=r;}
            }
        }
    }
    internal bool Accelerate;
    internal string GpuEncoder=GpuOptions.Auto;
    internal string[] Encoders=GpuOptions.All;
    void Live(NetworkStream s,IPAddress ip,Track t,string extra,Playback playback){
        bool accelerated=Accelerate&&!t.Music;
        if(Options.Remux&&t.Info.Compatible(t,hd,Options.Peak(hd,Options.Rate(hd,Meter.Estimate(ip.ToString()))))){
            if(TryLive(s,ip,t,extra,playback,"remux",false))return;
        }
        if(accelerated){
            foreach(var encoder in GpuOptions.Candidates(GpuEncoder,Encoders)){
                if(Options.Decode&&TryLive(s,ip,t,extra,playback,encoder,false,true))return;
                if(TryLive(s,ip,t,extra,playback,encoder,false))return;
            }
        }
        TryLive(s,ip,t,extra,playback,null,accelerated);
    }
    bool TryLive(NetworkStream s,IPAddress ip,Track t,string extra,Playback playback,string encoder,bool fallback,bool decode=false){
        if(playback.Replaced)return true;
        string exe=Converter.FFmpeg();
        if(exe==null){Reply(s,503,"",true);return true;}
        double estimate=Meter.Estimate(ip.ToString());
        string seek=t.Offset>0?" -ss "+t.Offset.ToString("0.###",CultureInfo.InvariantCulture):"";
        string before=decode?" -hwaccel "+(encoder=="h264_nvenc"?"cuda":"d3d11va"):"";
        string limit=t.Limit>0?" -t "+TimeSeek.Seconds(t.Limit)+" ":" ";
        var si=new ProcessStartInfo(exe,"-nostdin -hide_banner -loglevel error -nostats -stats_period 0.2 -progress pipe:2"+before+seek+Converter.Input+"\""+t.FileName+"\""+limit+Converter.Options(t,hd,encoder,Options,estimate)+" pipe:1"){
            WorkingDirectory=Converter.Folder(t),CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        string mode=t.Music?"":encoder=="remux"?"Remux":encoder!=null?"GPU · "+GpuOptions.Name(encoder)+(decode?" + HW":""):fallback?L.F("cpuFallback","GPU"):"CPU";
        using(var transfer=Meter.Begin(t,ip,mode))
        using(var p=new Process{StartInfo=si}){
            transfer.Goal=t.Music||t.Seeked?0:Options.Buffer;
            transfer.Superseded=()=>playback.Replaced;
            transfer.BeginAt=t.Offset;
            transfer.VideoMbps=t.Music?0:encoder=="remux"?t.Info.Bitrate:Options.Rate(hd,estimate)/1000.0;
            transfer.OutputFps=encoder=="remux"||Options.Native&&t.Info.Frame!=""?t.Info.Fps:25;
            string error="";
            p.ErrorDataReceived+=(o,a)=>{if(a.Data==null)return;transfer.Parse(a.Data);if(!a.Data.Contains("=")&&error=="")error=a.Data;};
            lock(gate){
                if(playback.Replaced)return true;
                if(stopped||encoders.Count>=2){Reply(s,503,"",true);return true;}
                p.Start();encoders.Add(p);playback.Process=p;
            }
            using(Usage.Watch(p))
            try{
                p.BeginErrorReadLine();
                var output=p.StandardOutput.BaseStream;
                Action begin=()=>{
                    note(L.F("stream",ip)+"   •   "+t.DisplayTitle+"   "+mode);
                    Headers(s,200,t.Mime,-1,extra);
                };
                bool started=false;
                if(transfer.Goal>0){
                    started=new PreRoll(transfer).Pump(output,s,begin,()=>stopped||playback.Replaced);
                }else{
                    var buf=new byte[65536];int n;
                    while(!stopped&&!playback.Replaced&&(n=output.Read(buf,0,buf.Length))>0){
                        if(!started){begin();started=true;}
                        transfer.MediaSent=transfer.Encoded;transfer.Send(s,buf,n);
                    }
                }
                if(stopped||playback.Replaced)return true;
                p.WaitForExit();
                // Never restart a stream after committing its HTTP headers.
                if(!started){
                    if(encoder!=null)return false;
                    Reply(s,500,"",true);note(L.T("ffFail")+" "+error);return true;
                }
                if(!stopped&&p.ExitCode!=0)note(L.T("ffFail")+" "+error);
                return true;
            }finally{
                lock(gate){encoders.Remove(p);playback.Process=null;}
                try{if(!p.HasExited)p.Kill();}catch{}
            }
        }
    }
}
}
