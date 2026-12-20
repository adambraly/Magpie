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
    internal SampleResult IncludingAudio(double seconds,double bps){
        if(bps<=0)return this;
        long bytes=checked((long)Math.Round(seconds*bps/8));
        return this with{Bytes=Bytes+bytes,Low=Low+bytes,High=High+bytes};
    }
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
    // Only a prefix reaches ffprobe. A missing Matroska seek index must never turn this
    // optional estimate into a multi-gigabyte scan of the source.
    internal const int AudioPrefixLimit=16*1024*1024;
    internal static async Task CopyAudioPrefix(Stream source,Stream input,CancellationToken token){
        byte[] buffer=new byte[64*1024];
        int left=AudioPrefixLimit;
        while(left>0){
            int n=await source.ReadAsync(buffer.AsMemory(0,Math.Min(left,buffer.Length)),token);
            if(n==0)return;
            await input.WriteAsync(buffer.AsMemory(0,n),token);left-=n;
        }
    }
    static async Task<string> AudioPackets(string path,CancellationToken token){
        var info=Command("ffprobe",["-v","error","-protocol_whitelist","pipe","-probesize","2097152","-analyzeduration","2000000",
            "-read_intervals","%+4","-select_streams","a","-show_entries","packet=stream_index,duration_time,size","-of","json","-i","pipe:0"]);
        info.RedirectStandardInput=true;
        using var probe=Process.Start(info)??throw new IOException("Could not start audio probe.");
        using var stop=token.Register(()=>{try{probe.Kill(true);}catch{}});
        var output=probe.StandardOutput.ReadToEndAsync(token);
        var errors=probe.StandardError.ReadToEndAsync(token);
        try{
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
            await CopyAudioPrefix(file,probe.StandardInput.BaseStream,token);
        }catch(IOException){ /* ffprobe may finish its interval and close stdin first. */ }
        finally{try{probe.StandardInput.Close();}catch(IOException){}}
        await probe.WaitForExitAsync(token);
        await errors;
        return await output;
    }
    internal static async Task<double> SampleAudioRate(Asset source,VideoSpec spec,Recipe plan,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(plan.Audio=="Remove"||spec.Audios==0)return 0;
        if(plan.Audio=="Compress")return 160000d*spec.Audios;
        if(spec.AudioBps>0)return spec.AudioBps;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try{
            var ct=timeout.Token;
            string data=await Task.Run(()=>AudioPackets(source.FileName,ct),ct).WaitAsync(ct);
            using var doc=JsonDocument.Parse(data);
            if(!doc.RootElement.TryGetProperty("packets",out var packets))return -1;
            var groups=packets.EnumerateArray().ToLookup(p=>p.GetProperty("stream_index").GetInt32());
            var audio=spec.Tracks?.Where(t=>t.Kind=="audio").ToArray();
            int[] indexes=audio?.Select(t=>t.Index).ToArray()??groups.Select(g=>g.Key).ToArray();
            if(indexes.Length!=spec.Audios)return -1;
            double total=0;
            foreach(int i in indexes){
                double known=audio?.First(t=>t.Index==i).BitRate??0;
                if(known>0){total+=known;continue;}
                double time=groups[i].Sum(p=>Parse(Prop(p,"duration_time")));
                double bytes=groups[i].Sum(p=>Parse(Prop(p,"size")));
                if(time<.25||bytes<=0)return -1;
                total+=8*bytes/time;
            }
            return total;
        }catch(Exception ex)when(ex is IOException or JsonException or OperationCanceledException or System.ComponentModel.Win32Exception or UnauthorizedAccessException){
            token.ThrowIfCancellationRequested();return -1;
        }
    }
    internal static (long Total,long Low,long High) Project(double entire,double audioBps,List<(long Bytes,double Seconds)> samples){
        if(samples.Count==0||samples.Any(s=>s.Bytes<=0||s.Seconds<=0))throw new IOException("No usable sample data.");
        long ProjectRate(double bytesPerSecond)=>checked((long)Math.Round(entire*(bytesPerSecond+Math.Max(0,audioBps)/8)));
        return (ProjectRate(samples.Sum(s=>(double)s.Bytes)/samples.Sum(s=>s.Seconds)),
            ProjectRate(samples.Min(s=>s.Bytes/s.Seconds)),ProjectRate(samples.Max(s=>s.Bytes/s.Seconds)));
    }

    internal static async Task<SampleResult> TestPreset(Asset source,VideoSpec spec,SampleScene[] scenes,Recipe basis,
        SamplePreset preset,double audioBps,SampleWorkspace workspace,Action<string> status,CancellationToken token,Action<int>? completed=null){
        var plan=preset.Apply(basis);
        var device=await Resolve(plan,token);
        SampleResult? comparison=null;
        if(device=="CPU")status("Waiting for CPU");
        await WithFallback(plan,spec,device,async (route,retry)=>{
            completed?.Invoke(0);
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
                    completed?.Invoke(measured.Count);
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
