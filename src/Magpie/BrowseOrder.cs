namespace Magpie;

// Keep paths, not the old results list. An index refresh can replace every Asset.
internal readonly record struct BrowsePosition(int Index,string? Path,string? Next){
    internal static BrowsePosition At(List<Asset> files,int index)=>
        new(index,files.ElementAtOrDefault(index)?.FileName,files.ElementAtOrDefault(index+1)?.FileName);

    internal int Resolve(List<Asset> files){
        var (slot,path,next)=this;
        if(files.Count==0||path==null)return 0;
        if(slot>=0&&slot<files.Count&&CI.Equals(files[slot].FileName,path))return slot;
        int found=files.FindIndex(a=>CI.Equals(a.FileName,path));
        if(found<0&&next!=null)found=files.FindIndex(a=>CI.Equals(a.FileName,next));
        return found>=0?found:Math.Clamp(slot,0,files.Count-1);
    }
}

internal sealed class BrowseOrder {
    int shuffleSeed;
    internal List<Asset> Sort(IEnumerable<Asset> files,string? sort,bool preserve){
        // A refresh must leave surviving files in the same shuffled order.
        if(sort=="Shuffle"&&!preserve)shuffleSeed=Random.Shared.Next();
        return (sort switch{
            "Newest"=>files.OrderByDescending(a=>a.Stamp),"Oldest"=>files.OrderBy(a=>a.Stamp),
            "Largest"=>files.OrderByDescending(a=>a.Bytes),"Smallest"=>files.OrderBy(a=>a.Bytes),
            "Folder"=>files.OrderBy(a=>a.FileName,CI),
            "Most tags"=>files.OrderByDescending(a=>a.Data.Tags.Count).ThenBy(a=>a.Name,CI),
            "Fewest tags"=>files.OrderBy(a=>a.Data.Tags.Count).ThenBy(a=>a.Name,CI),
            "Shuffle"=>files.OrderBy(a=>HashCode.Combine(shuffleSeed,CI.GetHashCode(a.FileName))),
            _=>files.OrderBy(a=>a.Name,CI)}).ToList();
    }

    // StopForChange releases the player and clears current before a file can be
    // moved. The old filtered view still identifies the file and its neighbours.
    internal static int Locate(List<Asset> files,string? focus,List<Asset> previous,int position,bool keepPlace){
        if(files.Count==0)return -1;
        if(!keepPlace||position<0||position>=previous.Count)
            return focus==null?-1:files.FindIndex(a=>CI.Equals(a.FileName,focus));
        string target=focus??previous[position].FileName;
        if(position<files.Count&&CI.Equals(files[position].FileName,target))return position;
        int found=files.FindIndex(a=>CI.Equals(a.FileName,target));
        if(found>=0)return found;
        // Most deletes simply shift the next item into the vacated slot.
        int slot=Math.Min(position,files.Count-1);
        int neighbour=position+1<previous.Count?position+1:position-1;
        if(neighbour>=0&&CI.Equals(previous[neighbour].FileName,files[slot].FileName))return slot;
        // Folder notifications can remove or insert other files in the same update.
        var locations=new Dictionary<string,int>(files.Count,CI);
        for(int i=0;i<files.Count;i++)locations.TryAdd(files[i].FileName,i);
        for(int i=position+1;i<previous.Count;i++)
            if(locations.TryGetValue(previous[i].FileName,out int next))return next;
        for(int i=position-1;i>=0;i--)
            if(locations.TryGetValue(previous[i].FileName,out int prior))return prior;
        return slot;
    }
}
