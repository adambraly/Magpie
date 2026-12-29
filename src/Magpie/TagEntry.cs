namespace Magpie;

internal sealed record TagCount(string Name,int Count){
    public string Total=>Count.ToString("N0");
}

internal sealed class TagCatalog {
    internal int Tagged {get;}
    internal TagCount[] Tags {get;}
    internal TagCatalog(IEnumerable<Asset> files){
        var counts=new Dictionary<string,int>(CI);
        foreach(var file in files){
            if(file.Data.Tags.Count==0)continue;
            Tagged++;
            foreach(string tag in file.Data.Tags)counts[tag]=counts.GetValueOrDefault(tag)+1;
        }
        Tags=counts.Select(x=>new TagCount(x.Key,x.Value)).OrderBy(t=>t.Name,CI).ToArray();
    }
    internal static bool Includes(Asset file,HashSet<string> required,bool matchAny=false){
        var tags=file.Data.Tags;
        if(tags.Count==0)return false;
        if(required.Count==0)return true;
        if(matchAny){
            foreach(var tag in tags)if(required.Contains(tag))return true;
            return false;
        }
        if(tags.Count<required.Count)return false;
        foreach(var name in required)if(!tags.Contains(name,CI))return false;
        return true;
    }
    internal IEnumerable<TagCount> Find(string query,int order){
        var text=query.Trim().TrimStart('#').Trim();
        var matches=Tags.Where(t=>t.Name.Contains(text,StringComparison.OrdinalIgnoreCase));
        return order switch{
            1=>matches.Reverse(),
            2=>matches.OrderByDescending(t=>t.Count),
            3=>matches.OrderBy(t=>t.Count),
            _=>matches
        };
    }
}

// Work on just the comma- or semicolon-separated tag under the caret.
internal sealed class TagEntry {
    static readonly char[] Separators=[',',';'];
    readonly string text;
    readonly int start,end;
    readonly HashSet<string> others;
    internal string Fragment {get;}
    static string Clean(string tag)=>tag.Trim().TrimStart('#').Trim();
    internal static List<string> Split(string text)=>text.Split(Separators,StringSplitOptions.RemoveEmptyEntries)
        .Select(Clean).Where(t=>t.Length>0).Distinct(CI).ToList();

    internal TagEntry(string text,int caret){
        this.text=text;
        start=caret==0?0:text.LastIndexOfAny(Separators,caret-1)+1;
        while(start<caret&&char.IsWhiteSpace(text[start]))start++;
        int next=text.IndexOfAny(Separators,caret);
        end=next<0?text.Length:next;
        Fragment=Clean(text[start..end]);
        others=new(Split(text[..start]+text[end..]),CI);
    }
    internal IEnumerable<string> Suggestions(IEnumerable<string> names){
        // Input is in recency order followed by alphabetical order. Preserve it within each tier.
        var matches=names.Where(n=>!others.Contains(n)&&n.Contains(Fragment,StringComparison.OrdinalIgnoreCase));
        if(Fragment=="")return matches;
        return matches.OrderBy(n=>CI.Equals(n,Fragment)?0:n.StartsWith(Fragment,StringComparison.OrdinalIgnoreCase)?1:2);
    }
    internal (string Text,int Caret) Complete(string name){
        string prefix=text[..start]+name;
        if(end==text.Length)return (prefix+", ",prefix.Length+2);
        string completed=prefix+text[end..];
        int caret=prefix.Length+1;
        while(caret<completed.Length&&char.IsWhiteSpace(completed[caret]))caret++;
        return (completed,caret);
    }
    internal static void Remember(Options settings,IEnumerable<string> applied){
        settings.RecentTags=applied.Reverse().Concat(settings.RecentTags).Distinct(CI).Take(8).ToList();
    }
}
