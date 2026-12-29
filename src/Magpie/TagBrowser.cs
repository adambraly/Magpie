namespace Magpie;

public partial class Shell {
    TagCatalog tagCatalog=new([]);
    readonly HashSet<string> requiredTags=new(CI);
    bool refreshingTags;
    bool MatchAnyTag=>MatchAnyTags.IsChecked==true;

    void SetTagMatch(bool any){
        // Restoring a smart folder must not change the preferred mode for new views.
        bool previous=refreshingTags;
        refreshingTags=true;
        try{(any?MatchAnyTags:MatchAllTags).IsChecked=true;}
        finally{refreshingTags=previous;}
    }

    void InitTags(){
        TagOrder.ItemsSource=new[]{"Name A–Z","Name Z–A","Most files","Fewest files"};
        TagOrder.SelectedIndex=Math.Clamp(cfg.TagSort,0,3);
        TagOrder.SelectionChanged+=(_,_)=>{
            cfg.TagSort=TagOrder.SelectedIndex;
            db.Save();RefreshTags();
        };
        void ChangeMatch(object sender,RoutedEventArgs e){
            if(refreshingTags||scope!="tagged")return;
            cfg.MatchAnyTag=MatchAnyTag;db.Save();
            if(requiredTags.Count>1)Filter(fromTop:true);
        }
        MatchAllTags.Checked+=ChangeMatch;
        MatchAnyTags.Checked+=ChangeMatch;
        TagFind.TextChanged+=(_,_)=>RefreshTags();
        ClearTagFind.Click+=(_,_)=>{TagFind.Clear();TagFind.Focus();};
        ShowFolders.Click+=(_,_)=>{FolderMode.IsChecked=true;Browse("all",true);};
        ClearTags.Click+=(_,_)=>{
            requiredTags.Clear();
            RefreshTags();Filter(fromTop:true);
        };
        TagList.SelectionChanged+=(_,e)=>{
            if(refreshingTags||scope!="tagged")return;
            foreach(TagCount tag in e.RemovedItems)requiredTags.Remove(tag.Name);
            foreach(TagCount tag in e.AddedItems)requiredTags.Add(tag.Name);
            DescribeTags();Filter(fromTop:true);
        };
    }
    void ShowTagPanel(){
        bool show=scope=="tagged"&&draggingMedia==null;
        FolderHeader.Visibility=NavScroll.Visibility=Vis(!show);
        TagPanel.Visibility=Vis(show);
        if(show)RefreshTags();
    }
    void DescribeTags(){
        TagsHeading.Text=requiredTags.Count==0?$"TAGS   ·   {tagCatalog.Tags.Length:N0}":$"{requiredTags.Count:N0} SELECTED";
        TagsHeading.ToolTip=requiredTags.Count==0?"Select tags to filter your library":string.Join("\n",requiredTags);
        ClearTags.IsEnabled=requiredTags.Count>0;
    }
    void RefreshTags(){
        if(TagPanel.Visibility!=Visibility.Visible)return;
        refreshingTags=true;
        try{
            TagFindHint.Visibility=Vis(TagFind.Text=="");ClearTagFind.Visibility=Vis(TagFind.Text!="");
            var rows=tagCatalog.Find(TagFind.Text,TagOrder.SelectedIndex).ToArray();
            // WPF retains selections for equal rows when the item source changes.
            TagList.UnselectAll();
            TagList.ItemsSource=rows;
            foreach(var row in rows)if(requiredTags.Contains(row.Name))TagList.SelectedItems.Add(row);
            TagsEmpty.Visibility=Vis(rows.Length==0);
            TagsEmpty.Text=tagCatalog.Tags.Length==0?"Open a file and press T to add your first tag.":"No matching tags.";
            DescribeTags();
        }finally{refreshingTags=false;}
    }
    void RestoreTags(Search saved){
        requiredTags.Clear();
        if(saved.Scope.StartsWith("tag:")){
            // Single-tag smart folders from earlier versions.
            scope="tagged";requiredTags.Add(saved.Scope[4..]);
        }else if(scope=="tagged"&&saved.RequiredTags!=null)requiredTags.UnionWith(saved.RequiredTags);
        if(scope=="tagged")SetTagMatch(saved.MatchAnyTag);
        TagFind.Clear();
    }
}
