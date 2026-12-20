namespace Magpie;

// Stream indexes are local to a single input. Never reuse another video's selections.
public sealed record TrackChoice(FileSnapshot Source,string[] Omitted,FileSnapshot[] External,int? SubtitleCount=null);
public sealed record MediaTrack(int Index,string Kind,string Codec,string Language,string Title,string Flags,
    long Bytes,double BitRate,int Channels,FileSnapshot? File=null,string Error="",FileSnapshot? Companion=null){
    internal string Key=>(File?.Path??"")+"#"+Index;
    internal bool Has(string flag)=>Flags.Split('+').Contains(flag);
    internal bool Chosen(TrackChoice? choice)=>choice==null||!choice.Omitted.Contains(Key,CI);
    internal string OutputCodec=>Codec is "mov_text" or "text" or "microdvd" or "sami"?"subrip":Codec;
}

public static partial class Engine {
    internal const string SubtitlePatterns="*.srt;*.ass;*.ssa;*.vtt;*.sup;*.idx;*.sub;*.smi;*.sami;*.mks";
    const string SubtitleFormats="srt,ass,webvtt,sup,vobsub,microdvd,sami,matroska,webm";
    const string StreamFields="stream=index,codec_type,codec_name,bit_rate,channels,width,height,pix_fmt,color_transfer,avg_frame_rate,r_frame_rate"+
        ":stream_disposition:stream_tags=language,title,BPS,BPS-eng,NUMBER_OF_BYTES,NUMBER_OF_BYTES-eng";
    static string Prop(JsonElement obj,string key)=>obj.ValueKind==JsonValueKind.Object&&obj.TryGetProperty(key,out var x)?x.ToString():"";
    static MediaTrack ReadTrack(JsonElement stream,double seconds){
        stream.TryGetProperty("tags",out var tags);
        string Tag(string key)=>Prop(tags,key) is {Length:>0} s?s:Prop(tags,key+"-eng");
        string flags=stream.TryGetProperty("disposition",out var d)?
            string.Join("+",d.EnumerateObject().Where(p=>p.Value.ToString()=="1").Select(p=>p.Name)):"";
        double rate=Parse(Prop(stream,"bit_rate"));
        long bytes=(long)Parse(Tag("NUMBER_OF_BYTES"));
        if(rate<=0)rate=Parse(Tag("BPS"));
        if(rate<=0&&seconds>0&&bytes>0)rate=bytes*8d/seconds;
        if(bytes<=0&&seconds>0)bytes=(long)(rate*seconds/8);
        return new(stream.GetProperty("index").GetInt32(),Prop(stream,"codec_type"),Prop(stream,"codec_name"),
            Tag("language"),Tag("title"),flags,bytes,rate,(int)Parse(Prop(stream,"channels")));
    }
    internal static VideoSpec WithTracks(VideoSpec video,IEnumerable<MediaTrack> tracks){
        var all=tracks.ToArray();
        var audio=all.Where(t=>t.Kind=="audio").ToArray();
        return video with{Tracks=all,Audios=audio.Length,Subs=all.Count(t=>t.Kind=="subtitle"),
            AudioBps=audio.All(t=>t.BitRate>0)?audio.Sum(t=>t.BitRate):0};
    }
    internal static VideoSpec SelectedTracks(Asset video,VideoSpec spec,Recipe recipe){
        if(recipe.Tracks is {} selection&&selection.Source!=FileSnapshot.Of(video))
            throw new IOException("This video's tracks changed. Reopen Audio & subtitles.");
        return WithTracks(spec,spec.Tracks!.Where(t=>t.Chosen(recipe.Tracks)&&(t.Kind!="audio"||recipe.Audio!="Remove")));
    }

