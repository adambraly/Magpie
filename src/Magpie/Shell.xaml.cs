using System.Windows.Threading;
using Microsoft.Win32;
namespace Magpie;
public partial class Shell:Window {
    readonly Library db=new();
    Options cfg=>db.Settings;
    List<Asset> library=[],view=[];
    BrowseOrder browseOrder=new();
    List<string> dirs=[];
    readonly HashSet<string> selected=new(CI),expanded=new(CI);
    HashSet<string>? duplicates;
    string scope="all";
    Asset? current;
    int index,page;
    bool grid,multi,hold,closing,busy;
    readonly List<FileSystemWatcher> watchers=[];
    Dictionary<string,string> offline=new(CI);
    int watcherVersion;
    CancellationTokenSource scan=new(),thumbs=new(),life=new();
    DispatcherTimer refresh=new(){Interval=TimeSpan.FromSeconds(2)},search=new(){Interval=TimeSpan.FromMilliseconds(200)};
    public Shell(){
        ApplyPalette();
        InitializeComponent();Style=(Style)Application.Current.FindResource(typeof(Window));
        MaximizeOnLoad();
        SetTheme(false);
        InitPlayer();
        InitBrowser();InitTags();
        Choose.Click+=(_,_)=>{if(cfg.Roots.Count==0||library.Count==0)AddFolder();else Browse("all",true);};
        PasteButton.Click+=(_,_)=>PastePath();
        Wire(Reload,"\uE72C","Refresh folders",()=>_=Rescan());
        ViewerMode.Click+=(_,_)=>{if(grid)SetLayout(false,false);};
        GalleryMode.Click+=(_,_)=>{if(!grid)SetLayout(true,false);};
        Wire(SaveFilter,"\uE734","Save this view",SaveSearch);
        Wire(Clear,"","Clear search",()=>FindBox.Clear(),false);
        Wire(Jobs,"\uE9D9","Encoding queue",ShowQueue,true,true);
        DismissStatus.Click+=(_,_)=>Note("");
        LoadReviews();
        Wire(Tools,"\uE912","Library tools",ShowTools,true,true);
        Wire(Settings,"\uE713","Settings",Preferences,true,true);
        SelectMode.Click+=(_,_)=>SetLayout(!multi||wasGrid,!multi);
        Type.ItemsSource=new[]{"All types","Photos","Videos","WebM","MP4","MKV","MOV","AVI","JPG","PNG","GIF","WebP","AVIF"};
        Sort.ItemsSource=new[]{"Name","Newest","Oldest","Largest","Smallest","Folder","Shuffle","Most tags","Fewest tags"};
        Type.SelectedIndex=Sort.SelectedIndex=0;Deep.IsChecked=cfg.Deep;
        Type.SelectionChanged+=(_,_)=>{if(!hold)Filter();};
        Sort.SelectionChanged+=(_,_)=>{if(!hold)Filter(fromTop:true);};
        AutoplayVideos.IsChecked=cfg.Autoplay;
        AutoplayVideos.Click+=(_,_)=>{cfg.Autoplay=AutoplayVideos.IsChecked==true;db.Save();};
        Deep.Click+=(_,_)=>{cfg.Deep=Deep.IsChecked==true;db.Save();Filter();};
        FindBox.TextChanged+=(_,_)=>{Hint.Visibility=Vis(FindBox.Text=="");Clear.Visibility=Vis(FindBox.Text!="");if(!hold){search.Stop();search.Start();}};
        search.Tick+=(_,_)=>{search.Stop();Filter();};
        refresh.Tick+=async(_,_)=>await FlushChanges();
        Loaded+=async(_,_)=>await StartLibrary();
        PreviewKeyDown+=KeyPressed;
        PreviewDragEnter+=DragHover;
        PreviewDragOver+=DragHover;
        PreviewDragLeave+=(_,_)=>{
            if(draggingMedia==null)return;
            ClearFolderHover();DescribeDrop(null);
        };
        PreviewDrop+=ReceiveDrop;
        Closing+=(_,e)=>{
            if(busy){e.Cancel=true;Note("Wait for the file operation to finish.");return;}
            if(stopping){e.Cancel=true;return;}
            if(running){
                e.Cancel=true;
                if(Confirm("Stop the encoding queue and exit? Unfinished copies will be discarded."))_=StopAndExit();
                return;
            }
            closing=true;cfg.Last=current?.FileName??cfg.Last;SaveBeforeClose();
            StopMedia();player?.Dispose();player=null;tick.Stop();refresh.Stop();search.Stop();scan.Cancel();thumbs.Cancel();life.Cancel();
            foreach(var w in watchers)w.Dispose();db.Save();db.Dispose();
        };
    }
    void MaximizeOnLoad(){
        Width=Math.Min(Width,SystemParameters.WorkArea.Width*.95);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height*.94);
    }
    void SetTheme(bool refresh=true){
        Engine.Bin=cfg.Ffmpeg;
        if(refresh)ApplyPalette();
        Title=cfg.Name;
        App.StyleTitleBar(this);
    }
    void ApplyPalette(){
        Application.Current.Resources["DeleteText"]=BrushOf(cfg.Dark?"#FF9E9E":"#B72735");
        string[] keys=["Paper","Rail","Ink","Muted","Edge","Hover","Tint","Accent","Surface","Field","OnPrimary","Track","Mark","FocusEdge","FolderTone","HeartTone","Subtle"];
        string[] colors=cfg.Dark?
            ["#101214","#171A1E","#F1F3F5","#A9B1BC","#2E3339","#292E34","#183C34","#7BE0C3","#1D2126","#090B0E","#07251E","#3B434D","#66DBB8","#65747B","#91A6B9","#FF8898","#969FA9"]:
            ["#FAFBFC","#EFF2F5","#172126","#55616D","#D9DFE4","#E6EBEF","#D4F1E7","#086451","#FFFFFF","#E7ECF0","#FFFFFF","#D3DCE1","#07745D","#88A0AE","#758FA6","#BD3F58","#64717C"];
        LinearGradientBrush Gradient(string a,string b)=>new(((SolidColorBrush)BrushOf(a)).Color,((SolidColorBrush)BrushOf(b)).Color,20);
        Application.Current.Resources["PrimaryFill"]=cfg.Dark?Gradient("#7FE3C1","#55D6B6"):Gradient("#087568","#046456");
        Application.Current.Resources["FeatureFill"]=cfg.Dark?Gradient("#183731","#1D2126"):Gradient("#E0F6F1","#FFFFFF");
        for(int i=0;i<keys.Length;i++)Application.Current.Resources[keys[i]]=BrushOf(colors[i]);
    }
    static Brush BrushOf(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    static Visibility Vis(bool yes)=>yes?Visibility.Visible:Visibility.Collapsed;
    static TextBlock Label(string text,double size=14,string color="Ink",bool bold=false){
        var b=new TextBlock{Text=text,FontSize=size,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
        b.SetResourceReference(TextBlock.ForegroundProperty,color);return b;
    }
    static TextBlock Glyph(string text,string color="Ink",double size=16){
        var g=Label(text,size,color);g.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");g.TextTrimming=TextTrimming.None;return g;
    }
    static StackPanel Row()=>new(){Orientation=Orientation.Horizontal};
    // Shared 24-unit canvas keeps the buttons and navigation symbols optically aligned.
    static FrameworkElement Symbol(string icon,string? color=null){
        string? data=icon switch{
            "\uE80A"=>"M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z",
            "\uEB51"=>"M12 21 L3.8 12.4 C-1.5 6.7 6 0 11 5.5 L12 6.6 13 5.5 C18 0 25.5 6.7 20.2 12.4 Z",
            "\uE8EC"=>"M3 4 Q3 3 4 3 H12 L22 13 13 22 3 12 Z M8.5 7.5 A1 1 0 1 1 6.5 7.5 A1 1 0 1 1 8.5 7.5",
            "\uE8F4"=>"M3 3L21 21 M3 7V12L13 22 17 18 M6 3H12L22 13 20 15",
            "\uE823"=>"M21.5 12 A9.5 9.5 0 1 1 2.5 12 A9.5 9.5 0 1 1 21.5 12 M12 6 V12 L16 14",
            "\uE8C8"=>"M10 8H19Q21 8 21 10V19Q21 21 19 21H10Q8 21 8 19V10Q8 8 10 8Z M4.5 16Q2.5 16 2.5 14V4.5Q2.5 2.5 4.5 2.5H14Q16 2.5 16 4.5",
            "\uE9D9"=>"M3 5H20 M3 11H11 M3 17H10 M15 10L22 15 15 20Z",
            "\uE912"=>"M3 10V4Q3 3 4 3H10V10Z M3 14H10V21H3Z M14 14H21V21H14Z M17 2L22 7 17 12 12 7Z",
            "\uE713"=>"M3 6H7 M11 6H21 M3 12H14 M18 12H21 M3 18H7 M11 18H21 M11 6 A2 2 0 1 1 7 6 A2 2 0 1 1 11 6 M18 12 A2 2 0 1 1 14 12 A2 2 0 1 1 18 12 M11 18 A2 2 0 1 1 7 18 A2 2 0 1 1 11 18",
            "\uE710"=>"M12 3V21 M3 12H21",
            "\uE734"=>"M12 2 L15.2 8.5 22.4 9.5 17.2 14.6 18.4 21.6 12 18.2 5.6 21.6 6.8 14.6 1.6 9.5 8.8 8.5 Z",
            "\uE72C"=>"M20.6 9A9 9 0 1 0 20.3 16 M21 3V9H15",
            "\uE9D5"=>"M3 12L6.7 16 14.5 7 M11 3H5Q3 3 3 5V7 M3 18V19Q3 21 5 21H19Q21 21 21 19V5Q21 3 19 3H16",
            "\uE74D"=>"M3 6H21 M9 6V3H15V6 M5 6L6.3 20Q6.5 21 8 21H16Q17.5 21 17.7 20L19 6 M10 10V17 M14 10V17",
            "\uE892"=>"M5 5V19 M19 5L9 12 19 19Z",
            "\uE893"=>"M19 5V19 M5 5L15 12 5 19Z",
            "\uE8EE"=>"M4 10V9Q4 6 8 6H20L17 3 M20 6L17 9 M20 14V15Q20 18 16 18H4L7 21 M4 18L7 15",
            "\uE740"=>"M3 9V3H9 M15 3H21V9 M21 15V21H15 M9 21H3V15",
            "\uE77F"=>"M8 5H5Q4 5 4 7V19Q4 21 6 21H18Q20 21 20 19V7Q20 5 18 5H16 M8 3H16V7H8Z M8 12H16 M8 16H14",
            "\uE944"=>"M3 3L10 10 M10 4V10H4 M21 21L14 14 M14 20V14H20",
            "\uE8DE"=>"M18 10V7H12L9 4H3V20H18V18 M11 14H22L19 11 M22 14L19 17",
            _=>null
        };
        if(data==null){
            var glyph=Glyph(icon,color??"Ink");
            if(color==null)glyph.ClearValue(TextBlock.ForegroundProperty);
            return glyph;
        }
        var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),StrokeThickness=1.85,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        if(color!=null)path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,color);
        else path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){
            RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Button),1)});
        var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(path);
        return new Viewbox{Width=17,Height=17,Child=canvas,VerticalAlignment=VerticalAlignment.Center};
    }
    static object Caption(string icon,string title){
        if(icon=="")return title;
        var row=Row();row.Children.Add(Symbol(icon));
        if(title!="")row.Children.Add(new TextBlock{Text=title,Margin=new(9,0,0,0),VerticalAlignment=VerticalAlignment.Center});
        return row;
    }
    static void Wire(Button b,string icon,string tip,Action action,bool set=true,bool show=false){
        b.ToolTip=tip;if(set)b.Content=Caption(icon,show?tip:"");b.Click+=(_,_)=>action();
    }
    Button Btn(string text,Action action,string icon="",string style="",string tip=""){
        var b=new Button{Content=Caption(icon,text)};
        if(style!="")b.Style=(Style)FindResource(style);
        if(tip!="")b.ToolTip=tip;b.Click+=(_,_)=>action();return b;
    }
    Button IconBtn(string icon,string tip,Action run)=>Btn("",run,icon,"Flat",tip);
    void Note(string message){Status.Text=message;Status.ToolTip=message;Status.Visibility=Vis(message.Length>0);}
    bool Confirm(string message)=>MessageBox.Show(this,message,cfg.Name,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Alert(string message)=>MessageBox.Show(this,message,cfg.Name,MessageBoxButton.OK,MessageBoxImage.Information);
    string? Pick(string title){var dlg=new OpenFolderDialog{Title=title};return dlg.ShowDialog(this)==true?dlg.FolderName:null;}
    async void AddFolder(){var dlg=new OpenFolderDialog{Title="Add folders to the library",Multiselect=true};if(dlg.ShowDialog(this)==true)await ImportPaths(dlg.FolderNames);}
    async Task AddRoots(IEnumerable<string> paths,string? focus=null){
        List<string> added=[];
        foreach(string path in paths){
            if(LibraryFolders.Add(cfg.Roots,path))added.Add(path);
        }
        db.Save();folderPlace=null;scope="all";hold=true;FindBox.Clear();Type.SelectedIndex=0;hold=false;search.Stop();
        if(fullReading){await Rescan(focus);return;}
        if(added.Count>0){
            Note("Reading added folders…");
            foreach(var path in added)ChangedPath(path,subtree:true);
        }
        else foreach(var path in paths)ChangedPath(path,subtree:true);
        await FlushChanges(focus,true);WatchFolders();
        Note("");
    }
    async void WatchFolders(){
        var version=++watcherVersion;
        foreach(var watcher in watchers)watcher.Dispose();watchers.Clear();
        if(!cfg.Watch)return;
        foreach(string path in cfg.Roots.Where(p=>!offline.ContainsKey(p)).ToArray()){
            try{
                var w=await Task.Run(()=>{
                    var watch=new FileSystemWatcher(path){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
                    void Change(object? _,FileSystemEventArgs e){
                        if(closing)return;
                        Dispatcher.InvokeAsync(()=>{
                            if(closing||version!=watcherVersion)return;
                            if(e is RenamedEventArgs renamed)ChangedPath(renamed.OldFullPath,true);
                            ChangedPath(e.FullPath,e.ChangeType==WatcherChangeTypes.Deleted,e.ChangeType is WatcherChangeTypes.Created or WatcherChangeTypes.Renamed);
                        });
                    }
                    watch.Created+=Change;watch.Deleted+=Change;watch.Renamed+=Change;watch.Changed+=Change;
                    watch.Error+=(_,_)=>Dispatcher.InvokeAsync(()=>{if(!closing&&version==watcherVersion)Note("Folder monitoring stopped. Press F5 to reconnect to "+path);});
                    try{watch.EnableRaisingEvents=true;return watch;}catch{watch.Dispose();throw;}
                });
                if(closing||version!=watcherVersion){w.Dispose();return;}
                watchers.Add(w);
            }catch(Exception ex){
                if(closing||version!=watcherVersion)return;
                Note("Use F5 to refresh "+path+". Live monitoring unavailable. "+ex.Message);
            }
        }
    }
    async Task Rescan(string? focus=null){
        if(closing||busy)return;
        scan.Cancel();scan=new();var token=scan.Token;fullReading=true;
        Note("Reading folders…");var roots=cfg.Roots.ToArray();
        try{
            var progress=new Progress<string>(s=>{if(!closing&&!token.IsCancellationRequested)Note(s);});
            var result=await Task.Run(()=>Walk(roots,token,progress),token);
            if(token.IsCancellationRequested||closing)return;
            library=result.Files;dirs=result.Dirs;offline=result.Offline;BuildFolderMap();
            foreach(var a in library)db.Attach(a);
            if(scope.StartsWith("dir:")&&!dirs.Contains(scope[4..],CI))scope="all";
            WatchFolders();DrawNav();Filter(focus,true);CacheIndex(false);
            if(offline.Count>0){
                var problem=offline.First();
                Note($"Reconnect in File Explorer and press F5.   {problem.Key}   ·   {problem.Value}");
                if(library.Count==0){WelcomeTitle.Text="Folder unavailable";WelcomeText.Text="Open the share or reconnect your drive in File Explorer, then press F5 to try again.";}
            }else Note(result.Failed>0?$"Skipped {result.Failed} inaccessible locations.":"");
        }catch(OperationCanceledException){}catch(Exception e){Note(e.Message);}
        finally{if(scan.Token==token){fullReading=false;if(!closing&&dirtyPaths.Count!=0)refresh.Start();}}
    }
    void HeaderLabel(string name){
        var label=Label(name.ToUpperInvariant(),11,"Muted",true);label.FontWeight=FontWeights.Bold;
        label.Margin=new(11,14,4,4);CollectionsNav.Children.Add(label);
    }
    Button NavItem(Panel parent,string key,string caption,string icon,int? n=null,int depth=0,bool child=false,Action? run=null,string? color=null,string? detail=null) {
        bool on=scope==key;
        var b=Btn("",run??(()=>Browse(key)),"","Navigation");
        bool folder=key.StartsWith("dir:");
        b.Margin=new(0,1,0,1);b.ToolTip=caption;b.Tag=key;
        if(parent==PinnedNav)b.SetResourceReference(MinHeightProperty,"ShortcutHeight");
        else b.MinHeight=32;
        b.Padding=new(folder?3+Math.Min(depth*16,Math.Max(48,Sidebar.ActualWidth-157)):9,4,8,4);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        System.Windows.Automation.AutomationProperties.SetName(b,caption);
        if(on)System.Windows.Automation.AutomationProperties.SetItemStatus(b,"Current");
        DockPanel line=new();
        if(folder){
            line.Tag=depth;
            var slot=new Border{Width=21,Background=Brushes.Transparent};
            if(child){
                var arrow=Glyph(expanded.Contains(key)?"\uE70D":"\uE76C","Muted",10);arrow.HorizontalAlignment=HorizontalAlignment.Center;
                slot.Child=arrow;slot.ToolTip=expanded.Contains(key)?"Collapse":"Expand";
                slot.PreviewMouseLeftButtonDown+=(_,e)=>{e.Handled=true;if(!expanded.Remove(key))expanded.Add(key);DrawFolders();};
            }
            if(detail==null)line.Children.Add(slot);
            else line.Margin=new(6,2,0,2);
            line.Children.Add(FolderIcon(on));
        }else{
            FrameworkElement sym=color==null?Symbol(icon,on?"Accent":key=="star"?"HeartTone":"Muted"):
                new Border{Width=10,Height=10,CornerRadius=new(5),Background=BrushOf(color),VerticalAlignment=VerticalAlignment.Center};
            sym.Margin=color==null?new(1,0,11,0):new(5,0,14,0);line.Children.Add(sym);
        }
        if(n.HasValue){var count=Label(n.Value.ToString("N0"),12,on?"Accent":"Subtle");count.Margin=new(8,0,0,0);DockPanel.SetDock(count,Dock.Right);line.Children.Add(count);}
        var name=Label(caption,folder?13:14,on?"Accent":"Ink",on);
        name.Tag="Caption";
        if(string.IsNullOrEmpty(detail))line.Children.Add(name);
        else{
            var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            labels.Children.Add(name);labels.Children.Add(Label(detail,11.5,"Muted"));
            line.Children.Add(labels);
        }
        b.Content=line;parent.Children.Add(b);return b;
    }
    static void Menu(Button b,string name,Action act) {
        b.ContextMenu??=new ContextMenu();var item=new MenuItem{Header=name};item.Click+=(_,_)=>act();b.ContextMenu.Items.Add(item);
    }
    static string RecentParent(string path){
        string? parent=Path.GetDirectoryName(path);
        if(parent==null)return "";
        if(parent.Length<=26)return parent;
        string leaf=Path.GetFileName(parent);
        string? above=Path.GetDirectoryName(parent);
        if(above==null)return parent;
        string pair=Path.Combine(Path.GetFileName(above),leaf);
        return @"…\"+(pair.Length<=26?pair:leaf);
    }
    void DrawFolders(){
        Nav.Children.Clear();
        FolderMode.Content=folderPlace==null?"Folders":"← Folders";
        FolderMode.ToolTip=folderPlace==null?"Library folders and their subfolders. Drop media on a folder to move it.":
            $"Return to {folderPlace.Filters.Title} where you left off";
        bool recent=RecentMode.IsChecked==true;
        CollectionsNav.Visibility=Vis(!recent&&draggingMedia==null);
        void Folder(string path,int depth){
            string key="dir:"+path;
            var b=NavItem(Nav,key,Path.GetFileName(path)==""?path:Path.GetFileName(path),"\uE838",folderCounts.GetValueOrDefault(path),depth,!recent&&folderChildren.Contains(path),
                ()=>{expanded.Add(key);Browse(key);if(recent)NavScroll.ScrollToTop();},detail:recent?RecentParent(path):null);
            b.ToolTip=path+"\nDrop media here to move it.";
            if(offline.TryGetValue(path,out var problem)){b.ToolTip=path+"\n"+problem+"\nPress F5 to reconnect.";b.Opacity=.65;}
            Menu(b,"Show in Explorer",()=>Explore(path));
            if(recent){
                Menu(b,"Remove from Recents",()=>{cfg.RecentFolders.RemoveAll(p=>CI.Equals(p,path));db.Save();DrawFolders();});
                return;
            }
            if(depth==0)Menu(b,"Remove from library",async()=>{if(Confirm("Remove this folder from your library? Files and saved tags stay in place.\n\n"+path)){
                cfg.Roots.Remove(path);cfg.RecentFolders.RemoveAll(p=>Under(p,path));
                offline.Remove(path);scope="all";db.Save();ChangedPath(path,true);
                if(fullReading)await Rescan();else{await FlushChanges(null,true);WatchFolders();CacheIndex(true);}
            }});
            if(expanded.Contains(key))foreach(string d in folderChildren[path])Folder(d,depth+1);
        }
        if(!recent){foreach(string r in cfg.Roots)Folder(r,0);return;}
        foreach(string path in cfg.RecentFolders){
            if(dirs.BinarySearch(path,CI)>=0&&cfg.Roots.Any(r=>Under(path,r)))Folder(path,0);
        }
        if(Nav.Children.Count==0){
            Nav.Children.Add(new TextBlock{Text="Folders you open or move files into will appear here.",Style=(Style)FindResource("Note"),
                TextWrapping=TextWrapping.Wrap,Margin=new(10,8,8,12)});
        }
        if(cfg.RecentFolders.Count>0)Nav.Children.Add(Btn("Clear recents",()=>{
            cfg.RecentFolders.Clear();db.Save();DrawFolders();
        },"","Flat","Clear these shortcuts. Your folders and files stay in place."));
    }
    void DrawNav(){
        PinnedNav.Children.Clear();
        NavItem(PinnedNav,"all","All media","\uE80A",library.Count);
        NavItem(PinnedNav,"star","Favorites","\uEB51",library.Count(a=>a.Data.Favorite));
        tagCatalog=new TagCatalog(library);
        NavItem(PinnedNav,"tagged","Tagged","\uE8EC",tagCatalog.Tagged,run:()=>Browse("tagged",true));
        NavItem(PinnedNav,"none","Untagged","\uE8F4",library.Count-tagCatalog.Tagged);
        NavItem(PinnedNav,"resume","Continue watching","\uE823",library.Count(a=>a.Data.Resume>0));
        NavItem(PinnedNav,"duplicate-tool","Find duplicates","\uE8C8",run:DetectDuplicates);
        if(lastScan!=null&&lastScan.Groups.Count>0)NavItem(PinnedNav,"dupes","Review copies","\uE8B3",lastScan.Extras,run:()=>ReviewDuplicates(lastScan));
        var deleted=cfg.Originals.Count(x=>x.Replacement==null);
        if(deleted>0)NavItem(PinnedNav,"trash","Recently deleted","\uE74D",deleted,run:()=>ShowOriginals(this,true));
        ShowTagPanel();
        if(TagPanel.Visibility==Visibility.Visible)return;
        DrawFolders();
        CollectionsNav.Children.Clear();
        if(cfg.Saved.Count>0){
            HeaderLabel("Smart folders");
            foreach(var saved in cfg.Saved){
                var btn=NavItem(CollectionsNav,"saved:"+saved.Title,saved.Title,"\uE71C",run:()=>{
                    RememberFolder();ApplySearch(saved);
                    Filter(fromTop:true);DrawNav();Heading.Text=saved.Title;
                });
                Menu(btn,"Remove smart folder",()=>{cfg.Saved.Remove(saved);db.Save();DrawNav();});
            }
        }
    }
    void Browse(string key,bool reset=false){
        if(!reset&&folderPlace!=null&&CI.Equals(key,folderPlace.Filters.Scope)){
            ReturnToFolders();return;
        }
        bool openingFolder=key.StartsWith("dir:");
        bool fromTop=key=="tagged"||((openingFolder||key=="all")&&scope!="all"&&!scope.StartsWith("dir:"));
        if(openingFolder){
            folderPlace=null;LibraryFolders.Remember(cfg,key[4..]);db.Save();
        }else if(scope!=key)RememberFolder();
        if(key=="tagged")SetTagMatch(cfg.MatchAnyTag);
        scope=key;hold=true;requiredTags.Clear();TagFind.Clear();FindBox.Clear();if(reset)Type.SelectedIndex=0;hold=false;search.Stop();
        selected.Clear();DrawNav();Filter(fromTop:fromTop);
    }
    string ScopeName=>scope switch{"star"=>"Favorites","tagged"=>requiredTags.Count==0?"Tagged":string.Join(MatchAnyTag?" or ":" + ",requiredTags),"none"=>"Untagged","resume"=>"Continue watching","dupes"=>"Exact duplicates",_ when scope.StartsWith("tag:")=>scope[4..],_ when scope.StartsWith("dir:")=>new DirectoryInfo(scope[4..]).Name,_=>"All media"};
    void Filter(string? focus=null,bool preserve=false,bool fromTop=false,FolderPlace? restore=null,VideoPosition? playback=null){
        if(closing)return;
        string media=Type.SelectedItem as string??"All types";
        var query=new MediaSearch(FindBox.Text);
        bool matchAny=MatchAnyTag;
        IEnumerable<Asset> result=scope switch{
            "tagged"=>library.Where(a=>TagCatalog.Includes(a,requiredTags,matchAny)),
            "star"=>library.Where(a=>a.Data.Favorite),"none"=>library.Where(a=>a.Data.Tags.Count==0),
            "resume"=>library.Where(a=>a.Data.Resume>0),"dupes"=>library.Where(a=>duplicates?.Contains(a.FileName)==true),
            _ when scope.StartsWith("tag:")=>library.Where(a=>a.Data.Tags.Contains(scope[4..],CI)),
            _ when scope.StartsWith("dir:")=>library.Where(a=>Deep.IsChecked==true?Under(a.Dir,scope[4..]):CI.Equals(a.Dir,scope[4..])),
            _=>library};
        result=media switch{"All types"=>result,"Videos"=>result.Where(a=>a.Movie),"Photos"=>result.Where(a=>!a.Movie),"JPG"=>result.Where(a=>a.Ext is "jpg" or "jpeg"),_=>result.Where(a=>CI.Equals(a.Ext,media))};
        if(!query.Empty)result=result.Where(query.Matches);
        var previous=view;
        view=browseOrder.Sort(result,Sort.SelectedItem as string,preserve);
        Heading.Text=ScopeName;Heading.ToolTip=scope.StartsWith("dir:")?scope[4..]:ScopeName;
        Deep.Visibility=Vis(scope.StartsWith("dir:"));
        Summary.Text=$"{view.Count:N0} {(view.Count==1?"item":"items")}    ·    {Util.Size(view.Sum(a=>a.Bytes))}";
        Summary.ToolTip=scope.StartsWith("dir:")?scope[4..]:$"{Summary.Text}   ·   {dirs.Count:N0} folders in library";
        if(!preserve)selected.Clear();else if(selected.Count>0)selected.IntersectWith(view.Select(a=>a.FileName));
        if(restore!=null){
            index=restore.Cursor.Resolve(view);page=index/PageSize;
            gridAnchor=grid&&restore.Highlight&&view.Count!=0?view[index].FileName:null;
        }else{
            var target=fromTop?null:focus??current?.FileName??(preserve&&grid?gridAnchor:null);
            int n=BrowseOrder.Locate(view,target,previous,index,preserve&&!grid);
            index=n<0?0:n;
            if(!preserve||focus!=null||n>=0)page=index/PageSize;
            if(grid&&n<0)gridAnchor=null;
        }
        if(!preserve&&grid)GridScroll.ScrollToTop();
        ShowView(restore?.Playback??playback);
    }
    bool wasGrid;
    void SetLayout(bool gallery,bool select){
        if(!multi&&select)wasGrid=grid;
        bool returning=gallery&&!grid&&current!=null;
        if(returning){page=index/PageSize;gridAnchor=current!.FileName;}
        if(!gallery&&grid&&view.Count>0&&index/PageSize!=page)index=Math.Min(page*PageSize,view.Count-1);
        grid=gallery;multi=select;selected.Clear();ShowView();
        if(returning)RevealGridAnchor();
    }
    void ShowView(VideoPosition? playback=null){
        thumbs.Cancel();thumbs=new();
        bool any=view.Count>0;
        Welcome.Visibility=Vis(!any);Watch.Visibility=Vis(any&&!grid);Gallery.Visibility=Vis(any&&grid);
        Header.Visibility=FilterLine.Visibility=Vis(!fullscreen&&(any||cfg.Roots.Count>0));
        SelectMode.Content=Caption(multi?"\uE73E":"\uE9D5",multi?"Done":"Select");SelectMode.IsEnabled=any||multi;LayoutMode.Visibility=Vis(!multi);
        GalleryMode.IsChecked=grid;ViewerMode.IsChecked=!grid;
        LayoutMode.IsEnabled=any;
        WelcomeTitle.Text=cfg.Roots.Count==0?"Add your first folder":library.Count==0?"No readable media yet":"No matching files";
        WelcomeText.Text=cfg.Roots.Count==0?"Drop a folder here or choose one below. Magpie includes subfolders and keeps your files where they are.":library.Count==0?"Add another folder or reconnect your drive, then refresh the library.":
            scope=="tagged"?(tagCatalog.Tagged==0?"Open a file in All media and press T to add your first tag.":"Try different tags, clear the selection or adjust the search and file type."):
            "Try a different search, turn on subfolders, or return to all media.";
        Choose.Content=library.Count==0?Caption("\uE710","Add a folder"):"Show all media";
        if(!any||grid){if(fullscreen)Full();sliding=false;StopMedia();current=null;Position.Text="";if(any)DrawGrid();return;}
        ChooseItem(index,playback:playback);
    }
    List<Asset> Targets()=>multi?view.Where(a=>selected.Contains(a.FileName)).ToList():current==null?[]:[current];
    Button Tile(Asset a,bool big,int idx){
        bool active=multi?selected.Contains(a.FileName):big?CI.Equals(a.FileName,gridAnchor):current==a;
        var b=Btn("",()=>{
            if(multi){
                if(!selected.Remove(a.FileName))selected.Add(a.FileName);
                int slot=idx-page*PageSize;
                if(slot>=0&&slot<Tiles.Children.Count)PaintSelection((Button)Tiles.Children[slot],selected.Contains(a.FileName));
                DrawBatch();
            }else if(big){index=idx;SetLayout(false,false);}else ChooseItem(idx);
        });
        b.Style=(Style)FindResource("Poster");
        b.Padding=new(2);b.Margin=big?new(3,2,3,3):new(2,3,2,3);b.BorderThickness=new(1.5);
        b.ToolTip=a.FileName+"\nDrag to a folder or recent destination to move.";
        if(active){b.SetResourceReference(BorderBrushProperty,"Accent");b.SetResourceReference(BackgroundProperty,"Tint");}
        else{b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;}
        System.Windows.Automation.AutomationProperties.SetName(b,a.Name);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;
        Grid pic=new(){ClipToBounds=true};pic.SetResourceReference(BackgroundProperty,"Field");
        pic.SizeChanged+=(_,e)=>pic.Clip=new RectangleGeometry(new Rect(e.NewSize),7,7);
        var im=new Image{Stretch=Stretch.Uniform};RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);pic.Children.Add(im);
        if(a.Movie||big&&a.Ext is "gif" or "webp"){
            var badge=new Border{Background=BrushOf("#D2090C10"),CornerRadius=new(4),Padding=new(6,3,6,3),Margin=new(6),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};
            var content=Row();
            if(a.Movie)content.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,0 L7,4 0,8 Z"),Fill=Brushes.White,VerticalAlignment=VerticalAlignment.Center});
            if(big)content.Children.Add(new TextBlock{Text=a.Ext.ToUpperInvariant(),Margin=new(a.Movie?5:0,0,0,0),Foreground=Brushes.White,FontSize=10.5,FontWeight=FontWeights.SemiBold});
            badge.Child=content;pic.Children.Add(badge);
        }
        if(multi){
            var marker=new Border{Width=27,Height=27,CornerRadius=new(7),BorderThickness=new(2),BorderBrush=Brushes.White,
                Effect=new System.Windows.Media.Effects.DropShadowEffect{Opacity=.5,BlurRadius=5,ShadowDepth=1},
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new(9),
                Child=new System.Windows.Shapes.Path{Data=Geometry.Parse("M1 7 L6 12 L16 1"),Stroke=Brushes.White,StrokeThickness=2.7,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            pic.Children.Add(marker);b.Tag=marker;PaintSelection(b,active);
        }else if(a.Data.Favorite){
            var heart=Glyph("\uEB52","HeartTone",13);
            pic.Children.Add(new Border{CornerRadius=new(6),Background=BrushOf("#C40B0F13"),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new(6),Padding=new(5),Child=heart});
        }
        var box=new DockPanel{ClipToBounds=true};
        if(big){
            var labels=new StackPanel{Margin=new(3,6,3,3)};DockPanel.SetDock(labels,Dock.Bottom);
            labels.Children.Add(Label(a.Name,13.5,"Ink",true));
            var meta=Label(Util.Size(a.Bytes)+(a.Data.Tags.Count>0?"   ·   "+string.Join(" · ",a.Data.Tags):""),12,"Muted");meta.Margin=new(0,2,0,0);
            labels.Children.Add(meta);box.Children.Add(labels);
        }
        box.Children.Add(pic);
        int edge=big?tilePixels:GalleryLayout.StandardPreview;
        EnableMediaDrag(b,a);
        b.Content=box;_=FillImage(im,a,thumbs.Token,edge);
        if(a.Movie&&!multi)HoverPreview(b,im,a,thumbs.Token,edge);
        return b;
    }
    static async Task FillImage(Image target,Asset a,CancellationToken ct,int edge){try{var bitmap=await Pictures.Load(a,true,ct,edge);if(!ct.IsCancellationRequested)target.Source=bitmap;}catch{}}
    static void PaintSelection(Button tile,bool active){
        if(tile.Tag is not Border marker)return;
        marker.Background=BrushOf(active?"#087260":"#990D1621");
        marker.Child.Visibility=Vis(active);
        if(active){tile.SetResourceReference(BorderBrushProperty,"Accent");tile.SetResourceReference(BackgroundProperty,"Tint");}
        else{tile.Background=Brushes.Transparent;tile.BorderBrush=Brushes.Transparent;}
        System.Windows.Automation.AutomationProperties.SetItemStatus(tile,active?"Selected":"Unselected");
    }
    void DrawBatch(){
        Batch.Children.Clear();Batch.Visibility=Vis(multi);
        if(multi){
            Batch.Children.Add(Btn(selected.Count==view.Count?"Clear":"Select all",()=>{if(selected.Count==view.Count)selected.Clear();else selected.UnionWith(view.Select(a=>a.FileName));DrawGrid();}));
            var count=Label("  "+selected.Count.ToString("N0")+" selected    ",13,"Accent",true);Batch.Children.Add(count);
            if(selected.Count>0){
                Batch.Children.Add(Btn("Tag",()=>TagFiles(Targets()),"\uE8EC"));
                Batch.Children.Add(Btn("Move / copy",()=>Manage(Targets()),"\uE8DE"));
                var delete=Btn("Delete",()=>DeleteMedia(Targets()),"\uE74D");delete.SetResourceReference(ForegroundProperty,"DeleteText");Batch.Children.Add(delete);
                if(selected.Any(p=>Video.Contains(Path.GetExtension(p).TrimStart('.'))))Batch.Children.Add(Btn("Make smaller",()=>Compress(Targets()),"\uE944","Primary"));
            }
        }
    }
    void DrawGrid(){
        thumbs.Cancel();thumbs=new();
        page=Math.Clamp(page,0,Math.Max(0,(view.Count-1)/PageSize));
        Tiles.Columns=layout.Columns;Tiles.Rows=layout.Rows;Tiles.Children.Clear();DrawBatch();
        for(int i=page*PageSize;i<Math.Min(view.Count,(page+1)*PageSize);i++)Tiles.Children.Add(Tile(view[i],true,i));
        Pages.Visibility=Visibility.Visible;
        PrevPage.IsEnabled=FirstPage.IsEnabled=page>0;
        NextPage.IsEnabled=LastPage.IsEnabled=page<PageTotal-1;
        if(!PageNumber.IsKeyboardFocusWithin)PageNumber.Text=(page+1).ToString();
        PageCount.Text=$"of {PageTotal:N0}";
        Position.Text=$"{page*PageSize+1:N0}–{Math.Min(view.Count,(page+1)*PageSize):N0} of {view.Count:N0}";
    }
}
