using Microsoft.Win32;
namespace Magpie;
public partial class Shell {
    sealed class Sheet:Window {
        readonly Shell shell;
        public StackPanel Panel=new();
        StackPanel? section;
        public StackPanel Foot=Row(),FootLeft=Row();
        public ScrollViewer Scroll {get;}
        public Sheet(Shell owner,string title,int width=510,bool showHeading=true){
            shell=owner;Owner=owner;Title=title;WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=width;SizeToContent=SizeToContent.Height;MaxHeight=Math.Min(SystemParameters.WorkArea.Height-45,840);
            ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;
            #if SELFTEST
            if(!owner.ShowActivated){ShowActivated=false;WindowStartupLocation=WindowStartupLocation.Manual;Left=-3500;Top=0;}
            #endif
            Style=(Style)Application.Current.FindResource(typeof(Window));
            DockPanel dock=new(){Margin=new(22,18,22,16)};dock.SetResourceReference(BackgroundProperty,"Paper");
            Content=dock;
            var header=Label(title,22,"Ink",true);header.Visibility=Vis(showHeading);header.Margin=new(2,0,0,14);header.ToolTip=title;
            DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
            Foot.HorizontalAlignment=HorizontalAlignment.Right;
            var buttons=new DockPanel();
            buttons.Children.Add(FootLeft);buttons.Children.Add(Foot);
            var footer=new Border{Child=buttons,BorderThickness=new(0,1,0,0),Margin=new(0,12,0,0),Padding=new(0,11,0,0)};
            footer.SetResourceReference(Border.BorderBrushProperty,"Edge");DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
            Scroll=new ScrollViewer{Content=Panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            dock.Children.Add(Scroll);
            var close=owner.Btn("Close",Close);close.IsCancel=true;Foot.Children.Add(close);
        }
        public void OK(string title,Func<bool>? validate=null){
            ((Button)Foot.Children[0]).Content="Cancel";
            var ok=shell.Btn(title,()=>{if(validate==null||validate())DialogResult=true;},"","Primary");
            ok.IsDefault=true;Foot.Children.Add(ok);
        }
        public void ActionRow(string text,string icon,Action action){
            var button=Add(shell.Btn("",()=>{Close();action();},"","Navigation"));
            System.Windows.Automation.AutomationProperties.SetName(button,text);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var line=new DockPanel();
            var arrow=Glyph("\uE76C","Subtle",11);DockPanel.SetDock(arrow,Dock.Right);line.Children.Add(arrow);
            var symbol=Symbol(icon,"Muted");symbol.Margin=new(0,0,12,0);line.Children.Add(symbol);
            line.Children.Add(Label(text));button.Content=line;
        }
        public void Section(string title,bool featured=false){
            section=new StackPanel();
            var card=new Border{Child=section,Style=(Style)FindResource(featured?"Feature":"Card"),Margin=new(0,0,4,11),Padding=new(14,12,14,13)};
            Panel.Children.Add(card);
            section.Children.Add(new TextBlock{Text=title.ToUpperInvariant(),Style=(Style)FindResource("Overline"),Margin=new(4,0,0,6)});
        }
        public T Add<T>(T el)where T:UIElement{(section??Panel).Children.Add(el);return el;}
        public TextBlock Text(string text,bool heading=false){
            var t=Label(text,heading?14:13,heading?"Ink":"Muted",heading);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=19;t.Margin=new(3,heading?9:4,3,6);return Add(t);
        }
        public TextBox Input(string label,string value="",int max=120){
            if(label!="")Text(label,true);return Add(new TextBox{Text=value,MaxLength=max,Margin=new(3,0,3,4)});
        }
        public CheckBox Check(string label,bool value=false)=>Add(new CheckBox{Content=label,IsChecked=value});
        public ComboBox PickOne(string name,string[] values,int idx=0){
            Text(name,true);return Add(new ComboBox{ItemsSource=values,SelectedIndex=idx});
        }
    }
    string? Prompt(string title,string text,string button,string value=""){
        var d=new Sheet(this,title,440);d.Text(text);var t=d.Input("",value,65);
        d.OK(button,()=>t.Text.Trim().Length>0);d.Loaded+=(_,_)=>{t.Focus();t.SelectAll();};
        return d.ShowDialog()==true?t.Text.Trim():null;
    }
    Search CurrentSearch(string name)=>new(name,scope,FindBox.Text,Type.Text,Deep.IsChecked==true,Sort.Text,
        scope=="tagged"?requiredTags.ToArray():null,scope=="tagged"&&MatchAnyTag);
    void SaveSearch(){
        string? name=Prompt("Save smart folder","Save the current location, tag filters, search, file type and sort order.","Save",ScopeName);
        if(name==null)return;
        if(cfg.Saved.Any(x=>CI.Equals(x.Title,name))&&!Confirm("Update this smart folder?"))return;
        cfg.Saved.RemoveAll(x=>CI.Equals(x.Title,name));
        cfg.Saved.Add(CurrentSearch(name));db.Save();DrawNav();
    }
    void TagFiles(List<Asset> list){
        if(list.Count==0)return;
        var dlg=new Sheet(this,"Tag "+(list.Count==1?list[0].Name:list.Count.ToString("N0")+" files"),560);
        var editor=dlg.Add(new TagEditor(tagCatalog,cfg.RecentTags,list));
        dlg.OK("Apply",()=>editor.Tags.Count>0);
        dlg.Loaded+=(_,_)=>editor.Field.Focus();
        if(dlg.ShowDialog()==true)ApplyTags(list,editor.Tags,editor.Remove.IsChecked==true);
    }
    void ApplyTags(List<Asset> list,List<string> tags,bool remove){
        db.Atomic(()=>{
            foreach(var file in list){
                if(remove)file.Data.Tags.RemoveAll(t=>tags.Contains(t,CI));
                else foreach(var t in tags)if(!file.Data.Tags.Contains(t,CI))file.Data.Tags.Add(t);
                db.Put(file);
            }
            if(!remove){TagEntry.Remember(cfg,tags);db.Save();}
        });
        DrawNav();Filter(null,true);Note($"Updated tags on {list.Count:N0} {(list.Count==1?"file":"files")}.");
    }
    void Explore(string path){
        var psi=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};
        if(File.Exists(path))psi.ArgumentList.Add("/select,");
        psi.ArgumentList.Add(path);Process.Start(psi);
    }
    Asset? editingFile;
    void InitRename(){
        RenameButton.Click+=(_,_)=>BeginRename();
        SaveRename.Click+=async(_,_)=>await CommitRename();
        CancelRename.Click+=(_,_)=>EndRename();
        RenameInput.PreviewKeyDown+=async(_,e)=>{
            if(e.Key!=Key.Enter)return;
            e.Handled=true;
            if(!e.IsRepeat)await CommitRename();
        };
        RenameInput.TextChanged+=(_,_)=>RenameError.Visibility=Visibility.Collapsed;
        RenamePanel.IsKeyboardFocusWithinChanged+=(_,_)=>{
            if(!RenamePanel.IsKeyboardFocusWithin)EndRename();
        };
    }
    void BeginRename(){
        if(busy||fullscreen||grid||current==null)return;
        if(IsPending(current)){Note("Finish the encode or review the copy before renaming this file.");return;}
        if(sliding)Slideshow();
        editingFile=current;
        RenameInput.Text=Path.GetFileNameWithoutExtension(current.Name);
        RenameExtension.Text=Path.GetExtension(current.Name);
        RenameError.Visibility=RenameButton.Visibility=Visibility.Collapsed;
        RenamePanel.Visibility=Visibility.Visible;
        RenameInput.Focus();RenameInput.SelectAll();
    }
    void EndRename(){
        if(editingFile==null)return;
        editingFile=null;
        RenamePanel.Visibility=Visibility.Collapsed;
        RenameButton.Visibility=Visibility.Visible;
    }
    void RenameProblem(string message){
        RenameError.Text=message;RenameError.Visibility=Visibility.Visible;
        RenameInput.Focus();
    }
    async Task CommitRename(){
        if(busy||editingFile is not Asset file)return;
        if(current?.FileName!=file.FileName){EndRename();return;}
        if(IsPending(file)){RenameProblem("Finish the pending encode or review first.");return;}
        string target;
        try{target=FileTransfer.RenameTarget(file,RenameInput.Text);}
        catch(ArgumentException ex){RenameProblem(ex.Message);return;}
        EndRename();
        if(target!=file.FileName)await TransferFiles([file],[target],false,rename:true);
    }
    void FollowRename(string from,string to){
        if(CI.Equals(cfg.Last,from))cfg.Last=to;
        if(duplicates?.Remove(from)==true)duplicates.Add(to);
        if(folderPlace is not { } place)return;
        string? Update(string? path)=>CI.Equals(path,from)?to:path;
        BrowsePosition Change(BrowsePosition p)=>p with{Path=Update(p.Path),Next=Update(p.Next)};
        folderPlace=place with{
            Cursor=Change(place.Cursor),Strip=Change(place.Strip),
            Playback=place.Playback is { } pos&&CI.Equals(pos.File,from)?pos with{File=to}:place.Playback,
            Checked=place.Checked.Select(s=>Update(s)!).ToArray()
        };
    }
    async void Manage(List<Asset> list){
        if(busy||list.Count==0)return;
        if(list.Any(IsPending)){Alert("Finish the pending encodes or review them in the queue before moving these files.");return;}
        string? picked=Pick("Choose a destination or create a new folder");if(picked==null)return;
        var roots=cfg.Roots.ToArray();
        string dest;
        try{dest=await Task.Run(()=>LibraryFolders.InLibrary(FolderImport.Normalize(picked),roots));}
        catch(Exception ex){if(!closing)Alert(ex.Message);return;}
        if(closing||busy)return;
        var included=cfg.Roots.FirstOrDefault(root=>Under(dest,root));
        var dlg=new Sheet(this,"Organize "+list.Count+" "+(list.Count==1?"file":"files"),590);
        dlg.Section("Destination",true);dlg.Text(dest);
        dlg.Section("Organization");
        var op=dlg.PickOne("Operation",["Move files","Copy files"]);
        var byType=dlg.Check("Create subfolders by file type");
        var rename=dlg.Input("Optional new name or numbered prefix","",80);
        var show=dlg.Add(new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(4,12,4,12)});
        var track=dlg.Check(included==null?"Add this folder to my library":"Already in your library",true);
        if(included!=null){track.IsEnabled=false;track.ToolTip=included;}
        dlg.Text("Tags follow your files. Existing names get a numbered suffix. Undo is available for the last move.");
        string Target(Asset file,int idx){
            string prefix=rename.Text.Trim(),name=prefix==""?file.Name:prefix+(list.Count==1?"":" "+(idx+1).ToString("D3"))+Path.GetExtension(file.Name);
            return Path.Combine(byType.IsChecked==true?Path.Combine(dest,file.Ext.ToUpperInvariant()):dest,name);
        }
        void Preview(){
            if(rename.Text.IndexOfAny(Path.GetInvalidFileNameChars())>=0){show.Text="Choose a valid filename.";return;}
            show.Text=string.Join("\n\n",list.Take(4).Select((a,i)=>a.Name+"   →   "+Target(a,i)))+(list.Count>4?"\n\n+ "+(list.Count-4)+" more":"");
        }
        byType.Click+=(_,_)=>Preview();rename.TextChanged+=(_,_)=>Preview();Preview();
        dlg.OK("Confirm",()=>rename.Text.IndexOfAny(Path.GetInvalidFileNameChars())<0);
        if(dlg.ShowDialog()!=true)return;
        var targets=list.Select(Target).ToArray();
        if(included==null&&track.IsChecked==true&&LibraryFolders.Add(cfg.Roots,dest)){
            ChangedPath(dest,subtree:true);WatchFolders();
        }
        await TransferFiles(list,targets,op.SelectedIndex==1);
    }
    async Task TransferFiles(List<Asset> list,string[] paths,bool copy,bool undo=false,bool existingFolder=false,bool rename=false){
        string? focus=null;
        var playback=rename?VideoHere():null;
        StopForChange(!existingFolder||current==null||list.Any(a=>CI.Equals(a.FileName,current.FileName)));IsEnabled=false;
        var errors=new List<string>();int ok=0;
        bool replaceUndo=!copy&&!undo;
        var destinations=new HashSet<string>(CI);
        try{
            for(int i=0;i<list.Count;i++){
                var a=list[i];string to=paths[i];
                if(!copy&&(to==a.FileName||(!rename&&CI.Equals(to,a.FileName))))continue;
                Note(rename?"Renaming "+a.Name+"…":$"{(copy?"Copying":"Moving")} {i+1} / {list.Count}   ·   {a.Name}");
                try{
                    var result=await Task.Run(()=>FileTransfer.Run(a,to,copy,undo,existingFolder,rename));
                    to=result.Path;
                    if(!copy){
                        if(undo)cfg.Undo.RemoveAll(x=>CI.Equals(x.To,a.FileName));
                        else{
                            if(replaceUndo){cfg.Undo.Clear();replaceUndo=false;}
                            cfg.Undo.Add(new(a.FileName,to,a.Bytes,result.Stamp));
                        }
                    }
                    if(rename){
                        focus=to;FollowRename(a.FileName,to);
                        if(playback?.File==a.FileName)playback=playback with{File=to};
                    }
                    if(!undo&&!copy&&!rename&&Path.GetDirectoryName(to) is string directory&&destinations.Add(directory))
                        LibraryFolders.Remember(cfg,directory);
                    if(!copy)ChangedPath(a.FileName,true);
                    ChangedPath(to);
                    db.Relocate(a.FileName,to,a.Data,copy);ok++;
                }catch(Exception e){errors.Add(a.Name+" — "+e.Message);}
            }
            db.Save();
        }finally{IsEnabled=true;await FinishChange(focus,playback);}
        if(rename){
            if(ok>0)Note("Renamed to "+Path.GetFileName(focus)+(undo?".":". Ctrl+Z to undo."));
            else{
                Note("");
                string message=errors.FirstOrDefault()??"Could not rename the file.";
                if(!undo&&current?.FileName==list[0].FileName){
                    BeginRename();
                    if(editingFile!=null){
                        RenameInput.Text=Path.GetFileNameWithoutExtension(paths[0]);RenameInput.SelectAll();
                        RenameProblem(message);return;
                    }
                }
                Alert(message);
            }
            return;
        }
        string where=existingFolder?" to "+Path.GetDirectoryName(paths[0]):"";
        Note($"{ok:N0} {(ok==1?"file":"files")} {(copy?"copied":"moved")}{where}"+(copy||undo||ok==0?".":". Ctrl+Z to undo."));
        if(errors.Count>0)Alert($"{errors.Count} operations could not finish.\n\n"+string.Join("\n",errors.Take(6)));
    }
    async void UndoMove(){
        if(cfg.Undo.Count==0){Note("There are no moves to undo.");return;}
        bool rename=cfg.Undo.Count==1&&CI.Equals(Path.GetDirectoryName(cfg.Undo[0].From),Path.GetDirectoryName(cfg.Undo[0].To));
        var ready=cfg.Undo.Where(t=>File.Exists(t.To)&&(!File.Exists(t.From)||rename&&CI.Equals(t.To,t.From))&&new FileInfo(t.To).Length==t.Bytes&&File.GetLastWriteTimeUtc(t.To).Ticks==t.Stamp).ToList();
        if(ready.Count==0){Alert("No unchanged files can be restored without conflicts.");return;}
        if(!Confirm(rename?$"Restore the name “{Path.GetFileName(ready[0].From)}”?":
            $"Move {ready.Count} of {cfg.Undo.Count} files back to their original folders? Changed or conflicting files will be skipped."))return;
        var files=ready.Select(x=>Asset.Read(x.To)).ToList();foreach(var a in files)db.Attach(a);
        if(files.Any(IsPending)){Alert("Wait for encoding to finish first.");return;}
        await TransferFiles(files,ready.Select(x=>x.From).ToArray(),false,true,rename:rename);
    }
    void Preferences(){
        var settings=new PreferencesPanel(cfg);
        var area=SystemParameters.WorkArea;
        var dlg=new Window{Owner=this,Title="Settings",Content=settings,ShowInTaskbar=false,
            Style=(Style)Application.Current.FindResource(typeof(Window)),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(795,area.Width),Height=Math.Min(608,area.Height),MinWidth=Math.Min(668,area.Width),MinHeight=Math.Min(425,area.Height)};
        #if SELFTEST
        if(!ShowActivated){dlg.ShowActivated=false;dlg.WindowStartupLocation=WindowStartupLocation.Manual;dlg.Left=-3500;dlg.Top=0;}
        #endif
        bool watching=cfg.Watch;
        settings.Save.Click+=(_,_)=>{if(settings.TrySave(cfg))dlg.DialogResult=true;};
        if(dlg.ShowDialog()!=true)return;
        db.Save();SetTheme();
        AutoplayVideos.IsChecked=cfg.Autoplay;
        if(watching!=cfg.Watch)WatchFolders();
        if(IsFilm&&loop!=null)MarkActive(loop,cfg.Loop);
        DrawNav();if(running)_=Drain();
    }
    void ShowTools(){
        var d=new Sheet(this,"Library tools",562,false);
        d.Section("Storage by file type");
        var formats=library.GroupBy(a=>a.Ext).Select(g=>(Name:g.Key.ToUpperInvariant(),Count:g.Count(),Bytes:g.Sum(a=>a.Bytes))).OrderByDescending(g=>g.Bytes).ToList();
        var total=formats.Sum(f=>f.Bytes);
        var summary=d.Add(new DockPanel{Margin=new(4,2,4,10)});
        var amount=Label(Util.Size(total),21,"Ink",true);DockPanel.SetDock(amount,Dock.Right);summary.Children.Add(amount);
        summary.Children.Add(Label($"{library.Count:N0} files   ·   {dirs.Count:N0} folders",13,"Muted"));
        var chart=d.Add(new Grid{Height=9,Margin=new(4,0,4,10)});
        chart.SizeChanged+=(_,e)=>chart.Clip=new RectangleGeometry(new Rect(e.NewSize),4,4);
        var parts=formats.Take(7).ToList();
        if(formats.Count>7)parts.Add(("Other",formats.Skip(7).Sum(f=>f.Count),formats.Skip(7).Sum(f=>f.Bytes)));
        string[] colors=["#33BA9C","#669FE5","#DD9D50","#9F88D9","#DC7597","#5FB3CC","#86AB62","#8794A2"];
        for(int i=0;i<parts.Count;i++){
            var p=parts[i];var brush=BrushOf(colors[i]);
            double fraction=total==0?1d/parts.Count:(double)p.Bytes/total;
            string detail=$"{p.Name}    ·    {p.Count:N0} files    ·    {Util.Size(p.Bytes)}";
            chart.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(fraction,GridUnitType.Star)});
            var bar=new Border{Background=brush,ToolTip=detail};Grid.SetColumn(bar,i);chart.Children.Add(bar);
            var row=d.Add(new DockPanel{Margin=new(4,3,4,3),ToolTip=detail});
            var size=Label(Util.Size(p.Bytes),13,"Ink",true);DockPanel.SetDock(size,Dock.Right);row.Children.Add(size);
            row.Children.Add(new Border{Background=brush,CornerRadius=new(3),Width=10,Height=10,Margin=new(0,0,10,0)});
            var type=Label(p.Name,13,"Ink",true);type.Width=80;row.Children.Add(type);
            row.Children.Add(Label(p.Count.ToString("N0")+(p.Count==1?" file":" files"),13,"Muted"));
        }
        d.Section("Explore");
        d.ActionRow("Find identical files","\uE8C8",DetectDuplicates);
        if(lastScan!=null)d.ActionRow("Review last scan","\uE8B3",()=>ReviewDuplicates(lastScan));
        d.ActionRow("Largest videos","\uE714",()=>{
            RememberFolder();ApplySearch(new Search("Largest videos","all","","Videos",Deep.IsChecked==true,"Largest"));
            grid=true;multi=false;DrawNav();Filter(fromTop:true);
        });
        d.Section("Recovery");
        d.ActionRow("Undo last move","\uE7A7",UndoMove);
        d.ActionRow("Recently deleted","\uE74D",()=>ShowOriginals(this,true));
        if(cfg.Originals.Any(x=>x.Replacement!=null))d.ActionRow("Manage original backups","\uE81C",()=>ShowOriginals(this));
        d.Section("Data and help");
        d.ActionRow("Export tags and bookmarks","\uEDE1",ExportTags);
        d.ActionRow("Open local data folder","\uE8DA",()=>Explore(Util.Home));
        d.ActionRow("Keyboard shortcuts","\uE765",Shortcuts);
        d.ShowDialog();
    }
    void ExportTags(){
        var dlg=new SaveFileDialog{Title="Export tags",FileName="Media metadata.json",Filter="JSON files|*.json"};
        if(dlg.ShowDialog(this)==true)File.WriteAllText(dlg.FileName,JsonSerializer.Serialize(db.Metadata,new JsonSerializerOptions{WriteIndented=true}));
    }
    void Shortcuts(){
        var d=new Sheet(this,"Keyboard shortcuts",560,false);
        void Keys(string label,string keys){
            var line=d.Add(new DockPanel{Margin=new(4,3,4,3)});
            var key=new Border{Child=Label(keys,12,"Ink",true),CornerRadius=new(5),Padding=new(8,3,8,3),Margin=new(10,0,0,0),BorderThickness=new(1)};
            key.SetResourceReference(Border.BackgroundProperty,"Paper");key.SetResourceReference(Border.BorderBrushProperty,"Edge");
            DockPanel.SetDock(key,Dock.Right);line.Children.Add(key);line.Children.Add(Label(label,13));
        }
        d.Section("Browse");
        Keys("Add a folder","Ctrl + O");Keys("Search","Ctrl + F");Keys("Refresh library","F5");
        Keys("Change page","Page Up / Page Down");Keys("Jump to a page","Ctrl + G");Keys("Resize thumbnails","Shift + wheel");
        Keys("Exit fullscreen or return to Gallery","Esc");
        d.Text("Search names and tags with plain text. Use #road trip for tags only or #\"road trip\" for an exact tag. Combine filters like #travel .webm >50.");
        d.Section("Organize");
        Keys("Select all","Ctrl + A");Keys("Favorite","F");Keys("Edit tags","T");Keys("Toggle a quick tag","1–9");
        Keys("Rename in Viewer","F2");Keys("Move or copy","M");Keys("Undo last move or rename","Ctrl + Z");Keys("Review files for deletion","Delete");Keys("Make smaller","C");
        d.Section("Viewer");
        Keys("Previous or next file","← / →");Keys("Fullscreen","F11 / Enter");Keys("Play or pause","Space");Keys("Next frame",".");
        Keys("Loop playback","L");Keys("Loop a section","A then B");Keys("Bookmark","K");Keys("Save frame","P");Keys("Slideshow","S");Keys("Rotate","R");
        d.Text("Use the wheel to zoom a photo and drag to pan. Drag the divider above the thumbnails to show more rows. Double-click it to reset.");
        d.ShowDialog();
    }
    void DetailsMenu(){
        if(current is not Asset a)return;
        var d=new Sheet(this,a.Name,525,false);
        d.Section("File details");d.Text(a.FileName);d.Text(a.Sub+"   ·   "+new DateTime(a.Stamp,DateTimeKind.Utc).ToLocalTime().ToString("g"));
        if(a.Movie){
            d.Section("Video");
            d.ActionRow("Save current frame as PNG","\uE722",Capture);d.ActionRow("Bookmark this position","\uE8A4",Bookmark);
            d.ActionRow("Export a clip","\uE8C6",()=>Compress([a],true));
            if(a.Data.Marks.Count>0)d.Section("Bookmarks");
            foreach(var mark in a.Data.Marks.OrderBy(m=>m.At))d.ActionRow(Clock(mark.At)+"    "+mark.Label,"\uE768",()=>{if(player!=null){if(ended)Restart();player.Time=mark.At;}});
        }
        d.Section("More actions");
        d.ActionRow("Show in File Explorer","\uE8DA",()=>Explore(a.FileName));d.ActionRow("Copy full path","\uE8C8",()=>Clipboard.SetText(a.FileName));d.ActionRow("Keyboard shortcuts","\uE765",Shortcuts);d.ShowDialog();
    }
    void Bookmark(){
        if(current?.Movie!=true||player==null)return;
        var file=current;long t=player.Time;string? name=Prompt("Bookmark at "+Clock(t),"Name this moment.","Save");
        if(name==null)return;file.Data.Marks.Add(new(t,name));db.Put(file);Note("Bookmark saved. Find it in the file’s ••• menu.");
    }
    async void Capture(){
        if(current?.Movie!=true||player==null)return;Asset a=current;long pos=player.Time;
        var picker=new SaveFileDialog{FileName=Path.GetFileNameWithoutExtension(a.Name)+" - "+Clock(pos).Replace(':','-')+".png",Filter="PNG image|*.png",OverwritePrompt=false};
        if(picker.ShowDialog(this)!=true)return;
        var path=Fresh(Path.GetDirectoryName(picker.FileName)!,Path.GetFileName(picker.FileName));
        try{await Engine.Still(a.FileName,pos,path,false,life.Token);Note("Frame saved to "+path);}catch(OperationCanceledException){}catch(Exception ex){Alert(ex.Message);}
    }
}
