namespace Magpie;
internal static class FolderMoveChecks {
    internal static void Run(string scratch,Action<bool,string> check){
        // Use a synthetic mapping, never contact the network.
        string? Share(string drive)=>drive.ToUpperInvariant() switch{
            "Z:"=>@"\\server\media","Y:"=>@"\\server\media\TV",_=>null
        };
        var settings=new Options{Roots=[@"Z:\TV"]};
        var alias=LibraryFolders.InLibrary(@"\\server\media\TV\Series",settings.Roots,Share);
        check(alias==@"Z:\TV\Series"&&!LibraryFolders.Add(settings.Roots,alias),"UNC subfolder reuses mapped root");
        check(LibraryFolders.InLibrary(@"Y:\Season 1",settings.Roots,Share)==@"Z:\TV\Season 1","aliases share one library path");
        check(LibraryFolders.InLibrary(@"Z:\TV\Season 1",[@"\\server\media"],Share)==@"\\server\media\TV\Season 1","drive destination under a UNC library");
        check(LibraryFolders.InLibrary(@"\\server\media\TV2",settings.Roots,Share)==@"\\server\media\TV2","sibling with a shared prefix is distinct");
        check(!LibraryFolders.Add(settings.Roots,@"z:\tv\Shows")&&settings.Roots.Count==1,"nested folder is not a new library root");
        LibraryFolders.Remember(settings,alias);
        LibraryFolders.Remember(settings,@"Z:\TV\Classic");
        LibraryFolders.Remember(settings,alias.ToUpperInvariant());
        LibraryFolders.Remember(settings,@"Z:\TV2\Other");
        check(settings.Roots.Count==1&&settings.RecentFolders.Count==2&&CI.Equals(settings.RecentFolders[0],alias),
            "recents are unique, most recent first and restricted to the library");
        for(int i=0;i<16;i++)LibraryFolders.Remember(settings,@"Z:\TV\"+i);
        var saved=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(settings))!;
        check(saved.RecentFolders.Count==12&&saved.RecentFolders[0]==@"Z:\TV\15"&&saved.RecentFolders.Last()==@"Z:\TV\4","recent folders persist and stay bounded");

        string root=Directory.CreateDirectory(Path.Combine(scratch,"moves")).FullName;
        string src=Directory.CreateDirectory(Path.Combine(root,"input")).FullName;
        string dst=Directory.CreateDirectory(Path.Combine(root,"Album")).FullName;
        Asset Write(string dir,string name,string content){
            var path=Path.Combine(dir,name);File.WriteAllText(path,content);return Asset.Read(path);
        }
        var a=Write(src,"same.png","original");
        var b=Write(src,"other.webp","other");
        var existing=Write(dst,"same.png","existing");
        List<Asset> view=[a,b,existing];
        var selected=new HashSet<string>([a.FileName,existing.FileName],CI);
        var batch=new FolderMove(a,view,selected,true);
        check(batch.Count==2&&batch.CountFor(dst)==1&&batch.To(dst).Single()==a,"selected tile carries selection but skips files already there");
        check(new FolderMove(b,view,selected,true).To(dst).Single()==b,"unselected gallery tile moves alone");
        var single=new FolderMove(b,view,selected,false);
        check(single.To(dst).Single()==b&&single.CountFor(src)==0,"strip moves the dragged file and rejects same-folder drops");
        var rename=Write(src,"Old.Name.PNG","rename fixture");
        check(FileTransfer.RenameTarget(rename,"Demo.png")==Path.Combine(src,"Demo.PNG")&&
            FileTransfer.RenameTarget(rename,"New.Name")==Path.Combine(src,"New.Name.PNG"),"viewer rename keeps original extension exactly once");
        foreach(string bad in new[]{"", "..","../path","a\\b","C:else","aux","COM1.recording",".magpie-hidden","name.",new string('x',253)}){
            try{FileTransfer.RenameTarget(rename,bad);check(false,"unsafe filename accepted");}
            catch(ArgumentException){check(true,"reject invalid or reserved rename");}
        }
        try{FileTransfer.Run(rename,a.FileName,false,false,false,rename:true);check(false,"must reject a duplicate name");}
        catch(IOException){check(File.ReadAllText(a.FileName)=="original"&&File.Exists(rename.FileName),"viewer rename never overwrites or auto-numbers a conflict");}
        string renamed=FileTransfer.RenameTarget(rename,"New.Name");
        FileTransfer.Run(rename,renamed,false,false,false,rename:true);
        check(File.ReadAllText(renamed)=="rename fixture"&&!File.Exists(rename.FileName),"viewer rename changes only the name");
        File.Delete(renamed);
        var original=Walk([root],default);
        var moved=FileTransfer.Run(a,existing.FileName,false,false,true);
        check(moved.Path==Path.Combine(dst,"same (2).png")&&File.ReadAllText(existing.FileName)=="existing"&&
            File.ReadAllText(moved.Path)=="original"&&!File.Exists(a.FileName),"collision moves without overwriting");
        var change=IndexChanges.Apply(original.Files,original.Dirs,[root],new(CI){[a.FileName]=ChangeType.Removed,[moved.Path]=ChangeType.Update},default);
        check(change.ReadTrees==0&&change.Files.Count==3&&change.Files.Any(f=>f.FileName==moved.Path)&&
            change.Dirs.SequenceEqual(original.Dirs),"move updates indexed paths without scanning or adding folders");
        FileTransfer.Run(Asset.Read(moved.Path),a.FileName,false,true,false);
        check(File.ReadAllText(a.FileName)=="original"&&!File.Exists(moved.Path),"undo restores original file after a collision");
        string missing=Path.Combine(root,"gone");
        try{FileTransfer.Run(b,Path.Combine(missing,b.Name),false,false,true);check(false,"missing target must fail");}
        catch(IOException){check(File.Exists(b.FileName)&&!Directory.Exists(missing),"drop never recreates a vanished folder");}
        File.AppendAllText(b.FileName," changed");
        try{FileTransfer.Run(b,Path.Combine(dst,b.Name),false,false,true);check(false,"changed file must fail");}
        catch(IOException){check(File.Exists(b.FileName)&&!File.Exists(Path.Combine(dst,b.Name)),"stale source stays in place");}
    }
}
