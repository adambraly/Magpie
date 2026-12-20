using Magpie;

internal static class TrackChecks {
    internal static async Task Run(string scratch,Action<bool,string> check){
        string folder=Directory.CreateDirectory(Path.Combine(scratch,"Track tests")).FullName;
        string FileIn(string name)=>Path.Combine(folder,name);
        async Task Generate(params string[] args){
            var info=new ProcessStartInfo(Path.Combine(Engine.Bin,"ffmpeg.exe")){CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=folder};
            foreach(var arg in new[]{"-nostdin","-v","error","-n"}.Concat(args))info.ArgumentList.Add(arg);
            using var p=Process.Start(info)!;await p.WaitForExitAsync();
            if(p.ExitCode!=0)throw new Exception("Could not generate multi-track test video.");
        }
        const string caption="1\n00:00:00,010 --> 00:00:01,000\nTest caption\n\n2\n00:00:01,100 --> 00:00:01,800\nTwo\n";
        File.WriteAllText(FileIn("Captions.srt"),caption);
        File.WriteAllText(FileIn("credits.txt"),"attachment");
        await Generate("-f","lavfi","-i","testsrc2=size=176x144:rate=24:duration=2",
            "-f","lavfi","-i","anullsrc=r=48000:cl=stereo:d=2","-i","Captions.srt",
            "-map","0:v","-map","1:a","-map","1:a","-map","2:s","-map","2:s",
            "-metadata:s:a:0","language=jpn","-metadata:s:a:1","language=eng","-metadata:s:s:0","language=eng",
            "-metadata:s:s:0","title=Dialogue","-metadata:s:s:1","language=fra","-disposition:s:0","default","-disposition:s:1","forced",
            "-c:v","libx264","-threads","2","-c:a","aac","-c:s:0","copy","-c:s:1","ass",
            "-attach","credits.txt","-metadata:s:t","mimetype=text/plain","Fixture.mkv");
        var source=Asset.Read(FileIn("Fixture.mkv"));
        var spec=await Engine.Probe(source.FileName,default);
        var plan=new Recipe(Auto:false,Hardware:"CPU",Codec:"H.264",Folder:Directory.CreateDirectory(FileIn("results")).FullName);
        var side=FileIn("Fixture.es.forced.srt");
        File.WriteAllText(side,caption);
        File.WriteAllText(FileIn("Fixture 2.srt"),caption);
        var discovered=await Engine.DiscoverTracks(source,spec,[],default);
        check(spec.Subs==2&&spec.Audios==2&&spec.Attachments==1&&discovered.Subs==3,"discover standalone and embedded subtitles and attached files");
        var original=discovered.Tracks!;
        var keep=new TrackChoice(FileSnapshot.Of(source),[original.First(t=>t.Kind=="audio").Key,original.First(t=>t.Kind=="subtitle").Key],
            Engine.SubtitleFiles(original).ToArray());
        var filtered=Engine.SelectedTracks(source,discovered,plan with{Tracks=keep});
        check(await Engine.SampleAudioRate(source,filtered,plan with{Audio="Compress"},default)==160000&&
            await Engine.SampleAudioRate(source,filtered,plan with{Audio="Remove"},default)==0,"sample estimates use selected audio only");
        var unknown=Engine.WithTracks(filtered,filtered.Tracks!.Select(t=>t with{BitRate=0}));
        check(await Engine.SampleAudioRate(source,unknown,plan,default)>0,"measure one selected audio track from a non-seekable prefix");
        async Task<VideoSpec> Encode(Recipe r,Asset? input=null){
            var result=await Engine.Encode(input??source,r,(_,_)=>{},default);
            return await Engine.Probe(result.Output!,default);
        }
        var full=await Encode(plan);
        check(full.Subs==3&&full.Audios==2&&full.Attachments==1&&
            full.Tracks!.Any(t=>t.Title=="Dialogue"&&t.Has("default"))&&
            full.Tracks!.Any(t=>t.Codec=="ass"&&t.Has("forced"))&&
            full.Tracks!.Any(t=>t.Language=="spa"&&t.Has("forced")),"MKV keeps language, title, default and forced flags and embeds matching SRT");
        var pick=await Encode(plan with{Tracks=keep,Audio="Compress"});
        check(pick.Subs==2&&pick.Audios==1&&pick.Tracks!.Single(t=>t.Kind=="audio").Language=="eng","manual selection removes only the specified audio and subtitle streams");
        var extra=FileSnapshot.Of(Asset.Read(FileIn("Captions.srt")));
        var added=await Encode(plan with{Tracks=keep with{External=[..keep.External,extra]}});
        check(added.Subs==3,"manually added subtitle with unrelated name");
        foreach(string format in new[]{"MP4","WebM"}){
            try{await Encode(plan with{Format=format});throw new Exception("Silent subtitle loss");}
            catch(IOException ex){check(ex.Message.Contains("MKV"),format+" blocked before dropping subtitles");}
        }
        var none=keep with{Omitted=original.Where(t=>t.Kind=="subtitle").Select(t=>t.Key).ToArray(),External=[]};
        var mp4=await Encode(plan with{Format="MP4",Tracks=none});
        check(mp4.Subs==0&&mp4.Audios==2,"explicit opt-out allows MP4");
        await Generate("-i","Fixture.mkv","-map","0:v","-map","0:s:0","-c:v","copy","-c:s","mov_text","Timed.mp4");
        var timed=await Encode(plan,Asset.Read(FileIn("Timed.mp4")));
        check(timed.Subs==1&&timed.Tracks!.Single().Codec=="subrip","MP4 timed text converted to a switchable MKV subtitle");
        File.WriteAllText(FileIn("Fixture.en.sdh.vtt"),"WEBVTT\n\n00:00:00.050 --> 00:00:01.500\n[Door opens]\n");
        var web=await Encode(plan with{Audio="Remove"});
        check(web.Subs==4&&web.Audios==0&&web.Tracks!.Any(t=>t.Codec=="webvtt"&&t.Has("hearing_impaired")),
            "WebVTT accessibility flag and all subtitles survive audio removal");
        try{await Encode(plan with{Tracks=keep with{SubtitleCount=2}});throw new Exception("Subtitle set changed after review");}
        catch(IOException ex){check(ex.Message.Contains("changed"),"new external subtitles trigger a review of an explicit selection");}
        var broken=FileIn("Fixture.de.srt");
        File.WriteAllText(broken,"bad subtitle");
        try{await Encode(plan);throw new Exception("Unreadable sidecar ignored");}
        catch(IOException ex){check(ex.Message.Contains("Fixture.de.srt"),"bad external subtitle reported by name");}
        File.AppendAllText(side,"\n");
        try{await Encode(plan with{Tracks=keep});throw new Exception("Changed track accepted");}
        catch(IOException ex){check(ex.Message.Contains(side),"changed external subtitle blocked");}
        FileSnapshot.Of(source).Check();
    }
}
