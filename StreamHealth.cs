using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SkaffaCast {
internal sealed partial class Traffic {
    internal Action<Transfer> Completed;
    readonly Dictionary<string,double> rates=new Dictionary<string,double>();
    internal double Estimate(string client){lock(gate){double rate;return rates.TryGetValue(client,out rate)?rate:0;}}
    internal sealed partial class Transfer {
        internal Track Item;
        internal Func<bool> Superseded;
        internal double Encoded,Speed,Buffered,MediaSent,OutputFps,VideoMbps;
        internal int Goal,Stalls;
        internal volatile bool Filling;
        internal long Written;
        internal double Duration {get{return Item.Info==null?0:Item.Info.Duration;}}
        internal double BeginAt,RunTime;
        double last,prior,blocked;
        internal void Send(Stream output,byte[] buffer,int length){
            long start=Stopwatch.GetTimestamp();
            output.Write(buffer,0,length);
            blocked+=(Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency;
            Sent(length);
        }
        long baseline;
        readonly Stopwatch timer=new Stopwatch();
        internal double Position {get{
            double total=Duration;
            return total<=0?0:Math.Min(total,BeginAt+Math.Min(RunTime,MediaSent));
        }}
        internal void Parse(string line){
            if(line.StartsWith("out_time_us="))Encoded=MediaInfo.Number(line.Substring(12))/1000000.0;
            if(line.StartsWith("speed="))Speed=MediaInfo.Number(line.Substring(6).TrimEnd('x'));
        }
        internal void Advance(int count){
            if(Written==0)timer.Start();
            Written+=count;
            double now=timer.Elapsed.TotalSeconds;
            // Do not count pre-roll, long stalls or a whole file downloaded in seconds as watched.
            RunTime+=Math.Min(1,now-last);last=now;
            if(Item.Direct&&Item.Bytes>0)MediaSent=Written*Duration/Item.Bytes;
            // Only use substantial video writes. Exclude time spent decoding, buffering
            // and pacing. Slow source media should never cap subsequent videos.
            if(!Item.Music&&now-prior>=3&&Written-baseline>=1048576){
                double rate=Math.Min(100,(Written-baseline)*8.0/Math.Max(.05,blocked)/1000000.0);
                lock(owner.gate){
                    double current;
                    if(owner.rates.TryGetValue(Client,out current))rate=current*.7+rate*.3;
                    owner.rates[Client]=rate;
                }
                prior=now;baseline=Written;blocked=0;
            }
        }
        void Finish(){
            if(Written>0&&owner.Completed!=null&&(Superseded==null||!Superseded()))owner.Completed(this);
        }
    }
}
// The server queues encoded output, not raw frames. Stop producing when the queue is full.
// Each block carries the latest FFmpeg media timestamp, avoiding constant-bitrate assumptions.
internal sealed class PreRoll {
    sealed class Block {internal byte[] Bytes;internal int Count;internal double Stamp;}
    readonly Queue<Block> queue=new Queue<Block>();
    const int Cap=2560,Chunk=65536; // 160 MiB maximum per live conversion
    readonly Traffic.Transfer live;
    bool end,abort;
    Exception error;
    double sent,produced;
    internal PreRoll(Traffic.Transfer t){live=t;}
    void Read(Stream input,Func<bool> stopped){
        try{
            while(!stopped()){
                lock(queue){
                    while(!abort&&!stopped()&&(queue.Count>=Cap||queue.Count>1&&produced-sent>live.Goal+2))Monitor.Wait(queue,150);
                    if(abort||stopped())return;
                }
                var item=new Block{Bytes=new byte[Chunk]};
                while(item.Count<Chunk){
                    int n=input.Read(item.Bytes,item.Count,Chunk-item.Count);
                    if(n==0)break;
                    item.Count+=n;
                }
                if(item.Count==0)return;
                lock(queue){
                    queue.Enqueue(item);
                    // FFmpeg reports time in bursts, especially when remuxing. Distribute the
                    // elapsed media time across the pending blocks so network writes stay smooth.
                    double stamp=live.Encoded;
                    if(stamp>produced){
                        int pending=queue.Count(b=>b.Stamp==0);
                        double step=(stamp-produced)/Math.Max(1,pending);
                        foreach(var b in queue)if(b.Stamp==0){produced+=step;b.Stamp=produced;}
                        produced=stamp;
                    }
                    live.Buffered=Math.Max(0,produced-sent);
                    Monitor.PulseAll(queue);
                }
            }
        }catch(Exception e){error=e;}
        finally{lock(queue){end=true;Monitor.PulseAll(queue);}}
    }
    internal bool Pump(Stream input,Stream output,Action headers,Func<bool> stopped){
        live.Filling=true;live.Start();
        var reader=Task.Factory.StartNew(()=>Read(input,stopped),TaskCreationOptions.LongRunning);
        try{
            var clock=new Stopwatch();double empty=-1,delay=0;
            while(!stopped()){
                Block next;
                lock(queue){
                    bool filling=live.Filling;
                    while(!stopped()&&!end&&(queue.Count==0||queue.Count<Cap&&(filling?live.Buffered<live.Goal:queue.Peek().Stamp==0))){
                        if(!filling&&empty<0)empty=clock.Elapsed.TotalSeconds;
                        Monitor.Wait(queue,150);
                    }
                    if(stopped())return true;
                    if(queue.Count==0){
                        if(error!=null)throw new IOException("FFmpeg",error);
                        return !live.Filling;
                    }
                    next=queue.Dequeue();
                    if(empty>=0&&clock.Elapsed.TotalSeconds-empty>.45)live.Stalls++;
                    empty=-1;sent=Math.Max(sent,next.Stamp);
                    live.Buffered=Math.Max(0,produced-sent);
                    Monitor.PulseAll(queue);
                }
                if(live.Filling){headers();live.Filling=false;clock.Start();}
                // Keep a small delivery lead, so the first network burst cannot drain the reserve.
                while(!stopped()&&sent>clock.Elapsed.TotalSeconds-delay+1.5)Thread.Sleep(30);
                if(stopped())return true;
                double before=clock.Elapsed.TotalSeconds;
                live.MediaSent=sent;live.Send(output,next.Bytes,next.Count);
                var blocked=clock.Elapsed.TotalSeconds-before;
                if(blocked>1)delay+=blocked;
            }
            return true;
        }finally{
            lock(queue){abort=true;Monitor.PulseAll(queue);}
            if(!reader.IsCompleted)reader.Wait(100);
        }
    }
}
internal static class Power {
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    static bool held;
    internal static void Awake(bool value){
        if(value==held)return;
        if(SetThreadExecutionState(value?0x80000001u:0x80000000u)!=0)held=value;
    }
}
}
