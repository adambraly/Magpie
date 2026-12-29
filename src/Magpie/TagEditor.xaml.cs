namespace Magpie;

internal partial class TagEditor:UserControl {
    readonly string[] available,assigned;
    readonly HashSet<string> recent;
    TagEntry entry=new("",0);
    string? completion;
    (string Text,int Caret,bool Removing)? lastEdit;
    internal List<string> Tags=>TagEntry.Split(Field.Text);
    internal TagEditor(TagCatalog catalog,List<string> history,List<Asset> files){
        InitializeComponent();
        var used=files.SelectMany(f=>f.Data.Tags).GroupBy(t=>t,CI).ToArray();
        var common=used.Where(g=>g.Count()==files.Count).Select(g=>g.Key).ToHashSet(CI);
        assigned=used.Select(g=>g.Key).Order(CI).ToArray();
        var pool=catalog.Tags.Select(t=>t.Name).Where(n=>!common.Contains(n)).ToArray();
        string[] last=history.Intersect(pool,CI).ToArray();
        recent=new(last,CI);
        available=[..last,..pool.Where(t=>!recent.Contains(t))];
        Field.TextChanged+=(_,_)=>Refresh();
        Field.SelectionChanged+=(_,_)=>Refresh();
        Field.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Tab&&Keyboard.Modifiers==ModifierKeys.None&&completion!=null){
                e.Handled=true;Complete(completion);
            }
        };
        Remove.IsEnabled=assigned.Length>0;
        Remove.Click+=(_,_)=>{Refresh();Field.Focus();};
        Refresh();
    }
    void Complete(string name){
        var result=entry.Complete(name);
        Field.Text=result.Text;
        Field.CaretIndex=result.Caret;
        Field.Focus();
    }
    void Add(Panel panel,string name,bool highlight){
        var chip=new Button{Content=new TextBlock{Text=name,TextTrimming=TextTrimming.CharacterEllipsis},
            ToolTip=name,MaxWidth=220,MinHeight=28,Padding=new(10,4,10,4),FontSize=13};
        if(highlight)chip.Style=(Style)FindResource("QuietAction");
        System.Windows.Automation.AutomationProperties.SetName(chip,name);
        chip.Click+=(_,_)=>Complete(name);
        panel.Children.Add(chip);
    }
    void Refresh(){
        var edit=(Field.Text,Field.CaretIndex,Remove.IsChecked==true);
        if(lastEdit==edit)return;
        lastEdit=edit;
        entry=new TagEntry(edit.Text,edit.CaretIndex);
        bool removing=Remove.IsChecked==true,typing=entry.Fragment!="";
        FieldTitle.Text=removing?"REMOVE TAGS":"ADD TAGS";
        Recent.Children.Clear();Suggestions.Children.Clear();
        var names=entry.Suggestions(removing?assigned:available).Take(81).ToArray();
        completion=typing?names.FirstOrDefault():null;
        foreach(string name in names.Take(80)){
            bool hot=!typing&&!removing&&recent.Contains(name);
            Add(hot?Recent:Suggestions,name,hot||name==completion);
        }
        RecentSection.Visibility=Recent.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
        ListTitle.Text=typing?"MATCHES":removing?"ON SELECTED FILES":Recent.Children.Count>0?"MORE TAGS":"EXISTING TAGS";
        ListTitle.Visibility=Suggestions.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
        Help.Text=names.Length>80?"Type more to narrow the list.":names.Length>0?"":
            removing?"No more matching tags on the selected files.":typing?"No matching tag. Apply to create it.":"Type a new tag above to get started.";
        Help.Visibility=Help.Text==""?Visibility.Collapsed:Visibility.Visible;
        Scroll.ScrollToTop();
    }
}
