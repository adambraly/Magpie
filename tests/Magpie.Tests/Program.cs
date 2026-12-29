global using System.Runtime.InteropServices;
global using System.Globalization;
global using System.Text.Json;
global using System.Diagnostics;
global using static Magpie.Util;
using Magpie;
try {
static void Check(bool ok,string description){
    if(!ok)throw new Exception(description);
    Console.WriteLine("OK "+description);
}
string scratch=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"model-"+Guid.NewGuid().ToString("N"))).FullName;
Home=Directory.CreateDirectory(Path.Combine(scratch,"data")).FullName;
string root=Directory.CreateDirectory(Path.Combine(scratch,"library")).FullName;
var legacy=JsonSerializer.Deserialize<Options>("""{"Name":"Media Shelf","Roots":["test"],"Dark":true}""")!;
Check(legacy.Name=="Magpie"&&legacy.Roots.Single()=="test"&&legacy.Dark,"old default name updated with library settings intact");
Check(new Options().Name=="Magpie"&&new Options{Name="  "}.Name=="Magpie"&&
    JsonSerializer.Deserialize<Options>("""{"Name":"My collection"}""")!.Name=="My collection","custom display name and default");
var profiles=Directory.CreateDirectory(Path.Combine(scratch,"profiles")).FullName;
Check(ProfileFolder(profiles)==Path.Combine(profiles,"Magpie"),"new profiles use Magpie");
var oldProfile=Directory.CreateDirectory(Path.Combine(profiles,LegacyProfile)).FullName;
File.WriteAllBytes(Path.Combine(oldProfile,"catalog.sqlite"),[]);
Check(ProfileFolder(profiles)==oldProfile,"existing catalog stays in place on upgrade");
Check(IsInternalFile(".magpie-new.mp4")&&IsInternalFile(".shelf-old.mp4")&&!IsInternalFile("photo.jpg"),"both generations of temporary files stay out of the index");
var token=CancellationToken.None;
TagChecks.Run(Check);
FolderMoveChecks.Run(scratch,Check);
await EncodeChecks.Run(scratch,Check,args);
{
    var order=new BrowseOrder();
    var folder=Enumerable.Range(0,177).Select(i=>new Asset{
        FileName=Path.Combine(root,i%2==0?"Pictures":"Clips",i.ToString("D3")+(i%2==0?".jpg":".mp4")),Bytes=(i*83)%181,Stamp=i*3
    }).ToList();
    foreach(var mode in new[]{"Name","Newest","Oldest","Largest","Smallest","Folder","Shuffle"}){
        var before=order.Sort(folder,mode,false);
        foreach(int pos in new[]{0,48,97,before.Count-1}){
            var after=order.Sort(folder.Where(a=>a!=before[pos]),mode,true);
            int at=BrowseOrder.Locate(after,null,before,pos,true);
            int expected=pos==before.Count-1?pos-1:pos+1;
            Check(after[at]==before[expected]&&at==Math.Min(pos,after.Count-1)&&after.SequenceEqual(before.Where(a=>a!=before[pos])),
                $"viewer delete keeps position in {mode} at {pos}");
        }
    }
    var cursor=BrowsePosition.At(folder,65);
    Check(cursor.Resolve(folder)==65&&cursor.Resolve(folder.Skip(12).ToList())==53,"folder return follows the file across index updates");
    Check(cursor.Resolve(folder.Where((_,i)=>i>10&&i!=65).ToList())==54,"folder return prefers the next file when the original is gone");
    Check(BrowsePosition.At(folder,folder.Count-1).Resolve(folder.Take(5).ToList())==4&&cursor.Resolve([])==0,"folder return clamps at the end and handles an empty folder");
    var videoFiles=folder.Where(a=>a.Movie).ToList();
    var changed=videoFiles.Where((_,i)=>i!=0&&i!=32&&i!=33).ToList();
    Check(changed[BrowseOrder.Locate(changed,null,videoFiles,32,true)]==videoFiles[34],"skip disappeared neighbours in filtered results");
    Check(BrowseOrder.Locate(videoFiles,null,videoFiles,36,true)==36,"failed delete stays on the same video");
    Check(BrowseOrder.Locate([],null,[folder[0]],0,true)==-1,"last deletion leaves empty results");
    Check(BrowseOrder.Locate(folder,null,folder,99,false)==-1,"a fresh browse has no stale location");
    Check(BrowseOrder.Locate(folder,folder[3].FileName,folder,99,true)==3,"explicit file focus wins on refresh");
}
var wide=GalleryLayout.Fit(3500,1850,180);
var compactGrid=GalleryLayout.Fit(950,630,180);
Check(wide.Count>36&&wide.Count>compactGrid.Count&&wide.Count==wide.Columns*wide.Rows,"large gallery fills complete rows beyond 36 items");
Check(GalleryLayout.Fit(1700,950,135).Count>GalleryLayout.Fit(1700,950,270).Count,"thumbnail size changes capacity");
var previousMax=GalleryLayout.Fit(2160,1100,270);
var largeTiles=GalleryLayout.Fit(2160,1100,GalleryLayout.MaxSize);
Check(previousMax.Columns==8&&GalleryLayout.Fit(2160,1100,540).Columns==4&&largeTiles.Columns==3,
    "gallery reaches four and three columns in a formerly eight-column window");
