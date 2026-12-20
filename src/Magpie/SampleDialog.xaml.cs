using System.Windows.Threading;
namespace Magpie;

internal partial class SampleDialog:Window {
    readonly List<Asset> files;
    readonly Recipe basis;
    readonly IReadOnlyDictionary<string,TrackChoice>? choices;
    readonly int slots;
    readonly List<SampleRow> rows=[];
    readonly HashSet<Task> pendingFrames=[];
    SampleWorkspace? workspace;
    SampleScene[] scenes=[];
    CancellationTokenSource? tests,preview;
    Task runTask=Task.CompletedTask;
    bool leaving,adjusting,playing;
    Asset source;
    double seconds,panX,panY,displayedAt;
    Point? drag;
    string caveat="";
    internal SampleResult? Choice {get;private set;}
    SampleResult? Selected=>(Results.SelectedItem as ListBoxItem)?.Tag is SampleRow row?row.Result:null;
    SampleResult? Other=>(Reference.SelectedItem as ComboBoxItem)?.Tag as SampleResult;
    static string SizeOf(long bytes)=>Util.Size(bytes);
    static TextBlock Text(string text,double size,string color,bool bold=false){
        var label=new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        label.SetResourceReference(TextBlock.ForegroundProperty,color);return label;
    }
    sealed class SampleRow {
        public readonly SamplePreset Preset;
        public readonly ListBoxItem Item=new(){IsEnabled=false};
        public readonly TextBlock State=Text("Waiting",12,"Muted");
        readonly TextBlock estimate=Text("—",15,"Ink",true);
        readonly TextBlock savings=Text("",12,"Accent",true);
        public SampleResult? Result;
        public int Completed;
        public SampleRow(SamplePreset preset){
            Preset=preset;
            var line=new DockPanel();
            var right=new StackPanel{Margin=new(6,0,0,0),HorizontalAlignment=HorizontalAlignment.Right};
            estimate.TextAlignment=savings.TextAlignment=TextAlignment.Right;
            right.Children.Add(estimate);right.Children.Add(savings);
            DockPanel.SetDock(right,Dock.Right);line.Children.Add(right);
            var left=new StackPanel();left.Children.Add(Text(preset.Label,13.5,"Ink",true));
            State.Margin=new(0,3,0,0);left.Children.Add(State);line.Children.Add(left);
            Item.Content=line;Item.Tag=this;
            System.Windows.Automation.AutomationProperties.SetName(Item,preset.Label);
        }
        public void Finish(SampleResult sample,long original){
            Result=sample;Item.IsEnabled=true;
            State.Text=sample.Setting+"   ·   "+sample.Device;
            estimate.Text=SizeOf(sample.Bytes);
            savings.Text=EncodeStats.Difference(original,sample.Bytes);
            if(sample.Bytes>=original)savings.SetResourceReference(TextBlock.ForegroundProperty,"DeleteText");
            Item.ToolTip=$"{sample.Preset.Label}    ·    {State.Text}\nIndividual scenes project to {SizeOf(sample.Low)} – {SizeOf(sample.High)}."+
                (sample.Retry==""?"":"\n"+sample.Retry);
            System.Windows.Automation.AutomationProperties.SetName(Item,$"{Preset.Label}, {State.Text}, {estimate.Text}, {savings.Text}");
        }
    }

