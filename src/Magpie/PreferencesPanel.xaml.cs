namespace Magpie;

internal partial class PreferencesPanel:UserControl {
    readonly TextBox[] tagFields=new TextBox[9];
    readonly RadioButton[] categories;
    public PreferencesPanel(Options cfg){
        InitializeComponent();
        VersionInfo.Text="Version "+typeof(PreferencesPanel).Assembly.GetName().Version?.ToString(3);
        categories=CategoryList.Children.Cast<RadioButton>().ToArray();
        foreach(var tab in categories)tab.Checked+=(_,_)=>{
            SectionTitle.Text=(string)tab.Content;
            for(int i=0;i<categories.Length;i++)
                Sections.Children[i].Visibility=categories[i]==tab?Visibility.Visible:Visibility.Collapsed;
            Scroller.ScrollToTop();
        };
        categories[0].IsChecked=true;
        (cfg.Dark?Night:Day).IsChecked=true;
        AppName.Text=cfg.Name;
        Autoplay.IsChecked=cfg.Autoplay;Repeat.IsChecked=cfg.Loop;
        SlideDelay.Text=cfg.SlideSeconds.ToString();
        WatchChanges.IsChecked=cfg.Watch;CheckStartup.IsChecked=cfg.VerifyOnStart;
        for(int i=0;i<tagFields.Length;i++){
            string key=(i+1).ToString();
            var line=new DockPanel{Margin=new(0,3,0,3)};
            var cap=new Border{CornerRadius=new(5),Width=29,Height=26,Margin=new(0,0,13,0),BorderThickness=new(1),
                Child=new TextBlock{Text=key,FontSize=13,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            cap.SetResourceReference(Border.BackgroundProperty,"Surface");
            cap.SetResourceReference(Border.BorderBrushProperty,"Edge");
            line.Children.Add(cap);
            var input=tagFields[i]=new TextBox{Text=cfg.Quick.ElementAtOrDefault(i)??"",MaxLength=300,Padding=new(10,4,10,4)};
            System.Windows.Automation.AutomationProperties.SetName(input,"Tag for key "+key);
            line.Children.Add(input);TagSlots.Children.Add(line);
        }
        Codec.ItemsSource=new[]{"HEVC  ·  H.265","AV1"};Codec.SelectedIndex=cfg.AutoAv1?1:0;
        Hardware.ItemsSource=new[]{"Automatic  ·  Prefer GPU","CPU"};Hardware.SelectedIndex=cfg.AutoCpu?1:0;
        Limit.ItemsSource=EncodeOptions.Limits();Limit.SelectedIndex=Math.Clamp(cfg.ParallelJobs,0,4);
        Decode.IsChecked=cfg.HardwareDecode;
        Ffmpeg.Text=cfg.Ffmpeg;
        PickFolder.Click+=(_,_)=>{
            var picker=new Microsoft.Win32.OpenFolderDialog{Title="Select the FFmpeg bin folder"};
            if(picker.ShowDialog(Window.GetWindow(this))==true)Ffmpeg.Text=picker.FolderName;
        };
    }
    bool Invalid(int section,TextBox field,string message){
        categories[section].IsChecked=true;Problem.Text=message;
        field.Focus();field.SelectAll();field.BringIntoView();return false;
    }
    // Validate every section before applying any edits to the active library.
    internal bool TrySave(Options cfg){
        if(!int.TryParse(SlideDelay.Text,out int seconds)||seconds is <1 or >600)
            return Invalid(2,SlideDelay,"Enter 1 to 600 seconds.");
        var tags=tagFields.Select(t=>t.Text.Trim().TrimStart('#').Trim()).ToList();
        for(int i=0;i<tags.Count;i++){
            if(tags[i].IndexOfAny([',',';'])>=0)return Invalid(3,tagFields[i],"Enter one tag per key.");
            if(tags[i]!=""&&tags.Take(i).Contains(tags[i],CI))return Invalid(3,tagFields[i],"This tag already has a key.");
        }
        while(tags.Count>0&&tags[^1]=="")tags.RemoveAt(tags.Count-1);
        string folder=Ffmpeg.Text.Trim();
        if(folder!=""&&new[]{"ffmpeg.exe","ffprobe.exe"}.Any(f=>!File.Exists(Path.Combine(folder,f))))
            return Invalid(4,Ffmpeg,"Choose a folder with FFmpeg and FFprobe.");
        Problem.Text="";
        cfg.Name=AppName.Text;cfg.Dark=Night.IsChecked==true;
        cfg.Autoplay=Autoplay.IsChecked==true;cfg.Loop=Repeat.IsChecked==true;cfg.SlideSeconds=seconds;
        cfg.Watch=WatchChanges.IsChecked==true;cfg.VerifyOnStart=CheckStartup.IsChecked==true;
        cfg.Quick=tags;cfg.Ffmpeg=folder;cfg.ParallelJobs=Limit.SelectedIndex;
        cfg.AutoAv1=Codec.SelectedIndex==1;cfg.AutoCpu=Hardware.SelectedIndex==1;
        cfg.HardwareDecode=Decode.IsChecked==true;
        return true;
    }
}
