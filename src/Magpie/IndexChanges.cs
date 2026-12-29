namespace Magpie;

public partial class Shell {
    readonly Dictionary<string,ChangeType> dirtyPaths=new(CI);
    bool fullReading,needsCache;
    CancellationTokenSource cacheSave=new();
    readonly SemaphoreSlim updating=new(1);
    void ChangedPath(string path,bool removed=false,bool subtree=false){
        if(closing||Under(path,Home)||IsInternalFile(Path.GetFileName(path)))return;
        var change=removed?ChangeType.Removed:subtree?ChangeType.NewTree:ChangeType.Update;
        if(change==ChangeType.Update&&dirtyPaths.GetValueOrDefault(path)==ChangeType.NewTree)return;
        // Dictionary assignment retains the old spelling on a case-only rename.
        if(change!=ChangeType.Removed)dirtyPaths.Remove(path);
        dirtyPaths[path]=change;refresh.Stop();refresh.Start();
    }
    async Task StartLibrary(){
        if(cfg.Roots.Count==0){DrawNav();Filter();return;}
        var roots=cfg.Roots.ToArray();var startToken=scan.Token;
        Note("Opening local file list…");
        var cache=await Task.Run(()=>LocalIndex.Read(roots));
        if(closing||startToken.IsCancellationRequested||!cfg.Roots.SequenceEqual(roots,CI))return;
        if(cache!=null){
            library=cache.Value.Files;dirs=cache.Value.Dirs;
            foreach(var a in library)db.Attach(a);
            BuildFolderMap();DrawNav();Filter(cfg.Last,true);WatchFolders();
            Note($"Loaded {library.Count:N0} files from the saved index. Press F5 to check all folders.");
            if(!cfg.VerifyOnStart)return;
        }
        await Rescan(cache==null?cfg.Last:null);
    }
    async void CacheIndex(bool delay){
        if(closing||offline.Count>0)return;
        cacheSave.Cancel();cacheSave=new();
        var ct=cacheSave.Token;needsCache=true;
        var roots=cfg.Roots.ToArray();var files=library;var folders=dirs;
        try{
            if(delay)await Task.Delay(4500,ct);
            await Task.Run(()=>LocalIndex.Write(roots,files,folders,ct),ct);
            if(!ct.IsCancellationRequested)needsCache=false;
        }catch(OperationCanceledException){}
        catch(Exception e){if(!closing)Note("Could not save the local file list. "+e.Message);}
    }
    void SaveBeforeClose(){
        cacheSave.Cancel();
        if(needsCache&&offline.Count==0&&!fullReading)try{LocalIndex.Write(cfg.Roots.ToArray(),library,dirs,CancellationToken.None);}catch{}
    }
    async Task FlushChanges(string? focus=null,bool redraw=false,VideoPosition? playback=null){
        if(closing)return;
        refresh.Stop();
        await updating.WaitAsync();
        try{
            if(closing)return;
            if(fullReading||busy){refresh.Start();return;}
            var pending=new Dictionary<string,ChangeType>(dirtyPaths,CI);
            dirtyPaths.Clear();var ct=scan.Token;
            try{
                if(pending.Count!=0){
                    var roots=cfg.Roots.ToArray();var before=library;var folders=dirs;
                    var result=await Task.Run(()=>IndexChanges.Apply(before,folders,roots,pending,ct),ct);
                    if(closing)return;
                    ct.ThrowIfCancellationRequested();
                    if(result.Changed){
                        library=result.Files;dirs=result.Dirs;
                        foreach(var f in library)db.Attach(f);
                        BuildFolderMap();CacheIndex(true);redraw=true;
                    }
                    if(result.Errors>0)Note($"{result.Errors:N0} updates unavailable. Press F5 to retry.");
                }
                if(redraw){
                    if(scope.StartsWith("dir:")&&!dirs.Contains(scope[4..],CI))scope="all";
                    DrawNav();Filter(focus,true,playback:playback);
                }
            }catch(OperationCanceledException){
                if(!closing)foreach(var pair in pending)dirtyPaths.TryAdd(pair.Key,pair.Value);
            }catch(Exception e){if(!closing)Note("Refresh failed. Press F5 to retry. "+e.Message);}
        }finally{
            updating.Release();
            if(!closing&&dirtyPaths.Count>0)refresh.Start();
        }
    }
}