Check(GalleryLayout.Fit(700,450,GalleryLayout.MaxSize).Count==1&&GalleryLayout.Fit(2160,1100,900)==largeTiles,
    "maximum zoom fits narrow windows and clamps out-of-range settings");
Check(previousMax.PreviewEdge(2160,1)==360&&largeTiles.PreviewEdge(2160,1)==960&&previousMax.PreviewEdge(2160,1.5)==960,
    "use larger previews for zoomed tiles and high DPI");
Check(JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(new Options{TileSize=720}))?.TileSize==720,
    "save and restore maximum gallery zoom");
Check(wide.PageAt(1234,4000)*wide.Count<=1234&&(wide.PageAt(1234,4000)+1)*wide.Count>1234,"gallery resize preserves current file");
var strip=GalleryLayout.Filmstrip(1370,255);
Check(strip.Rows==3&&strip.FirstVisible(0,400)==0&&strip.FirstVisible(399,400)+strip.Count==400&&
    strip.FirstVisible(122,400)+strip.Count>122,"draggable filmstrip keeps current and following files visible");
Asset Add(string name,int count,long age){
    var path=Path.Combine(root,name);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path,new byte[count]);
    File.SetLastWriteTimeUtc(path,DateTime.UtcNow.Date.AddDays(-age));
    return Asset.Read(path);
}
var older=Add("keeper.jpg",121,60);
var middle=Add(@"inbox\copy.jpg",121,20);
var latest=Add(@"inbox\recent\other.jpg",121,1);
var small=Add("tiny.png",25,50);
var tiny=Add(@"inbox\tiny.png",25,2);
var original=Walk([root],token);
var rules=new ScanRules([],[],null,true,"All types",0,long.MaxValue,new(CI),false);
var report=await DuplicateScanner.Scan(original.Files,rules,"test",null,token);
Check(report.Groups.Count==2&&report.Extras==3,"5 files, 2 distinct contents and 3 extra copies");
var selection=new CopySelection(report);
var sets=selection.Sets;
var large=sets.First(g=>g.Match.Each==121);
HashSet<string> Checked()=>sets.SelectMany(x=>x.Rows).Where(r=>r.Marked).Select(x=>x.FileName).ToHashSet();
var session=new ReviewSession();
var preview=session.Preview;
var displayed=new List<string>();
bool enabled=true;
void Enable(bool value)=>enabled=value;
await preview.Load(0,t=>Task.FromResult("first"),displayed.Add);
for(int i=0;i<100;i++){
    var filteredOut=selection.Find("",0,true);
    if(filteredOut.Count!=0)throw new Exception("Unexpected checks");
    preview.Cancel();preview.Cancel();
    var pending=preview.Load(60000,t=>Task.FromResult("stale"),displayed.Add);
    preview.Cancel();preview.Cancel();await pending;
}
Check(displayed.SequenceEqual(["first"]),"100 empty With selections cycles, repeated cancellation and close");
var oldRead=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
var oldLoad=preview.Load(0,t=>oldRead.Task,displayed.Add);
var newRead=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
var newLoad=preview.Load(0,t=>newRead.Task,displayed.Add);
oldRead.SetResult("stale");await oldLoad;
newRead.SetResult("new");await newLoad;
Check(displayed.SequenceEqual(["first","new"]),"an old read finishing late cannot replace the current preview");
var duringDelete=preview.Load(60000,t=>Task.FromResult("stale"),displayed.Add);
try{
    await session.Remove(Enable,async()=>{
        if(enabled||!session.Working)throw new Exception("Review is still interactive");
        await Task.Yield();
        throw new IOException("fixture unavailable");
    });
    throw new Exception("Failure was lost");
}catch(IOException ex)when(ex.Message=="fixture unavailable"){}
await duringDelete;
Check(enabled&&!session.Working&&displayed.Count==2,"failed deletion unlocks review and permits close");
try{
    await session.Remove(value=>{Enable(value);if(!value)throw new IOException("setup");},
        ()=>throw new Exception("Removal should not run"));
}catch(IOException ex)when(ex.Message=="setup"){}
Check(enabled&&!session.Working,"even a failure while disabling controls allows close");
var canceledRead=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
var canceledLoad=preview.Load(0,t=>{
    t.Register(()=>throw new InvalidOperationException("cancel callback"));
    return canceledRead.Task;
},displayed.Add);
try{
    await session.Remove(Enable,()=>throw new Exception("Must stop before file changes"));
    throw new Exception("Cancellation failure was lost");
}catch(AggregateException ex)when(ex.InnerException?.Message=="cancel callback"){}
canceledRead.SetResult("stale");await canceledLoad;preview.Cancel();
Check(enabled&&!session.Working&&displayed.Count==2,"preview cancellation error unlocks review before any file operation");
CopySelection.Apply(sets,CopyRule.KeepNewest);
Check(large.Count==2&&Checked().SetEquals(["keeper.jpg","copy.jpg","tiny.png"]),"keep most recent per file");
CopySelection.Apply(sets,CopyRule.Oldest);
Check(Checked().SetEquals(["keeper.jpg","tiny.png"]),"mark one oldest");
CopySelection.Apply(sets,CopyRule.Newest);
Check(Checked().SetEquals(["other.jpg","tiny.png"]),"mark one newest");
CopySelection.Apply(sets,CopyRule.KeepOldest);
Check(!Checked().Contains("keeper.jpg")&&large.Count==2,"keep oldest");
CopySelection.Apply(sets,CopyRule.Reverse);
Check(large.Count==1&&Checked().Contains("keeper.jpg"),"invert selection");
CopySelection.Apply(sets,CopyRule.ShortPath);
Check(!Checked().Contains("keeper.jpg")&&large.Count==2,"shortest path");
CopySelection.Apply(sets,CopyRule.LongPath);
Check(!Checked().Contains("other.jpg")&&large.Count==2,"longest path");
CopySelection.Apply(sets,CopyRule.Clear);
CopySelection.Apply(sets,CopyRule.Match,pattern:@"*\inbox\*");
Check(large.Count==2&&!Checked().Contains("keeper.jpg"),"select by path");
CopySelection.Apply(sets,CopyRule.Unmatch,pattern:"other.*");
Check(large.Count==1&&Checked().Contains("copy.jpg"),"uncheck by name");
CopySelection.Apply(sets,CopyRule.Smallest,1);
Check(Checked().SetEquals(["tiny.png"])&&large.Count==0,"select one smallest extra");
Check(selection.Find("",0,true).Single().Rows.Length==2&&selection.Find("recent",0,true).Count==0,
    "With selections shows both the checked file and the copy being kept");
