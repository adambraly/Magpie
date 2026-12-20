namespace Magpie;

public record VideoSpec(double Seconds,int Width,int Height,string Codec,int Audios,int Subs,string Color,string Pixel,double Fps=0,double AudioBps=0,MediaTrack[]? Tracks=null,int Attachments=0);
public enum Destination {Beside,Review,Subfolder,Custom}
public record Recipe(bool Auto=true,string Codec="HEVC",string Format="MKV",int Quality=24,int Height=0,int Fps=0,string Audio="Copy",string Hardware="auto",int Minimum=10,int Target=0,string Folder="",double Start=0,double End=0,Destination SaveAs=Destination.Beside,bool Suffix=false,bool HardwareDecode=true,TrackChoice? Tracks=null);
public record Result(string? Output,long Size,string Note,string Encoder="",string Retry="");
public static partial class Engine {
    public static string Bin="";
    static string Find(string tool) {
        foreach(string d in new[]{Bin,Path.Combine(AppContext.BaseDirectory,"ffmpeg"),AppContext.BaseDirectory}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(';').Reverse())){
            if(string.IsNullOrWhiteSpace(d)||!Path.IsPathFullyQualified(d.Trim('"')))continue;
            string p=Path.Combine(d.Trim('"'),tool+".exe"); if(File.Exists(p))return p;
        }
        throw new IOException($"Can't find {tool}. Extract the entire Magpie ZIP or choose the FFmpeg bin folder in Settings → Encoding.");
    }
    public static string Tools=>Path.GetDirectoryName(Find("ffmpeg"))!;
    static string Num(double n)=>n.ToString("0.###",CultureInfo.InvariantCulture);
    static double Parse(string? text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var d)&&double.IsFinite(d)?d:0;
    static ProcessStartInfo Command(string tool,List<string> args){
        var info=new ProcessStartInfo(Find(tool)){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
        foreach(var a in args)info.ArgumentList.Add(a);
        return info;
    }
    static async Task<string> Run(string tool,List<string> args,CancellationToken ct,Action<ProgressReader>? progress=null) {
        ct.ThrowIfCancellationRequested();
        using Process pr=new(){StartInfo=Command(tool,args)};
        pr.Start();
        using var reg=ct.Register(()=>{try{pr.Kill(true);}catch{}});
        var errors=pr.StandardError.ReadToEndAsync();
        string output="";
        if(progress==null)output=await pr.StandardOutput.ReadToEndAsync();
        else {
            var block=new ProgressReader();
            while(await pr.StandardOutput.ReadLineAsync() is string line)if(block.Read(line))progress(block);
        }
        await pr.WaitForExitAsync();ct.ThrowIfCancellationRequested();
        string err=(await errors).Trim();
        if(pr.ExitCode!=0)throw new EncoderError(err.Length>0?err[..Math.Min(1000,err.Length)]:tool+" could not process this file.");
        return output;
    }
    public static async Task<VideoSpec> Probe(string path,CancellationToken ct) {
        var json=await Run("ffprobe",["-v","error","-protocol_whitelist","file,pipe","-show_entries","format=duration:"+StreamFields,"-of","json","-i",path],ct);
        using var doc=JsonDocument.Parse(json);
        var streams=doc.RootElement.GetProperty("streams").EnumerateArray().ToList();
        var v=streams.FirstOrDefault(s=>Prop(s,"codec_type")=="video"&&(!s.TryGetProperty("disposition",out var disp)||Prop(disp,"attached_pic")!="1"));
        if(v.ValueKind!=JsonValueKind.Object)throw new IOException("No video stream found.");
        static double Rate(string fraction){
            var p=fraction.Split('/');
            return p.Length==2&&Parse(p[1])>0?Parse(p[0])/Parse(p[1]):0;
        }
        double fps=Rate(Prop(v,"avg_frame_rate"));
        double seconds=Parse(Prop(doc.RootElement.GetProperty("format"),"duration"));
        var tracks=streams.Where(s=>Prop(s,"codec_type") is "audio" or "subtitle").Select(s=>ReadTrack(s,seconds));
        return WithTracks(new(seconds,(int)Parse(Prop(v,"width")),(int)Parse(Prop(v,"height")),Prop(v,"codec_name"),
            0,0,Prop(v,"color_transfer"),Prop(v,"pix_fmt"),fps>0?fps:Rate(Prop(v,"r_frame_rate")),
            Attachments:streams.Count(s=>Prop(s,"codec_type")=="attachment")),tracks);
    }
    static List<string> Base()=>["-nostdin","-hide_banner","-loglevel","error","-n","-protocol_whitelist","file,pipe"];
    public static async Task Still(string path,long ms,string dest,bool small,CancellationToken ct,bool videoOnly=false,int edge=GalleryLayout.StandardPreview){
        var a=Base();if(ms>0)a.AddRange(["-ss",Num(ms/1000d)]);
        a.AddRange(["-i",path,"-map",videoOnly?"0:V:0":"0:v:0","-frames:v","1","-an","-threads","1"]);
        if(small)a.AddRange(["-vf",$"scale={edge}:{edge}:force_original_aspect_ratio=decrease"]);
        a.AddRange(["-update","1",dest]);await Run("ffmpeg",a,ct);
        if(!File.Exists(dest))throw new IOException("No frame at this position.");
    }
    internal static List<string> Args(Asset src,VideoSpec spec,Recipe r,EncodeRoute route,string path,double start,double duration,bool test) {
        var a=Base();a.AddRange(["-progress","pipe:1","-nostats"]);
        if(route.Nvdec)a.AddRange(["-hwaccel","cuda","-hwaccel_output_format","cuda"]);
        if(start>0)a.AddRange(["-ss",Num(start)]);
        a.AddRange(["-i",src.FileName]);
        var inputs=SideInputs(spec,test);
        foreach(string file in inputs){
            a.AddRange(["-protocol_whitelist","file","-format_whitelist",SubtitleFormats]);
            if(start>0)a.AddRange(["-ss",Num(start)]);
            a.AddRange(["-i",file]);
        }
        if(duration>0)a.AddRange(["-t",Num(duration)]);
        a.AddRange(["-map","0:V:0","-map_metadata","0"]);
        MapTracks(a,spec,r,inputs,test);
        if(test||r.End>0)a.AddRange(["-map_chapters","-1"]);
        var codec=CodecName(r.Codec,route.Device);
        a.AddRange(["-c:v",codec,"-threads","4"]);
        if(route.Device=="nvenc")a.AddRange(["-preset","p5","-tune","hq"]);
        if(codec=="libx265")a.AddRange(["-preset","fast","-x265-params","pools=4:frame-threads=2:log-level=error"]);
        if(codec=="libx264")a.AddRange(["-preset","fast"]);
        if(codec=="libaom-av1"||codec=="libvpx-vp9")a.AddRange(["-cpu-used","5","-row-mt","1"]);
        if(r.Target>0) {
            double seconds=r.End>0?r.End-r.Start:spec.Seconds;
            int kb=(int)(r.Target*8388.608*.975/seconds)-(r.Audio=="Remove"?0:160*spec.Audios);
            if(kb<64)throw new IOException("Target too small for this duration and audio selection.");
            a.AddRange(["-b:v",kb+"k"]);
        }else {
            int quality=r.Auto?(route.Device=="CPU"?(r.Codec=="AV1"?28:24):(r.Codec=="AV1"?24:20)):r.Quality;
            string q=quality.ToString(CultureInfo.InvariantCulture);
            switch(route.Device){
                case "nvenc":a.AddRange(["-rc","vbr","-cq",q,"-b:v","0"]);break;
                case "qsv":a.AddRange(["-global_quality",q]);break;
                case "amf":a.AddRange(["-rc","cqp","-qp_i",q,"-qp_p",q]);break;
                default:a.AddRange(["-crf",q]);if(r.Codec is "AV1" or "VP9")a.AddRange(["-b:v","0"]);break;
            }
        }
        if(!route.Nvdec){
            string scale=r.Height>0?$"scale=-2:trunc(min(ih\\,{r.Height})/2)*2,":"";
            bool ten=TenBit(spec)&&r.Codec is "HEVC" or "AV1";
            string pixel=ten?(route.Device=="CPU"?"yuv420p10le":"p010le"):"yuv420p";
            a.AddRange(["-vf",scale+"pad=ceil(iw/2)*2:ceil(ih/2)*2","-pix_fmt",pixel]);
        }
        if(r.Fps>0)a.AddRange(["-r",r.Fps.ToString()]);
        if(r.Format=="MP4"){a.AddRange(["-movflags","+faststart"]);if(r.Codec=="HEVC")a.AddRange(["-tag:v","hvc1"]);}
        a.Add(path);return a;
    }
    public static string OutputName(string source,Recipe r){
        string ext="."+r.Format.ToLowerInvariant();
        if(CI.Equals(ext,Path.GetExtension(source)))ext=Path.GetExtension(source);
        return Path.GetFileNameWithoutExtension(source)+(r.End>0?" - clip":r.Suffix?" - compressed":"")+ext;
    }
    public static string OutputFolder(Asset src,Recipe r)=>
        r.SaveAs==Destination.Subfolder?Path.Combine(src.Dir,"Compressed"):
        !string.IsNullOrWhiteSpace(r.Folder)&&r.SaveAs!=Destination.Review?r.Folder:src.Dir;
    internal static string PublishCopy(string tmp,string folder,string name,CancellationToken ct){
        for(int attempt=0;;attempt++){
            ct.ThrowIfCancellationRequested();
            string path=Fresh(folder,name);
            try{File.Move(tmp,path,false);return path;}
            catch(IOException)when(attempt<16&&File.Exists(path)&&File.Exists(tmp)){}
        }
    }
    public static async Task<Result> Encode(Asset src,Recipe r,Action<double,string> report,CancellationToken ct,Action<EncodeStats>? stats=null) {
        if(r.SaveAs==Destination.Review&&(r.Start!=0||r.End!=0))throw new IOException("Clips cannot replace an original.");
        FileSnapshot.Of(src).Check();
        report(0,"Reading video");
        VideoSpec spec=await Probe(src.FileName,ct);
        if(spec.Seconds<=0)throw new IOException("Video has no reliable duration.");
        if(r.End>0&&(r.End<=r.Start||r.Start<0||r.End>spec.Seconds+0.5))throw new IOException("Invalid clip boundaries.");
        if(r.Auto&&(spec.Color is "smpte2084" or "arib-std-b67"||spec.Pixel.Contains("12")||spec.Pixel.Contains("yuva")))return new(null,0,"Skipped special color format. Review manually.");
        report(0,"Checking audio and subtitles");
        var selected=r.Tracks?.External??[];
        foreach(var file in selected)file.Check();
        spec=SelectedTracks(src,await DiscoverTracks(src,spec,selected.Select(f=>f.Path),ct),r);
        ValidateTracks(spec,r.Format);
        if((r.Tracks?.SubtitleCount is int count&&count!=spec.Subs)||selected.Except(SubtitleFiles(spec.Tracks!)).Any())
            throw new IOException("Subtitle files changed. Review Audio & subtitles.");
        report(0,r.Hardware=="CPU"?"Waiting for CPU":"Checking hardware");
        string device=await Resolve(r,ct);
        if(device=="CPU"&&r.Hardware!="CPU")report(0,"Hardware unavailable · Waiting for CPU");
        return await WithFallback(r,spec,device,async (route,retry)=>{
            var state=new EncodeStats(route.Label,retry);
            stats?.Invoke(state);
            FileSnapshot.Of(src).Check();
            var result=await EncodeOnce(src,spec,r,route,report,ct,state,stats);
            return result with{Encoder=route.Label,Retry=retry};
        },ct);
    }
    static async Task<Result> EncodeOnce(Asset src,VideoSpec spec,Recipe r,EncodeRoute route,Action<double,string> report,
        CancellationToken ct,EncodeStats state,Action<EncodeStats>? stats){
        var folder=OutputFolder(src,r);
        string ext="."+r.Format.ToLowerInvariant();
        string tmp=Path.Combine(folder,FilePrefix+Guid.NewGuid().ToString("N")+ext);
        string sample=Path.Combine(Cache,Guid.NewGuid().ToString("N")+ext);
        double len=r.End>0?r.End-r.Start:spec.Seconds;
        double offset=0;
        try{
            if(r.Auto&&len>12){
                double part=Math.Min(3,len/10);long bytes=0;
                for(int i=0;i<3;i++){
                    report(.05*i,$"Testing sample {i+1} of 3");
                    await Run("ffmpeg",Args(src,spec,r,route,sample,(len-part)*(.12+.38*i),part,true),ct);
                    bytes+=new FileInfo(sample).Length; File.Delete(sample);
                }
                double estimate=bytes*len/(3*part);
                state=state with{EstimatedBytes=(long)estimate};stats?.Invoke(state);
                if(estimate>=src.Bytes*(1-r.Minimum/100d))return new(null,0,"Skipped · estimated savings below "+r.Minimum+"%");
                report(.15,"Estimated output "+Size((long)estimate));offset=.15;
            }
            Directory.CreateDirectory(folder);
            if(!folder.StartsWith(@"\\")&&(new DriveInfo(Path.GetPathRoot(folder)!)).AvailableFreeSpace<16*1024*1024)throw new IOException("Insufficient free space.");
            report(offset,"Encoding");
            await Run("ffmpeg",Args(src,spec,r,route,tmp,r.Start,r.End>0?len:0,false),ct,block=>{
                var t=block.Seconds;
                stats?.Invoke(block.Snapshot(state,len));
                report(offset+Math.Clamp(t/len,0,1)*(.96-offset),"Encoding · "+Clock((long)(t*1000))+" / "+Clock((long)(len*1000)));
            });
            report(.97,"Checking output");
            var file=new FileInfo(tmp);
            if(!file.Exists||file.Length<=0)throw new IOException("Empty output.");
            if(r.Auto&&file.Length>=src.Bytes*(1-r.Minimum/100d))return new(null,0,"Skipped · actual savings below "+r.Minimum+"%");
            var check=await Probe(tmp,ct);
            if(Math.Abs(check.Seconds-len)>Math.Max(1.5,len*.008)||check.Seconds<=0||check.Width==0||check.Height==0)
                throw new IOException("Output failed stream or duration checks.");
            VerifyTracks(spec,check,r);
            var verify=Base();verify.AddRange(["-xerror","-ss",Num(check.Seconds*.46),"-i",tmp,"-map","0:V:0","-frames:v","1","-f","null","-"]);
            await Run("ffmpeg",verify,ct);ct.ThrowIfCancellationRequested();
            FileSnapshot.Of(src).Check();
            foreach(var sidecar in SubtitleFiles(spec.Tracks!))sidecar.Check();
            long size=file.Length;
            string path=PublishCopy(tmp,folder,OutputName(src.Name,r),ct);
            return new(path,size,Size(src.Bytes)+" → "+Size(size)+"   ·   "+EncodeStats.Difference(src.Bytes,size));
        }finally{foreach(string t in new[]{tmp,sample})try{File.Delete(t);}catch{}}
    }
}
