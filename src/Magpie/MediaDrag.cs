using System.Windows.Threading;
namespace Magpie;

public partial class Shell {
    // The payload carries no paths. Only this window can complete its own move.
    const string MediaFormat="Magpie.InternalMedia";
    FolderMove? draggingMedia;
    string? dropFolder;
    Button? hoverFolder;
    Point? dragPosition;
    long hoverSince;
    RadioButton? hoverTab;
    int scrollDirection;
    long scrollAfter;

    void EnableMediaDrag(Button tile,Asset asset){
        Point? origin=null;
        tile.PreviewMouseLeftButtonDown+=(_,e)=>origin=e.GetPosition(this);
        tile.LostMouseCapture+=(_,_)=>origin=null;
        tile.PreviewMouseMove+=async(_,e)=>{
            if(origin is not Point start||!tile.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed||
               draggingMedia!=null||busy||closing)return;
            var delta=e.GetPosition(this)-start;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&
               Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            origin=null;e.Handled=true;
            // Release the button before starting the modal drag loop to suppress its normal Click.
            tile.ReleaseMouseCapture();
            try{
                var move=new FolderMove(asset,view,selected,multi);
                if(BeginMediaDrag(move) is string folder)await MoveToFolder(move,folder);
            }catch(Exception ex){if(!closing)Alert("Could not move files. "+ex.Message);}
        };
    }

    string? BeginMediaDrag(FolderMove move){
        var data=new DataObject();data.SetData(MediaFormat,"move",false);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
        timer.Tick+=(_,_)=>ScrollOrExpand();
        draggingMedia=move;dropFolder=null;
        try{
            if(scope=="tagged"){ShowTagPanel();DrawFolders();NavScroll.UpdateLayout();}
            CollectionsNav.Visibility=Visibility.Collapsed;
            DragNotice.Visibility=Visibility.Visible;
            DescribeDrop(null);
            timer.Start();
            var effect=DragDrop.DoDragDrop(this,data,DragDropEffects.Move);
            return effect==DragDropEffects.Move?dropFolder:null;
        }finally{
            timer.Stop();ClearFolderHover();
            draggingMedia=null;dropFolder=null;
            DragNotice.Visibility=Visibility.Collapsed;
            CollectionsNav.Visibility=Vis(RecentMode.IsChecked!=true);
            if(!closing&&scope=="tagged")ShowTagPanel();
        }
    }

    async Task MoveToFolder(FolderMove move,string folder){
        if(closing||busy||!cfg.Roots.Any(root=>Under(folder,root))||offline.ContainsKey(folder))return;
        var files=move.To(folder);
        if(files.Count==0)return;
        if(files.Any(IsPending)){Alert("Finish encoding or reviewing the selected files before moving them.");return;}
        var paths=files.Select(a=>Path.Combine(folder,a.Name)).ToArray();
        await TransferFiles(files,paths,false,existingFolder:true);
    }

    void DescribeDrop(string? path){
        if(draggingMedia==null)return;
        int count=path==null?draggingMedia.Count:draggingMedia.CountFor(path);
        string what=count==1?"1 file":$"{count:N0} files";
        DragTitle.Text=path==null?$"Drag {what} to a folder":offline.ContainsKey(path)?"Folder offline":
            count==0?"Already in this folder":$"Move {what} to";
        DragPath.Text=path??"Hold over a folder to expand it  ·  Esc to cancel";
    }
    void ClearFolderHover(){
        hoverFolder?.ClearValue(BorderBrushProperty);
        hoverFolder?.ClearValue(BackgroundProperty);
        hoverFolder=null;hoverTab=null;dragPosition=null;scrollDirection=0;
    }
    Button? FolderAt(Point position){
        if(!NavScroll.IsVisible||!new Rect(NavScroll.RenderSize).Contains(position))return null;
        for(var hit=VisualTreeHelper.HitTest(NavScroll,position)?.VisualHit;hit!=null&&hit!=NavScroll;hit=VisualTreeHelper.GetParent(hit)){
            if(hit is Button {Tag:string key} b&&b.Parent==Nav&&key.StartsWith("dir:"))return b;
        }
        return null;
    }
    string? UpdateFolderHover(Point position){
        var target=FolderAt(position);
        string? path=target?.Tag is string key?key[4..]:null;
        bool allowed=path!=null&&draggingMedia?.CountFor(path)>0&&!offline.ContainsKey(path)&&!busy&&!closing;
        RadioButton? tab=null;
        if(position.Y<0){
            foreach(var candidate in new[]{RecentMode,FolderMode}){
                var point=NavScroll.TranslatePoint(position,candidate);
                if(candidate.IsChecked!=true&&new Rect(candidate.RenderSize).Contains(point))tab=candidate;
            }
        }
        if(target!=hoverFolder||tab!=hoverTab){
            hoverTab=tab;
            hoverFolder?.ClearValue(BorderBrushProperty);hoverFolder?.ClearValue(BackgroundProperty);
            hoverFolder=target;hoverSince=Environment.TickCount64;
            if(allowed){
                target!.SetResourceReference(BorderBrushProperty,"Accent");
                target.SetResourceReference(BackgroundProperty,"Tint");
            }
            DescribeDrop(path);
        }
        return allowed?path:null;
    }

    void ScrollOrExpand(){
        if(dragPosition is not Point pos||draggingMedia==null||busy||closing)return;
        long now=Environment.TickCount64;
        int direction=0;
        if(new Rect(NavScroll.RenderSize).Contains(pos)){
            if(pos.Y<22&&NavScroll.VerticalOffset>0)direction=-1;
            else if(pos.Y>NavScroll.ActualHeight-22&&NavScroll.VerticalOffset<NavScroll.ScrollableHeight)direction=1;
        }
        if(direction!=scrollDirection){scrollDirection=direction;scrollAfter=now+340;}
        if(direction!=0&&now>=scrollAfter){
            NavScroll.ScrollToVerticalOffset(NavScroll.VerticalOffset+direction*24);
            return;
        }
        UpdateFolderHover(pos);
        if(hoverTab!=null&&now-hoverSince>=450){hoverTab.IsChecked=true;hoverTab=null;}
        if(RecentMode.IsChecked!=true&&hoverFolder?.Tag is string key&&now-hoverSince>=650&&folderChildren.Contains(key[4..])&&expanded.Add(key)){
            DrawFolders();
        }
    }

    bool HandleMediaDrag(DragEventArgs e,bool drop){
        if(draggingMedia==null)return false;
        e.Handled=true;e.Effects=DragDropEffects.None;
        if(!e.AllowedEffects.HasFlag(DragDropEffects.Move)||!e.Data.GetDataPresent(MediaFormat,false))return true;
        var position=e.GetPosition(NavScroll);
        dragPosition=position;
        if(UpdateFolderHover(position) is string folder){
            e.Effects=DragDropEffects.Move;
            if(drop)dropFolder=folder;
        }
        return true;
    }
}
