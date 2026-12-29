using System.Windows.Threading;
namespace Magpie;

public partial class Shell {
    // One in-session return point, shared by all shortcuts until a folder is opened.
    sealed record FolderPlace(Search Filters,BrowseOrder Order,BrowsePosition Cursor,BrowsePosition Strip,
        bool Gallery,bool Highlight,bool Selecting,bool WasGrid,string[] Checked,
        int TileSize,double StripHeight,double TreeOffset,string[] Expanded,VideoPosition? Playback);
    FolderPlace? folderPlace;
    double treeOffset;

    void RememberFolder(){
        if(folderPlace!=null||!(scope=="all"||scope.StartsWith("dir:")))return;
        int at=grid&&index/PageSize!=page?page*PageSize:index;
        folderPlace=new(CurrentSearch(Heading.Text),browseOrder,BrowsePosition.At(view,at),BrowsePosition.At(view,stripStart),
            grid,gridAnchor!=null,multi,wasGrid,selected.ToArray(),cfg.TileSize,cfg.StripHeight,
            RecentMode.IsChecked==true?treeOffset:NavScroll.VerticalOffset,expanded.ToArray(),VideoHere());
        browseOrder=new(); // Shuffling another view must not reshuffle this folder.
    }
    void ApplySearch(Search saved){
        search.Stop();hold=true;
        try{
            scope=saved.Scope;RestoreTags(saved);
            FindBox.Text=saved.Query;Sort.SelectedItem=saved.Order;Type.SelectedItem=saved.Kind;Deep.IsChecked=saved.Recursive;
        }finally{hold=false;}
    }
    void ReturnToFolders(){
        var place=folderPlace;
        folderPlace=null;
        FolderMode.IsChecked=true;
        if(place==null||place.Filters.Scope.StartsWith("dir:")&&!dirs.Contains(place.Filters.Scope[4..],CI)){
            Browse("all",true);return;
        }
        ApplySearch(place.Filters);
        browseOrder=place.Order;
        grid=place.Gallery;multi=place.Selecting;wasGrid=place.WasGrid;
        selected.Clear();selected.UnionWith(place.Checked);
        expanded.Clear();expanded.UnionWith(place.Expanded);
        zoomIndex=-1;
        cfg.StripHeight=place.StripHeight;
        DrawNav();Filter(preserve:true,restore:place);
        TileSize.Value=place.TileSize;
        Heading.Text=place.Filters.Title;
        NavScroll.ScrollToVerticalOffset(place.TreeOffset);
        if(!grid&&view.Count!=0){
            // The viewer's Loaded layout pass centers the strip. Restore its independent scroll afterwards.
            var restored=view;
            int at=index;
            Dispatcher.InvokeAsync(()=>{
                if(!closing&&!grid&&view==restored&&index==at)ScrollStrip(place.Strip.Resolve(view));
            },DispatcherPriority.Loaded);
        }
    }

