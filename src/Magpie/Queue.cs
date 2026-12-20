using Microsoft.Win32;
namespace Magpie;
public partial class Shell {
    sealed class Job(Asset file,Recipe plan){
        public Asset Source=file;public Recipe Plan=plan;
        public string Status="Waiting";
        public double Progress;
        public bool Done,Replaced;
        public string? Output;
        public long OutputBytes;
        public PendingReview? Review;
        public CancellationTokenSource? Stop;
        public EncodeStats? Stats;
        public bool Waiting=>!Done&&Stop==null;
        public bool Active=>Stop!=null;
        public void Cancel(){
            if(Done)return;
            if(Stop is { } stop){Status="Canceling…";stop.Cancel();}
            else {Done=true;Status="Canceled";}
        }
    }
    readonly List<Job> jobs=[];
    readonly EncodingPool pool=new();
    bool running=>pool.Running;
    bool paused,stopping;
    int Limit=>Engine.Slots(cfg.ParallelJobs,Engine.Nvidia.Value);
    bool IsPending(Asset a)=>LockedFile(a.FileName)||cfg.Pending.Any(r=>CI.Equals(r.Original.Path,a.FileName)||CI.Equals(r.Copy.Path,a.FileName));
    void Compress(List<Asset> files,bool trim=false){
        if(stopping)return;
        var list=files.Where(x=>x.Movie&&!IsPending(x)).DistinctBy(x=>x.FileName,CI).ToList();
        if(list.Count==0){Alert("There are no new videos to queue.");return;}
        var d=new Sheet(this,trim?"Export clip":"Make smaller",625);
        string input=(list.Count==1?list[0].Name:$"{list.Count:N0} videos")+"   ·   "+Util.Size(list.Sum(a=>a.Bytes));
        var controls=d.Add(new EncodeOptions(cfg,input,trim));
        var choices=new Dictionary<string,TrackChoice>(CI);
        controls.Tracks.Click+=(_,_)=>{
            var panel=new TrackPicker(list,controls.SampleBasis(),choices);
            var window=new Window{Owner=d,Title="Audio & subtitles",Content=panel,ShowInTaskbar=false,
                Style=(Style)Application.Current.FindResource(typeof(Window)),WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(720,SystemParameters.WorkArea.Width*.95),Height=Math.Min(730,SystemParameters.WorkArea.Height*.93),
                MinWidth=490,MinHeight=420};
            if(window.ShowDialog()==true){
                choices=panel.Choices;
                controls.TrackSummary=list.Count==1?panel.Counts:$"Custom tracks for {choices.Count:N0} of {list.Count:N0} videos.";
                controls.DescribeTracks();
            }
        };
        if(list.Count!=files.Count)d.Text("Photos and queued files are excluded.");
        TextBox? start=null,end=null;
        if(trim){
            start=d.Input("Start in seconds",pointA>=0?(pointA/1000d).ToString("0.###",CultureInfo.InvariantCulture):"0");
            end=d.Input("End in seconds",(Math.Max(0,pointB>=0?pointB:player?.Length??0)/1000d).ToString("0.###",CultureInfo.InvariantCulture));
        }
        var destinations=trim?new[]{"Beside original","Compressed subfolder","Choose another folder"}:
            new[]{"Beside original","Replace after preview","Compressed subfolder","Choose another folder"};
        var destination=d.PickOne("After encoding",destinations);
        Destination Policy()=>trim&&destination.SelectedIndex>0?(Destination)(destination.SelectedIndex+1):(Destination)destination.SelectedIndex;
        var suffix=d.Check("Add “ - compressed” to the filename");suffix.Visibility=Vis(!trim);
        var location=d.Add(new DockPanel());var browse=Btn("Choose…",()=>{});
        DockPanel.SetDock(browse,Dock.Right);location.Children.Add(browse);
        var path=Label("Select an output folder",13,"Muted");path.Margin=new(4);location.Children.Add(path);
        string folder="";
        browse.Click+=(_,_)=>{var picker=new OpenFolderDialog{Title="Save encoded copies in"};if(picker.ShowDialog(d)==true){folder=picker.FolderName;path.Text=folder;path.ToolTip=folder;}};
        var outputInfo=d.Text("");
        void UpdateOutput(){
            var policy=Policy();location.Visibility=Vis(policy==Destination.Custom);
            var sample=new Recipe(Format:controls.Container,End:trim?1:0,Suffix:!trim&&suffix.IsChecked==true);
            string name=Engine.OutputName(list[0].Name,sample);
            outputInfo.Text=policy==Destination.Review?
                $"After approval   ·   {name}\nReview each copy in Encoding queue. The original stays recoverable after replacement.":
                $"Output   ·   {name}\nExisting names get a number. Originals stay in place.";
        }
        destination.SelectionChanged+=(_,_)=>UpdateOutput();controls.Changed+=UpdateOutput;
        suffix.Click+=(_,_)=>UpdateOutput();UpdateOutput();
        var error=d.Text("");error.SetResourceReference(ForegroundProperty,"DeleteText");error.Visibility=Visibility.Collapsed;
        Recipe plan=new();
        bool Validate(){
            bool Fail(string msg){error.Text=msg;error.Visibility=Visibility.Visible;return false;}
            if(Policy()==Destination.Custom&&string.IsNullOrWhiteSpace(folder))return Fail("Choose an output folder.");
            double from=0,to=0;
            if(trim&&(!double.TryParse(start!.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out from)||!double.TryParse(end!.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out to)||!double.IsFinite(from)||!double.IsFinite(to)||from<0||from>=to))return Fail("Enter a valid start and end time.");
            try{plan=controls.Plan(folder,from,to);}catch(ArgumentException ex){return Fail(ex.Message);}
            if(plan.Format!="MKV"&&choices.Values.Any(c=>c.SubtitleCount>0))
                return Fail($"Choose MKV or uncheck the selected subtitles in Audio & subtitles before using {plan.Format}.");
            return true;
        }
        d.OK(trim?"Export clip":"Queue "+list.Count.ToString("N0")+" video"+(list.Count>1?"s":""),Validate);
        if(!trim){
            var compare=Btn("Compare samples…",()=>{
                var test=new SampleDialog(list,controls.SampleBasis(),Engine.Slots(controls.Limit.SelectedIndex,Engine.Nvidia.Value),choices){Owner=d};
                if(test.ShowDialog()==true&&test.Choice is SampleResult chosen){
                    controls.ApplySample(chosen);
                    error.Visibility=Visibility.Collapsed;
                    if(controls.Parent is FrameworkElement parent)parent.BringIntoView(new Rect(0,0,1,1));
                }
            },"\uE8B3","QuietAction","Test HEVC and AV1 on matching scenes before queuing");
            d.Foot.Children.Insert(0,compare);
        }
        if(d.ShowDialog()!=true||stopping)return;
        controls.SavePreferences();db.Save();
        plan=plan with{Folder=Policy()==Destination.Custom?folder:"",SaveAs=Policy(),Suffix=!trim&&suffix.IsChecked==true};
        foreach(var a in list)jobs.Add(new(a,plan with{Tracks=choices.GetValueOrDefault(a.FileName)}));
        _=Drain();
    }