    // Only match the video's own name, optionally followed by language and accessibility labels.
    static readonly Lazy<Dictionary<string,string>> Languages=new(()=>{
        var names=new Dictionary<string,string>(CI);
        foreach(var c in CultureInfo.GetCultures(CultureTypes.NeutralCultures)){
            if(c.Name=="")continue;
            string code=c.ThreeLetterISOLanguageName;
            names.TryAdd(c.TwoLetterISOLanguageName,code);names.TryAdd(code,code);names.TryAdd(c.EnglishName,code);
        }
        foreach(string code in "und mul zxx fre ger chi dut cze rum gre wel per alb arm baq bur geo ice mac mao may slo tib".Split(' '))names.TryAdd(code,code);
        return names;
    });
    internal static bool MatchSubtitle(string video,string file,out string language,out string flags){
        language="";flags="";
        string stem=Path.GetFileNameWithoutExtension(video),name=Path.GetFileNameWithoutExtension(file);
        if(!SubtitlePatterns.Split(';').Contains("*"+Path.GetExtension(file),CI)||!name.StartsWith(stem,StringComparison.OrdinalIgnoreCase))return false;
        if(name.Length==stem.Length)return true;
        if(!". _-[".Contains(name[stem.Length]))return false;
        var tags=new HashSet<string>();
        foreach(string part in name[stem.Length..].Split(['.',' ','_','[',']','(',')'],StringSplitOptions.RemoveEmptyEntries)){
            string token=part.Trim('-').ToLowerInvariant();
            if(token is "" or "full" or "sub" or "subs" or "subtitles")continue;
            if(token is "forced" or "default"){tags.Add(token);continue;}
            if(token is "sdh" or "cc"||token=="hi"&&language!=""){tags.Add("hearing_impaired");continue;}
            string[] locale=token.Split('-');
            if(language!=""||!Languages.Value.TryGetValue(locale[0],out string? code)||
                locale.Skip(1).Any(s=>s.Length is not (2 or 4)||!s.All(char.IsAsciiLetter)))return false;
            language=code;
        }
        flags=string.Join("+",tags);
        return true;
    }
    static string SubtitleInput(string path)=>CI.Equals(Path.GetExtension(path),".sub")&&File.Exists(Path.ChangeExtension(path,".idx"))
        ?Path.ChangeExtension(path,".idx"):path;
    static async Task<MediaTrack[]> ExternalTracks(Asset source,string path,CancellationToken ct){
        var file=FileSnapshot.Of(Asset.Read(path));
        try{
            file.Check();
            FileSnapshot? companion=CI.Equals(Path.GetExtension(path),".idx")?FileSnapshot.Of(Asset.Read(Path.ChangeExtension(path,".sub"))):null;
            companion?.Check();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var data=await Run("ffprobe",["-v","error","-protocol_whitelist","file","-format_whitelist",SubtitleFormats,
                "-show_entries",StreamFields,"-of","json","-i",path],timeout.Token);
            using var doc=JsonDocument.Parse(data);
            var subs=doc.RootElement.GetProperty("streams").EnumerateArray().Where(s=>Prop(s,"codec_type")=="subtitle").Select(s=>ReadTrack(s,0)).ToArray();
            if(subs.Length==0)throw new IOException("No readable subtitle streams.");
            if(!MatchSubtitle(source.FileName,path,out var lang,out var flags)){lang=flags="";}
            return subs.Select(t=>t with{File=file,Companion=companion,
                Language=t.Language is "" or "und"?lang:t.Language,
                Flags=string.Join("+",(t.Flags+"+"+flags).Split('+',StringSplitOptions.RemoveEmptyEntries).Distinct()),
                Bytes=subs.Length==1?file.Bytes+(companion?.Bytes??0):t.Bytes}).ToArray();
        }catch(Exception ex)when(ex is IOException or JsonException or OperationCanceledException){
            ct.ThrowIfCancellationRequested();
            return [new(-1,"subtitle",Path.GetExtension(path).TrimStart('.'),"","","",file.Bytes,0,0,file,
                ex is OperationCanceledException?"Subtitle scan timed out.":ex.Message)];
        }
    }
    internal static async Task<VideoSpec> DiscoverTracks(Asset source,VideoSpec spec,IEnumerable<string> added,CancellationToken ct){
        var files=new HashSet<string>(CI);
        foreach(string path in Directory.EnumerateFiles(source.Dir,Path.GetFileNameWithoutExtension(source.Name)+"*")){
            ct.ThrowIfCancellationRequested();
            if(MatchSubtitle(source.FileName,path,out _,out _))files.Add(SubtitleInput(path));
        }
        foreach(string path in added)files.Add(SubtitleInput(path));
        var tracks=spec.Tracks!.ToList();
        foreach(string path in files.Order(CI)){
            ct.ThrowIfCancellationRequested();
            tracks.AddRange(await ExternalTracks(source,path,ct));
        }
        return WithTracks(spec,tracks);
    }
    internal static IEnumerable<FileSnapshot> SubtitleFiles(IEnumerable<MediaTrack> tracks)=>
        tracks.SelectMany(t=>new[]{t.File,t.Companion}).OfType<FileSnapshot>().Distinct();
    internal static void ValidateTracks(VideoSpec spec,string format){
        if(spec.Subs>0&&format!="MKV")
            throw new IOException($"Subtitles are selected. Choose MKV or uncheck the subtitles in Audio & subtitles before using {format}.");
        foreach(var sub in spec.Tracks!.Where(t=>t.Kind=="subtitle")){
            string name=sub.File==null?$"Subtitle stream {sub.Index}":Path.GetFileName(sub.File.Path);
            if(sub.Error!="")throw new IOException($"{name} could not be read. Fix it or uncheck it in Audio & subtitles.\n{sub.Error}");
            if(sub.OutputCodec is not ("subrip" or "ass" or "ssa" or "webvtt" or "hdmv_pgs_subtitle" or "dvd_subtitle" or "dvb_subtitle"))
                throw new IOException($"{name} uses {sub.Codec}, which Magpie cannot preserve. Review Audio & subtitles.");
        }
    }
    static string[] SideInputs(VideoSpec spec,bool test)=>test?[]:
        (spec.Tracks??[]).Where(t=>t.File!=null).Select(t=>t.File!.Path).Distinct(CI).ToArray();
    static void MapTracks(List<string> args,VideoSpec spec,Recipe r,string[] inputs,bool test){
        if(r.Audio!="Remove"){
            if(spec.Tracks==null)args.AddRange(["-map","0:a?"]);
            else{
                int index=0;
                foreach(var track in spec.Tracks.Where(t=>t.Kind=="audio")){
                    args.AddRange(["-map","0:"+track.Index]);
                    if(r.Format=="MKV")args.AddRange(["-disposition:a:"+index++,track.Flags==""?"0":track.Flags]);
                }
            }
            args.AddRange(["-c:a",r.Audio=="Copy"?"copy":r.Format=="WebM"?"libopus":"aac"]);
            if(r.Audio=="Compress")args.AddRange(["-b:a","160k"]);
        }
        if(test||r.Format!="MKV")return;
        if(spec.Tracks==null)args.AddRange(["-map","0:s?","-c:s","copy"]);
        else{
            int index=0;
            foreach(var track in spec.Tracks.Where(t=>t.Kind=="subtitle")){
                int input=track.File==null?0:1+Array.IndexOf(inputs,track.File.Path);
                string id=":s:"+index++;
                args.AddRange(["-map",$"{input}:{track.Index}","-c"+id,track.OutputCodec==track.Codec?"copy":"srt",
                    "-disposition"+id,track.Flags==""?"0":track.Flags]);
                if(track.Language!="")args.AddRange(["-metadata:s"+id,"language="+track.Language]);
                if(track.Title!="")args.AddRange(["-metadata:s"+id,"title="+track.Title]);
            }
        }
        args.AddRange(["-map","0:t?","-c:t","copy"]);
    }
    static void VerifyTracks(VideoSpec expected,VideoSpec actual,Recipe plan){
        if(expected.Audios!=actual.Audios||expected.Subs!=actual.Subs)
            throw new IOException("Audio or subtitle count changed. No output was saved.");
        if(plan.Format!="MKV")return;
        if(expected.Attachments!=actual.Attachments)throw new IOException("An attachment was lost. No output was saved.");
        foreach(string kind in new[]{"audio","subtitle"}){
            var before=expected.Tracks!.Where(t=>t.Kind==kind);
            var after=actual.Tracks!.Where(t=>t.Kind==kind);
            foreach(var (a,b) in before.Zip(after)){
                if((kind=="subtitle"&&a.OutputCodec!=b.Codec)||(kind=="audio"&&plan.Audio=="Copy"&&a.Codec!=b.Codec)||
                    (a.Language is not ("" or "und")&&!CI.Equals(a.Language,b.Language))||
                    (a.Title!=""&&a.Title!=b.Title)||a.Has("default")!=b.Has("default")||a.Has("forced")!=b.Has("forced")||
                    (kind=="subtitle"&&a.Has("hearing_impaired")!=b.Has("hearing_impaired")))
                    throw new IOException($"Could not verify {kind} stream {a.Index} ({a.Codec}, {a.Language}). No output was saved.");
            }
        }
    }
}
