using System.Threading.Channels;
using System.Text.RegularExpressions;
namespace Magpie;

// Frames are borrowed until the presentation callback returns.
internal sealed record NativeFrame(int Width,int Height,double Time,byte[] Pixels);
public static partial class Engine {
    // The filter emits a header before writing each raw frame. Using the post-rotation
    // geometry and PTS keeps portrait, fractional-rate and variable-rate media intact.
    static readonly Regex frameHeader=new(@"\bn:\s*\d+\s+pts:\s*(-?\d+)\s+pts_time:.*?\bs:(\d+)x(\d+)\s",RegexOptions.CultureInvariant);
    static async Task ReadNative(string path,double start,double duration,ChannelWriter<NativeFrame> writer,CancellationToken ct){
        try{
            ct.ThrowIfCancellationRequested();
            var args=Base();
            args[args.IndexOf("-loglevel")+1]="info";
            args.AddRange(["-nostats","-threads","4","-ss",Num(start),"-t",Num(duration),"-i",path,
                "-map","0:V:0","-an","-sn","-filter_threads","2","-vf","settb=AVTB,setpts=PTS-STARTPTS,format=bgra,showinfo=checksum=0",
                "-fps_mode","passthrough","-threads:v","1","-pix_fmt","bgra","-f","rawvideo","pipe:1"]);
            using var pr=new Process{StartInfo=Command("ffmpeg",args)};
            pr.Start();
            void Kill(){try{pr.Kill(true);}catch{}}
            using var reg=ct.Register(Kill);
            var headers=Channel.CreateUnbounded<(double Time,int W,int H)>(new(){SingleWriter=true,SingleReader=true});
            string error="";
            async Task ParseHeaders(){
                try{
                    while(await pr.StandardError.ReadLineAsync() is string line){
                        if(line.Contains("Parsed_showinfo_",StringComparison.Ordinal)){
                            var match=frameHeader.Match(line);
                            if(match.Success){
                                var m=match.Groups;
                                headers.Writer.TryWrite((Parse(m[1].Value)/1000000,(int)Parse(m[2].Value),(int)Parse(m[3].Value)));
                            }
                        }else if(line.Trim().Length>0)error=line.Trim();
                    }
                    headers.Writer.TryComplete();
                }catch(Exception e){headers.Writer.TryComplete(e);}
            }
            var logs=ParseHeaders();
            int n=0;
            try{
                // One queued, one in the presenter and one being decoded. Never allocate
                // a full clip. The producer must complete WriteAsync before reusing a slot.
                var buffers=new byte[3][];
                var pipe=pr.StandardOutput.BaseStream;
                while(true){
                    // Read one byte first so a failed decoder cannot leave us waiting for a header.
                    int first=pipe.ReadByte();
                    if(first<0)break;
                    var header=await headers.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(4),ct);
                    if(header.W<1||header.H<1||(long)header.W*header.H>40_000_000)
                        throw new IOException("This frame is too large for the comparison viewer.");
                    int slot=n%buffers.Length,size=checked(header.W*header.H*4);
                    if(buffers[slot]?.Length!=size)buffers[slot]=GC.AllocateUninitializedArray<byte>(size);
                    var buf=buffers[slot];buf[0]=(byte)first;
                    pipe.ReadExactly(buf,1,size-1);
                    ct.ThrowIfCancellationRequested();
                    await writer.WriteAsync(new(header.W,header.H,header.Time,buf),ct);
                    n++;
                }
                await pr.WaitForExitAsync();await logs;ct.ThrowIfCancellationRequested();
                if(pr.ExitCode!=0||n==0)throw new IOException("Could not decode video frames. "+error);
            }finally{
                if(!pr.HasExited){Kill();await pr.WaitForExitAsync();}
                await logs;
            }
            writer.TryComplete();
        }catch(Exception ex){writer.TryComplete(ct.IsCancellationRequested?new OperationCanceledException(ct):ex);}
    }

    internal static async Task PlaySamples(string left,double leftAt,string right,double rightAt,double duration,
        Func<NativeFrame?,NativeFrame?,double,Task> show,CancellationToken ct){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token=stop.Token;
        static Channel<NativeFrame> Stream()=>Channel.CreateBounded<NativeFrame>(new BoundedChannelOptions(1){SingleReader=true,SingleWriter=true});
        var a=Stream();var b=Stream();
        var leftTask=Task.Run(()=>ReadNative(left,leftAt,duration,a.Writer,token));
        var rightTask=Task.Run(()=>ReadNative(right,rightAt,duration,b.Writer,token));
        async ValueTask<NativeFrame?> Next(ChannelReader<NativeFrame> input){
            if(!await input.WaitToReadAsync(token))return null;
            return await input.ReadAsync(token);
        }
        try{
            NativeFrame? x=await Next(a.Reader),y=await Next(b.Reader);
            var timer=Stopwatch.StartNew();
            // Merge presentation timestamps. For intentional FPS conversions, keep
            // the slower pane on its current frame until that stream advances.
            while(x!=null||y!=null){
                double t=Math.Min(x?.Time??double.MaxValue,y?.Time??double.MaxValue);
                bool showX=x!=null&&x.Time<=t+.0011,showY=y!=null&&y.Time<=t+.0011;
                double remaining=1000*t-timer.Elapsed.TotalMilliseconds;
                if(remaining>=1)await Task.Delay((int)remaining,token);
                token.ThrowIfCancellationRequested();
                await show(showX?x:null,showY?y:null,t);
                if(showX)x=await Next(a.Reader);
                if(showY)y=await Next(b.Reader);
            }
            ct.ThrowIfCancellationRequested();
        }finally{
            stop.Cancel();await Task.WhenAll(leftTask,rightTask);
        }
    }
}
