using System.Windows.Threading;
namespace Magpie;

internal partial class DuplicateReview:Window {
    readonly Shell app;
    ScanReport report;
    CopySelection selection;
    List<CopyList> shown=[];
    readonly DispatcherTimer delay=new(){Interval=TimeSpan.FromMilliseconds(200)};
    readonly ReviewSession session=new();
    bool applying,rebuilding;
    CopyRow? Highlight=>Rows.SelectedItem as CopyRow;
    const string Instructions="Click a row to preview it. Check files for deletion. One copy of each file always stays.";
    static readonly (string Title,CopyRule Rule,string Help)[] rules=[
        ("Select all outside the reference folder",CopyRule.Extras,"Select all copies outside the reference folder. Files in it are protected."),
        ("Select all largest",CopyRule.AllLargest,"Check every extra copy tied for the largest file size shown, regardless of the Copies field."),
        ("Select all smallest",CopyRule.AllSmallest,"Check every extra copy tied for the smallest file size shown, regardless of the Copies field."),
        ("Select all but the newest",CopyRule.KeepNewest,"Keep the most recently modified copy of each file and select the rest."),
        ("Select all but the oldest",CopyRule.KeepOldest,"Keep the earliest modified copy of each file and select the rest."),
        ("Select only the newest",CopyRule.Newest,"Select the most recently modified eligible copy of each file for deletion."),
        ("Select only the oldest",CopyRule.Oldest,"Select the earliest modified eligible copy of each file for deletion."),
        ("Keep the shortest path",CopyRule.ShortPath,"Keep the copy with the shortest full path and select the rest."),
        ("Keep the longest path",CopyRule.LongPath,"Keep the copy with the longest full path and select the rest."),
        ("Keep favorites",CopyRule.KeepFavorites,"Select all except favorites. If none are favorites, keep the newest copy."),
        ("Select by name or path…",CopyRule.Match,"Add checks for files with a matching name or folder path."),
        ("Deselect by name or path…",CopyRule.Unmatch,"Remove checks for files with a matching name or folder path."),
        ("Invert selection",CopyRule.Reverse,"Swap checked and unchecked copies. Always keep at least one copy.")];
    internal DuplicateReview(Shell shell,ScanReport result){
        InitializeComponent();app=shell;Owner=app;report=result;selection=new(report);
        Style=(Style)Application.Current.FindResource(typeof(Window));
        Width=Math.Min(Width,SystemParameters.WorkArea.Width*.96);Height=Math.Min(Height,SystemParameters.WorkArea.Height*.94);
        #if SELFTEST
        if(!app.ShowActivated){ShowActivated=false;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.Manual;Left=-3500;Top=0;}
        #endif
        SizeChanged+=(_,_)=>SideWidth.MaxWidth=Math.Max(218,ActualWidth-692);
        Largest.Click+=(_,_)=>Apply(CopyRule.Largest);
        Smallest.Click+=(_,_)=>Apply(CopyRule.Smallest);
        SizeCount.GotKeyboardFocus+=(_,_)=>SizeCount.SelectAll();
        Rules.Items.Add(new ComboBoxItem{Content="More selection rules",IsEnabled=false});
        foreach(var item in rules){
            // Without a reference folder, "all extras" is identical to keeping the newest.
            if(item.Rule==CopyRule.Extras&&!report.HasReference)continue;
            Rules.Items.Add(new ComboBoxItem{Content=item.Title,Tag=item.Rule,ToolTip=item.Help});
        }
        Rules.SelectedIndex=0;
        Rules.SelectionChanged+=(_,_)=>{
            if(applying||Rules.SelectedItem is not ComboBoxItem {Tag:CopyRule rule})return;
            Rules.SelectedIndex=0;
            Dispatcher.InvokeAsync(()=>{if(IsVisible&&!session.Working)Apply(rule);},DispatcherPriority.Background);
        };
        Sort.ItemsSource=new[]{"Most extra space","Smallest first","Largest first","Most copies","Recently modified","File name"};Sort.SelectedIndex=0;
        Sort.SelectionChanged+=(_,_)=>Rebuild();
        delay.Tick+=(_,_)=>Rebuild();
        Search.TextChanged+=(_,_)=>{
            SearchHint.Visibility=Search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            ResetSearch.Visibility=Search.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            delay.Stop();delay.Start();Delete.IsEnabled=SelectionTools.IsEnabled=false;
        };
        ResetSearch.Click+=(_,_)=>Search.Clear();
        CheckedOnly.Click+=(_,_)=>Rebuild();
        Clear.Click+=(_,_)=>{CopySelection.Apply(selection.Sets,CopyRule.Clear);CheckedOnly.IsChecked=false;Rebuild();};
        Rows.SelectionChanged+=(_,_)=>{if(!rebuilding)ShowPreview();};
        Rows.PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton==MouseButton.Middle&&e.OriginalSource is DependencyObject origin&&
                ItemsControl.ContainerFromElement(Rows,origin) is ListBoxItem {DataContext:CopyRow {File:not null} row}){
                row.Set.Apply(CopyRule.Reverse);ChecksChanged(row);e.Handled=true;
            }
        };
        Rows.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Space&&Highlight is CopyRow r&&e.OriginalSource is not CheckBox){e.Handled=true;Toggle(r);}};
        Rows.MouseDoubleClick+=(_,e)=>{
            if(e.OriginalSource is not DependencyObject target)return;
            for(var p=target;p!=null;p=VisualTreeHelper.GetParent(p)){
                if(p is CheckBox)return;
                if(p is ListBoxItem item&&item.DataContext is CopyRow {File:not null} r){CompareRow(r);return;}
                if(p==Rows)break;
            }
        };
        Compare.Click+=(_,_)=>{if(Highlight is CopyRow row)CompareRow(row);};
        ShowFolder.Click+=(_,_)=>{if(Highlight?.File is Asset file)app.RevealDuplicate(file);};
        Keep.Click+=(_,_)=>{
            if(Highlight is not CopyRow { File:not null } row)return;
            row.Set.SetChecked(r=>r!=row);ChecksChanged(row);
        };
        OpenGrid.Click+=(_,_)=>{if(Highlight is CopyRow row){Close();app.OpenDuplicateGrid(row.Set.Match);}};
        Details.Click+=(_,_)=>MessageBox.Show(this,report.Description+
            $"\n{report.InScope:N0} files in scope\n{report.Sampled:N0} sampled\n{report.Hashed:N0} fully compared by SHA-256\n{report.Skipped:N0} skipped\n\n"+
            "Dates come from Last modified. Matching dates are resolved by alphabetical path. Copies of one file have the same size. Smallest and largest select extra copies across different files."+
            (report.Errors.Count>0?"\n\n"+string.Join("\n",report.Errors.Take(10)):""),"Scan details");
        Delete.Click+=async(_,_)=>await DeleteChecked();
        NewScan.Click+=(_,_)=>{Close();app.ScanAgain();};
        CloseButton.Click+=(_,_)=>Close();
        Closing+=(_,e)=>{if(session.Working)e.Cancel=true;};
        Closed+=(_,_)=>{delay.Stop();session.Preview.Cancel();};
        PreviewKeyDown+=async(_,e)=>{
            if(session.Working||Keyboard.FocusedElement is TextBox||Rules.IsDropDownOpen||Sort.IsDropDownOpen)return;
            if(e.Key==Key.Delete&&Delete.IsEnabled&&!e.IsRepeat){e.Handled=true;await DeleteChecked();}
            else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.F){Search.Focus();Search.SelectAll();e.Handled=true;}
        };
        Rebuild();
    }
    static string Plural(int n,string singular,string more)=>n==1?singular:more;
    void Rebuild(){
        delay.Stop();
        string filter=Search.Text.Trim();
        var active=Highlight;
        bool checkedOnly=CheckedOnly.IsChecked==true;
        shown=selection.Find(filter,Sort.SelectedIndex,checkedOnly);
        var rows=shown.SelectMany(s=>s.Entries()).ToList();
        var selected=active?.File!=null&&shown.Contains(active.Set)?active:shown.FirstOrDefault()?.Rows.FirstOrDefault();
        // Replacing ItemsSource can briefly clear the highlight. Only request
        // a preview for the final row, including when the filter finds nothing.
        rebuilding=true;
        try{
            Rows.ItemsSource=rows;
            Rows.SelectedItem=selected;
        }finally{rebuilding=false;}
        if(selected!=null)Rows.ScrollIntoView(selected==selected.Set.Rows[0]?selected.Set.Header:selected);
        if(selected==null||active!=selected)ShowPreview();
        bool none=rows.Count==0;
        if(none)Empty.Text=report.Groups.Count==0?"No extra copies left to review.":
            checkedOnly?"No checks here. Turn off “With selections” to see all matches.":"No matching files. Try clearing the search.";
        Empty.Visibility=none?Visibility.Visible:Visibility.Collapsed;
        SelectionTools.IsEnabled=!none;
        int files=shown.Count,copies=shown.Sum(x=>x.Match.Extra);
        Summary.Text=$"{files:N0} {Plural(files,"file has","files have")} identical copies    ·    {copies:N0} extra {Plural(copies,"copy","copies")}    ·    {Util.Size(shown.Sum(x=>x.Match.ExtraBytes))} extra";
        UpdateCounts();
    }
    void UpdateCounts(string? hint=null){
        int n=shown.Sum(s=>s.Count),hidden=selection.Sets.Sum(s=>s.Count)-n;
        long bytes=shown.Sum(s=>s.Match.Each*s.Count);
        Clear.IsEnabled=n+hidden>0;Delete.IsEnabled=n>0&&!delay.IsEnabled;
        Count.Text=n==0?"Nothing selected":$"{n:N0} selected    ·    {Util.Size(bytes)}";
        Delete.Content=n>0?$"Delete selected ({n:N0})…":"Delete selected…";
        Hint.Text=hidden>0?$"{hidden:N0} other checked files hidden by filters. Delete only affects shown results.":hint??
            (report.HasReference?"Reference files are protected. Checks and deletion only apply to other copies.":Instructions);
        Hint.ToolTip=Hint.Text;
    }
    void Toggle(CopyRow row){
        if(!row.Set.Toggle(row)){UpdateCounts("Keep one copy. Uncheck a different row to change which copy stays.");return;}
        ChecksChanged(row);
    }
    void ChecksChanged(CopyRow row){
        if(CheckedOnly.IsChecked==true&&row.Set.Count==0)Rebuild();else UpdateCounts();
    }
    void CheckRow(object sender,RoutedEventArgs e){
        if(sender is CheckBox box&&box.DataContext is CopyRow r){Toggle(r);box.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();}
    }
    void Apply(CopyRule rule){
        if(applying||session.Working||delay.IsEnabled||shown.Count==0)return;
        applying=true;
        try{
            string pattern="";int limit=int.MaxValue;
            if(rule is CopyRule.Match or CopyRule.Unmatch){
                string? response=app.SelectionInput(this,rule==CopyRule.Match?"Check matching copies":"Uncheck matching copies",
                    @"Match names or full paths. Use * for any text and ? for one character. For example, *\Downloads\* or *.webm.","");
                if(string.IsNullOrWhiteSpace(response))return;
                pattern=response.Replace('/','\\');
                if(!pattern.Contains('*')&&!pattern.Contains('?'))pattern="*"+pattern+"*";
            }
            bool byCount=rule is CopyRule.Smallest or CopyRule.Largest;
            bool allTies=rule is CopyRule.AllLargest or CopyRule.AllSmallest;
            if(byCount&&(!int.TryParse(SizeCount.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out limit)||limit<1)){
                Hint.Text="Enter a whole number of copies, starting at 1.";Hint.ToolTip=Hint.Text;
                SizeCount.Focus();SizeCount.SelectAll();return;
            }
            CopySelection.Apply(shown,rule,limit,pattern);
            bool sameSize=allTies&&shown.All(s=>s.Match.Each==shown[0].Match.Each);
            if(CheckedOnly.IsChecked==true)Rebuild();
            if(byCount||allTies){
                var first=shown.SelectMany(s=>s.Rows).FirstOrDefault(r=>r.Marked);
                if(first==null){UpdateCounts();return;}
                Rows.SelectedItem=first;Rows.ScrollIntoView(first);
                string order=rule is CopyRule.Largest or CopyRule.AllLargest?"largest":"smallest";
                string kept=report.HasReference?"Reference copies stay.":"The newest copy of each file stays.";
                string action=sameSize?$"All files are {first.SizeLabel}. Selected all extra copies.":
                    allTies?$"Selected all extra copies at the {order} size ({first.SizeLabel}).":
                    $"Selected the {order} available copies across visible results.";
                UpdateCounts($"{action} {kept}");
            }else UpdateCounts(rules.First(x=>x.Rule==rule).Help);
        }finally{applying=false;}
    }
    static void EndThumbnail(Image im){
        if(im.Tag is ReviewPreview prior)prior.Cancel();
        im.Source=null;
    }
    void ChangeThumbnail(object sender,DependencyPropertyChangedEventArgs e){if(sender is Image {IsLoaded:true} im)LoadThumbnail(im,new RoutedEventArgs());}
    void ReleaseThumbnail(object sender,RoutedEventArgs e)=>EndThumbnail((Image)sender);
    void LoadThumbnail(object sender,RoutedEventArgs e){
        var im=(Image)sender;EndThumbnail(im);
        if(im.DataContext is not CopyRow {File:Asset file})return;
        var thumbnail=(ReviewPreview)(im.Tag??=new ReviewPreview());
        _=thumbnail.Load(90,token=>Pictures.Load(file,true,token),image=>im.Source=image);
    }
    void CompareRow(CopyRow row){
        if(row.File==null)return;
        var partner=row.Set.Partner(row);
        app.PairPreview(this,partner.File!,row.File);
    }
    void ShowPreview(){
        Preview.Source=null;
        if(Highlight is not CopyRow {File:Asset a} row){
            session.Preview.Cancel();Info.Visibility=Visibility.Collapsed;LoadState.Text="Choose a file to preview";return;
        }
        Info.Visibility=Visibility.Visible;NameLabel.Text=a.Name;NameLabel.ToolTip=a.Name;
        Keep.Content=row.Reference?"Select other copies":"Keep this copy";
        FileMeta.Text=a.Ext.ToUpperInvariant()+"   ·   "+row.SizeLabel+"   ·   "+row.Modified;
        Folder.Text=a.Dir;Folder.ToolTip=a.FileName;
        LoadState.Text="Loading…";
        _=session.Preview.Load(115,token=>Pictures.Load(a,true,token),
            image=>{Preview.Source=image;LoadState.Text="";},()=>LoadState.Text="Preview unavailable");
    }
    async Task DeleteChecked(){
        if(session.Working||delay.IsEnabled)return;
        var plans=shown.Where(s=>s.Count>0).Select(s=>new RemovalSet(s.Match,s.Rows.Where(x=>x.Marked).Select(x=>x.File!).ToList())).ToList();
        if(plans.Count==0||!app.ConfirmRemoval(this,plans))return;
        try{
            var outcome=await session.Remove(enabled=>ReviewPanel.IsEnabled=enabled,
                ()=>app.RemoveDuplicates(report,plans,(n,total)=>Count.Text=$"Moving {n:N0} of {total:N0}…"));
            report=outcome.Report;
            var retained=selection.Sets.SelectMany(x=>x.Rows).Where(r=>r.Marked&&!outcome.Removed.Contains(r.FullPath)).Select(x=>x.FullPath).ToHashSet(CI);
            selection=new(report);foreach(var group in selection.Sets)group.SetChecked(r=>retained.Contains(r.FullPath));
            CheckedOnly.IsChecked=false;Rebuild();
            UpdateCounts($"{outcome.Removed.Count:N0} moved to Recently deleted. Restore them there or remove them permanently to free space.");
            if(outcome.Issues.Count>0)MessageBox.Show(this,string.Join("\n\n",outcome.Issues.Take(6)),"Skipped copies");
        }catch(Exception ex){
            UpdateCounts();ShowPreview();
            MessageBox.Show(this,ex.Message,"Could not finish removing copies");
        }
    }
}
