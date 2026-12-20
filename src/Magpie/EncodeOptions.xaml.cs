namespace Magpie;

internal partial class EncodeOptions:UserControl {
    readonly Options cfg;
    readonly ComboBox codec,format,quality,resolution,fps,audio;
    readonly TextBox target;
    CancellationTokenSource? probe;
    string[] devices=[];
    bool updating;
    internal bool IsAuto=>Auto.IsChecked==true;
    // SelectionChanged runs before WPF synchronizes ComboBox.Text.
    internal string Container=>IsAuto?"MKV":(string)format.SelectedItem;
    string Codec=>IsAuto?(AutoCodec.SelectedIndex==1?"AV1":"HEVC"):(string)codec.SelectedItem;
    string SelectedDevice=>Hardware.SelectedIndex>=0?devices[Hardware.SelectedIndex]:"auto";
    internal event Action? Changed;
    internal string TrackSummary="";

    internal static string[] Limits(){
        int n=Engine.Slots(0,Engine.Nvidia.Value);
        return [$"Automatic  ·  {n} {(n==1?"job":"jobs")}","1 job","2 jobs","3 jobs","4 jobs"];
    }
    public EncodeOptions(Options settings,string files,bool clip){
        InitializeComponent();cfg=settings;
        Files.Text=files;Files.ToolTip=files;
        if(clip){Modes.Visibility=Visibility.Collapsed;Manual.IsChecked=true;}
        ComboBox Field(string label,params string[] values){
            var field=new StackPanel{Margin=new(0,0,5,4)};Advanced.Children.Add(field);
            field.Children.Add(new TextBlock{Text=label,Style=(Style)FindResource("FieldLabel")});
            var c=new ComboBox{ItemsSource=values,SelectedIndex=0};
            System.Windows.Automation.AutomationProperties.SetName(c,label);
            field.Children.Add(c);return c;
        }
        codec=Field("Video codec","H.264","HEVC","AV1","VP9");
        format=Field("Container","MP4","MKV","WebM");format.SelectedIndex=1;
        quality=Field("Quality",SamplePreset.Names);
        resolution=Field("Resolution","Keep source","Up to 2160p","Up to 1080p","Up to 720p","Up to 480p");
        fps=Field("Frame rate","Keep source","60 fps","30 fps","24 fps");
        audio=Field("Audio","Compress to 160 kbps","Copy original","Remove");
        var panel=new StackPanel{Margin=new(0,0,5,4)};
        panel.Children.Add(new TextBlock{Text="Target MB (optional)",Style=(Style)FindResource("FieldLabel")});
        target=new TextBox{Margin=new(3,2,3,2),MaxLength=7};panel.Children.Add(target);Advanced.Children.Add(panel);
        target.TextChanged+=(_,_)=>quality.IsEnabled=string.IsNullOrWhiteSpace(target.Text);
        AutoCodec.ItemsSource=new[]{"HEVC  ·  H.265","AV1"};AutoCodec.SelectedIndex=cfg.AutoAv1?1:0;
        Minimum.ItemsSource=new[]{"5%","10%","20%","30%","50%"};Minimum.SelectedIndex=1;
        Limit.ItemsSource=Limits();Limit.SelectedIndex=Math.Clamp(cfg.ParallelJobs,0,4);
        Decode.IsChecked=cfg.HardwareDecode;
        Auto.Checked+=(_,_)=>Refresh(true);Manual.Checked+=(_,_)=>Refresh(true);
        AutoCodec.SelectionChanged+=(_,_)=>Refresh();
        codec.SelectionChanged+=(_,_)=>{
            updating=true;
            if(codec.SelectedIndex==3&&format.SelectedIndex==0||codec.SelectedIndex<2&&format.SelectedIndex==2)format.SelectedIndex=1;
            updating=false;Refresh();
        };
        Hardware.SelectionChanged+=(_,_)=>{if(!updating)Detect();};
        audio.SelectionChanged+=(_,_)=>Describe();
        format.SelectionChanged+=(_,_)=>{if(!updating)Describe();};
        Loaded+=(_,_)=>Detect();Unloaded+=(_,_)=>probe?.Cancel();
        Refresh(true);
    }
    void Refresh(bool reset=false){
        updating=true;
        var prior=reset?(IsAuto&&cfg.AutoCpu?"CPU":"auto"):SelectedDevice;
        Automatic.Visibility=IsAuto?Visibility.Visible:Visibility.Collapsed;
        Advanced.Visibility=IsAuto?Visibility.Collapsed:Visibility.Visible;
        devices=Codec switch{
            "VP9"=>["CPU"],"AV1"=>["auto","CPU","nvenc"],
            _=>["auto","CPU","nvenc","qsv","amf"]
        };
        Hardware.ItemsSource=devices.Select(d=>d=="auto"?"Automatic  ·  Prefer GPU":new EncodeRoute(d).Label).ToArray();
        Hardware.SelectedIndex=Math.Max(0,Array.IndexOf(devices,prior));Hardware.IsEnabled=devices.Length>1;
        updating=false;Describe();Detect();
    }
    void Describe(){
        Summary.Text=Codec+"  /  "+Container;
        Explanation.Text=IsAuto?"High quality with original resolution and frame rate. Selected audio is copied. Three short samples estimate savings on videos over 12 seconds.":
            "A target size overrides quality. Manual encodes can be larger than the original.";
        DescribeTracks();
        Changed?.Invoke();
    }
    internal void DescribeTracks(){
        string audioLabel=!IsAuto&&audio.SelectedIndex==2?"Audio removed. ":"";
        TrackStatus.Text=audioLabel+(TrackSummary==""?
            Container=="MKV"?"Keep embedded and matching external subtitles in MKV.":$"{Container} requires subtitles to be unchecked. Choose MKV to keep them.":
            TrackSummary+(Container=="MKV"?"":" Subtitles require MKV."));
    }
    async void Detect(){
        Decode.IsEnabled=SelectedDevice is "auto" or "nvenc";
        if(!IsLoaded)return;
        probe?.Cancel();
        using var request=new CancellationTokenSource();probe=request;
        var choice=SelectedDevice;
        Device.Text="Checking…";Detection.Text="Testing the encoder with a single generated frame…";
        try{
            var test=new Recipe(Codec:Codec,Hardware:choice);
            var device=await Task.Run(()=>Engine.Resolve(test,request.Token));
            if(request.IsCancellationRequested)return;
            Device.Text=new EncodeRoute(device).Label;
            Decode.IsEnabled=device=="nvenc";
            string name=device=="nvenc"&&Engine.Nvidia.Value.Length>0?Engine.Nvidia.Value:Device.Text;
            Detection.Text=device=="CPU"?(choice=="CPU"?"CPU encoding runs one video at a time.":"No compatible hardware encoder responded. Magpie will use the CPU."):
                $"{name} is ready. Magpie can retry on the CPU if encoding fails.";
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!request.IsCancellationRequested){Device.Text="Unavailable";Detection.Text=ex.Message;}}
        finally{if(probe==request)probe=null;}
    }
    internal Recipe SampleBasis(){
        if(IsAuto)return Plan("",0,0);
        return new(false,Codec,Container,Height:new[]{0,2160,1080,720,480}[resolution.SelectedIndex],
            Fps:new[]{0,60,30,24}[fps.SelectedIndex],Audio:new[]{"Compress","Copy","Remove"}[audio.SelectedIndex],
            Hardware:SelectedDevice,HardwareDecode:Decode.IsChecked==true);
    }
    internal void ApplySample(SampleResult sample){
        var plan=sample.Plan;
        Manual.IsChecked=true;
        codec.SelectedItem=plan.Codec;format.SelectedItem=plan.Format;
        quality.SelectedIndex=sample.Preset.Index;
        audio.SelectedIndex=Array.IndexOf(new[]{"Compress","Copy","Remove"},plan.Audio);
        resolution.SelectedIndex=Array.IndexOf(new[]{0,2160,1080,720,480},plan.Height);
        fps.SelectedIndex=Array.IndexOf(new[]{0,60,30,24},plan.Fps);
        target.Clear();Hardware.SelectedIndex=Array.IndexOf(devices,plan.Hardware);
        Decode.IsChecked=plan.HardwareDecode;
        Describe();
    }
    internal Recipe Plan(string folder,double from,double to){
        if(IsAuto)return new Recipe(Codec:Codec,Hardware:SelectedDevice,Minimum:new[]{5,10,20,30,50}[Minimum.SelectedIndex],
            Folder:folder,HardwareDecode:Decode.IsChecked==true);
        int mb=0;
        if(target.Text.Trim()!=""&&(!int.TryParse(target.Text,out mb)||mb<=0))throw new ArgumentException("Enter a positive whole number of MB or leave the target blank.");
        if(format.SelectedIndex==2&&codec.SelectedIndex<2)throw new ArgumentException("Use VP9 or AV1 for WebM.");
        if(format.SelectedIndex==0&&codec.SelectedIndex==3)throw new ArgumentException("Use WebM or MKV for VP9.");
        if(audio.SelectedIndex==1&&format.SelectedIndex==2)throw new ArgumentException("Choose compressed audio or remove audio for WebM.");
        if(mb>0&&audio.SelectedIndex==1)throw new ArgumentException("Choose compressed audio or remove audio for a target size.");
        return new(false,Codec,Container,SamplePreset.Value(Codec,quality.SelectedIndex),
            new[]{0,2160,1080,720,480}[resolution.SelectedIndex],new[]{0,60,30,24}[fps.SelectedIndex],
            new[]{"Compress","Copy","Remove"}[audio.SelectedIndex],SelectedDevice,0,mb,folder,from,to,HardwareDecode:Decode.IsChecked==true);
    }
    internal void SavePreferences(){
        cfg.ParallelJobs=Limit.SelectedIndex;cfg.HardwareDecode=Decode.IsChecked==true;
        if(IsAuto){cfg.AutoAv1=Codec=="AV1";cfg.AutoCpu=SelectedDevice=="CPU";}
    }
}
