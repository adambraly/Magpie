using Magpie;

internal static class EncodeChecks {
    internal static async Task Run(string scratch,Action<bool,string> check,string[] args){
        var spec=new VideoSpec(120,1920,1080,"h264",1,0,"bt709","yuv420p");
        var source=new Asset{FileName=Path.Combine(scratch,"test.mp4")};
        var auto=new Recipe();
        var av1=auto with{Codec="AV1"};
        check(Engine.Slots(0,"NVIDIA GeForce RTX 5090")==3&&Engine.Slots(0,"NVIDIA GeForce RTX 5090 Laptop GPU")==1&&
            Engine.Slots(0,"")==1&&Engine.Slots(1,"RTX 5090")==1&&Engine.Slots(99,"")==4,"adaptive and manual queue limits");
        var routes=Engine.Routes(av1,spec,"nvenc").ToArray();
        check(routes.SequenceEqual([new EncodeRoute("nvenc",true),new EncodeRoute("nvenc"),new EncodeRoute("CPU")]),"NVDEC to software decoding to CPU");
        check(!Engine.Routes(auto with{Height=720},spec,"nvenc").First().Nvdec&&
            !Engine.Routes(auto with{HardwareDecode=false},spec,"nvenc").First().Nvdec&&
            !Engine.Routes(auto,spec with{Width=319},"nvenc").First().Nvdec,"resizing, odd dimensions and opt-out avoid CUDA surfaces");
        foreach(string codec in new[]{"H.264","HEVC","AV1"}){
            var command=Engine.Args(source,spec,auto with{Codec=codec},routes[0],"copy.mkv",0,0,false);
            check(command.Contains(codec switch{"H.264"=>"h264_nvenc","HEVC"=>"hevc_nvenc",_=>"av1_nvenc"})&&
                command.IndexOf("-hwaccel")<command.IndexOf("-i")&&command.Contains("cuda")&&!command.Contains("-vf")&&
                command.Contains("-cq")&&command.Contains("p5")&&command.Contains("-c:s"),codec+" NVENC arguments");
        }
        check(Engine.Args(source,spec with{Pixel="yuv420p10le"},av1,routes[1],"copy.mkv",0,0,false).Contains("p010le"),"10-bit NVENC system memory input");
        var order=new List<EncodeRoute>();
        var result=await Engine.WithFallback(av1,spec,"nvenc",(route,reason)=>{
            order.Add(route);
            if(route.Device!="CPU")throw new Engine.EncoderError("Encoder unavailable");
            return Task.FromResult(new Result(null,0,"test",route.Label,reason));
        },default);
        check(order.SequenceEqual(routes)&&result.Encoder=="CPU"&&result.Retry!="","GPU failure retries preserve codec and report fallback");
        order.Clear();
        try{
            await Engine.WithFallback(av1,spec,"nvenc",(route,reason)=>{
                order.Add(route);throw new Engine.EncoderError("No space left on device");
            },default);
        }catch(Engine.EncoderError){}
        check(order.Count==1,"no hardware retries after storage errors");
        order.Clear();
        using var cancel=new CancellationTokenSource();
        try{
            await Engine.WithFallback(auto,spec,"nvenc",(route,reason)=>{
                order.Add(route);cancel.Cancel();throw new Engine.EncoderError("Encoder unavailable");
            },cancel.Token);
        }catch(OperationCanceledException){}
        check(order.Count==1,"cancellation prevents retries");
        var reader=new ProgressReader();
        foreach(var s in new[]{"fps=145.20","out_time_us=30000000","speed=2.5x","total_size=1000000"})reader.Read(s);
        var snapshot=reader.Snapshot(new("NVENC"),120);
        check(reader.Read("progress=continue")&&snapshot.Fps==145.2&&snapshot.Speed==2.5&&snapshot.Remaining==36&&snapshot.EstimatedBytes==4000000,"FFmpeg fps, speed, ETA and estimated bytes");
        reader.Read("speed=N/A");check(reader.Snapshot(new("CPU"),120).Remaining==null,"unknown rate has no fake ETA");
        int inUse=0,high=0;
        await Task.WhenAll(Enumerable.Range(0,3).Select(i=>Engine.WithFallback(auto,spec,"CPU",async (_,_)=>{
            high=Math.Max(high,Interlocked.Increment(ref inUse));await Task.Delay(6);Interlocked.Decrement(ref inUse);
            return new Result(null,0,"");
        },default)));
        check(high==1,"one CPU encode during parallel fallback");
        var pool=new EncodingPool();
        int waiting=9,started=0,finished=0,peak=0;
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var three=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Work(){
            int count=Interlocked.Increment(ref started);
            if(count==3)three.TrySetResult();
            peak=Math.Max(peak,count-finished);
            await gate.Task;Interlocked.Increment(ref finished);
        }
        Task? Next()=>waiting-->0?Work():null;
        Task batch=pool.Start(()=>3,Next);
        await three.Task.WaitAsync(TimeSpan.FromSeconds(5));
        check(started==3&&finished==0,"three active jobs start together");
        gate.SetResult();await batch.WaitAsync(TimeSpan.FromSeconds(5));
        check(peak==3&&finished==9&&!pool.Running,"bounded pool refills and drains");
        var directory=Directory.CreateDirectory(Path.Combine(scratch,"collision")).FullName;
        File.WriteAllText(Path.Combine(directory,"same.mkv"),"original");
        var files=await Task.WhenAll(Enumerable.Range(0,3).Select(i=>Task.Run(()=>{
            var tmp=Path.Combine(directory,i+".tmp");File.WriteAllText(tmp,i.ToString());
            return Engine.PublishCopy(tmp,directory,"same.mkv",default);
        })));
        check(files.Distinct().Count()==3&&File.ReadAllText(Path.Combine(directory,"same.mkv"))=="original","concurrent names preserve original and all copies");
        var fast=Engine.Scenes(12339,false);var thorough=Engine.Scenes(12339,true);
        check(fast.Length==3&&fast.All(x=>x.Seconds==5)&&fast[1].Start==6167&&
            thorough.Length==5&&thorough.All(x=>x.Seconds==8),"3 and 5 matching scenes spread across a long video");
        foreach(double length in new[]{1,3.9,4,9.9,10,15,30,60,12339}){
            var spans=Engine.Scenes(length,true);
            if(spans.Any(x=>x.Start<0||x.Start+x.Seconds>length)||spans.Sum(x=>x.Seconds)>length*.51)throw new Exception("Unsafe sample bounds");
        }
        check(Engine.Scenes(2,false).Single().Seconds==1,"short videos use only a portion");
        var projected=Engine.Project(1000,320000,[(1000000L,2d),(2000000L,2d)]);
        check(projected==(790000000,540000000,1040000000),"full size and scene spread add audio once");
        var basePlan=new Recipe(Codec:"VP9",Format:"WebM",Fps:30,Height:720,Hardware:"amf",Audio:"Compress",Target:123);
        var trials=SamplePreset.All.Select(p=>p.Apply(basePlan)).ToArray();
        check(trials.Length==6&&trials.All(r=>!r.Auto&&r.Target==0&&r.Format=="MKV"&&r.Height==720&&r.Fps==30&&r.Audio=="Compress")&&
            trials.Where(r=>r.Codec=="HEVC").Select(r=>r.Quality).SequenceEqual([20,23,28])&&
            trials.Where(r=>r.Codec=="AV1").Select(r=>r.Quality).SequenceEqual([28,31,36]),"six exact manual recipes without bitrate override");
        check(trials.Where(r=>r.Codec=="AV1").All(r=>r.Hardware=="CPU"),"unsupported AV1 hardware switches to CPU");
        var strip=new GalleryLayout(10,2);
        check(strip.StripRange(0,50).StartsWith("Top")&&strip.StripRange(10,50)=="Thumbnails 11–30"&&
            strip.StripRange(30,50).StartsWith("Bottom"),"thumbnail range distinguishes top, middle and bottom");
        check(Engine.MatchSubtitle("Film.mkv","Film.en-US.forced.srt",out string lang,out var flags)&&lang=="eng"&&flags=="forced"&&
            Engine.MatchSubtitle("Film.mkv","Film.Japanese.ass",out lang,out _)&&lang=="jpn"&&
            !Engine.MatchSubtitle("Film.mkv","Film 2.en.srt",out _,out _)&&!Engine.MatchSubtitle("Film.mkv","Film.mp4",out _,out _),
            "match language and flag suffixes without picking up sequels");
        using(var input=new MemoryStream(new byte[Engine.AudioPrefixLimit+4096])){
            await Engine.CopyAudioPrefix(input,Stream.Null,default);
            check(input.Position==Engine.AudioPrefixLimit,"audio fallback cannot read beyond 16 MiB");
        }
        if(args.Length!=2||args[0]!="--codec-tests")return;
        // Optional integration fixture. No GPU or user media is accessed.
        Engine.Bin=args[1];
        Directory.CreateDirectory(Cache);
        await TrackChecks.Run(scratch,check);
        async Task<string> Fixture(string name,string video,string? filter=null){
            string path=Path.Combine(scratch,name+".mp4");
            var start=new ProcessStartInfo(Path.Combine(Engine.Bin,"ffmpeg.exe")){UseShellExecute=false,CreateNoWindow=true};
            foreach(var part in new[]{"-v","error","-f","lavfi","-i",video,"-an","-threads","3","-c:v","libx264","-preset","ultrafast","-fps_mode","passthrough","-n"})start.ArgumentList.Add(part);
            if(filter!=null){start.ArgumentList.Add("-vf");start.ArgumentList.Add(filter);}
            start.ArgumentList.Add(path);
            using var gen=Process.Start(start)!;await gen.WaitForExitAsync();
            if(gen.ExitCode!=0)throw new Exception("Video fixture failed.");return path;
        }
        string video60=await Fixture("motion60","testsrc2=size=1920x1080:rate=60:duration=2");
        string fractional=await Fixture("portrait","testsrc2=size=240x426:rate=30000/1001:duration=2");
        string varied=await Fixture("variable","testsrc2=size=320x180:rate=30:duration=2","select='lt(n,15)+gte(n,15)*not(mod(n,3))'");
        var wall=Stopwatch.StartNew();int frames=0;
        await Engine.PlaySamples(video60,0,video60,0,2,(a,b,t)=>{
            if(frames==0)wall.Restart();
            if(a?.Width!=1920||b?.Height!=1080||a.Pixels.Length!=1920*1080*4||b.Pixels.Length!=1920*1080*4||Math.Abs(t-frames/60d)>.00001)throw new Exception("Native preview mismatch.");
            frames++;return Task.CompletedTask;
        },default);
        check(frames==120,"120 synchronized native 1080p60 pairs in "+wall.ElapsedMilliseconds+" ms after startup");
        int portrait=0,vfr=0;
        await Engine.PlaySamples(fractional,0,varied,0,1,(a,b,time)=>{
            if(a!=null){
                if(a.Width!=240||a.Height!=426||Math.Abs(a.Time-portrait*1001/30000d)>.00001)throw new Exception("Fractional FPS error");
                portrait++;
            }
            if(b!=null){
                if(b.Width!=320||b.Height!=180||Math.Abs(b.Time-(vfr<15?vfr:15+(vfr-15)*3)/30d)>.00001)throw new Exception("Variable FPS error");
                vfr++;
            }
            return Task.CompletedTask;
        },default);
        check(portrait==30&&vfr==20,"independent portrait 29.97 and variable frame timestamps");
        string clip=Path.Combine(scratch,"fixture.mp4");
        var create=new ProcessStartInfo(Path.Combine(Engine.Bin,"ffmpeg.exe")){UseShellExecute=false,CreateNoWindow=true};
        foreach(string word in new[]{"-v","error","-f","lavfi","-i","testsrc2=size=320x240:rate=24:duration=14","-an","-threads","2","-c:v","libx264","-crf","5","-preset","ultrafast","-n",clip})create.ArgumentList.Add(word);
        using var process=Process.Start(create)!;
        await process.WaitForExitAsync();check(process.ExitCode==0,"generate silent 14-second scratch clip");
        var original=Asset.Read(clip);
        var plan=auto with{Hardware="CPU",SaveAs=Destination.Review};
        int sampled=0;var updates=new List<EncodeStats>();
        var copy=await Engine.Encode(original,plan,(_,m)=>{if(m.StartsWith("Testing sample"))sampled++;},default,updates.Add);
        check(copy.Output!=null&&sampled==3&&copy.Size<original.Bytes&&File.Exists(clip)&&updates.Count>2&&
            (await Engine.Probe(copy.Output,default)).Codec=="hevc","Auto HEVC samples, progress and verified review copy");
        var compact=await Engine.Encode(original,plan with{Auto=false,Codec="AV1",Start=1,End=2,SaveAs=Destination.Beside,Audio="Remove",Quality=32},(_,_)=>{},default);
        check(compact.Output!=null&&(await Engine.Probe(compact.Output,default)).Codec=="av1","real AV1 clip and stream check");
        var skip=await Engine.Encode(original,plan with{Minimum=99},(_,_)=>{},default);
        check(skip.Output==null&&skip.Note.StartsWith("Skipped"),"Auto minimum savings honored");
        using var canceled=new CancellationTokenSource();
        try{
            await Engine.Encode(original,plan with{Auto=false},(_,msg)=>{if(msg.StartsWith("Encoding"))canceled.Cancel();},canceled.Token);
            throw new Exception("Ignored cancellation");
        }catch(OperationCanceledException){}
        check(!Directory.EnumerateFiles(scratch,FilePrefix+"*").Any()&&!Directory.EnumerateFiles(Cache).Any(),"cancellation cleans temporary encodes");
        var specTest=await Engine.Probe(clip,default);
        check(specTest.Fps==24&&specTest.Width==320&&specTest.Codec=="h264","comparison input metadata");
        var scenes=Engine.Scenes(specTest.Seconds,false);
        var trialList=new List<SampleResult>();
        string workspace;
        using(var temp=new SampleWorkspace()){
            workspace=temp.Folder;
            foreach(var preset in SamplePreset.All){
                var trial=await Engine.TestPreset(original,specTest,scenes,plan,preset,0,temp,_=>{},default);
                trialList.Add(trial);
                check(trial.Paths.Length==3&&trial.Paths.All(p=>Under(p,workspace)&&File.Exists(p))&&
                    trial.Plan==preset.Apply(plan)&&trial.Bytes>=trial.Low&&trial.Bytes<=trial.High&&trial.Bytes>0,"3 verified clips and weighted projection for "+preset.Label);
            }
            check(trialList.SelectMany(t=>t.Paths).Distinct().Count()==18,"sample filenames are isolated");
            string first=trialList[0].Paths[1],second=trialList[3].Paths[1];
            int pairs=0;
            await Engine.PlaySamples(first,0,second,0,.5,(a,b,time)=>{
                if(a?.Pixels.Length!=320*240*4||b?.Pixels.Length!=320*240*4||Math.Abs(time-pairs/24d)>.0011)throw new Exception("Bad preview pair");
                pairs++;return Task.CompletedTask;
            },default);
            check(pairs==12,"HEVC and AV1 on one preview clock");
            int originalPairs=0;
            await Engine.PlaySamples(clip,scenes[1].Start,first,0,.5,(a,b,time)=>{
                originalPairs++;return Task.CompletedTask;
            },default);
            check(originalPairs==12,"original and test matching playback");
            string still=temp.NewFile("png");
            await Engine.Still(second,800,still,false,default,true);
            check(File.Exists(still)&&new FileInfo(still).Length>0,"full detail paused frame");
            using var partial=new CancellationTokenSource();
            try{
                await Engine.TestPreset(original,specTest,scenes,plan,SamplePreset.All[0],0,temp,_=>partial.Cancel(),partial.Token);
                throw new Exception("Canceled test ran");
            }catch(OperationCanceledException){}
            using var stopPreview=new CancellationTokenSource();
            try{
                await Engine.PlaySamples(first,0,second,0,1,(a,b,time)=>{stopPreview.Cancel();return Task.CompletedTask;},stopPreview.Token);
                throw new Exception("Preview continued");
            }catch(OperationCanceledException){}
            check(Directory.EnumerateFiles(workspace).Count()==19,"test and motion cancellation leaves only completed samples and the still");
        }
        FileSnapshot.Of(original).Check();
        check(!Directory.Exists(workspace)&&Directory.EnumerateFiles(scratch,"*.mp4").Count()==4,"comparison cleanup preserves the inputs");
    }
}
