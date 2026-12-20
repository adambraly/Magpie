namespace Magpie;

internal sealed record EncodeRoute(string Device,bool Nvdec=false){
    public string Label=>Device switch{
        "nvenc"=>Nvdec?"NVENC + NVDEC":"NVIDIA NVENC",
        "qsv"=>"Intel Quick Sync","amf"=>"AMD AMF",_=>"CPU"
    };
}

public record EncodeStats(string Encoder,string Retry="",double Fps=0,double Speed=0,double? Remaining=null,long? EstimatedBytes=null){
    public static string Time(double seconds){
        var span=TimeSpan.FromSeconds(Math.Clamp(Math.Ceiling(seconds),0,315360000));
        return span.TotalHours>=1?$"{(int)span.TotalHours}h {span.Minutes:00}m":span.TotalMinutes>=1?$"{span.Minutes}m {span.Seconds:00}s":$"{span.Seconds}s";
    }
    public static string Difference(long input,long output){
        if(input<=0||input==output)return "Same size";
        return $"{Math.Abs(1-output/(double)input):P0} {(output<input?"smaller":"larger")}";
    }
    public string Live(long bytes){
        List<string> parts=[];
        if(Fps>0)parts.Add($"{Fps:0.#} fps");
        if(Speed>0)parts.Add($"{Speed:0.##}×");
        if(Remaining is double left)parts.Add($"~{Time(left)} left");
        if(EstimatedBytes is long estimate)parts.Add($"Est. {Size(estimate)}  ·  {Difference(bytes,estimate)}");
        return string.Join("    ·    ",parts);
    }
}

// One event per FFmpeg progress block. Startup often supplies N/A for rate fields.
internal sealed class ProgressReader {
    double seconds,fps,speed,bytes;
    public double Seconds=>seconds;
    public bool Read(string line){
        int i=line.IndexOf('=');
        if(i<1)return false;
        string field=line[..i],raw=line[(i+1)..].Trim().TrimEnd('x');
        double n=double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double v)&&double.IsFinite(v)&&v>=0?v:0;
        switch(field){
            case "out_time_us":seconds=n/1000000;break;
            case "fps":fps=n;break;
            case "speed":speed=n;break;
            case "total_size":bytes=n;break;
            case "progress":return true;
        }
        return false;
    }
    public EncodeStats Snapshot(EncodeStats state,double length){
        double estimate=seconds>0?bytes*length/seconds:0;
        return state with{Fps=fps,Speed=speed,
            Remaining=speed>0&&seconds>0?Math.Max(0,length-seconds)/speed:null,
            EstimatedBytes=seconds>=Math.Min(3,length*.1)&&estimate>0&&estimate<long.MaxValue?(long)estimate:state.EstimatedBytes};
    }
}

public static partial class Engine {
    // No external utilities or persistent identifiers are needed to suggest the batch size.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct DisplayAdapter {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Model;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string? device,uint index,ref DisplayAdapter adapter,uint flags);
    static string NvidiaName(){
        if(!OperatingSystem.IsWindows())return "";
        for(uint i=0;i<64;i++){
            var a=new DisplayAdapter{Size=Marshal.SizeOf<DisplayAdapter>()};
            if(!EnumDisplayDevices(null,i,ref a,0))break;
            if(a.Model.Contains("NVIDIA",StringComparison.OrdinalIgnoreCase))return a.Model;
        }
        return "";
    }
    internal static readonly Lazy<string> Nvidia=new(NvidiaName);
    internal static int Slots(int requested,string model)=>requested>0?Math.Clamp(requested,1,4):
        model.Contains("RTX 5090",StringComparison.OrdinalIgnoreCase)&&!model.Contains("Laptop",StringComparison.OrdinalIgnoreCase)?3:1;

    internal static string CodecName(string codec,string device)=>(codec,device) switch{
        ("H.264","CPU")=>"libx264",("HEVC","CPU")=>"libx265",("AV1","CPU")=>"libaom-av1",("VP9","CPU")=>"libvpx-vp9",
        ("AV1","nvenc")=>"av1_nvenc",
        ("HEVC" or "H.264","nvenc" or "amf" or "qsv")=>(codec=="HEVC"?"hevc_":"h264_")+device,
        _=>throw new IOException("Unsupported codec and encoder combination.")
    };