    string? gridAnchor;
    Dictionary<string,int> folderCounts=new(CI);
    ILookup<string?,string> folderChildren=Array.Empty<string>().ToLookup(p=>Path.GetDirectoryName(p),CI);
    // Folder totals depend on the index, not on selection, tags or expansion state.
    void BuildFolderMap(){
        folderChildren=dirs.Where(d=>!cfg.Roots.Contains(d,CI)).ToLookup(d=>Path.GetDirectoryName(d),CI);
        var counts=new Dictionary<string,int>(CI);
        foreach(var a in library){var dir=a.Dir;counts[dir]=counts.GetValueOrDefault(dir)+1;}
        foreach(var d in dirs.OrderByDescending(d=>d.Length))
            if(Path.GetDirectoryName(d) is string parent)counts[parent]=counts.GetValueOrDefault(parent)+counts.GetValueOrDefault(d);
        folderCounts=counts;
    }
    int PageTotal=>Math.Max(1,(view.Count+PageSize-1)/PageSize);
    GalleryLayout layout=new(4,3);
    int tilePixels=GalleryLayout.StandardPreview;
    int PageSize=>layout.Count;
    int stripStart;
    double grabY,grabHeight;
    Point zoomPoint;
    long zoomTick;
    int zoomIndex=-1;
    int? zoomTarget;
    void ZoomGallery(Point point,int delta){
        if(!grid||view.Count==0||delta==0)return;
        int direction=Math.Sign(delta);
        double size=TileSize.Value;
        // Skip slider stops that would produce exactly the same rows and columns.
        do{
            double next=Math.Clamp(size+direction*TileSize.TickFrequency,TileSize.Minimum,TileSize.Maximum);
            if(next==size)break;
            size=next;
        }while(GalleryLayout.Fit(GridScroll.ActualWidth,GridScroll.ActualHeight,(int)size)==layout);
        if(size==TileSize.Value)return;
        long now=Environment.TickCount64;
        if(zoomIndex<0||zoomIndex>=view.Count||zoomIndex/PageSize!=page||now-zoomTick>650||(point-zoomPoint).Length>6){
            int col=Math.Clamp((int)(point.X*layout.Columns/Math.Max(1,Tiles.ActualWidth)),0,layout.Columns-1);
            int row=Math.Clamp((int)(point.Y*layout.Rows/Math.Max(1,Tiles.ActualHeight)),0,layout.Rows-1);
            zoomIndex=Math.Min(view.Count-1,page*PageSize+row*layout.Columns+col);
            zoomPoint=point;
        }
        zoomTick=now;zoomTarget=zoomIndex;
        try{TileSize.Value=size;}finally{zoomTarget=null;}
    }
    void FitGallery(){
        if(!grid||GridScroll.ActualWidth<1||GridScroll.ActualHeight<1)return;
        var fit=GalleryLayout.Fit(GridScroll.ActualWidth,GridScroll.ActualHeight,cfg.TileSize);
        int pixels=fit.PreviewEdge(GridScroll.ActualWidth,VisualTreeHelper.GetDpi(GridScroll).DpiScaleX);
        if(fit==layout&&pixels==tilePixels)return;
        tilePixels=pixels;
        int anchor=zoomTarget??(index/PageSize==page?index:page*PageSize);
        layout=fit;page=fit.PageAt(anchor,view.Count);
        if(index/PageSize!=page){index=anchor;gridAnchor=null;}
        DrawGrid();
    }
    void FitStrip(bool redraw=false,int? start=null){
        if(grid||fullscreen||current==null||ViewerArea.ActualHeight<=0)return;
        double other=ViewerArea.RowDefinitions.Skip(1).Take(4).Sum(row=>row.ActualHeight);
        double max=Math.Max(58,ViewerArea.ActualHeight-Math.Max(0,other)-130);
        Strip.Height=Math.Clamp(cfg.StripHeight,58,max);
        var fit=GalleryLayout.Filmstrip(ViewerArea.ActualWidth-13,Strip.Height);
        if(!redraw&&Strip.Columns==fit.Columns&&Strip.Rows==fit.Rows&&Strip.Children.Count>0)return;
        Strip.Columns=fit.Columns;Strip.Rows=fit.Rows;
        int last=Math.Max(0,view.Count-fit.Count);
        stripStart=start.HasValue?Math.Clamp(start.Value,0,last):fit.FirstVisible(index,view.Count);
        StripNavigation.Visibility=StripScroll.Visibility=Vis(last>0);
        StripScroll.Maximum=last;
        // Keep the thumb grabbable even in folders with thousands of rows.
        StripScroll.ViewportSize=Math.Max(fit.Count,22d*last/Math.Max(1,Strip.Height-6-22));
        StripScroll.SmallChange=fit.Columns;StripScroll.LargeChange=fit.Count;
        StripScroll.Value=stripStart;
        StripTop.Visibility=Vis(stripStart>0);
        StripRange.Text=fit.StripRange(stripStart,view.Count);
        StripRange.SetResourceReference(TextBlock.ForegroundProperty,stripStart==0||stripStart==last?"Accent":"Muted");
        StripScroll.ToolTip=StripRange.Text;
        thumbs.Cancel();thumbs=new();Strip.Children.Clear();
        for(int i=stripStart;i<Math.Min(view.Count,stripStart+fit.Count);i++)Strip.Children.Add(Tile(view[i],false,i));
    }
    void ScrollStrip(int first){
        int target=Math.Clamp(first,0,Math.Max(0,view.Count-Strip.Rows*Strip.Columns));
        if(target!=stripStart)FitStrip(true,target);
    }
    void ResizeStrip(double value){
        cfg.StripHeight=Math.Round(Math.Max(58,value));FitStrip();
        cfg.StripHeight=Strip.Height;
    }
    void InitGallery(){
        SmallerTiles.Click+=(_,_)=>ZoomGallery(new Point(0,0),-120);
        LargerTiles.Click+=(_,_)=>ZoomGallery(new Point(0,0),120);
        TileSize.Maximum=GalleryLayout.MaxSize;
        TileSize.Minimum=GalleryLayout.MinSize;
        TileSize.Value=cfg.TileSize;
        GridScroll.SizeChanged+=(_,_)=>FitGallery();
        GridScroll.IsVisibleChanged+=(_,_)=>{if(GridScroll.IsVisible)Dispatcher.InvokeAsync(FitGallery,DispatcherPriority.Loaded);};
        GridScroll.PreviewMouseWheel+=(_,e)=>{
            if(e.Delta==0)return;
            if((Keyboard.Modifiers&(ModifierKeys.Shift|ModifierKeys.Control))!=0)ZoomGallery(e.GetPosition(Tiles),e.Delta);
            else GoPage(page-Math.Sign(e.Delta));
            e.Handled=true;
        };
        TileSize.ValueChanged+=(_,_)=>{cfg.TileSize=(int)TileSize.Value;FitGallery();};
        TileSize.MouseDoubleClick+=(_,e)=>{TileSize.Value=180;e.Handled=true;};
        ViewerArea.SizeChanged+=(_,_)=>FitStrip();
        ViewerArea.IsVisibleChanged+=(_,_)=>{if(ViewerArea.IsVisible)Dispatcher.InvokeAsync(()=>FitStrip(true),DispatcherPriority.Loaded);};
        TagBox.SizeChanged+=(_,_)=>FitStrip();
        StripGrip.DragStarted+=(_,_)=>{grabY=Mouse.GetPosition(ViewerArea).Y;grabHeight=Strip.ActualHeight;};
        StripGrip.DragDelta+=(_,_)=>ResizeStrip(grabHeight+grabY-Mouse.GetPosition(ViewerArea).Y);
        StripGrip.DragCompleted+=(_,_)=>{if(!closing)db.Save();};
        StripGrip.MouseDoubleClick+=(_,e)=>{ResizeStrip(85);db.Save();e.Handled=true;};
        StripGrip.PreviewKeyDown+=(_,e)=>{
            if(e.Key is not (Key.Up or Key.Down or Key.Home))return;
            ResizeStrip(e.Key==Key.Home?85:Strip.ActualHeight+(e.Key==Key.Up?85:-85));db.Save();e.Handled=true;
        };
        StripTop.Click+=(_,_)=>ScrollStrip(0);
        StripScroll.Scroll+=(_,e)=>ScrollStrip((int)Math.Round(e.NewValue));
        StripArea.PreviewMouseWheel+=(_,e)=>{
            if(e.Delta==0)return;
            ScrollStrip(stripStart-Math.Sign(e.Delta)*Strip.Columns);e.Handled=true;
        };
    }
    static FrameworkElement FolderIcon(bool active){
        var path=new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M1,4 Q1,2 3,2 L7,2 9.3,4.5 17,4.5 Q19,4.5 19,6.5 L19,15 Q19,17 17,17 H3 Q1,17 1,15 Z"),
            Stretch=Stretch.Uniform,Width=16,Height=14,StrokeThickness=1.2,
            VerticalAlignment=VerticalAlignment.Center,StrokeLineJoin=PenLineJoin.Round,Margin=new(1,0,9,0)
        };
        path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,active?"Accent":"FolderTone");
        path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,active?"Accent":"FolderTone");
        return path;
    }
    void ApplySidebar(){
        RailGrip.Visibility=Vis(!fullscreen);
        Divider.Width=new GridLength(fullscreen?0:7);
        Sidebar.MinWidth=fullscreen?0:202;
        Sidebar.MaxWidth=fullscreen?0:Math.Max(202,RootPanel.ActualWidth-628);
        Sidebar.Width=new GridLength(fullscreen?0:Math.Clamp(cfg.SidebarWidth,Sidebar.MinWidth,Sidebar.MaxWidth));
    }
    void KeepWidth(){
        if(fullscreen||closing)return;
        cfg.SidebarWidth=Sidebar.Width.Value;db.Save();
    }
    void InitBrowser(){
        InitGallery();
        Wire(AddFolderButton,"\uE710","Add folder  ·  Ctrl+O",AddFolder);
        AddFolderButton.Content=Caption("\uE710","Add");
        void ChangeFolderList(object sender,RoutedEventArgs e){
            bool recent=RecentMode.IsChecked==true;
            if(recent)treeOffset=NavScroll.VerticalOffset;
            DrawFolders();
            NavScroll.ScrollToVerticalOffset(recent?0:treeOffset);
        }
        FolderMode.Checked+=ChangeFolderList;
        // Only a click navigates. Drag hover can switch the sidebar tab too.
        FolderMode.Click+=(_,_)=>{if(folderPlace!=null&&draggingMedia==null)ReturnToFolders();};
        RecentMode.Checked+=ChangeFolderList;
        Wire(PasteFolderButton,"\uE77F","Paste folder path",PastePath);
        RootPanel.SizeChanged+=(_,e)=>{if(e.WidthChanged)ApplySidebar();};
        RailGrip.DragCompleted+=(_,_)=>KeepWidth();
        RailGrip.KeyUp+=(_,e)=>{if(e.Key==Key.Left||e.Key==Key.Right)KeepWidth();};
        RailGrip.MouseDoubleClick+=(_,e)=>{e.Handled=true;cfg.SidebarWidth=252;ApplySidebar();db.Save();};
        Rail.SizeChanged+=(_,e)=>{
            if(e.HeightChanged&&e.NewSize.Height>0){
                // Leave room for folders when both optional shortcuts and the queue are visible.
                bool compact=e.NewSize.Height<700;
                double rowHeight=compact?28:35;
                LibraryHeading.Margin=compact?new(12,9,0,5):new(12,17,0,9);
                if(!Equals(Rail.Resources["ShortcutHeight"],rowHeight)){
                    Rail.Resources["ShortcutHeight"]=rowHeight;
                    RailTools.Margin=compact?new(0,5,0,5):new(0,10,0,12);
                }
            }
            if(!e.WidthChanged||fullscreen)return;
            bool narrow=e.NewSize.Width<244;
            AddFolderButton.Content=narrow?Symbol("\uE710"):Caption("\uE710","Add");
            PasteFolderButton.Width=narrow?26:30;
            FolderMode.Padding=RecentMode.Padding=new Thickness(narrow?4:6,5,narrow?4:6,5);
            foreach(var b in Nav.Children.OfType<Button>()){
                if(b.Content is DockPanel {Tag:int depth})b.Padding=new(3+Math.Min(depth*16,Math.Max(48,e.NewSize.Width-157)),4,8,4);
            }
        };
        FindBox.SizeChanged+=(_,e)=>{
            double width=e.NewSize.Width;
            SearchLabel.Text=width<182?"Search":width<280?"Search files or tags":"Search files or tags   ·   # for tags only";
            SearchKey.Visibility=Vis(width>=338||width is >=224 and <280);
        };
        Body.SizeChanged+=(_,e)=>{
            var width=e.NewSize.Width;
            FirstPage.Visibility=LastPage.Visibility=Vis(width>=755);
            TileSize.Width=width<755?78:115;
            FilterIcon.Visibility=Vis(width>=815);
            QuickChecks.Margin=width<750&&Deep.Visibility==Visibility.Visible?new(0):new(14,0,0,0);
            SaveFilter.Content=Caption("\uE734",width>=895?"Save view":"");
            if(width<850){Type.Width=100;Sort.Width=111;Deep.Content="Subfolders";}
            else{Type.Width=112;Sort.Width=119;Deep.Content="Include subfolders";}
        };
        FirstPage.Click+=(_,_)=>GoPage(0);
        LastPage.Click+=(_,_)=>GoPage(PageTotal-1);
        PrevPage.Click+=(_,_)=>GoPage(page-1);
        NextPage.Click+=(_,_)=>GoPage(page+1);
        PageNumber.GotKeyboardFocus+=(_,_)=>PageNumber.SelectAll();
        PageNumber.PreviewMouseLeftButtonDown+=(_,e)=>{if(!PageNumber.IsKeyboardFocusWithin){e.Handled=true;PageNumber.Focus();}};
        PageNumber.LostKeyboardFocus+=(_,_)=>PageNumber.Text=(page+1).ToString();
        PageNumber.PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.Enter)return;
            e.Handled=true;
            if(int.TryParse(PageNumber.Text,NumberStyles.Integer|NumberStyles.AllowThousands,CultureInfo.CurrentCulture,out int n)&&n>0&&n<=PageTotal){
                GridScroll.Focus();GoPage(n-1);
            }else{PageNumber.SelectAll();Note($"Enter a page from 1 to {PageTotal:N0}.");}
        };
    }
    void GoPage(int next){
        if(!grid||view.Count==0)return;
        int target=Math.Clamp(next,0,PageTotal-1);
        if(target==page){PageNumber.Text=(page+1).ToString();return;}
        page=target;index=page*PageSize;gridAnchor=null;zoomIndex=-1;
        DrawGrid();GridScroll.ScrollToTop();PageNumber.Text=(page+1).ToString();
    }
    void RevealGridAnchor(){
        if(index/PageSize!=page||index%PageSize>=Tiles.Children.Count)return;
        var item=(Button)Tiles.Children[index%PageSize];
        Dispatcher.InvokeAsync(()=>{
            if(!closing&&grid&&item.IsVisible&&Tiles.Children.Contains(item))item.BringIntoView();
        },DispatcherPriority.Loaded);
    }
    bool Back(){
        if(busy||Type.IsDropDownOpen||Sort.IsDropDownOpen||rate?.IsDropDownOpen==true)return false;
        if(fullscreen)Full();
        else if(PageNumber.IsKeyboardFocusWithin||FindBox.IsKeyboardFocusWithin)Keyboard.ClearFocus();
        else if(multi)SetLayout(wasGrid,false);
        else if(!grid&&current!=null)SetLayout(true,false);
        else return false;
        return true;
    }
}