    void ShowActivity(){
        if(closing||stopping)return;
        var active=jobs.Where(j=>j.Active).ToList();
        if(active.Count==0){JobProgress.Visibility=Visibility.Collapsed;UpdateQueueLabel();return;}
        JobProgress.Visibility=Visibility.Visible;JobProgress.Value=active.Average(j=>j.Progress);
        Jobs.Content=Caption("\uE9D9",paused?"Pausing…":$"Encoding  ·  {active.Count} active");
        string report=active.Count==1?active[0].Source.Name+"    "+active[0].Status:
            $"{active.Count} encoding    ·    {jobs.Count(j=>j.Waiting):N0} waiting";
        var left=active.Select(j=>j.Stats?.Remaining).ToArray();
        if(left.All(x=>x.HasValue))report+=$"    ·    ~{EncodeStats.Time(left.Max()!.Value)} left in active jobs";
        Note(report);
    }
    async Task RunJob(Job j){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        j.Stop=stop;j.Status="Reading video";ShowActivity();
        var updates=new Progress<(double Progress,string Status,EncodeStats? Stats)>(s=>{
            if(j.Done||closing||stop.IsCancellationRequested)return;
            j.Progress=s.Progress;j.Status=s.Status;j.Stats=s.Stats;ShowActivity();
        });
        try{
            var result=await Task.Run(async()=>{
                EncodeStats? stats=null;
                IProgress<(double,string,EncodeStats?)> sink=updates;
                return await Engine.Encode(j.Source,j.Plan,(p,msg)=>sink.Report((p,msg,stats)),stop.Token,s=>stats=s);
            });
            j.Output=result.Output;j.OutputBytes=result.Size;j.Status=result.Note;
            if(result.Encoder!="")j.Stats=new(result.Encoder,result.Retry);
            if(result.Output!=null){
                var meta=j.Source.Data.Copy();
                if(j.Plan.End>0)meta.Marks.Clear();
                db.Put(result.Output,meta);
                ChangedPath(result.Output);
                if(j.Plan.SaveAs==Destination.Review){
                    j.Review=new(FileSnapshot.Of(j.Source),FileSnapshot.Of(Asset.Read(result.Output)),j.Plan);
                    cfg.Pending.Add(j.Review);db.Save();j.Status="Ready for review   ·   "+result.Note;
                }
            }
        }catch(OperationCanceledException){j.Status="Canceled";}
        catch(Exception ex){j.Status="Failed · "+ex.Message;}
        finally{j.Stop=null;j.Done=true;j.Progress=1;ShowActivity();}
    }
    Task? StartNext(){
        if(stopping||paused||closing)return null;
        bool cpuBusy=jobs.Any(j=>j.Active&&(j.Plan.Hardware=="CPU"||j.Stats?.Encoder=="CPU"));
        var next=jobs.FirstOrDefault(j=>j.Waiting&&(!cpuBusy||j.Plan.Hardware!="CPU"));
        return next==null?null:RunJob(next);
    }
    async Task Drain(){
        if(closing||stopping)return;
        bool already=running;
        await pool.Start(()=>Limit,StartNext);
        if(already||running||closing||stopping)return;
        if(!jobs.Any(j=>j.Waiting))paused=false;
        UpdateQueueLabel();
        if(dirtyPaths.Count!=0)await FlushChanges();
        if(!closing&&!running)Note(paused?"Queue paused":$"Queue complete    ·    {jobs.Count(j=>j.Output!=null):N0} copies    ·    See encoding queue");
    }
    async Task StopAndExit(){
        stopping=true;
        foreach(var j in jobs.Where(j=>j.Active).ToList())j.Cancel();
        Note("Stopping encoders and removing unfinished copies…");
        await Task.Yield();
        await pool.Completion;
        stopping=false;Close();
    }

