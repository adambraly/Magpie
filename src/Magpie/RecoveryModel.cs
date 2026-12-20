namespace Magpie;
public sealed record FileSnapshot(string Path,long Bytes,long Stamp){
    public static FileSnapshot Of(Asset a)=>new(a.FileName,a.Bytes,a.Stamp);
    public Asset Asset()=>new(){FileName=Path,Bytes=Bytes,Stamp=Stamp};
    public void Check(){
        var p=new FileInfo(Path);
        if(!p.Exists||p.Length!=Bytes||p.LastWriteTimeUtc.Ticks!=Stamp||(p.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException("File missing, inaccessible or changed. Refresh and check the file before trying again.\n"+Path);
    }
}
public sealed record PendingReview(FileSnapshot Original,FileSnapshot Copy,Recipe Plan){
    public string FinalPath=>Path.Combine(Path.GetDirectoryName(Original.Path)!,Engine.OutputName(Original.Path,Plan));
    public void Check(){
        if(!CI.Equals(Path.GetDirectoryName(Original.Path),Path.GetDirectoryName(Copy.Path))||
            CI.Equals(Original.Path,Copy.Path)||Plan.SaveAs!=Destination.Review||Plan.Start!=0||Plan.End!=0||
            Plan.Format.ToLowerInvariant() is not ("webm" or "mp4" or "mkv"))
            throw new IOException("Only a full-length copy in the original folder can replace a video.");
        Original.Check();Copy.Check();
        if(!CI.Equals(FinalPath,Original.Path)&&!CI.Equals(FinalPath,Copy.Path)&&(File.Exists(FinalPath)||Directory.Exists(FinalPath)))
            throw new IOException("Another file already has the requested name. Both files have been kept.\n"+FinalPath);
    }
}
// All recovery names are derived from a generated ID in the source directory.
// Renames never overwrite. This also works where the Windows recycle bin is unavailable.
public sealed record OriginalBackup(Guid Id,FileSnapshot Source,FileSnapshot? Replacement,DateTime Created){
    // Missing on records written by versions up to 1.6.1.
    public bool MagpieName {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string Storage=>Path.Combine(Path.GetDirectoryName(Source.Path)!,(MagpieName?FilePrefix:LegacyPrefix)+(Replacement==null?"deleted-":"original-")+Id.ToString("N")+".bak");
    public void Store(PendingReview? review){
        if(review!=null)review.Check();else Source.Check();
        File.Move(Source.Path,Storage,false);
        try{
            (Source with{Path=Storage}).Check();
            if(review!=null){
                review.Copy.Check();
                if(!CI.Equals(review.Copy.Path,review.FinalPath))File.Move(review.Copy.Path,review.FinalPath,false);
            }
        }catch{
            // The replacement may have failed because the destination was taken.
            // If rollback is blocked, the saved journal still points to Storage.
            File.Move(Storage,Source.Path,false);throw;
        }
    }
    public string? Restore(){
        (Source with{Path=Storage}).Check();
        string? aside=null;
        if(File.Exists(Source.Path)){
            if(Replacement==null||!CI.Equals(Replacement.Path,Source.Path))
                throw new IOException("A file already occupies the original path. Move it before restoring.");
            Replacement.Check();
            aside=Fresh(Path.GetDirectoryName(Source.Path)!,Path.GetFileName(Source.Path));
            File.Move(Source.Path,aside,false);
        }
        try{File.Move(Storage,Source.Path,false);}
        catch{if(aside!=null)File.Move(aside,Source.Path,false);throw;}
        return aside;
    }
    public void Purge(){
        (Source with{Path=Storage}).Check();
        Replacement?.Check();
        File.Delete(Storage);
    }
}
