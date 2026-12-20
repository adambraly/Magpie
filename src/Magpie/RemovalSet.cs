namespace Magpie;
internal sealed record RemovalResult(ScanReport Report,HashSet<string> Removed,List<string> Issues);
internal sealed record RemovalSet(MatchSet Match,List<Asset> Chosen){
    public FileStream OpenSurvivor(){
        var candidates=Match.Members.Skip(Match.ReferenceCount).ToHashSet();
        if(Chosen.Count==0||Chosen.Any(a=>!candidates.Contains(a)))throw new IOException("The selection includes a protected file.");
        var targets=Chosen.Select(a=>a.FileName).ToHashSet(CI);
        foreach(var file in Match.Members.Where(f=>!targets.Contains(f.FileName))){
            try{
                var stream=new FileStream(file.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
                try{FileSnapshot.Of(file).Check();return stream;}catch{stream.Dispose();throw;}
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        throw new IOException("No unchanged, readable copy could be kept. Rescan before removing files.");
    }
}
