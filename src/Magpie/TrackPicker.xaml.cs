using Microsoft.Win32;
namespace Magpie;

internal partial class TrackPicker:UserControl {
    readonly List<Asset> videos;
    readonly Recipe plan;
    readonly Dictionary<MediaTrack,CheckBox> boxes=[];
    readonly Dictionary<string,VideoSpec> loaded=new(CI);
    readonly HashSet<string> unresolved=new(CI);
    internal readonly Dictionary<string,TrackChoice> Choices;
    internal string Counts="";
    CancellationTokenSource? pending;
    Asset Source=>videos[SourceList.SelectedIndex];
    internal TrackPicker(List<Asset> videos,Recipe plan,Dictionary<string,TrackChoice> choices){
        InitializeComponent();
        this.videos=videos;this.plan=plan;
        Choices=new(choices,CI);
        SourceList.ItemsSource=videos.Select(v=>v.Name+"   ·   "+v.Dir).ToArray();
        SourceList.SelectedIndex=0;
        SourceList.Visibility=videos.Count==1?Visibility.Collapsed:Visibility.Visible;
        SourceName.Visibility=videos.Count==1?Visibility.Visible:Visibility.Collapsed;
        Scope.Text=videos.Count==1?"Changes apply to this encode only.":"Edit each video separately. Unedited videos keep all tracks.";
        SourceList.SelectionChanged+=(_,_)=>LoadFile([]);
        Loaded+=(_,_)=>LoadFile([]);
        Unloaded+=(_,_)=>pending?.Cancel();
        Add.Click+=(_,_)=>{
            var dialog=new OpenFileDialog{Title="Add subtitles",Multiselect=true,InitialDirectory=Source.Dir,
                Filter="Subtitle files|"+Engine.SubtitlePatterns};
            if(dialog.ShowDialog(Window.GetWindow(this))==true)LoadFile(dialog.FileNames);
        };
        Apply.Click+=(_,_)=>Window.GetWindow(this).DialogResult=true;
    }
    async void LoadFile(string[] additions){
        pending?.Cancel();
        using var request=new CancellationTokenSource();
        pending=request;
        var ct=request.Token;
        var video=Source;
        var choice=Choices.GetValueOrDefault(video.FileName);
        SourceName.Text=video.Name;SourceName.ToolTip=SourceList.ToolTip=video.FileName;
        Apply.IsEnabled=Add.IsEnabled=false;
        Rows.Children.Clear();boxes.Clear();Scroller.ScrollToTop();
        Summary.Text="Reading audio and subtitle tracks…";
        Details.Text="Checking for matching subtitle files in the video folder.";
        try{
            if(!loaded.TryGetValue(video.FileName,out var spec)||additions.Length>0){
                var extras=choice?.External.Select(f=>f.Path)??[];
                if(spec!=null)extras=spec.Tracks!.Where(t=>t.File!=null).Select(t=>t.File!.Path);
                spec=await Task.Run(async()=>{
                    FileSnapshot.Of(video).Check();
                    var info=await Engine.Probe(video.FileName,ct);
                    return await Engine.DiscoverTracks(video,info,extras.Concat(additions),ct);
                },ct);
                ct.ThrowIfCancellationRequested();
                loaded[video.FileName]=spec;
            }
            Section("Audio",spec.Tracks!.Where(t=>t.Kind=="audio").ToArray(),choice,plan.Audio=="Remove");
            Section("Subtitles",spec.Tracks!.Where(t=>t.Kind=="subtitle").ToArray(),choice,false);
            Add.IsEnabled=true;
            Update();
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception ex){
            if(!ct.IsCancellationRequested){
                Summary.Text="Could not read tracks";
                Details.Text=ex.Message;
                Add.IsEnabled=true;
            }
        }finally{if(pending==request)pending=null;}
    }
    static TextBlock Label(string text,string style)=>new(){Text=text,Style=(Style)Application.Current.FindResource(style)};
    void Section(string name,MediaTrack[] tracks,TrackChoice? choice,bool muted){
        var header=new DockPanel{Margin=new(0,2,0,3)};
        Rows.Children.Add(header);
        if(tracks.Length>0&&!muted){
            foreach(bool select in new[]{false,true}){
                var action=new Button{Content=select?"All":"None",Style=(Style)FindResource("Flat"),MinWidth=50};
                action.Click+=(_,_)=>{foreach(var track in tracks)boxes[track].IsChecked=select;Update();};
                DockPanel.SetDock(action,Dock.Right);header.Children.Add(action);
            }
        }
        var heading=Label($"{name.ToUpperInvariant()}   ·   {tracks.Length}","Overline");
        heading.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(heading);
        if(tracks.Length==0||muted){
            var empty=Label(muted?"Audio is set to Remove in Manual. Change it to choose tracks.":
                name=="Audio"?"No audio tracks.":"No embedded or matching subtitles. Use Add subtitles to choose a file.","CaptionText");
            empty.Margin=new(0,5,0,15);Rows.Children.Add(empty);
        }
        foreach(var t in tracks){
            var fields=new StackPanel();
            string title=t.Title!=""?t.Title:t.File!=null?Path.GetFileName(t.File.Path):$"{name} track {t.Index}";
            string lang=t.Language is "" or "und"?"Unknown language":t.Language.ToUpperInvariant();
            fields.Children.Add(Label(lang+"   ·   "+title,"Note"));
            var parts=new List<string>{t.File==null?"Embedded":"External",t.Codec.ToUpperInvariant()};
            if(t.Channels>0)parts.Add($"{t.Channels} ch");
            if(t.BitRate>0&&t.Kind=="audio")parts.Add($"{t.BitRate/1000:0} kbps");
            if(t.Has("default"))parts.Add("Default");
            if(t.Has("forced"))parts.Add("Forced");
            if(t.Has("hearing_impaired"))parts.Add("SDH");
            if(t.OutputCodec!=t.Codec)parts.Add("Convert to SRT");
            var description=Label(string.Join("   ·   ",parts),"CaptionText");
            description.Margin=new(0,3,0,0);fields.Children.Add(description);
            if(t.Error!=""){
                var warning=Label("Unreadable subtitle. Hover for details.","CaptionText");
                warning.SetResourceReference(TextBlock.ForegroundProperty,"DeleteText");fields.Children.Add(warning);
            }
            var line=new DockPanel();
            var size=Label(t.Bytes>0?"~"+Util.Size(t.Bytes):"Size unknown","CaptionText");
            size.VerticalAlignment=VerticalAlignment.Center;size.Margin=new(8,0,0,0);
            DockPanel.SetDock(size,Dock.Right);line.Children.Add(size);line.Children.Add(fields);
            var box=new CheckBox{IsChecked=!muted&&t.Chosen(choice),IsEnabled=!muted,Content=line,Margin=new(10,8,12,8),
                ToolTip=t.Error!=""?t.Error:t.File?.Path??title};
            System.Windows.Automation.AutomationProperties.SetName(box,lang+" "+title);
            box.Click+=(_,_)=>Update();
            boxes.Add(t,box);
            Rows.Children.Add(new Border{Style=(Style)FindResource("Card"),Child=box,Margin=new(0,0,0,5),Padding=new(0)});
        }
    }
    void Update(){
        var keep=boxes.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToArray();
        var previous=Choices.GetValueOrDefault(Source.FileName);
        var omitted=boxes.Where(p=>p.Value.IsEnabled?p.Value.IsChecked!=true:!p.Key.Chosen(previous)).Select(p=>p.Key.Key).ToArray();
        int audio=keep.Count(t=>t.Kind=="audio"),subs=keep.Length-audio;
        var spec=Engine.WithTracks(loaded[Source.FileName],keep);
        Counts=$"{subs} subtitle{(subs==1?"":"s")} selected ({keep.Count(t=>t.File!=null)} external)";
        Summary.Text=$"{audio} audio track{(audio==1?"":"s")}   ·   {Counts}   ·   {plan.Format}";
        try{
            Engine.ValidateTracks(spec,"MKV");
            Choices[Source.FileName]=new(FileSnapshot.Of(Source),omitted,Engine.SubtitleFiles(keep).ToArray(),subs);
            unresolved.Remove(Source.FileName);
            Details.Text=subs!=0&&plan.Format!="MKV"?"Switch to MKV in Manual to keep these subtitles. Magpie blocks this selection for "+plan.Format+".":
                "Checked subtitles are embedded as switchable tracks in MKV. Separate files stay in place. Sizes are estimates for the source tracks.";
            Apply.IsEnabled=unresolved.Count==0;
            if(unresolved.Count>0)Details.Text="Review the unresolved subtitles for "+Path.GetFileName(unresolved.First())+" before applying.";
        }catch(IOException ex){
            unresolved.Add(Source.FileName);
            Details.Text=ex.Message.Split('\n')[0];Apply.IsEnabled=false;
        }
    }
}
