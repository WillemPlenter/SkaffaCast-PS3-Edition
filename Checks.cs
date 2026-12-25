#if TEST
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;

namespace SkaffaCast {
internal partial class Checks {
    static void Check(bool test,string name){if(!test)throw new Exception(name);File.AppendAllText("results.txt","OK "+name+"\r\n");}
    static void Snap(Interface ui,string file,int w,int h){
        var el=(Grid)ui.window.Content;
        el.Measure(new Size(w,h));el.Arrange(new Rect(0,0,w,h));el.UpdateLayout();
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(el);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(file+".png"))png.Save(stream);
    }
    static string Body(string op,string args){
        return "<s:Envelope xmlns:s='http://schemas.xmlsoap.org/soap/envelope/'><s:Body><u:"+op+" xmlns:u='"+Catalog.CD+"'>"+args+"</u:"+op+"></s:Body></s:Envelope>";
    }
    static XElement Browse(WebClient c,string host,string id,int index,int count,bool meta){
        string soap=Body("Browse","<ObjectID>"+id+"</ObjectID><BrowseFlag>Browse"+(meta?"Metadata":"DirectChildren")+"</BrowseFlag><Filter>*</Filter><StartingIndex>"+index+"</StartingIndex><RequestedCount>"+count+"</RequestedCount><SortCriteria/>");
        c.Headers["Content-Type"]="text/xml; charset=utf-8";
        c.Headers["SOAPACTION"]="\""+Catalog.CD+"#Browse\"";
        var text=c.UploadString(host+"control/content",soap);
        return XElement.Parse(XElement.Parse(text).Descendants("Result").Single().Value);
    }
    static HttpWebRequest Request(string url,string method){
        var r=(HttpWebRequest)WebRequest.Create(url);r.Proxy=null;r.Method=method;r.Timeout=15000;r.KeepAlive=false;return r;
    }
    static void Until(Func<bool> done,string name){
        var start=DateTime.UtcNow;
        while(!done()&&(DateTime.UtcNow-start).TotalSeconds<15){
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));
            Thread.Sleep(10);
        }
        Check(done(),name);
    }
    static void Click(Interface ui,string button){ui.Find<Button>(button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void TestCaptions(){
        var ui=new Interface(true);
        var film=Path.GetFullPath("Avond aan zee.mkv");
        var sidecar=Path.GetFullPath("Avond aan zee.nl.srt");
        var pgs=Path.GetFullPath("pgstest.mkv");
        var source=Path.GetFullPath("sample.mpg");
        ui.lib.Add(new[]{film,pgs,source});ui.Refresh();
        var rows=ui.Find<ListBox>("Items");
        rows.SelectedItem=ui.lib.Items.Single(t=>t.FileName==film);
        var list=ui.Find<ListBox>("SubList");
        Click(ui,"Subs");
        Until(()=>list.Items.Count==4,"UI found sidecar and two embedded tracks");
        var embedded=list.Items.Cast<Caption>().Single(x=>x.Embedded&&x.Index==1);
        Check(embedded.Name=="Dutch"&&embedded.Codec=="subrip","embedded language");
        list.SelectedItem=embedded;
        Click(ui,"Later");Click(ui,"Later");ui.Find<ComboBox>("SubSize").SelectedIndex=2;
        Snap(ui,"sub-dialog",930,578);
        Click(ui,"Apply");
        Until(()=>ui.Find<Grid>("Overlay").Visibility!=Visibility.Visible,"UI embedded selection saved");
        var lib=new Library();lib.Load(Path.GetFullPath("test-ui.xml"));
        var chosen=lib.Items.Single(x=>x.FileName==film);
        Check(chosen.Sub.Enabled&&chosen.Sub.Ready&&chosen.Sub.Index==1&&chosen.Sub.Delay==200&&chosen.Sub.Size==2,"settings preserved");
        Check(File.ReadAllText(Path.Combine(Caption.Cache,chosen.Sub.CacheId+".ass")).Contains("Eén, twee, drie"),"selected text is Dutch");
        Snap(ui,"sub-on",1084,689);
        var graphics=lib.Items.Single(x=>x.FileName==pgs);
        graphics.Sub=Caption.Probe(graphics,CancellationToken.None).Single();
        Check(graphics.Sub.Bitmap&&graphics.Sub.Codec=="hdmv_pgs_subtitle","detected PGS");
        var external=lib.Items.Single(x=>x.FileName==source);
        Check(external.Direct,"direct before subtitles");
        external.Sub=Caption.External(sidecar);external.Sub.Prepare(external,CancellationToken.None);
        Check(!external.Direct&&external.Sub.Ready,"SRT triggers transcoding");
        var lan=new Lan{Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        using(var srv=new Server(lan,null,lib.Uuid,false,Interface.Logo(),msg=>File.AppendAllText("requests.txt",msg+"\r\n")))
        using(var client=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Start(lib.Items);
            foreach(var t in lib.Items){
                string url=Browse(client,srv.Host,t.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value;
                string name=t==chosen?"embedded":t==graphics?"pgs":"sidecar";
                string output="sub-"+name+".mpg";client.DownloadFile(url,output);
                Check(new FileInfo(output).Length>120000,name+" streaming");
            }
        }
        string tmp=Path.GetFullPath("captioned-"+Guid.NewGuid()+".mpg");
        Converter.Copy(chosen,tmp,true,CancellationToken.None,x=>{});
        Check(new FileInfo(tmp).Length>120000,"1080p copy with subs");File.Copy(tmp,"sub-copy.mpg",true);File.Delete(tmp);
        Click(ui,"Subs");list.SelectedIndex=0;Click(ui,"Apply");
        Until(()=>ui.Find<Grid>("Overlay").Visibility!=Visibility.Visible,"UI off");
        Check(!((Track)rows.SelectedItem).Sub.Enabled,"captions disabled");
        rows.SelectedItem=ui.lib.Items.Single(x=>x.FileName==source);
        Snap(ui,"compact",930,578);
        Click(ui,"Subs");
        Until(()=>list.Items.Count>=3,"external list");
        list.SelectedItem=list.Items.Cast<Caption>().First(x=>x.Source.EndsWith("nl.srt"));
        Click(ui,"Apply");Until(()=>ui.Find<Grid>("Overlay").Visibility!=Visibility.Visible,"UI sidecar save");
        Check(!((Track)rows.SelectedItem).Direct,"subtitles override direct play");
        Click(ui,"Subs");list.SelectedIndex=0;Click(ui,"Apply");
        Until(()=>ui.Find<Grid>("Overlay").Visibility!=Visibility.Visible,"off after SRT");
        Check(((Track)rows.SelectedItem).Direct,"restore original mode");
        var demo=new Track(Path.GetFullPath(@"Testfilm\SkaffaCast - Ondertiteltest.mkv"),"");
        var options=Caption.Probe(demo,CancellationToken.None);
        Check(options.Count==2&&Caption.Neighbours(demo).Count()==1,"demo with two subtitle tracks and SRT");
        demo.Sub=options[0];
        demo.Sub.Prepare(demo,CancellationToken.None);
        using(var srv=new Server(lan,null,lib.Uuid,false,Interface.Logo(),msg=>{}))
        using(var client=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            srv.Start(new[]{demo});
            string url=Browse(client,srv.Host,demo.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value;
            client.DownloadFile(url,"teststream.mpg");
            Check(new FileInfo("teststream.mpg").Length>120000,"20 second demo streaming");
        }
        var sample=new Interface(true);sample.lib.Items.Add(demo);sample.Refresh();
        sample.Find<TextBlock>("Address").Text="Ethernet";
        sample.lib.Items[0].FileName=@"D:\Testfilm\SkaffaCast - Ondertiteltest.mkv";
        sample.Refresh();
        sample.Find<ListBox>("Items").SelectedIndex=0;
        Snap(sample,"preview-main",1084,689);
        demo.FileName=Path.GetFullPath(@"Testfilm\SkaffaCast - Ondertiteltest.mkv");
        Click(sample,"Subs");
        Until(()=>sample.Find<ListBox>("SubList").Items.Count==4,"demo options");
        Snap(sample,"preview-subs",1084,689);
        Click(sample,"Back");
    }
    public static void Run(){
        File.WriteAllText("results.txt","");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var ui=new Interface(true);
        Taskbar.Test(ui.window,Check);
        Snap(ui,"empty",1084,689);
        ui.Find<Button>("Settings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Snap(ui,"settings",930,578);
        ui.Find<Button>("Back").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Converter.Available,"FFmpeg detected");
        string input=Path.GetFullPath("sample.mkv"),source=Path.GetFullPath("sample.mpg");
        string music="Test & résumé.mp3";
        File.WriteAllBytes(music,new byte[]{0,1,2,3,4,5,6,7,8,9});
        ui.lib.Add(new[]{input,source,source,music,"Main.xaml"});
        Check(ui.lib.Items.Count==3,"file selection, duplicate removal and type filter");
        ui.Refresh();
        var rows=ui.Find<ListBox>("Items");rows.SelectedIndex=0;
        Snap(ui,"full",1084,689);
        rows.SelectedItem=ui.lib.Items.First(t=>t.Ext==".mpg");
        ui.Find<Button>("Mode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(ui.lib.Items.Single(t=>t.Ext==".mpg").ForceLive,"force live");
        ui.Find<Button>("Mode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(ui.lib.Items.Single(t=>t.Ext==".mpg").Direct,"restore original");
        ui.Find<TextBox>("Search").Text="résumé";
        Check(rows.Items.Count==1,"search");ui.Find<TextBox>("Search").Clear();
        ui.Find<RadioButton>("Films").IsChecked=true;Check(rows.Items.Count==2,"movie filter");
        string saved=Path.GetFullPath("test.xml");ui.lib.Save(saved);
        var copy=new Library();copy.Load(saved);
        Check(copy.Items.Count==3&&copy.Uuid==ui.lib.Uuid,"persistent library");
        var lan=new Lan{Address=IPAddress.Loopback,Mask=IPAddress.Parse("255.0.0.0")};
        var privateLan=new Lan{Address=IPAddress.Parse("192.168.10.5"),Mask=IPAddress.Parse("255.255.255.0")};
        Check(privateLan.Local(IPAddress.Parse("192.168.10.20"))&&!privateLan.Local(IPAddress.Parse("192.168.11.3"))&&!privateLan.Local(IPAddress.Parse("8.8.8.8")),"subnet filter");
        using(var server=new Server(lan,null,copy.Uuid,true,Interface.Logo(),msg=>File.AppendAllText("requests.txt",msg+"\r\n")))
        using(var c=new WebClient{Proxy=null,Encoding=Encoding.UTF8}){
            server.Start(copy.Items);
            using(var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
                socket.Client.ReceiveTimeout=4000;
                var msg=Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nST: "+Catalog.Device+"\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n\r\n");
                socket.Send(msg,msg.Length,new IPEndPoint(IPAddress.Loopback,server.SearchPort));
                IPEndPoint sender=null;var reply=Encoding.ASCII.GetString(socket.Receive(ref sender));
                Check(reply.Contains(server.Host+"device.xml")&&reply.Contains(copy.Uuid),"SSDP search via loopback");
                socket.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,IPAddress.Loopback.GetAddressBytes());
                socket.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastTimeToLive,0);
                socket.MulticastLoopback=true;
                socket.Send(msg,msg.Length,new IPEndPoint(IPAddress.Parse("239.255.255.250"),server.SearchPort));
                reply=Encoding.ASCII.GetString(socket.Receive(ref sender));
                Check(reply.Contains(server.Host+"device.xml")&&reply.Contains(copy.Uuid),"SSDP multicast, local interface");
            }
            var host=server.Host;
            Check(XElement.Parse(c.DownloadString(host+"device.xml")).Descendants(Catalog.D+"friendlyName").Single().Value=="SkaffaCast PS3 Edition","device description");
            var advertised=XElement.Parse(c.DownloadString(host+"device.xml")).Descendants(Catalog.D+"icon").Single();
            var iconBytes=c.DownloadData(new Uri(new Uri(host),advertised.Element(Catalog.D+"url").Value));
            Check(iconBytes.SequenceEqual(c.DownloadData(host+"icon.png")),"new and cached DLNA icon URLs serve identical artwork");
            Check(iconBytes.SequenceEqual(c.DownloadData(host+"icon-ps3-edition.png")),"v1.6.0 icon address preserved");
            using(var art=typeof(Interface).Assembly.GetManifestResourceStream("logo.png"))
            using(var sha=System.Security.Cryptography.SHA256.Create()){
                Check(BitConverter.ToString(sha.ComputeHash(art)).Replace("-","")=="9C2477CA504F456542D3666A5C8492EC0D2145C69DA3EAB5FBECB7CAAF792612",
                    "exact original DLNA artwork and lettering from v1.6.0");
            }
            File.WriteAllBytes("received-icon.png",iconBytes);
            using(var iconData=new MemoryStream(iconBytes)){
                var serverLogo=BitmapFrame.Create(iconData,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                Check(iconBytes.SequenceEqual(Interface.Logo())&&serverLogo.PixelWidth==120&&serverLogo.PixelHeight==120,"SkaffaCast DLNA icon");
                var pixels=new byte[120*120*4];
                new FormatConvertedBitmap(serverLogo,PixelFormats.Bgra32,null,0).CopyPixels(pixels,120*4,0);
                using(var art=typeof(Interface).Assembly.GetManifestResourceStream("logo.png")){
                    var reference=new byte[pixels.Length];
                    new FormatConvertedBitmap(BitmapFrame.Create(art),PixelFormats.Bgra32,null,0).CopyPixels(reference,120*4,0);
                    var background=new[]{29,15,9};
                    for(int i=0;i<reference.Length;i+=4){
                        int alpha=reference[i+3];
                        for(int channel=0;channel<3;channel++){
                            int expected=(reference[i+channel]*alpha+background[channel]*(255-alpha)+127)/255;
                            if(Math.Abs(pixels[i+channel]-expected)>2)throw new Exception("DPI scaling or clipping in server icon at pixel "+i/4);
                        }
                    }
                    Check(true,"all 14,400 DLNA pixels preserve the original artwork over the background");
                }
                Check(pixels[3]==255&&pixels[2]<30&&pixels[1]<30&&pixels[0]<30,"dark backing for the silver lettering");
                Check(Enumerable.Range(106*120,7*120).Count(i=>pixels[i*4+3]>64&&pixels[i*4+2]>70)>75,"PS3 Edition lettering present at bottom");
            }
            Check(((BitmapSource)ui.Find<Image>("Logo").Source).PixelWidth==1254,"original logo resource");
            foreach(string scpd in new[]{"content","connection"})Check(XElement.Parse(c.DownloadString(host+scpd+".xml")).Descendants(Catalog.P+"action").Count()>=3,"SCPD "+scpd);
            Check(Browse(c,host,"0",0,0,false).Elements().Count()==2,"browse root");
            Check(Browse(c,host,"2",1,1,false).Elements().Count()==1,"paging");
            var song=Browse(c,host,"1",0,0,false);
            Check(song.Descendants(Catalog.Dc+"title").Single().Value=="Test & résumé","UTF-8 and XML escaping");
            string audio=song.Descendants(Catalog.Didl+"res").Single().Value;
            Check(c.DownloadData(audio).Length==10,"audio transport, synthetic bytes");
            var video=Browse(c,host,"2",0,0,false);
            var original=video.Descendants(Catalog.Didl+"res").Single(e=>e.Attribute("size")!=null).Value;
            var live=video.Descendants(Catalog.Didl+"res").Single(e=>e.Attribute("size")==null).Value;
            var mkv=copy.Items.Single(x=>x.Ext==".mkv");
            Check(Browse(c,host,mkv.Id,0,0,true).Descendants(Catalog.Didl+"res").Single().Value==live,"metadata");
            using(var head=Request(original,"HEAD").GetResponse())Check(head.ContentLength==new FileInfo(source).Length&&head.ContentType=="video/mpeg","HEAD");
            Check(server.Meter.Session==10,"HEAD and browsing excluded from media bytes");
            var get=Request(original,"GET");get.AddRange(123,456);
            using(var r=(HttpWebResponse)get.GetResponse())using(var stream=new MemoryStream()){
                r.GetResponseStream().CopyTo(stream);Check(r.StatusCode==HttpStatusCode.PartialContent&&stream.ToArray().SequenceEqual(File.ReadAllBytes(source).Skip(123).Take(334)),"range bytes");
            }
            var bad=Request(original,"GET");bad.AddRange(99999999);
            try{bad.GetResponse();throw new Exception("expected 416");}catch(WebException e){Check((int)((HttpWebResponse)e.Response).StatusCode==416,"416 range rejected");e.Response.Close();}
            Check(server.Meter.Session==344,"partial transfers counted exactly");
            c.DownloadFile(live,"live.mpg");Check(new FileInfo("live.mpg").Length>120000,"1080p MKV live over HTTP");
            Check(server.Meter.Session==344+new FileInfo("live.mpg").Length,"transcoded media byte count");
            string tmp=Path.GetFullPath("converted-"+Guid.NewGuid()+".mpg");
            Converter.Copy(mkv,tmp,false,CancellationToken.None,x=>{});
            Check(new FileInfo(tmp).Length>120000,"720p pre-conversion");File.Copy(tmp,"offline.mpg",true);File.Delete(tmp);
            var callback=new TcpListener(IPAddress.Loopback,0);callback.Start();
            try{
                var subscribe=Request(host+"event/content","SUBSCRIBE");
                subscribe.Headers["CALLBACK"]="<http://127.0.0.1:"+((IPEndPoint)callback.LocalEndpoint).Port+"/cb>";
                subscribe.Headers["NT"]="upnp:event";
                string sid;
                using(var reply=subscribe.GetResponse())sid=reply.Headers["SID"];
                for(int i=0;i<2;i++){
                    if(i==1)server.Refresh(new Track[0]);
                    var accept=callback.AcceptTcpClientAsync();
                    Check(accept.Wait(4000),"receive subscription event");
                    using(var conn=accept.Result)using(var reader=new StreamReader(conn.GetStream())){
                        string msg=reader.ReadToEnd();
                        Check(msg.Contains("SystemUpdateID")&&msg.Contains("SEQ: "+i)&&msg.Contains(sid),"event "+i);
                    }
                }
                var end=Request(host+"event/content","UNSUBSCRIBE");end.Headers["SID"]=sid;
                using(var ans=(HttpWebResponse)end.GetResponse())Check(ans.StatusCode==HttpStatusCode.OK,"unsubscribe");
            }finally{callback.Stop();}
            Check(!Browse(c,host,"2",0,0,false).HasElements,"refresh");
            try{c.DownloadData(original);throw new Exception("expected 404");}catch(WebException e){Check((int)((HttpWebResponse)e.Response).StatusCode==404,"removed file unavailable");e.Response.Close();}
        }
        using(var srv=new Server(lan,null,copy.Uuid,false,Interface.Logo(),msg=>{}))using(var client=new WebClient{Proxy=null}){
            srv.Start(copy.Items);
            Check(client.DownloadString(srv.Host+"device.xml").Contains(copy.Uuid),"restart");
        }
        Check(true,"stopped");
        TestCaptions();
        TestAutoEnglish();
        TestPreferences();
        TestUpdates();
        TestSix();
        V2();
    }
}
}
#endif