    static readonly SemaphoreSlim probing=new(1,1),cpuSlot=new(1,1);
    static readonly Dictionary<string,(bool Ok,long Until)> support=new(CI);
    internal static async Task<string> Resolve(Recipe plan,CancellationToken ct){
        if(plan.Hardware=="CPU"||plan.Codec=="VP9")return "CPU";
        string[] candidates=plan.Hardware!="auto"?[plan.Hardware]:plan.Codec=="AV1"?["nvenc"]:["nvenc","qsv","amf"];
        string exe=Find("ffmpeg");
        await probing.WaitAsync(ct);
        try{
            foreach(var device in candidates){
                string codec=CodecName(plan.Codec,device);
                string key=exe+"|"+codec;
                if(!support.TryGetValue(key,out var hit)||Environment.TickCount64>=hit.Until){
                    // Listing an encoder proves only that it was compiled in. Actually open it.
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(8));
                    bool ok=false;
                    try{
                        var args=Base();
                        args.AddRange(["-f","lavfi","-i","color=black:s=320x240:r=25","-an","-frames:v","1","-c:v",codec]);
                        if(device=="nvenc")args.AddRange(["-preset","p5","-tune","hq"]);
                        args.AddRange(["-f","null","-"]);
                        await Run("ffmpeg",args,timeout.Token);ok=true;
                    }catch(OperationCanceledException)when(!ct.IsCancellationRequested){}
                    catch(IOException){ct.ThrowIfCancellationRequested();}
                    hit=(ok,Environment.TickCount64+(ok?600000:60000));
                    support[key]=hit;
                }
                if(hit.Ok)return device;
            }
            return "CPU";
        }finally{probing.Release();}
    }

    internal static bool TenBit(VideoSpec v)=>v.Pixel.Contains("10",StringComparison.Ordinal);
    internal static IEnumerable<EncodeRoute> Routes(Recipe r,VideoSpec v,string device){
        // Keep decoded frames on the GPU only when there is no CPU filter or format conversion.
        if(device=="nvenc"&&r.HardwareDecode&&r.Height==0&&v.Width%2==0&&v.Height%2==0&&
            (v.Pixel is "nv12" or "yuv420p"||(v.Pixel is "yuv420p10le" or "p010le")&&r.Codec!="H.264")&&
            v.Codec is "h264" or "hevc" or "av1" or "vp9" or "mpeg2video")
            yield return new(device,true);
        if(device!="CPU")yield return new(device);
        yield return new("CPU");
    }

    internal sealed class EncoderError(string message):IOException(message);
    internal static bool CanRetry(string error){
        string[] permanent=["No space left","Permission denied","Access is denied","Input/output error","No such file",
            "Invalid data found","Error opening input","Disk full","Read-only file system","File exists","Network is unreachable"];
        return !permanent.Any(s=>error.Contains(s,StringComparison.OrdinalIgnoreCase));
    }
    internal static async Task<Result> WithFallback(Recipe plan,VideoSpec spec,string device,
        Func<EncodeRoute,string,Task<Result>> attempt,CancellationToken ct){
        string why=device=="CPU"&&plan.Hardware!="CPU"?"Hardware unavailable": "";
        foreach(var route in Routes(plan,spec,device)){
            ct.ThrowIfCancellationRequested();
            bool cpu=route.Device=="CPU";
            if(cpu)await cpuSlot.WaitAsync(ct);
            try{
                ct.ThrowIfCancellationRequested();
                return await attempt(route,why);
            }catch(EncoderError ex)when(!cpu&&CanRetry(ex.Message)){
                ct.ThrowIfCancellationRequested();
                why=route.Nvdec?"Retry with CPU decoding":"GPU encode failed";
            }finally{if(cpu)cpuSlot.Release();}
        }
        throw new IOException("No usable encoder.");
    }
}