CopySelection.Apply(sets,CopyRule.Largest,1);
Check(large.Count==1&&sets.Sum(x=>x.Count)==1&&!Checked().Contains("other.jpg"),"one-click largest keeps newest");
CopySelection.Apply(selection.Find("tiny",0),CopyRule.Smallest,100);
Check(large.Count==1&&sets.Sum(x=>x.Count)==2,"size limit keeps last copy and preserves hidden checks");
CopySelection.Apply(sets,CopyRule.Largest,2);
Check(large.Count==2&&sets.Sum(x=>x.Count)==2,"select two largest extras");
Check(!large.Toggle(large.Rows.Single(r=>!r.Marked)),"cannot check last copy");
var filtered=selection.Find("recent",0);
Check(filtered.Count==1&&filtered[0].Rows.Length==3,"path search includes siblings");
var refs=await DuplicateScanner.Scan(original.Files,rules with{Reference=Path.Combine(root,"inbox")}, "reference",null,token);
var onlyExtras=new CopySelection(refs).Sets;
CopySelection.Apply(onlyExtras,CopyRule.Extras);
Check(onlyExtras.Sum(x=>x.Count)==2,"only outside copies marked in reference mode");
{
    CopyList Copies(string name,long bytes,int count)=>new(new MatchSet(Enumerable.Range(1,count)
        .Select(i=>new Asset{FileName=Path.Combine(root,$"{name}-{i}.jpg"),Bytes=bytes,Stamp=i}).ToList(),0));
    foreach(var rule in new[]{CopyRule.AllLargest,CopyRule.AllSmallest}){
        var pairs=new List<CopyList>{Copies("mid",100,2),Copies("large",121,2),Copies("small",25,2)};
        CopySelection.Apply(pairs,rule,1);
        Check(pairs.All(p=>p.Count==1&&p.Rows[0].Marked&&!p.Rows[1].Marked),
            rule+" checks one extra in every differently sized pair, ignoring Copies");

        var results=new CopySelection(report);
        CopySelection.Apply(results.Find("",2),rule);
        Check(results.Sets.Sum(g=>g.Count)==report.Extras&&results.Sets.All(g=>g.Unchecked==1&&
            !g.Rows.MaxBy(r=>r.File!.Stamp)!.Marked),rule+" keeps the newest file in both the scanned pair and triple");

        CopySelection.Apply(results.Sets,CopyRule.Clear);
        var hidden=results.Sets.Single(g=>g.Match.Each==121);
        hidden.Toggle(hidden.Rows[^1]);
        CopySelection.Apply(results.Find("tiny",0),rule);
        Check(hidden.Count==1&&hidden.Rows[^1].Marked&&results.Sets.Single(g=>g.Match.Each==25).Count==1,
            rule+" only replaces visible checks");
        CopySelection.Apply(results.Find("no-such-file",0),rule);
        Check(hidden.Count==1&&results.Sets.Sum(g=>g.Count)==2,rule+" leaves checks alone with no matches");

        var protectedSets=new CopySelection(refs).Sets;
        CopySelection.Apply(protectedSets,rule);
        Check(protectedSets.Count==2&&protectedSets.All(g=>g.Rows.All(r=>r.Marked!=r.Reference)),
            rule+" selects all outside copies across pairs and protects every reference");
    }
}
var favorite=large.Rows[0];favorite.File!.Data.Favorite=true;
large.Apply(CopyRule.KeepFavorites);
Check(!favorite.Marked&&large.Count==2,"favorite protected");
foreach(var action in Enum.GetValues<CopyRule>()){
    var protectedSets=new CopySelection(refs).Sets;
    CopySelection.Apply(protectedSets,action,2,"*");
    Check(protectedSets.All(s=>s.Unchecked>0&&s.Rows.All(r=>!r.Reference||!r.Marked)),action+" protects references");
}
var first=large.Match.Members.First();
var rest=large.Match.Members.Skip(1).ToList();
bool Rejects(RemovalSet plan){
    try{using var keep=plan.OpenSurvivor();return false;}catch(IOException){return true;}
}
Check(Rejects(new(large.Match,large.Match.Members)),"reject a plan with no retained file");
Check(Rejects(new(refs.Groups[0],[refs.Groups[0].Members[0]])),"reject a reference file");
var plan=new RemovalSet(large.Match,rest);
var removedAll=await session.Remove(Enable,()=>Task.FromResult(new RemovalResult(
    CopySelection.Remaining(report,sets.SelectMany(s=>s.Rows.Skip(1)).Select(r=>r.FullPath).ToHashSet(CI)),new(CI),[])));
