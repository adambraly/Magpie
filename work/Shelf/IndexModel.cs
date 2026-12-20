namespace Shelf;

// Store only paths, sizes and write times. Media and its user metadata live elsewhere.
internal static class LocalIndex {
    static string IndexPath=>Path.Combine(Home,"file-list.v1");
    public static (List<Asset> Files,List<string> Dirs)? Read(string[] roots){
        try{
            using var stream=File.Open(IndexPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var input=new BinaryReader(stream);
            if(input.ReadString()!="MediaIndex1"||input.ReadInt32()!=roots.Length)return null;
            foreach(var root in roots)if(!CI.Equals(root,input.ReadString()))return null;
            int n=input.ReadInt32();if(n<0||n>stream.Length/2)return null;
            List<string> dirs=[];List<Asset> files=[];
            for(int i=0;i<n;i++){
                string dir=input.ReadString();
                if(!roots.Any(r=>Under(dir,r))||dir!=Path.GetFullPath(dir))return null;
                dirs.Add(dir);
                int count=input.ReadInt32();if(count<0||count>stream.Length/17)return null;
                for(int j=0;j<count;j++){
                    string name=input.ReadString();if(Path.GetFileName(name)!=name||!Supported(name))return null;
                    files.Add(new(){FileName=Path.Combine(dir,name),Bytes=input.ReadInt64(),Stamp=input.ReadInt64()});
                }
            }
            if(stream.Position!=stream.Length)return null;
            return(files,dirs);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException or NotSupportedException){return null;}
    }
    public static void Write(string[] roots,List<Asset> files,List<string> dirs,CancellationToken token){
        var file=IndexPath+".tmp-"+Guid.NewGuid().ToString("N");
        try{
            var grouped=files.ToLookup(f=>f.Dir,CI);
            token.ThrowIfCancellationRequested();
            using(var output=new BinaryWriter(File.Open(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
                output.Write("MediaIndex1");output.Write(roots.Length);foreach(var root in roots)output.Write(root);
                output.Write(dirs.Count);
                foreach(var dir in dirs){
                    token.ThrowIfCancellationRequested();
                    output.Write(dir);var items=grouped[dir];output.Write(items.Count());
                    foreach(var a in items){output.Write(a.Name);output.Write(a.Bytes);output.Write(a.Stamp);}
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(file,IndexPath,true);
        }finally{try{File.Delete(file);}catch(IOException){}}
    }
}
internal enum ChangeType {Update,NewTree,Removed}
internal record ChangeBatch(List<Asset> Files,List<string> Dirs,bool Changed,int Errors,int ReadTrees);
internal static class IndexChanges {
    internal static ChangeBatch Apply(List<Asset> files,List<string> dirs,string[] roots,
        Dictionary<string,ChangeType> paths,CancellationToken token){
        Dictionary<string,Asset> updates=new(CI);
        HashSet<string> removed=new(CI),addedDirs=new(CI),removedDirs=new(CI);
        var known=dirs.ToHashSet(CI);
        int errors=0,readTrees=0;
        void Remove(string path){removed.Add(path);if(known.Contains(path))removedDirs.Add(path);}
        void AddParents(string path,string root){
            for(string? d=Path.GetDirectoryName(path);d!=null&&Under(d,root)&&!known.Contains(d);d=Path.GetDirectoryName(d))addedDirs.Add(d);
        }
        var trees=new HashSet<string>(CI);
        foreach(var (path,kind) in paths.OrderBy(p=>p.Key.Length)){
            token.ThrowIfCancellationRequested();
            if(Under(path,Home))continue;
            if(kind==ChangeType.Removed){Remove(path);continue;}
            string? root=roots.FirstOrDefault(r=>Under(path,r));
            if(root==null||Path.GetFileName(path).StartsWith(".shelf-",StringComparison.Ordinal))continue;
            try{
                // As with a manual full scan, use enumeration on an explicitly
                // included UNC root. Some shares deny attribute queries on it.
                var attributes=kind==ChangeType.NewTree&&CI.Equals(root,path)?FileAttributes.Directory:File.GetAttributes(path);
                if((attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0){Remove(path);continue;}
                if((attributes&FileAttributes.Directory)!=0){
                    // LastWrite on a parent is commonly raised for every child write.
                    if(kind!=ChangeType.NewTree&&known.Contains(path))continue;
                    if(trees.Any(t=>Under(path,t)))continue;
                    var result=Walk([path],token);readTrees++;errors+=result.Failed;
                    if(result.Offline.Count>0)continue;
                    if(known.Contains(path)&&result.Failed==0)removedDirs.Add(path);
                    addedDirs.UnionWith(result.Dirs);trees.Add(path);AddParents(path,root);
                    foreach(var a in result.Files)updates[a.FileName]=a;
                }else if(Supported(path)){
                    var item=Asset.Read(path);updates[path]=item;AddParents(path,root);
                }
            }catch(FileNotFoundException){Remove(path);}
            catch(DirectoryNotFoundException){Remove(path);}
            catch(IOException){errors++;}
            catch(UnauthorizedAccessException){errors++;}
        }
        bool changed=false;
        bool Pruned(string path){
            if(removedDirs.Count==0)return false;
            for(string? p=path;p!=null;p=Path.GetDirectoryName(p))if(removedDirs.Contains(p))return true;
            return false;
        }
        if(removedDirs.Count>0)changed=known.RemoveWhere(Pruned)>0;
        foreach(var d in addedDirs)changed|=known.Add(d);
        if(updates.Count==0&&removed.Count==0&&!changed)return new(files,dirs,false,errors,readTrees);
        List<Asset> output=new(files.Count);
        foreach(var old in files){
            token.ThrowIfCancellationRequested();
            if(updates.Remove(old.FileName,out var next)){
                if(old.Stamp==next.Stamp&&old.Bytes==next.Bytes&&old.FileName==next.FileName)output.Add(old);
                else{output.Add(next);changed=true;}
            }else if(removed.Contains(old.FileName)||Pruned(old.FileName))changed=true;
            else output.Add(old);
        }
        changed|=updates.Count>0;output.AddRange(updates.Values);
        return changed?new(output,known.Order(CI).ToList(),true,errors,readTrees):new(files,dirs,false,errors,readTrees);
    }
}
