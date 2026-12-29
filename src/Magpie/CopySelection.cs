using System.ComponentModel;
using System.IO.Enumeration;

namespace Magpie;

internal enum CopyRule {
    Extras,KeepNewest,KeepOldest,Newest,Oldest,ShortPath,LongPath,KeepFavorites,Smallest,Largest,AllSmallest,AllLargest,Match,Unmatch,Reverse,Clear
}

// Highlight is owned by the list. Only Marked files are candidates for deletion.
internal sealed class CopyRow:INotifyPropertyChanged {
    public Asset? File { get; }
    public CopyList Set { get; }
    public bool IsHeader=>File==null;
    public bool Reference { get; }
    public bool Marked {get;private set;}
    public bool CanMark=>!IsHeader&&!Reference&&(Marked||Set.Unchecked>1);
    public string FileName=>File?.Name??"";
    public string Location=>File?.Dir??"";
    public string FullPath=>File?.FileName??"";
    public string Modified=>File==null?"":new DateTime(File.Stamp,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd   HH:mm");
    public string SizeLabel=>File==null?"":Size(File.Bytes);
    public string Status=>Reference?"Reference":Marked?"Delete":Set.Unchecked==1?"Keep":"";
    public string Caption=>$"{Set.Rows.Length:N0} identical files   ·   {Size(Set.Match.Each)} each";
    public string Count=>Set.Count==0?"":$"{Set.Count:N0} selected";
    public event PropertyChangedEventHandler? PropertyChanged;
    public CopyRow(CopyList set,Asset? file,bool reference=false){Set=set;File=file;Reference=reference;}
    internal void Mark(bool value)=>Marked=value&&!Reference&&!IsHeader;
    internal void Notify()=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(null));
}

internal sealed class CopyList {
    public MatchSet Match {get;}
    public CopyRow Header {get;}
    public CopyRow[] Rows {get;}
    public int Count {get;private set;}
    public int Unchecked=>Rows.Length-Count;
    public CopyList(MatchSet match){
        Match=match;Header=new(this,null);
        Rows=match.Members.Select((a,n)=>new CopyRow(this,a,n<match.ReferenceCount)).ToArray();
    }
    public bool Toggle(CopyRow r){
        if(r.Set!=this||!r.CanMark)return false;
        int before=Unchecked;r.Mark(!r.Marked);Count+=r.Marked?1:-1;
        if(before==1||Unchecked==1)Notify();else{r.Notify();Header.Notify();}
        return true;
    }
    void Notify(){Header.Notify();foreach(var r in Rows)r.Notify();}
    public void SetChecked(Func<CopyRow,bool> mark){
        int n=0;
        foreach(var r in Rows){r.Mark(!r.Reference&&mark(r));if(r.Marked)n++;}
        if(n==Rows.Length){Rows[0].Mark(false);n--;}
        Count=n;Notify();
    }
    public void Apply(CopyRule rule,int limit=int.MaxValue,string pattern=""){
        if(rule==CopyRule.Clear){SetChecked(_=>false);return;}
        if(rule==CopyRule.Reverse){SetChecked(r=>!r.Marked);return;}
        if(rule is CopyRule.Match or CopyRule.Unmatch){
            // The .NET glob matcher treats backslashes as escapes. Use a neutral separator.
            string glob=pattern.Replace('\\','/');
            bool Matches(CopyRow r)=>FileSystemName.MatchesSimpleExpression(glob,r.FullPath.Replace('\\','/'),true)||FileSystemName.MatchesSimpleExpression(glob,r.FileName,true);
            SetChecked(r=>rule==CopyRule.Match?r.Marked||Matches(r):r.Marked&&!Matches(r));return;
        }
        var candidates=rule is CopyRule.Newest or CopyRule.Oldest?Rows.Where(x=>!x.Reference).ToArray():Rows;
        if(candidates.Length==0)return;
        // Matching rows arrive in path order. Equal timestamps and lengths keep this stable order.
        var chosen=rule switch{
            CopyRule.Oldest or CopyRule.KeepOldest=>candidates.MinBy(r=>r.File!.Stamp),
            CopyRule.ShortPath=>candidates.MinBy(r=>r.FullPath.Length),
            CopyRule.LongPath=>candidates.MaxBy(r=>r.FullPath.Length),
            _=>candidates.MaxBy(r=>r.File!.Stamp)
        };
        if(rule is CopyRule.Newest or CopyRule.Oldest){SetChecked(r=>r==chosen);return;}
        if(rule==CopyRule.KeepFavorites&&Rows.Any(r=>r.File!.Data.Favorite)){
            SetChecked(r=>!r.File!.Data.Favorite);return;
        }
        bool useReference=Match.ReferenceCount>0&&rule is CopyRule.Extras or CopyRule.Smallest or CopyRule.Largest;
        SetChecked(r=>(useReference||r!=chosen)&&limit-- > 0);
    }
    public CopyRow Partner(CopyRow row)=>Rows.FirstOrDefault(r=>r!=row&&!r.Marked)??Rows.First(r=>r!=row);
    public IEnumerable<CopyRow> Entries(){yield return Header;foreach(var row in Rows)yield return row;}
}

internal sealed class CopySelection {
    public List<CopyList> Sets {get;}
    public CopySelection(ScanReport report){Sets=report.Groups.Select(g=>new CopyList(g)).ToList();}
    public List<CopyList> Find(string query,int sort,bool withSelections=false){
        IEnumerable<CopyList> matches=Sets;
        if(withSelections)matches=matches.Where(s=>s.Count>0);
        if(query.Length>0)matches=matches.Where(s=>s.Rows.Any(r=>r.FullPath.Contains(query,StringComparison.OrdinalIgnoreCase)));
        return (sort switch {
            1=>matches.OrderBy(s=>s.Match.Each),2=>matches.OrderByDescending(s=>s.Match.Each),
            3=>matches.OrderByDescending(s=>s.Rows.Length),4=>matches.OrderByDescending(s=>s.Rows.Max(r=>r.File!.Stamp)),
            5=>matches.OrderBy(s=>s.Rows[0].FileName,CI),_=>matches
        }).ToList();
    }
    public static void Apply(List<CopyList> sets,CopyRule rule,int limit=int.MaxValue,string pattern=""){
        if(rule is CopyRule.AllLargest or CopyRule.AllSmallest){
            if(sets.Count==0)return;
            // Exact copies share a size. Include every set tied by file size, regardless of copy count.
            long size=rule==CopyRule.AllLargest?sets.Max(s=>s.Match.Each):sets.Min(s=>s.Match.Each);
            foreach(var set in sets)set.Apply(set.Match.Each==size?CopyRule.Extras:CopyRule.Clear);
            return;
        }
        IEnumerable<CopyList> ordered=rule switch{
            CopyRule.Smallest=>sets.OrderBy(s=>s.Match.Each),
            CopyRule.Largest=>sets.OrderByDescending(s=>s.Match.Each),
            _=>sets
        };
        foreach(var set in ordered){
            set.Apply(rule,Math.Max(0,limit),pattern);
            if(rule is CopyRule.Smallest or CopyRule.Largest)limit-=set.Count;
        }
    }
    public static ScanReport Remaining(ScanReport report,HashSet<string> removed){
        var kept=new List<MatchSet>();
        foreach(var g in report.Groups){
            var left=g.Members.Where(f=>!removed.Contains(f.FileName)).ToList();
            if(left.Count>=2&&left.Count>g.ReferenceCount)kept.Add(new(left,g.ReferenceCount));
        }
        return report with{Groups=kept.OrderByDescending(g=>g.ExtraBytes).ToList()};
    }
}
