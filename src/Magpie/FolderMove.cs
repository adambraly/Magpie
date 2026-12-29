using System.Text;
namespace Magpie;

internal static class LibraryFolders {
    [DllImport("mpr.dll",CharSet=CharSet.Unicode)]
    static extern int WNetGetConnection(string local,StringBuilder remote,ref int length);

    static string? MappedShare(string drive){
        int length=32768;
        var share=new StringBuilder(length);
        return WNetGetConnection(drive,share,ref length)==0?share.ToString():null;
    }

    // Resolve drive aliases when adding or picking a folder, never while hovering over the tree.
    // Keep the spelling used by the catalog so metadata and watcher paths still match.
    internal static string InLibrary(string path,IReadOnlyList<string> roots,Func<string,string?>? lookup=null){
        if(roots.Count==0||roots.Any(r=>Under(path,r)))return path;
        var drives=new Dictionary<string,string?>(CI);
        string NetworkPath(string candidate){
            if(candidate.Length<3||candidate[1]!=':')return candidate;
            string drive=candidate[..2];
            if(!drives.TryGetValue(drive,out var share))drives[drive]=share=(lookup??MappedShare)(drive);
            return share==null?candidate:Path.Combine(share,candidate[3..]);
        }
        var full=NetworkPath(path);
        foreach(string root in roots){
            string mapped=NetworkPath(root);
            if(!Under(full,mapped))continue;
            var relative=Path.GetRelativePath(mapped,full);
            return relative=="."?root:Path.Combine(root,relative);
        }
        return path;
    }

    internal static void Remember(Options settings,string path){
        if(!settings.Roots.Any(root=>Under(path,root)))return;
        var recent=settings.RecentFolders;
        recent.RemoveAll(p=>CI.Equals(p,path));
        recent.Insert(0,path);
        const int limit=12;
        if(recent.Count>limit)recent.RemoveRange(limit,recent.Count-limit);
    }

    internal static bool Add(List<string> roots,string path){
        if(roots.Any(root=>Under(path,root)))return false;
        roots.RemoveAll(root=>Under(root,path));
        roots.Add(path);
        return true;
    }
}

internal sealed class FolderMove {
    readonly List<Asset> files;
    readonly Dictionary<string,int> byFolder=new(CI);
    internal FolderMove(Asset tile,List<Asset> view,HashSet<string> selected,bool multi){
        files=multi&&selected.Contains(tile.FileName)?view.Where(a=>selected.Contains(a.FileName)).ToList():[tile];
        foreach(var a in files)byFolder[a.Dir]=byFolder.GetValueOrDefault(a.Dir)+1;
    }
    internal int Count=>files.Count;
    internal int CountFor(string folder)=>Count-byFolder.GetValueOrDefault(folder);
    internal List<Asset> To(string folder)=>files.Where(a=>!CI.Equals(a.Dir,folder)).ToList();
}

internal static class FileTransfer {
    internal static string RenameTarget(Asset file,string text){
        string stem=text.Trim(),ext=Path.GetExtension(file.Name);
        if(!CI.Equals(stem,Path.GetFileNameWithoutExtension(file.Name))&&stem.EndsWith(ext,StringComparison.OrdinalIgnoreCase))
            stem=stem[..^ext.Length];
        if(stem.Length==0||stem.EndsWith('.')||stem.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new ArgumentException("Enter a valid file name without a path or trailing period.");
        string name=stem+ext;
        if(name.Length>255)throw new ArgumentException("Choose a shorter file name.");
        var device=stem.Split('.')[0].TrimEnd().ToUpperInvariant();
        if(IsInternalFile(name)||device is "CON" or "AUX" or "PRN" or "NUL" or "CONIN$" or "CONOUT$"||
            (device.Length==4&&(device.StartsWith("COM")||device.StartsWith("LPT"))&&"0123456789¹²³".Contains(device[3])))
            throw new ArgumentException("That name is reserved. Choose another name.");
        return Path.Combine(file.Dir,name);
    }

    // Called on the transfer worker. Name checks and timestamps can both require network I/O.
    internal static (string Path,long Stamp) Run(Asset file,string target,bool copy,bool undo,bool existingFolder,bool rename=false){
        var source=new FileInfo(file.FileName);
        if(source.Length!=file.Bytes||source.LastWriteTimeUtc.Ticks!=file.Stamp)
            throw new IOException("Source changed since scan.");
        string dir=Path.GetDirectoryName(target)!;
        if(rename){
            if(!CI.Equals(dir,file.Dir)||!CI.Equals(Path.GetExtension(target),Path.GetExtension(file.Name)))
                throw new IOException("Renaming must keep the same folder and extension.");
            if(!CI.Equals(target,file.FileName)&&(File.Exists(target)||Directory.Exists(target)))
                throw new IOException("That name is already in use. Choose another name.");
        }else{
            if(!existingFolder)Directory.CreateDirectory(dir);
            if(!undo)target=Fresh(dir,Path.GetFileName(target));
        }
        if(copy)File.Copy(file.FileName,target,false);
        else File.Move(file.FileName,target,false);
        return (target,copy||undo?0:File.GetLastWriteTimeUtc(target).Ticks);
    }
}