preview.Cancel();preview.Cancel();
Check(enabled&&!session.Working&&removedAll.Report.Groups.Count==0,"empty results after removal and repeated close are safe");
var entry=new OriginalBackup(Guid.NewGuid(),FileSnapshot.Of(rest[0]),null,DateTime.UtcNow){MagpieName=true};
var priorRecord=JsonSerializer.Deserialize<OriginalBackup>(JsonSerializer.Serialize(new{entry.Id,entry.Source,entry.Replacement,entry.Created}))!;
Check(Path.GetFileName(priorRecord.Storage).StartsWith(".shelf-deleted-")&&Path.GetFileName(entry.Storage).StartsWith(".magpie-deleted-"),"backup paths remain stable across the rename");
var fixtureResult=await session.Remove(Enable,async()=>{
    using var guard=plan.OpenSurvivor();
    if(OperatingSystem.IsWindows()){
        using var catalog=new Library();
        catalog.Settings.Roots.Add(root);
        catalog.Atomic(()=>{
            catalog.Save();
            catalog.Put(entry.Storage,new Info{Tags=["Fixture"],Favorite=true});
            catalog.RecordRecovery(entry);
        });
    }
    await Task.Run(()=>entry.Store(null));
    var paths=new HashSet<string>(CI){entry.Source.Path};
    return new RemovalResult(CopySelection.Remaining(report,paths),paths,[]);
});
Check(enabled&&!session.Working&&fixtureResult.Report.Extras==2&&File.Exists(first.FileName)&&
    !File.Exists(entry.Source.Path)&&File.Exists(entry.Storage),"recoverable remove on fixture and unlock");