    internal SampleDialog(List<Asset> videos,Recipe settings,int maxJobs,IReadOnlyDictionary<string,TrackChoice>? choices=null){
        this.choices=choices;
        InitializeComponent();Style=(Style)Application.Current.FindResource(typeof(Window));
        Width=Math.Min(Width,SystemParameters.WorkArea.Width*.96);Height=Math.Min(Height,SystemParameters.WorkArea.Height*.93);
        files=videos;source=files[0];basis=settings;slots=Math.Clamp(maxJobs,1,3);
        Sources.ItemsSource=files.Select(x=>x.Name+"   ·   "+x.Dir).ToArray();Sources.SelectedIndex=0;
        if(files.Count>1)Sources.Visibility=Visibility.Visible;
        Coverage.ItemsSource=new[]{"Quick  ·  3 scenes","Extended  ·  5 scenes"};Coverage.SelectedIndex=0;
        Zoom.ItemsSource=new[]{"Fit","1:1 pixels","2×","4×","8×"};Zoom.SelectedIndex=0;
        Run.Click+=(_,_)=>{if(tests!=null){Run.IsEnabled=false;ProgressLabel.Text="Stopping tests…";tests.Cancel();}else Start();};
        Sources.SelectionChanged+=(_,_)=>Start();Coverage.SelectionChanged+=(_,_)=>Start();
        Results.SelectionChanged+=(_,_)=>SelectResult();
        Reference.SelectionChanged+=(_,_)=>RefreshPreview();
        Scene.SelectionChanged+=(_,_)=>{if(!adjusting){SetTime(0);RefreshPreview();}};
        Scrub.ValueChanged+=(_,_)=>{if(!adjusting)RefreshPreview();};
        Play.Click+=(_,_)=>{
            if(!playing){RefreshPreview(true);return;}
            if(Overlay.Visibility==Visibility.Visible){RefreshPreview();return;}
            CancelPreview();playing=false;Play.Content="Play";SetTime(displayedAt);
        };
        Zoom.SelectionChanged+=(_,_)=>{panX=panY=0;TransformViews();};
        CanvasArea.SizeChanged+=(_,_)=>TransformViews();
        CanvasArea.MouseWheel+=(_,e)=>{Zoom.SelectedIndex=Math.Clamp(Zoom.SelectedIndex+Math.Sign(e.Delta),0,Zoom.Items.Count-1);e.Handled=true;};
        CanvasArea.MouseLeftButtonDown+=(_,e)=>{if(Zoom.SelectedIndex>0){drag=e.GetPosition(CanvasArea);CanvasArea.CaptureMouse();}};
        CanvasArea.MouseMove+=(_,e)=>{
            if(drag is not Point old||e.LeftButton!=MouseButtonState.Pressed)return;
            var next=e.GetPosition(CanvasArea);panX+=next.X-old.X;panY+=next.Y-old.Y;drag=next;TransformViews();
        };
        CanvasArea.MouseLeftButtonUp+=(_,_)=>{drag=null;CanvasArea.ReleaseMouseCapture();};
        CanvasArea.LostMouseCapture+=(_,_)=>drag=null;
        Back.Click+=(_,_)=>Close();
        Use.Click+=(_,_)=>{if(Selected!=null){Choice=Selected;DialogResult=true;}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&!Coverage.IsDropDownOpen&&!Scene.IsDropDownOpen&&!Reference.IsDropDownOpen&&!Zoom.IsDropDownOpen&&!Sources.IsDropDownOpen){e.Handled=true;Close();}};
        Loaded+=(_,_)=>Start();
        Closed+=async(_,_)=>{
            leaving=true;tests?.Cancel();CancelPreview();
            await runTask;await WaitForFrames();
            workspace?.Dispose();workspace=null;
        };
    }

    void Start(){
        if(leaving||tests!=null||Sources.SelectedIndex<0)return;
        source=files[Sources.SelectedIndex];
        FileLabel.Text=source.Name+"   ·   "+SizeOf(source.Bytes);FileLabel.ToolTip=Sources.ToolTip=source.FileName;
        Coverage.IsEnabled=Sources.IsEnabled=false;Run.Content="Stop tests";Run.IsEnabled=true;
        Meter.Value=0;Metadata.Text="Reading video…";ProgressLabel.Text="Reading track metadata…";
        CancelPreview();
        adjusting=true;
        Results.Items.Clear();Reference.Items.Clear();Scene.ItemsSource=null;
        Reference.Items.Add(new ComboBoxItem{Content="Original   ·   "+SizeOf(source.Bytes)});Reference.SelectedIndex=0;
        LeftImage.Source=RightImage.Source=null;Scrub.Value=0;Zoom.SelectedIndex=0;
        adjusting=false;
        Playback.IsEnabled=Zoom.IsEnabled=Use.IsEnabled=Reference.IsEnabled=Scene.IsEnabled=false;
        Candidate.Text="Select a completed test";SetMessage("Preparing the first comparison…");
        Advice.Text="Select a result to compare it with the original or another test.";
        Note.Text="Use in Manual fills in your settings. You decide when to queue the full encode.";
        rows.Clear();
        foreach(var preset in SamplePreset.All){var row=new SampleRow(preset);rows.Add(row);Results.Items.Add(row.Item);}
        tests=new CancellationTokenSource();
        runTask=Analyze(tests,Coverage.SelectedIndex==1);
    }

    async Task Analyze(CancellationTokenSource operation,bool longer){
        var ct=operation.Token;
        var clock=Stopwatch.StartNew();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        string stage="Reading video and track metadata";
        void ShowProgress(){
            if(leaving||ct.IsCancellationRequested)return;
            ProgressLabel.Text=stage+"    ·    "+Clock(clock.ElapsedMilliseconds)+" elapsed";
            ProgressLabel.ToolTip=ProgressLabel.Text;
        }
        timer.Tick+=(_,_)=>ShowProgress();
        timer.Start();ShowProgress();
        try{
            await WaitForFrames();
            workspace?.Dispose();workspace=null;
            ct.ThrowIfCancellationRequested();
            var work=workspace=new SampleWorkspace();
            var video=source;
            var plan=basis with{Tracks=choices?.GetValueOrDefault(video.FileName)};
            var spec=await Task.Run(async()=>{
                FileSnapshot.Of(video).Check();
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(30));
                try{return Engine.SelectedTracks(video,await Engine.Probe(video.FileName,limit.Token),plan);}
                catch(OperationCanceledException)when(!ct.IsCancellationRequested){
                    throw new IOException("Reading video metadata took over 30 seconds. Check the drive or network connection and try again.");
                }
            },ct);
            ct.ThrowIfCancellationRequested();
            scenes=Engine.Scenes(spec.Seconds,longer);seconds=scenes[0].Seconds;
            string fps=spec.Fps>0?$"    ·    {spec.Fps:0.##} fps":"";
            string codec=spec.Codec=="h264"?"H.264":spec.Codec.ToUpperInvariant();
            Metadata.Text=$"{codec}    ·    {spec.Width} × {spec.Height}{fps}    ·    {Clock((long)(1000*spec.Seconds))}    ·    {video.Bytes*8d/spec.Seconds/1000000:0.##} Mbps total";
            Metadata.ToolTip=Metadata.Text;
            if(spec.Color is "smpte2084" or "arib-std-b67"||spec.Pixel.Contains("12")||spec.Pixel.Contains("yuva"))
                throw new IOException("This source requires special color handling. Use Manual to review its settings.");
            caveat="Estimating audio in the background. Sizes currently show video only.";
            Note.Text=caveat;Note.ToolTip=caveat;
            adjusting=true;
            Scene.ItemsSource=scenes.Select((s,i)=>$"Scene {i+1}   ·   {Clock((long)(s.Start*1000))}").ToArray();Scene.SelectedIndex=0;
            adjusting=false;
            double audioRate=0;
            int finished=0;
            Meter.Maximum=rows.Count*scenes.Length;
            void UpdateProgress(){
                int count=rows.Sum(row=>row.Completed);
                Meter.Value=count;
                stage=$"{count} / {Meter.Maximum} scenes verified    ·    {finished} / {rows.Count} settings tested    ·    {caveat}";
                ShowProgress();
            }
            UpdateProgress();
            async Task EstimateAudio(){
                audioRate=await Engine.SampleAudioRate(video,spec,plan,ct);
                ct.ThrowIfCancellationRequested();
                caveat=audioRate<0?"Video only. Audio bitrate unavailable.":
                    audioRate==0?"Video only. No audio selected.":
                    $"Includes {spec.Audios} audio track{(spec.Audios==1?"":"s")}. Subtitles and attachments may add size.";
                UpdateProgress();
                // Results may be visible already. Refresh their numbers without restarting playback.
                foreach(var row in rows.Where(x=>x.Result!=null)){
                    var prior=row.Result!;
                    var revised=prior.IncludingAudio(spec.Seconds,audioRate);
                    var entry=Reference.Items.Cast<ComboBoxItem>().First(x=>ReferenceEquals(x.Tag,prior));
                    row.Finish(revised,video.Bytes);
                    entry.Tag=revised;entry.Content=revised.Preset.Label+"    ·    "+SizeOf(revised.Bytes);
                }
                if(Selected==null){Note.Text=caveat;Note.ToolTip=caveat;}
                else SelectResult(false);
            }
            using var gate=new SemaphoreSlim(slots);
            async Task Test(SampleRow row){
                await gate.WaitAsync(ct);
                try{
                    row.State.Text="Checking encoder…";
                    IProgress<string> progress=new Progress<string>(s=>{
                        if(!leaving&&tests==operation&&row.Result==null&&!ct.IsCancellationRequested&&row.Item.ToolTip==null)row.State.Text=s;
                    });
                    IProgress<int> scenesDone=new Progress<int>(count=>{
                        if(leaving||tests!=operation||ct.IsCancellationRequested||row.Result!=null)return;
                        row.Completed=count;UpdateProgress();
                    });
                    var raw=await Task.Run(()=>Engine.TestPreset(video,spec,scenes,plan,row.Preset,0,work,progress.Report,ct,scenesDone.Report),ct);
                    var sample=raw.IncludingAudio(spec.Seconds,audioRate);
                    row.Completed=scenes.Length;
                    ct.ThrowIfCancellationRequested();
                    row.Finish(sample,video.Bytes);
                    int position=1+rows.TakeWhile(r=>r!=row).Count(r=>r.Result!=null);
                    Reference.Items.Insert(position,new ComboBoxItem{Content=sample.Preset.Label+"    ·    "+SizeOf(sample.Bytes),Tag=sample});
                    if(Results.SelectedItem==null)Results.SelectedItem=row.Item;
                }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
                catch(Exception ex){
                    if(!leaving){
                        row.State.Text="Unavailable";row.Item.ToolTip=ex.Message;
                        ToolTipService.SetShowOnDisabled(row.Item,true);
                    }
                }finally{
                    gate.Release();
                    if(!leaving&&!ct.IsCancellationRequested){finished++;UpdateProgress();}
                }
            }
            var audio=EstimateAudio();
            await Task.WhenAll(rows.Select(Test).Append(audio));
            ct.ThrowIfCancellationRequested();
            int available=rows.Count(r=>r.Result!=null);
            if(available<6)ProgressLabel.Text=$"{available} of 6 ready. Hover over an unavailable result for details.";
            if(available==0)SetMessage("No test could finish. "+rows[0].Item.ToolTip);
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){
            if(!leaving){
                foreach(var row in rows.Where(r=>r.Result==null))row.State.Text="Stopped";
                ProgressLabel.Text="Tests stopped. Completed comparisons are still available.";
                if(Selected==null)SetMessage("Choose Run again to test these settings.");
            }
        }catch(Exception ex){
            if(!leaving){
                foreach(var row in rows.Where(r=>r.Result==null))row.State.Text="Unavailable";
                ProgressLabel.Text="Could not complete the comparison.";SetMessage(ex.Message);
            }
        }finally{
            timer.Stop();ProgressLabel.ToolTip=ProgressLabel.Text;
            tests=null;operation.Dispose();
            if(!leaving){Coverage.IsEnabled=Sources.IsEnabled=Run.IsEnabled=true;Run.Content="Run again";}
        }
    }

    void SelectResult(bool refresh=true){
        if(adjusting||Selected is not SampleResult choice)return;
        adjusting=true;
        if(Other==choice)Reference.SelectedIndex=0;
        foreach(ComboBoxItem entry in Reference.Items)entry.IsEnabled=!ReferenceEquals(entry.Tag,choice);
        adjusting=false;
        Candidate.Text=choice.Preset.Label+"   ·   "+SizeOf(choice.Bytes);
        Candidate.ToolTip=choice.Device+"   ·   "+choice.Setting;
        Advice.Text=$"{choice.Plan.Format}    ·    {choice.Setting}    ·    {SizeOf(choice.Bytes)} estimated    ·    {EncodeStats.Difference(source.Bytes,choice.Bytes)}";
        Advice.ToolTip=Advice.Text;
        Note.Text=files.Count>1?$"Only this video was sampled. Manual settings will apply to all {files.Count:N0} videos when queued.":
            $"Scene estimates vary from {SizeOf(choice.Low)} to {SizeOf(choice.High)}. Use in Manual clears the MB target.";
        Note.ToolTip=Note.Text+" "+caveat;
        Scene.IsEnabled=Use.IsEnabled=Playback.IsEnabled=Zoom.IsEnabled=Reference.IsEnabled=true;
        if(refresh)RefreshPreview();
    }
    void SetMessage(string message){
        Message.Text=message;Message.ToolTip=message;Overlay.Visibility=message==""?Visibility.Collapsed:Visibility.Visible;
    }
    void TransformViews(){
        if(LeftImage.Source is not BitmapSource first||RightImage.Source is not BitmapSource second)return;
        double w=LeftPane.ActualWidth,h=LeftPane.ActualHeight;
        if(w<=0||h<=0)return;
        bool native=Zoom.SelectedIndex==1;
        double dpi=VisualTreeHelper.GetDpi(CanvasArea).DpiScaleX;
        double PixelScale(BitmapSource image)=>native?1/dpi:
            (1<<Math.Max(0,Zoom.SelectedIndex-1))*Math.Min(w/image.PixelWidth,h/image.PixelHeight);
        double ax=first.PixelWidth*PixelScale(first),ay=first.PixelHeight*PixelScale(first);
        double bx=second.PixelWidth*PixelScale(second),by=second.PixelHeight*PixelScale(second);
        double x=Math.Max(0,(Math.Max(ax,bx)-w)/2),y=Math.Max(0,(Math.Max(ay,by)-h)/2);
        panX=Math.Clamp(panX,-x,x);panY=Math.Clamp(panY,-y,y);
        void Transform(Image image,BitmapSource frame,double width,double height){
            double scale=PixelScale(frame)/Math.Min(w/frame.PixelWidth,h/frame.PixelHeight);
            double tx=panX*width/Math.Max(ax,bx),ty=panY*height/Math.Max(ay,by);
            image.RenderTransform=new MatrixTransform(scale,0,0,scale,tx,ty);
            RenderOptions.SetBitmapScalingMode(image,native?BitmapScalingMode.NearestNeighbor:BitmapScalingMode.Linear);
        }
        Transform(LeftImage,first,ax,ay);Transform(RightImage,second,bx,by);
        CanvasArea.Cursor=x>0||y>0?Cursors.Hand:Cursors.Arrow;
        Fidelity.Text=first.PixelWidth==second.PixelWidth&&first.PixelHeight==second.PixelHeight?
            $"{first.PixelWidth} × {first.PixelHeight}":$"{first.PixelHeight}p / {second.PixelHeight}p";
    }
    void CancelPreview(){
        var previous=preview;preview=null;previous?.Cancel();
    }
    async Task WaitForFrames(){
        var pending=pendingFrames.ToArray();
        await Task.WhenAll(pending);
    }
    void SetTime(double offset){
        adjusting=true;
        Scrub.Value=Math.Clamp(offset/seconds,0,1);
        Time.Text=$"{offset:0.0} / {seconds:0.0} s";
        adjusting=false;
    }
    void RefreshPreview(bool play=false){
        if(leaving||adjusting||Selected is not SampleResult selected||Scene.SelectedIndex<0||workspace==null)return;
        CancelPreview();
        var request=preview=new CancellationTokenSource();
        int n=Scene.SelectedIndex;
        double offset=Math.Min(seconds*Scrub.Value,Math.Max(0,seconds-.04));
        if(play&&offset>=seconds-.08)offset=0;
        var left=Other;
        string path=left?.Paths[n]??source.FileName;
        double start=left==null?scenes[n].Start:0;
        SetTime(offset);
        playing=play;Play.Content=play?"Pause":"Play";
        SetMessage(play?"Starting playback…":"Loading full-resolution frames…");
        var task=Display(request,workspace,path,start,selected.Paths[n],offset,play);
        pendingFrames.Add(task);
        _=Retire(task);
    }
    async Task Retire(Task task){try{await task;}finally{pendingFrames.Remove(task);}}
    static async Task<BitmapSource> Still(SampleWorkspace workspace,string file,double at,CancellationToken ct){
        var png=workspace.NewFile("png");
        try{
            await Engine.Still(file,(long)Math.Round(at*1000),png,false,ct,true);
            ct.ThrowIfCancellationRequested();
            return Pictures.Read(png);
        }finally{try{File.Delete(png);}catch(IOException){}}
    }
    async Task Display(CancellationTokenSource request,SampleWorkspace work,string left,double start,string right,double offset,bool play){
        var ct=request.Token;
        try{
            if(play){
                bool changed=false;
                void Present(Image image,NativeFrame? frame){
                    if(frame==null)return;
                    int w=frame.Width,h=frame.Height;
                    if(image.Source is not WriteableBitmap bmp||bmp.PixelWidth!=w||bmp.PixelHeight!=h){
                        bmp=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
                        image.Source=bmp;changed=true;
                    }
                    bmp.WritePixels(new(0,0,w,h),frame.Pixels,w*4,0);
                }
                double last=-1,position=0;
                await Task.Run(()=>Engine.PlaySamples(left,start+offset,right,offset,seconds-offset,(a,b,t)=>
                    Dispatcher.InvokeAsync(()=>{
                        if(ct.IsCancellationRequested)return;
                        Present(LeftImage,a);Present(RightImage,b);
                        if(changed){TransformViews();changed=false;}
                        if(last<0)SetMessage("");
                        position=t;displayedAt=offset+t;
                        if(t-last>=.05){SetTime(offset+t);last=t;}
                    },DispatcherPriority.Render,ct).Task,ct),ct);
                ct.ThrowIfCancellationRequested();
                SetTime(offset+position);return;
            }else await Task.Delay(145,ct);
            var frames=await Task.Run(()=>Task.WhenAll(Still(work,left,start+offset,ct),Still(work,right,offset,ct)),ct);
            ct.ThrowIfCancellationRequested();
            LeftImage.Source=frames[0];RightImage.Source=frames[1];TransformViews();SetTime(offset);SetMessage("");
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception ex){
            if(!ct.IsCancellationRequested){
                LeftImage.Source=RightImage.Source=null;
                SetMessage("Preview unavailable. "+ex.Message);
            }
        }finally{
            if(preview==request){preview=null;playing=false;Play.Content="Play";}
            request.Dispose();
        }
    }
}
