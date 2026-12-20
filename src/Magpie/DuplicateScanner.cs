using System.Security.Cryptography;
namespace Magpie;

internal sealed record ScanRules(List<string> Include,List<string> Exclude,string? Reference,
    bool Recursive,string MediaType,long MinBytes,long MaxBytes,HashSet<string> Extensions,bool AcrossFolders) {
    internal bool ReferenceFile(Asset a)=>Reference!=null&&Under(a.FileName,Reference);
    public bool Includes(Asset a) {
        if(a.Bytes<=0||a.Bytes<MinBytes||a.Bytes>MaxBytes)return false;
        if(MediaType=="Videos"&&!a.Movie||MediaType=="Photos"&&a.Movie)return false;
        if(Extensions.Count!=0&&!Extensions.Contains(a.Ext))return false;
        if(Exclude.Any(p=>Under(a.FileName,p)))return false;
        return Include.Count==0||Include.Any(p=>Recursive?Under(a.FileName,p):CI.Equals(a.Dir,p));
    }
    public bool Eligible(List<Asset> files){
        if(files.Count<2)return false;
        if(Reference!=null&&(!files.Any(ReferenceFile)||files.All(ReferenceFile)))return false;
        return !AcrossFolders||files.Any(f=>!CI.Equals(f.Dir,files[0].Dir));
    }
}
internal sealed record MatchSet(List<Asset> Members,int ReferenceCount){
    public long Each=>Members[0].Bytes;
    public int Extra=>Members.Count-Math.Max(1,ReferenceCount);
    public long ExtraBytes=>Extra*Each;
    public string Summary=>$"{Members[0].Name}    ·    {Members.Count:N0} files    ·    {Size(ExtraBytes)} extra";
}
internal sealed record ScanProgress(string Stage,int Count,int Total,double Fraction,string Path);
internal sealed record ScanReport(List<MatchSet> Groups,int InScope,int Sampled,int Hashed,int Skipped,List<string> Errors,string Description,bool HasReference){
    public int Extras=>Groups.Sum(g=>g.Extra);
    public long ExtraBytes=>Groups.Sum(g=>g.ExtraBytes);
    public HashSet<string> Reviewable=>Groups.SelectMany(g=>g.Members.Skip(g.ReferenceCount)).Select(a=>a.FileName).ToHashSet(CI);
}

internal static class DuplicateScanner {
    const int Slice=4096;
    public static async Task<ScanReport> Scan(List<Asset> files,ScanRules rules,string description,IProgress<ScanProgress>? progress,CancellationToken ct){
        var clock=Stopwatch.StartNew();
        void Report(string stage,int count,int total,double fraction,string path="",bool force=false){
            if(progress==null||(!force&&clock.ElapsedMilliseconds<125))return;
            progress.Report(new(stage,count,total,Math.Clamp(fraction,0,1),path));clock.Restart();
        }
        Report("Grouping by size",0,files.Count,0,force:true);
        List<Asset> scoped=[];
        foreach(var a in files){ct.ThrowIfCancellationRequested();if(rules.Includes(a))scoped.Add(a);}
        var candidates=scoped.GroupBy(a=>a.Bytes).Select(g=>g.ToList()).Where(rules.Eligible).ToList();
        int total=candidates.Sum(g=>g.Count),seen=0,sampled=0,hashed=0,skipped=0;
        List<string> errors=[];List<List<Asset>> pending=[];List<MatchSet> matches=[];
        byte[] buffer=new byte[512*1024];
        // Only a full hash can create a match. Two short reads rule out many large
        // same-sized videos before transferring them across a network share.
        async Task<string?> Hash(Asset a,bool sample,Action<long>? tick=null){
            try{
                ct.ThrowIfCancellationRequested();
                using var file=new FileStream(a.FileName,FileMode.Open,FileAccess.Read,FileShare.Read,1,
                    FileOptions.Asynchronous|(sample?FileOptions.RandomAccess:FileOptions.SequentialScan));
                void Validate(){
                    if(file.Length!=a.Bytes||File.GetLastWriteTimeUtc(a.FileName).Ticks!=a.Stamp)throw new IOException("File changed. Refresh the library and scan again.");
                }
                Validate();
                if(sample){
                    await file.ReadExactlyAsync(buffer.AsMemory(0,Slice),ct);
                    file.Position=a.Bytes-Slice;
                    await file.ReadExactlyAsync(buffer.AsMemory(Slice,Slice),ct);
                    sampled++;
                    return Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0,Slice*2)));
                }
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long bytes=0;
                while(true){
                    ct.ThrowIfCancellationRequested();
                    int got=await file.ReadAsync(buffer.AsMemory(),ct);
                    if(got==0)break;
                    hash.AppendData(buffer,0,got);bytes+=got;tick?.Invoke(bytes);
                }
                Validate();
                if(bytes!=a.Bytes)throw new IOException("Incomplete read.");
                hashed++;return Convert.ToHexString(hash.GetHashAndReset());
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){
                skipped++;if(errors.Count<30)errors.Add(a.FileName+"   ·   "+e.Message);return null;
            }
        }
        Report("Sampling candidates",0,total,0,force:true);
        foreach(var group in candidates){
            ct.ThrowIfCancellationRequested();
            if(group[0].Bytes<=Slice*4){pending.Add(group);seen+=group.Count;continue;}
            Dictionary<string,List<Asset>> samples=[];
            foreach(var a in group){
                Report("Sampling candidates",seen,total,.25*seen/total,a.Name);
                var key=await Hash(a,true);seen++;
                if(key==null)continue;
                if(!samples.TryGetValue(key,out var bucket))samples[key]=bucket=[];
                bucket.Add(a);
            }
            pending.AddRange(samples.Values.Where(rules.Eligible));
        }
        int toHash=pending.Sum(x=>x.Count);long totalBytes=pending.Sum(x=>x.Sum(a=>a.Bytes)),read=0;
        seen=0;
        Report("Comparing full files",0,toHash,.25,force:true);
        foreach(var group in pending){
            Dictionary<string,List<Asset>> full=[];
            foreach(var a in group){
                string? key=await Hash(a,false,n=>Report("Comparing full files",seen,toHash,.25+.75*(read+n)/totalBytes,a.Name));
                seen++;read+=a.Bytes;
                if(key==null)continue;
                if(!full.TryGetValue(key,out var bucket))full[key]=bucket=[];
                bucket.Add(a);
            }
            foreach(var groupFiles in full.Values.Where(rules.Eligible)){
                var sorted=groupFiles.OrderByDescending(rules.ReferenceFile).ThenBy(a=>a.FileName,CI).ToList();
                matches.Add(new(sorted,sorted.Count(rules.ReferenceFile)));
            }
        }
        ct.ThrowIfCancellationRequested();
        Report("Complete",seen,toHash,1,force:true);
        return new(matches.OrderByDescending(x=>x.ExtraBytes).ToList(),scoped.Count,sampled,hashed,skipped,errors,description,rules.Reference!=null);
    }
}