if(OperatingSystem.IsWindows()){
    using var reopened=new Library();
    var recovered=reopened.Settings.Originals.Single();
    Check(recovered==entry&&reopened.Settings.Roots.Single()==root&&reopened.Metadata[recovered.Storage].Favorite,
        "temporary catalog retains Recently deleted after reopening");
    recovered.Restore();
    reopened.Atomic(()=>{
        reopened.Put(recovered.Source.Path,reopened.Metadata[recovered.Storage]);
        reopened.Forget(recovered.Storage);
        reopened.ForgetRecovery(recovered);
    });
    using var verify=new Library();
    Check(verify.Settings.Originals.Count==0&&verify.Metadata[entry.Source.Path].Tags.Single()=="Fixture",
        "restored metadata and cleared recovery record after restart");
}else{
    entry.Restore();
}
Check(File.Exists(rest[0].FileName)&&!File.Exists(entry.Storage),"restore on fixture");
File.AppendAllText(first.FileName,"changed");
Check(Rejects(plan),"changed retained file stops removal");
Check(CopySelection.Remaining(report,rest.Select(r=>r.FileName).ToHashSet(CI)).Extras==1,"remove resolved results");
var result=IndexChanges.Apply(original.Files,original.Dirs,[root],new(CI){[first.FileName]=ChangeType.Update,[root]=ChangeType.Update},token);
Check(result.Changed&&result.ReadTrees==0&&result.Files.Count==5,"one edit requires no tree walk");
var nested=Add(@"new\deep\clip.mp4",24,10);
var added=IndexChanges.Apply(result.Files,result.Dirs,[root],new(CI){[Path.Combine(root,"new")]=ChangeType.NewTree,[nested.Dir]=ChangeType.NewTree},token);
Check(added.Files.Count==6&&added.ReadTrees==1,"one walk for nested new folder");
var removed=IndexChanges.Apply(added.Files,added.Dirs,[root],new(CI){[Path.Combine(root,"new")]=ChangeType.Removed},token);
Check(removed.Files.Count==5&&removed.ReadTrees==0,"directory removal uses index");
LocalIndex.Write([root],removed.Files,removed.Dirs,token);
Check(LocalIndex.Read([root])?.Files.Count==5&&LocalIndex.Read([root+"2"])==null,"cache reload and root mismatch");
var synthetic=Enumerable.Range(0,286099).Select(i=>new Asset{FileName=Path.Combine(root,"f"+i+".webm"),Bytes=26438000L,Stamp=100}).ToList();
var timer=Stopwatch.StartNew();
var delta=IndexChanges.Apply(synthetic,[root],[root],new(CI){[older.FileName]=ChangeType.Update},token);
Check(delta.Files.Count==286100&&delta.ReadTrees==0,"286,099 synthetic records, zero tree walks for one addition");
Console.WriteLine("Synthetic index delta ms "+timer.ElapsedMilliseconds);
}catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=1;}