    sealed record QueueRow(Job Job,TextBlock Name,TextBlock State,TextBlock Stats,ProgressBar Bar,Button Cancel,Button Compare,Button Reveal);
    void ShowQueue(){
        var d=new Sheet(this,"Encoding queue",794);
        var summary=d.Add(new Border{Style=(Style)FindResource("Feature")});
        var top=new StackPanel();summary.Child=top;
        var metrics=new System.Windows.Controls.Primitives.UniformGrid{Columns=4};top.Children.Add(metrics);
        TextBlock Metric(string title){
            var cell=new StackPanel();metrics.Children.Add(cell);
            cell.Children.Add(new TextBlock{Text=title,Style=(Style)FindResource("Overline")});
            var t=Label("—",20,"Ink",true);t.Margin=new(0,5,0,0);cell.Children.Add(t);return t;
        }
        var active=Metric("ACTIVE");var waiting=Metric("WAITING");var done=Metric("FINISHED");var savings=Metric("SIZE REDUCTION");
        savings.ToolTip="Difference between source sizes and completed full video copies. Originals and backups still occupy space.";
        var total=new ProgressBar{Maximum=1,Height=6,Margin=new(0,14,0,0)};top.Children.Add(total);
        var tools=d.Add(new DockPanel{Margin=new(0,12,0,8)});
        var limit=new ComboBox{ItemsSource=EncodeOptions.Limits(),SelectedIndex=Math.Clamp(cfg.ParallelJobs,0,4),Width=185};
        limit.SelectionChanged+=(_,_)=>{if(limit.SelectedIndex>=0){cfg.ParallelJobs=limit.SelectedIndex;db.Save();_=Drain();}};
        var restore=Btn("Original backups",()=>ShowOriginals(d),"\uE777","Flat");
        DockPanel.SetDock(restore,Dock.Right);tools.Children.Add(restore);
        var l=Label("Parallel jobs",13,"Muted",true);l.Margin=new(2,0,9,0);tools.Children.Add(l);
        limit.HorizontalAlignment=HorizontalAlignment.Left;tools.Children.Add(limit);
        var status=d.Text("");
        var panel=d.Add(new StackPanel());
        var rows=new List<QueueRow>();
        var pages=d.Add(Row());pages.HorizontalAlignment=HorizontalAlignment.Center;
        int page=0;const int rowsPerPage=25;
        var previous=Btn("Previous",()=>page--);var next=Btn("Next",()=>page++);
        var pageLabel=Label("",13,"Muted");pageLabel.Margin=new(12,0,12,0);
        pages.Children.Add(previous);pages.Children.Add(pageLabel);pages.Children.Add(next);
        QueueRow CreateRow(Job j){
            var card=new Border{Style=(Style)FindResource("Card"),Padding=new(14,10,12,10),Margin=new(0,0,0,7)};
            panel.Children.Add(card);
            var box=new StackPanel();card.Child=box;
            var line=new DockPanel();box.Children.Add(line);
            var actions=Row();DockPanel.SetDock(actions,Dock.Right);line.Children.Add(actions);
            var stop=Btn("Cancel",()=>{j.Cancel();if(!jobs.Any(x=>!x.Done)){paused=false;UpdateQueueLabel();}},"","Flat");actions.Children.Add(stop);
            var compare=Btn("",()=>Compare(d,j),"",j.Review!=null?"Primary":"");actions.Children.Add(compare);
            var show=IconBtn("\uE8B7","Show file",()=>{if(j.Output!=null)Explore(j.Output);});actions.Children.Add(show);
            var name=Label(j.Source.Name,14,"Ink",true);name.ToolTip=j.Source.FileName;line.Children.Add(name);
            var state=Label("",13,"Muted");state.TextWrapping=TextWrapping.Wrap;state.MaxHeight=56;box.Children.Add(state);
            var bar=new ProgressBar{Maximum=1,Height=5,Margin=new(0,9,0,3)};box.Children.Add(bar);
            var stats=Label("",12,"Accent",true);stats.Margin=new(0,5,0,0);box.Children.Add(stats);
            return new(j,name,state,stats,bar,stop,compare,show);
        }
        Button pause=Btn("",()=>{paused=!paused;ShowActivity();_=Drain();});
        var stopAll=Btn("Stop active",()=>{paused=true;foreach(var j in jobs.Where(j=>j.Active).ToArray())j.Cancel();});
        var clear=Btn("Clear waiting",()=>{foreach(var j in jobs.Where(j=>j.Waiting))j.Cancel();if(!jobs.Any(j=>!j.Done))paused=false;UpdateQueueLabel();});
        var purge=Btn("Clear finished",()=>{jobs.RemoveAll(j=>j.Done&&j.Review==null);d.Close();});
        if(jobs.Count>0)foreach(var b in new[]{pause,stopAll,clear,purge})d.Foot.Children.Insert(d.Foot.Children.Count-1,b);
        int lastFinished=-1,lastRunning=-1,lastPage=-1;
        void Update(){
            int n=jobs.Count,runningCount=jobs.Count(j=>j.Active),finished=jobs.Count(j=>j.Done),pending=n-runningCount-finished;
            restore.Visibility=Vis(cfg.Originals.Any(x=>x.Replacement!=null));purge.IsEnabled=jobs.Any(j=>j.Done&&j.Review==null);
            pause.Content=paused?"Resume":"Pause after active";pause.IsEnabled=paused||pending>0;stopAll.IsEnabled=runningCount>0;clear.IsEnabled=pending>0;
            active.Text=$"{runningCount} / {Limit}";waiting.Text=pending.ToString("N0");done.Text=finished.ToString("N0");
            long diff=jobs.Where(j=>j.Output!=null&&j.Plan.End==0&&j.OutputBytes>0).Sum(j=>j.Source.Bytes-j.OutputBytes);
            savings.Text=(diff<0?"−":"")+Util.Size(Math.Abs(diff));total.Value=n==0?0:(finished+jobs.Where(j=>j.Active).Sum(j=>j.Progress))/n;
            var rates=jobs.Where(j=>j.Active).Select(j=>j.Stats?.Remaining).ToList();
            status.Text=n==0?"Select videos and choose Make smaller to start a batch.":paused?"Paused. Active encodes can finish.":runningCount>0?
                (rates.All(t=>t.HasValue)?$"Active videos finish in about {EncodeStats.Time(rates.Max()!.Value)}.":"Measuring encoding speed…"):
                $"{jobs.Count(j=>j.Output!=null):N0} copies created    ·    {jobs.Count(j=>j.Review!=null):N0} awaiting review";
            int max=Math.Max(0,(n-1)/rowsPerPage);page=Math.Clamp(page,0,max);
            if(finished!=lastFinished||runningCount!=lastRunning||lastPage!=page){
                lastFinished=finished;lastRunning=runningCount;lastPage=page;
                var visible=jobs.OrderBy(j=>j.Active?0:j.Review!=null?1:j.Waiting?2:3).Skip(rowsPerPage*page).Take(rowsPerPage).ToArray();
                if(!rows.Select(r=>r.Job).SequenceEqual(visible)){
                    panel.Children.Clear();rows.Clear();foreach(var j in visible)rows.Add(CreateRow(j));
                }
                pages.Visibility=Vis(max>0);previous.IsEnabled=page>0;next.IsEnabled=page<max;pageLabel.Text=$"{page+1} of {max+1}";
            }
            foreach(var r in rows){
                var j=r.Job;
                var encoder=j.Stats?.Encoder;
                r.Name.Text=j.Source.Name+"    ·    "+j.Plan.Codec+" / "+j.Plan.Format+(encoder!=null?"    ·    "+encoder:"");
                r.Name.ToolTip=r.Name.Text+"\n"+j.Source.FileName;
                r.State.Text=j.Status;r.State.ToolTip=j.Status;
                if(j.Status.StartsWith("Failed"))r.State.SetResourceReference(ForegroundProperty,"DeleteText");
                var detail=j.Active?j.Stats?.Live(j.Source.Bytes):null;
                r.Stats.Text=string.Join("    ·    ",new[]{j.Stats?.Retry,detail}.Where(s=>!string.IsNullOrEmpty(s)));
                r.Stats.Visibility=Vis(r.Stats.Text!="");r.Bar.Value=j.Progress;r.Bar.Visibility=Vis(j.Active);
                r.Cancel.Visibility=Vis(!j.Done);r.Cancel.IsEnabled=j.Stop?.IsCancellationRequested!=true;
                r.Reveal.Visibility=Vis(j.Output!=null);r.Compare.Visibility=Vis(j.Output!=null&&!j.Replaced);
                r.Compare.Content=j.Review!=null?"Review replacement":"Compare";
            }
        }
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        timer.Tick+=(_,_)=>Update();timer.Start();
        try{Update();d.ShowDialog();}finally{timer.Stop();}
    }
}
