#if SELFTEST
using System.Windows.Threading;
namespace Magpie;
public partial class Shell{
    async Task VerifyBrowser(string test,Action<bool,string> check,Action<string> shot){
        cfg.Dark=true;SetTheme();
        string root=Path.Combine(test,"Travel");string coast=Path.Combine(root,"Coast");
        string[] names=["Alpenglow","Saffron","North Point","Pine Valley","Skyline","Midnight","Low Tide","Snowline"];
        string[] folders=["Alpine","Coast","Coast/Islands","City/Evening","Desert","West coast panoramas"];
        for(int i=0;i<46;i++){
            var sub=Directory.CreateDirectory(Path.Combine(root,folders[i%folders.Length]));
            var file=Path.Combine(sub.FullName,$"{i+1:00}  {names[i%8]}.png");
            File.Copy(Path.Combine(test,"images",(i%8)+".png"),file);
        }
        for(int i=0;i<12;i++)Directory.CreateDirectory(Path.Combine(root,$"Folder {i+1:D2}"));
        await ImportPaths([root]);
        expanded.Add("dir:"+root);expanded.Add("dir:"+coast);Browse("dir:"+root);
        await Task.Delay(500);UpdateLayout();
        double Offset(string dir){
            var button=Nav.Children.OfType<Button>().First(x=>(string?)x.Tag=="dir:"+dir);
            var caption=((DockPanel)button.Content).Children.OfType<TextBlock>().Single(x=>x.Tag as string=="Caption");
            return caption.TranslatePoint(new(),Nav).X;
        }
        check(Offset(coast)==Offset(Path.Combine(root,"Alpine"))&&Offset(Path.Combine(coast,"Islands"))>Offset(coast),"folder labels align at equal depth, including leaves");
        Sidebar.Width=new GridLength(328);KeepWidth();UpdateLayout();
        using(var db2=new Library())check(db2.Settings.SidebarWidth==328,"sidebar width retained");
        var count=folderCounts[coast];folderCounts[coast]=286099;DrawNav();UpdateLayout();
        var counted=(DockPanel)Nav.Children.OfType<Button>().First(x=>x.Tag as string=="dir:"+coast).Content;
        var totalLabel=counted.Children.OfType<TextBlock>().First();
        check(totalLabel.Text==286099.ToString("N0")&&totalLabel.ActualWidth>=36&&Offset(coast)==Offset(Path.Combine(root,"Alpine")),"six-digit count leaves icon and name aligned");
        folderCounts[coast]=count;
        check(view.Count==46,"includes test subfolders");
        var playing=current;
        ScrollStrip(view.Count);
        check(StripRange.Text.StartsWith("Bottom")&&StripScroll.Value==StripScroll.Maximum,"last thumbnail range");
        StripTop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(stripStart==0&&StripRange.Text.StartsWith("Top")&&current==playing,"strip jump preserves viewer");
        ChooseItem(24);Sort.SelectedItem="Largest";
        check(index==0&&stripStart==0&&current?.Bytes==view.Max(v=>v.Bytes),"new sort opens largest file at the top");
        Sort.SelectedItem="Name";
        var autoplay=cfg.Autoplay;
        AutoplayVideos.IsChecked=!autoplay;AutoplayVideos.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(cfg.Autoplay!=autoplay&&new PreferencesPanel(cfg).Autoplay.IsChecked==cfg.Autoplay,"quick autoplay syncs with settings");
        AutoplayVideos.IsChecked=autoplay;AutoplayVideos.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<view.Count;i++){if(i%5==0)view[i].Data.Favorite=true;view[i].Data.Tags.Add(new[]{"Landscape","Travel","Coast","To edit"}[i%4]);}
        DrawNav();DrawInfo();await Task.Delay(400);shot("Viewer");
        var tagsBefore=view[0].Data.Tags.Count;
        var chip=(Border)Chips.Children[0];
        var chipParts=((DockPanel)chip.Child).Children;
        check(chipParts.OfType<Button>().Single().Content as string=="×"&&chipParts.OfType<TextBlock>().Any(),"only the x is a removal button");
        var chosen=view[0];ApplyTags([chosen],["Road Trip"],false);
        Browse("tagged",true);UpdateLayout();
        check(tagCatalog.Tagged==46&&TagPanel.IsVisible&&TagList.Items.Count==5,"pinned Tagged view shows all tagged files");
        TagList.SelectedItems.Add(TagList.Items.Cast<TagCount>().Single(t=>t.Name=="Landscape"));
        TagFind.Text="road";
        TagList.SelectedItems.Add(TagList.Items[0]);
        check(requiredTags.Count==2&&view.Single()==chosen,"narrowing tag names preserves hidden selections");
        MatchAnyTags.IsChecked=true;
        check(MatchAnyTag&&requiredTags.Count==2&&view.Count==12&&view.Contains(chosen)&&
            view.All(a=>a.Data.Tags.Contains("Landscape",CI)),"Match any includes hidden selections once");
        var either=CurrentSearch("Any landscape or road trip");
        MatchAllTags.IsChecked=true;
        check(view.Single()==chosen&&requiredTags.Count==2,"switch back to Match all with the same selection");
        RestoreTags(either);RefreshTags();Filter(fromTop:true);
        check(MatchAnyTag&&view.Count==12&&!cfg.MatchAnyTag,"smart folders restore Match any without changing the default");
        MatchAllTags.IsChecked=true;
        TagFind.Clear();TagOrder.SelectedIndex=2;
        check(TagList.SelectedItems.Count==2&&view.Single()==chosen,"sorting tags keeps all checked filters");
        ClearTags.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(view.Count==46&&requiredTags.Count==0&&TagList.SelectedItems.Count==0,"clear all tag filters");
        TagList.SelectedItems.Add(TagList.Items[0]);
        RestoreTags(new Search("Earlier view","tag:Road Trip","","All types",true,"Name"));
        RefreshTags();Filter(fromTop:true);
        check(TagList.SelectedItems.Cast<TagCount>().Single().Name=="Road Trip"&&view.Single()==chosen,"restore only the saved checkmarks");
        ClearTags.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ApplyTags([chosen],["Road Trip"],true);
        ShowFolders.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(chosen.Data.Tags.Count==tagsBefore&&FolderHeader.IsVisible&&scope=="dir:"+root,"return to folders after filtering tags");
        ChooseItem(24);ScrollStrip(4);
        var folderFile=current;int folderStrip=stripStart;
        Browse("star");ChooseItem(1);Browse("tagged",true);ChooseItem(2);SetLayout(true,false);
        ShowFolders.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Dispatcher.InvokeAsync(()=>UpdateLayout(),DispatcherPriority.ContextIdle);
        check(!grid&&scope=="dir:"+root&&current==folderFile&&stripStart==folderStrip,"shortcuts preserve open folder, viewer file and strip");
        RenameButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(RenameInput.Text==Path.GetFileNameWithoutExtension(folderFile!.Name)&&RenameExtension.Text==".png","filename opens stem editor");
        CancelRename.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(editingFile==null&&current==folderFile,"cancel rename keeps viewer");
        ChooseItem(0);
        double Top(FrameworkElement control)=>control.TranslatePoint(new(),Rail).Y;
        var shortcuts=PinnedNav.Children.OfType<Button>().ToArray();
        check(shortcuts.Select(b=>b.Tag as string).Take(6).SequenceEqual(["all","star","tagged","none","resume","duplicate-tool"]),"library shortcuts are pinned");
        var fixedItems=shortcuts.Cast<FrameworkElement>().Concat([FolderHeader,AddFolderButton,PasteFolderButton,RailTools]).ToArray();
        var initial=fixedItems.Select(Top).ToArray();
        NavScroll.ScrollToBottom();await Dispatcher.InvokeAsync(()=>UpdateLayout(),DispatcherPriority.ContextIdle);
        double savedOffset=NavScroll.VerticalOffset;
        check(savedOffset>0&&Top(Nav)<Top(NavScroll)&&fixedItems.Select(Top).SequenceEqual(initial),"only folder and collection list scrolls");
        DrawFolders();UpdateLayout();
        check(NavScroll.VerticalOffset==savedOffset&&shortcuts[0]==PinnedNav.Children[0],"expanding the tree preserves scroll and shortcuts");
        NavScroll.ScrollToTop();await Dispatcher.InvokeAsync(()=>UpdateLayout(),DispatcherPriority.ContextIdle);
        void Escape(){
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            RaiseEvent(e);
            check(e.Handled,"Esc handled");
        }
        fullscreen=true;Escape();check(!fullscreen&&!grid,"fullscreen Esc keeps viewer");
        Escape();check(grid&&page==0&&gridAnchor==view[0].FileName,"Esc opens grid on current item");
        await Task.Delay(800);shot("Grid");
        int capacity=PageSize;
        check(capacity==Tiles.Columns*Tiles.Rows&&GalleryMode.IsChecked==true,"gallery indicates active view and uses fitted page capacity");
        double originalTileSize=TileSize.Value;
        TileSize.Value=270;
        int oldColumns=layout.Columns;
        for(int step=0;step<48&&TileSize.Value<TileSize.Maximum;step++)ZoomGallery(new Point(1,1),120);
        check(TileSize.Value==720&&layout.Columns<=Math.Ceiling(oldColumns/2d)&&tilePixels==GalleryLayout.LargePreview,"wheel and slider reach large gallery previews");
        TileSize.Value=originalTileSize;UpdateLayout();
        GoPage(1);check(page==1&&Tiles.Children.Count==Math.Min(capacity,view.Count-capacity),"second page");
        Sort.SelectedItem="Smallest";check(page==0&&index==0&&gridAnchor==null,"gallery sort resets page and focus");
        Sort.SelectedItem="Name";GoPage(1);
        int clicked=Math.Min(3,Tiles.Children.Count-1);
        ((Button)Tiles.Children[clicked]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(current==view[capacity+clicked]&&ViewerMode.IsChecked==true,"tile opens viewer");
        Escape();await Task.Delay(100);
        check(grid&&page==1&&gridAnchor==view[capacity+clicked].FileName,"return to second page with highlighted item");
        var highlight=gridAnchor;
        Browse("star");SetLayout(false,false);ChooseItem(1);
        FolderMode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
        check(grid&&scope=="dir:"+root&&page==1&&gridAnchor==highlight,"Folders from Favorites restores highlighted Gallery page");
        GoPage(0);((Button)Tiles.Children[capacity-1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ChooseItem(capacity);
        Escape();check(page==1&&gridAnchor==view[capacity].FileName,"viewer page crossing");
        GoPage(0);((Button)Tiles.Children[capacity-1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Escape();
        await Task.Delay(160);
        var bottom=(Button)Tiles.Children[capacity-1];
        check(bottom.TranslatePoint(new(0,bottom.ActualHeight),GridScroll).Y<=GridScroll.ActualHeight+1,"last viewed file scrolled into view");
        GoPage(1);
        SetLayout(true,true);Escape();check(!multi&&grid&&page==1,"Esc exits multi selection without page reset");
        var normal=view;
        view=Enumerable.Repeat(normal[0],4717*PageSize).Concat(normal.Take(4)).ToList();GoPage(4717);
        check(PageTotal==4718&&Tiles.Children.Count==4&&!NextPage.IsEnabled,"4,718 pages and partial final page");
        PageNumber.Text="3072";
        PageNumber.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});
        check(page==3071&&NextPage.IsEnabled&&PrevPage.IsEnabled,"page number jump");
        view=normal;GoPage(0);
        cfg.Dark=false;SetTheme();Width=950;Height=685;await Task.Delay(200);
        check(Body.ActualWidth>=580&&LayoutMode.ActualWidth>=100,"compact layout");
        check(Top(LibraryHeading)<20&&NavScroll.ViewportHeight>=156&&Top(Settings)>Top(NavScroll),"compact sidebar keeps room for folders");
        check(Sidebar.ActualWidth<328&&cfg.SidebarWidth==328,"temporary sidebar clamp");
        shot("Compact");
        Width=1280;Height=840;await Task.Delay(150);check(Math.Abs(Sidebar.ActualWidth-328)<1,"sidebar width restored");
        var rules=new ScanRules([],[],null,true,"All types",0,long.MaxValue,new(CI),false);
        Task<ScanReport> Run(ScanRules r)=>Task.Run(()=>DuplicateScanner.Scan(library,r,"Entire library",null,life.Token));
        var found=await Run(rules);
        check(found is {Groups.Count:8,Extras:38,Skipped:0,Sampled:46,Hashed:46},"sample and full hash stages");
        var limited=await Run(rules with{Include=[coast],Recursive=false});
        check(limited.InScope==8,"chosen folders with recursion off");
        var refs=await Run(rules with{Reference=coast,Exclude=[Path.Combine(coast,"Islands")]});
        check(refs.Groups.Count>0&&refs.Groups.All(x=>x.ReferenceCount>0)&&refs.Reviewable.All(p=>!Under(p,coast)),"reference files excluded from review grid");
        check((await Run(rules with{MinBytes=long.MaxValue})).InScope==0,"size control");
        check((await Run(rules with{MediaType="Videos"})).InScope==0,"media type control");
        check((await Run(rules with{Extensions=new(CI){"jpg"}})).InScope==0,"extension control");
        check((await Run(rules with{AcrossFolders=true})).Groups.All(g=>g.Members.Select(a=>a.Dir).Distinct().Count()>1),"cross-folder groups");
        var testFiles=new List<Asset>();
        foreach(var n in new[]{0,1,2,3}){
            var file=Path.Combine(test,n+".bin");var bytes=new byte[65000];if(n==1)bytes[15000]=3;if(n==2)bytes[2]=5;
            File.WriteAllBytes(file,bytes);testFiles.Add(Asset.Read(file));
        }
        var mixed=await DuplicateScanner.Scan(testFiles,rules,"Test",null,life.Token);
        check(mixed.Groups.Count==1&&mixed.Sampled==4&&mixed.Hashed==3&&mixed.Reviewable.SetEquals(new[]{testFiles[0].FileName,testFiles[3].FileName}),"same size or identical samples alone cannot produce a match");
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        try{await DuplicateScanner.Scan(testFiles,rules,"Test",null,cancel.Token);check(false,"must cancel");}
        catch(OperationCanceledException){check(true,"scan cancellation");}
        cfg.Dark=true;SetTheme();
        var hiddenRun=StartScan(library,rules,"Entire library");
        progressWindow?.Close();await hiddenRun;
        check(lastScan?.Groups.Count==8&&progressWindow==null,"background progress window can hide and finish");
        var prior=lastScan;
        var aborted=StartScan(library,rules,"Entire library");
        scanning?.Cancel();await aborted;check(ReferenceEquals(prior,lastScan),"cancel preserves results");
        void Inspect(Action open,string name){
            DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(850)};
            timer.Tick+=(_,_)=>{
                timer.Stop();var child=OwnedWindows[0];
                var frame=(FrameworkElement)child.Content;frame.UpdateLayout();
                var bmp=new RenderTargetBitmap((int)frame.ActualWidth+42,(int)frame.ActualHeight+33,96,96,PixelFormats.Pbgra32);
                var scene=new DrawingVisual();using(var dc=scene.RenderOpen())dc.DrawRectangle(child.Background,null,new Rect(0,0,bmp.Width,bmp.Height));
                bmp.Render(scene);bmp.Render(frame);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using var stream=File.Create(Path.Combine(test,name+".png"));enc.Save(stream);
                if(name=="Delete")check(!((Button)((Sheet)child).Foot.Children[1]).IsDefault,"batch delete does not default to confirm");
                if(name=="ViewerDelete"){
                    var confirm=(Button)((Sheet)child).Foot.Children[1];
                    check(confirm.IsDefault&&((Button)((Sheet)child).Foot.Children[0]).IsCancel,"viewer Enter confirms and Escape cancels");
                    confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return;
                }
                if(name=="Scan")check(((Button)((Sheet)child).Foot.Children[1]).IsEnabled,"scan form preflight");
                if(child is DuplicateReview reviewWindow){
                    check(reviewWindow.Rows.Items.Count==54,"review lists all 46 copies with dividers");
                    check(reviewWindow.Rows.SelectedItem!=null&&!reviewWindow.Delete.IsEnabled,"highlight does not check");
                    void FilterChecks(bool value){
                        reviewWindow.CheckedOnly.IsChecked=value;
                        reviewWindow.CheckedOnly.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    for(int i=0;i<3;i++){
                        FilterChecks(true);
                        check(reviewWindow.Rows.Items.Count==0&&!reviewWindow.Delete.IsEnabled,"empty checked results");
                        FilterChecks(false);
                        check(reviewWindow.Rows.Items.Count==54&&reviewWindow.Rows.SelectedItem!=null,"return to all copies");
                    }
                    reviewWindow.Largest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var marked=(CopyRow)reviewWindow.Rows.SelectedItem!;
                    check(marked.Marked&&marked.Set.Count==1&&marked.File!.Bytes==found.Groups.Max(s=>s.Each),"select largest in a single click");
                    FilterChecks(true);
                    check(reviewWindow.Rows.Items.Count==marked.Set.Rows.Length+1&&reviewWindow.Rows.SelectedItem==marked,"checked filter retains preview and keeper");
                    FilterChecks(false);
                    reviewWindow.SizeCount.Text="2";
                    reviewWindow.Smallest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    check(reviewWindow.Rows.Items.OfType<CopyRow>().Count(row=>row.Marked)==2,"inline size selection count");
                    reviewWindow.SizeCount.Text="";
                    void CheckAllSizes(string title){
                        reviewWindow.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        reviewWindow.Rules.SelectedItem=reviewWindow.Rules.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Content,title));
                        // Allow the menu's deferred selection handler to run before inspecting the checks.
                        Dispatcher.Invoke(()=>{},DispatcherPriority.ContextIdle);
                        var markedRows=reviewWindow.Rows.Items.OfType<CopyRow>().Where(row=>row.Marked).ToList();
                        check(markedRows.Count==found.Extras&&markedRows.Select(r=>r.Set).Distinct().Count()==found.Groups.Count&&
                            markedRows.All(r=>r.Set.Unchecked==1)&&reviewWindow.Rows.SelectedItem==markedRows[0]&&
                            reviewWindow.Rules.SelectedIndex==0,title+" checks extras in every set and highlights the first selection");
                    }
                    CheckAllSizes("Select all largest");
                    CheckAllSizes("Select all smallest");
                    reviewWindow.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    reviewWindow.Rows.SelectedIndex=1;
                    reviewWindow.OpenGrid.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return;
                }
                child.Close();
            };timer.Start();open();
        }
        Inspect(DetectDuplicates,"Scan");
        Inspect(()=>ComparePair(this,found.Groups[0].Members[0],found.Groups[0].Members[1]),"Verify");
        Inspect(()=>ReviewDuplicates(found),"Results");
        check(view.Count==found.Groups[0].Members.Count&&scope=="dupes","review single group");
        Browse("dir:"+root);GoPage(0);SetLayout(true,true);UpdateLayout();
        foreach(int slot in new[]{0,2,5})((Button)Tiles.Children[slot]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(selected.Count==3&&Targets().Count==3&&((Border)((Button)Tiles.Children[0]).Tag).Child.IsVisible,"visible batch checks");
        await Task.Delay(600);shot("Selection");
        Inspect(()=>DeleteMedia(Targets()),"Delete");
        check(Targets().All(a=>File.Exists(a.FileName)),"cancel delete keeps every selection");
        SetLayout(true,false);
        // Cover a real viewer removal past the first page and the final item.
        SetLayout(false,false);
        foreach(int pos in new[]{Math.Min(PageSize+2,view.Count-2),view.Count-1}){
            ChooseItem(pos);
            var file=view[pos];var neighbour=view[pos+1<view.Count?pos+1:pos-1];
            Inspect(()=>DeleteMedia([file]),"ViewerDelete");
            for(int tick=0;tick<200&&(busy||current==null);tick++)await Task.Delay(25);
            check(current?.FileName==neighbour.FileName&&index==Math.Min(pos,view.Count-1)&&!grid&&scope=="dir:"+root,
                "viewer keeps the neighbour and folder after delete");
            var backup=cfg.Originals.Single(r=>r.Source.Path==file.FileName);
            StopForChange();
            try{await Recover(backup,false);}finally{await FinishChange(file.FileName);}
        }
        SetLayout(true,false);
        var sourceFile=library[0];string originalPath=sourceFile.FileName;
        var trash=await SaveOriginal(sourceFile,null);
        check(!File.Exists(originalPath)&&File.Exists(trash.Storage),"recoverable delete");
        using(var reopened=new Library())check(reopened.Settings.Originals.Any(r=>r.Id==trash.Id),"recovery survives restart");
        await Recover(trash,false);
        check(File.Exists(originalPath)&&db.Metadata[originalPath].Tags.SequenceEqual(sourceFile.Data.Tags),"file and tag restore");
        var discarded=await SaveOriginal(sourceFile,null);
        await Recover(discarded,true);
        check(!File.Exists(discarded.Storage)&&!cfg.Originals.Contains(discarded),"purge generated backup");
        var beside=new Recipe();var replace=beside with{SaveAs=Destination.Review};
        var scratch=Directory.CreateDirectory(Path.Combine(test,"Replacements")).FullName;
        string seed=Path.Combine(test,"source.mp4"),sample=Path.Combine(test,"compact.mkv");
        if(!File.Exists(seed)||!File.Exists(sample))return;
        string orig=Path.Combine(scratch,"Lake.mp4"),candidate=Path.Combine(scratch,"Lake.mkv");
        File.Copy(seed,orig);File.Copy(sample,candidate);
        Asset original=Asset.Read(orig);original.Data.Tags.Add("Keep");original.Data.Favorite=true;original.Data.Marks.Add(new(500,"start"));
        check(Engine.OutputName(orig,beside)=="Lake.mkv"&&Engine.OutputFolder(original,beside)==scratch,"same base name beside original");
        check(Engine.OutputName(orig,beside with{Suffix=true})=="Lake - compressed.mkv","optional suffix");
        check(Engine.OutputName(orig,beside with{Format="MP4",End=2})=="Lake - clip.mp4","clip always separate");
        check(Engine.OutputFolder(original,beside with{SaveAs=Destination.Subfolder})==Path.Combine(scratch,"Compressed"),"optional subfolder");
        var review=new PendingReview(FileSnapshot.Of(original),FileSnapshot.Of(Asset.Read(candidate)),replace);
        Inspect(()=>Compress([original]),"Encoding");
        cfg.Pending.Add(review);db.Save();using(var again=new Library())check(again.Settings.Pending.Single()==review,"pending review persists");
        Inspect(()=>Compare(this,new Job(original,replace){Review=review,Output=candidate,Done=true}),"Review");
        check(File.Exists(orig)&&File.Exists(candidate),"preview never replaces on close");
        var replaced=await SaveOriginal(original,review);
        check(File.Exists(candidate)&&!File.Exists(orig)&&File.Exists(replaced.Storage)&&db.Metadata[candidate].Marks.Count==1&&db.Metadata[candidate].Favorite,"format-changing replacement preserves metadata");
        await Recover(replaced,false);
        check(File.Exists(orig)&&File.Exists(candidate)&&db.Metadata[orig].Tags.Contains("Keep"),"restore retains converted copy");
        string upload=Path.Combine(scratch,"Lake (2).mkv");
        File.Copy(sample,upload);
        var conflict=review with{Copy=FileSnapshot.Of(Asset.Read(upload))};
        try{await SaveOriginal(original,conflict);check(false,"collision should fail");}catch(IOException){}
        check(File.Exists(orig)&&File.Exists(upload)&&File.Exists(candidate),"collision leaves files intact");
        File.AppendAllText(upload,"change");
        try{await SaveOriginal(original,conflict);check(false,"changed output should fail");}catch(IOException){}
        check(File.Exists(orig),"changed preview leaves original intact");
        string same=Path.Combine(scratch,"Original.mkv");File.Copy(sample,same);
        string secondary=Fresh(scratch,Engine.OutputName(same,beside));File.Copy(sample,secondary);
        var sameSource=Asset.Read(same);
        var sameReview=new PendingReview(FileSnapshot.Of(sameSource),FileSnapshot.Of(Asset.Read(secondary)),replace);
        var priorOriginal=await SaveOriginal(sameSource,sameReview);
        check(File.Exists(same)&&!File.Exists(secondary)&&File.Exists(priorOriginal.Storage),"same-extension replacement");
        await Recover(priorOriginal,false);
        check(File.Exists(same)&&File.Exists(secondary),"restore keeps both same-extension files");
    }
}
#endif
