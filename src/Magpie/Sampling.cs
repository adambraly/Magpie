namespace Magpie;

internal sealed record SampleScene(double Start,double Seconds);
internal sealed record SamplePreset(string Codec,int Index){
    internal static readonly string[] Names=["Balanced","High","Very high","Smaller file"];
    internal static int Value(string codec,int index)=>new[]{23,20,17,28}[index]+(codec is "AV1" or "VP9"?8:0);
    internal int Quality=>Value(Codec,Index);
    internal string Name=>Names[Index];
    internal string Label=>$"{Codec}  ·  {Name}";
    // Use the same quality values as Manual mode. A bitrate target would cancel the quality comparison.
    internal Recipe Apply(Recipe basis)=>basis with{
        Auto=false,Codec=Codec,Quality=Quality,Format=basis.Format=="WebM"?"MKV":basis.Format,
        Hardware=Codec=="AV1"&&basis.Hardware is "amf" or "qsv"?"CPU":basis.Hardware,
        Minimum=0,Target=0,Start=0,End=0,Folder="",SaveAs=Destination.Beside,Suffix=false
    };
    internal static readonly SamplePreset[] All=(from codec in new[]{"HEVC","AV1"}
        from index in new[]{1,0,3} select new SamplePreset(codec,index)).ToArray();
}
internal sealed record SampleResult(SamplePreset Preset,Recipe Plan,string Device,string Retry,
    string[] Paths,long Bytes,long Low,long High){
    internal string Setting=>Plan.Hardware switch{
        "CPU"=>"CRF "+Plan.Quality,"nvenc"=>"CQ "+Plan.Quality,"amf"=>"QP "+Plan.Quality,_=>"Q "+Plan.Quality
    };
}

// Only this run's files may be removed. None of the sample paths enter the library or queue.
internal sealed class SampleWorkspace:IDisposable {
    internal string Folder {get;}=Path.Combine(Cache,".magpie-trial-"+Guid.NewGuid().ToString("N"));
    readonly System.Collections.Concurrent.ConcurrentBag<string> files=new();
    internal SampleWorkspace(){Directory.CreateDirectory(Folder);}
    internal string NewFile(string extension){
        if(extension is not ("mkv" or "mp4" or "png"))throw new ArgumentException("Unknown test format.");
        var path=Path.Combine(Folder,Guid.NewGuid().ToString("N")+"."+extension);files.Add(path);return path;
    }
    public void Dispose(){
        foreach(string file in files)try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
        try{Directory.Delete(Folder,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

public static partial class Engine {
    internal static SampleScene[] Scenes(double seconds,bool longer){
        if(!double.IsFinite(seconds)||seconds<1)throw new IOException("Choose a video at least a second long with a readable duration.");
        int count=seconds<4?1:seconds<10?2:longer?5:3;
        double length=Math.Round(Math.Min(longer?8:5,seconds/(count*2)),3);
        return Enumerable.Range(0,count).Select(i=>new SampleScene(Math.Round(seconds*(i+.5)/count-length/2,3),length)).ToArray();
    }
    internal static async Task<double> SampleAudioRate(Asset source,VideoSpec spec,Recipe plan,SampleScene[] scenes,CancellationToken token){
        if(plan.Audio=="Remove"||spec.Audios==0)return 0;
        if(plan.Audio=="Compress")return 160000d*spec.Audios;
        if(spec.AudioBps>0)return spec.AudioBps;
        // Matroska often omits stream bitrates. Count packets in the selected regions, once for all presets.
        var intervals=string.Join(",",scenes.Select(s=>Num(s.Start)+"%+"+Num(s.Seconds)));
        string data;
        try{
            data=await Run("ffprobe",["-v","error","-protocol_whitelist","file,pipe","-read_intervals",intervals,
                "-select_streams","a","-show_entries","packet=stream_index,duration_time,size","-of","json","-i",source.FileName],token);
        }catch(EncoderError){token.ThrowIfCancellationRequested();return -1;}
        using var doc=JsonDocument.Parse(data);
        if(!doc.RootElement.TryGetProperty("packets",out var packets))return -1;
        var tracks=packets.EnumerateArray().GroupBy(p=>p.GetProperty("stream_index").GetInt32()).ToList();
        double total=0;
        foreach(var track in tracks){
            double time=track.Sum(p=>p.TryGetProperty("duration_time",out var d)?Parse(d.ToString()):0);
            if(time<=0)return -1;
            total+=8*track.Sum(p=>Parse(p.GetProperty("size").ToString()))/time;
        }
        return tracks.Count==spec.Audios?total:-1;
    }
    internal static (long Total,long Low,long High) Project(double entire,double audioBps,List<(long Bytes,double Seconds)> samples){
        if(samples.Count==0||samples.Any(s=>s.Bytes<=0||s.Seconds<=0))throw new IOException("No usable sample data.");
        long ProjectRate(double bytesPerSecond)=>checked((long)Math.Round(entire*(bytesPerSecond+Math.Max(0,audioBps)/8)));
        return (ProjectRate(samples.Sum(s=>(double)s.Bytes)/samples.Sum(s=>s.Seconds)),
            ProjectRate(samples.Min(s=>s.Bytes/s.Seconds)),ProjectRate(samples.Max(s=>s.Bytes/s.Seconds)));
    }

    internal static async Task<SampleResult> TestPreset(Asset source,VideoSpec spec,SampleScene[] scenes,Recipe basis,
        SamplePreset preset,double audioBps,SampleWorkspace workspace,Action<string> status,CancellationToken token){
        var plan=preset.Apply(basis);
        var device=await Resolve(plan,token);
        SampleResult? comparison=null;
        if(device=="CPU")status("Waiting for CPU");
        await WithFallback(plan,spec,device,async (route,retry)=>{
            List<string> paths=[];
            List<(long Bytes,double Seconds)> measured=[];
            // Restart all scenes on fallback so one estimate always represents one encoder.
            try{
                foreach(var scene in scenes){
                    token.ThrowIfCancellationRequested();FileSnapshot.Of(source).Check();
                    status($"{route.Label}   ·   {paths.Count+1} / {scenes.Length}");
                    string path=workspace.NewFile(plan.Format.ToLowerInvariant());paths.Add(path);
                    // Exclude preroll from copied audio and avoid remuxing it 18 times.
                    var command=Args(source,spec,plan with{Audio="Remove"},route,path,scene.Start,scene.Seconds,true);
                    int metadata=command.IndexOf("-map_metadata");if(metadata>=0)command[metadata+1]="-1";
                    await Run("ffmpeg",command,token);
                    var sample=await Probe(path,token);
                    if(sample.Codec!=preset.Codec.ToLowerInvariant()||sample.Seconds<=0||sample.Width<=0||
                       Math.Abs(sample.Seconds-scene.Seconds)>Math.Max(.45,scene.Seconds*.1))
                        throw new EncoderError("Sample duration or codec could not be verified.");
                    measured.Add((new FileInfo(path).Length,sample.Seconds));
                }
                FileSnapshot.Of(source).Check();
                var size=Project(spec.Seconds,audioBps,measured);
                comparison=new(preset,plan with{Hardware=route.Device},route.Label,retry,paths.ToArray(),size.Total,size.Low,size.High);
                return new Result(null,size.Total,"Sample complete");
            }finally{
                if(comparison==null)foreach(string file in paths)try{File.Delete(file);}catch(IOException){}
            }
        },token);
        return comparison!;
    }

}
