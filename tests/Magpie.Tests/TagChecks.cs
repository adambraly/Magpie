using Magpie;

internal static class TagChecks {
    internal static void Run(Action<bool,string> check){
        Asset File(string name,params string[] tags)=>new(){FileName=name,Bytes=60*1048576,Data=new(){Tags=[..tags]}};
        var plain=File(@"C:\Beach\Road trip.webm");
        var trip=File("Sea.webm","Road Trip","Beach");
        var more=File("Castle.png","European road trip","Review");
        var split=File("Trip.webm","Road","Trip","Beach");
        var near=File("Other.png","Beaches");
        Asset[] files=[plain,trip,more,split,near];
        bool Finds(string text,params Asset[] expected)=>files.Where(new MediaSearch(text).Matches).SequenceEqual(expected);
        check(Finds("beach",plain,trip,split,near),"plain text includes paths and tags");
        check(Finds("#beach",trip,split,near)&&Finds("#Bea",trip,split,near),"tag-only search ignores paths and supports partial text");
        check(Finds("#road trip",trip,more)&&Finds("# ROAD TRIP",trip,more),"multiword searches stay within a single tag");
        check(Finds("#\"road trip\"",trip)&&Finds("#\"Beach\"",trip,split),"quoted tag matches complete name");
        check(Finds("#road trip #beach",trip)&&Finds("#road #trip #beach",trip,split),"all tag phrases must match");
        check(Finds("sea #road trip .webm >50 -#review",trip)&&Finds("#\"road trip\" sea",trip),"tag and media filters compose");
        check(Finds("#road trip -#review",trip)&&Finds("-#road trip",plain,split,near),"multiword tag exclusion");
        check(Finds("#",trip,more,split,near)&&Finds("-#",plain)&&Finds("",files),"tagged, untagged and empty query");
        check(Finds("\"Road trip\"",plain,trip,more)&&Finds("#\"road tri",trip,more),"quoted phrases and unfinished input");
        trip.Data.Favorite=true;
        check(Finds("is:favorite .webm <100",trip),"original search filters still work");
        var catalog=new TagCatalog(files);
        check(catalog.Tagged==4&&catalog.Tags.Single(t=>t.Name=="Beach").Count==2,"count tagged files separately from individual tag assignments");
        check(catalog.Find("",2).First().Name=="Beach"&&catalog.Find("",3).Last().Name=="Beach"&&
            catalog.Find("bea",0).Select(t=>t.Name).SequenceEqual(["Beach","Beaches"])&&catalog.Find("bea",1).First().Name=="Beaches",
            "sort tag list by file count or alphabetical order and narrow names");
        HashSet<string> picked=new(CI){"beach","road trip"};
        check(files.Where(f=>TagCatalog.Includes(f,picked)).SequenceEqual([trip]),"sidebar requires all exact tags, including case variants");
        var roadOnly=File("Drive.jpg","ROAD TRIP");
        Asset[] candidates=[..files,roadOnly];
        check(candidates.Where(f=>TagCatalog.Includes(f,picked,true)).SequenceEqual([trip,split,roadOnly]),
            "Match any includes either exact tag and returns a file with both only once");
        check(candidates.Where(f=>TagCatalog.Includes(f,picked)).SequenceEqual([trip]),
            "Match all keeps only the intersection after switching back");
        picked.Add("missing");
        check(candidates.Count(f=>TagCatalog.Includes(f,picked,true))==3&&!candidates.Any(f=>TagCatalog.Includes(f,picked)),
            "a missing saved tag does not hide other matches in Match any");
        picked.Remove("missing");picked.Remove("beach");
        check(candidates.All(f=>TagCatalog.Includes(f,picked)==TagCatalog.Includes(f,picked,true)),
            "both tag modes agree with a single selection");
        picked.Clear();
        check(files.Count(f=>TagCatalog.Includes(f,picked))==4,"clearing selected tags stays in Tagged");
        check(files.Count(f=>TagCatalog.Includes(f,picked,true))==4&&!TagCatalog.Includes(plain,picked,true),
            "clearing Match any shows all tagged files and excludes untagged media");
        var order=new BrowseOrder();
        check(order.Sort(files,"Most tags",false).First()==split&&order.Sort(files,"Fewest tags",false).First()==plain,
            "sort media by tag count");
        var options=new Options();
        TagEntry.Remember(options,["Beach","Road Trip"]);TagEntry.Remember(options,["beach"]);
        check(options.RecentTags.SequenceEqual(["beach","Road Trip"]),"reuse moves a tag to the front without duplicates");
        options.Saved.Add(new Search("Coast","tagged","sea","Videos",true,"Most tags",["Beach","Road Trip"]));
        var saved=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(options))!;
        check(saved.Saved.Single().RequiredTags!.SequenceEqual(["Beach","Road Trip"])&&saved.RecentTags.SequenceEqual(options.RecentTags),
            "tag combinations and recents survive settings round trip");
        options.MatchAnyTag=true;
        options.Saved.Add(options.Saved[0] with{Title="Either",MatchAnyTag=true});
        saved=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(options))!;
        check(saved.MatchAnyTag&&!saved.Saved[0].MatchAnyTag&&saved.Saved[1].MatchAnyTag,
            "smart folders and the default tag mode persist independently");
        var legacyTags=JsonSerializer.Deserialize<Options>("""{"Saved":[{"Scope":"tagged","RequiredTags":["Beach","Road Trip"]}]}""")!;
        check(!legacyTags.MatchAnyTag&&!legacyTags.Saved[0].MatchAnyTag,"existing tag filters default to Match all");
        var old=JsonSerializer.Deserialize<Options>("""{"Saved":[{"Scope":"tag:Beach","Title":"Trip"}]}""")!;
        check(old.RecentTags.Count==0&&old.Saved[0].RequiredTags==null,"older libraries start without invented recent tags");
        var edit=new TagEntry("Beach, ro",9);
        check(edit.Suggestions(["Beach","Broadway","Road Trip","Rock"]).SequenceEqual(["Road Trip","Rock","Broadway"])&&
            edit.Complete("Road Trip")==("Beach, Road Trip, ",18),"complete one item and rank prefix matches before substrings");
        var middle=new TagEntry("Beach, ro; Review",9);
        check(middle.Complete("Road Trip")==("Beach, Road Trip; Review",18),"completion preserves following tags");
        var blank=new TagEntry("Beach, ",7);
        check(blank.Suggestions(["beach","Road Trip"]).Single()=="Road Trip"&&TagEntry.Split("#Beach, Road Trip; beach, ").SequenceEqual(["Beach","Road Trip"]),
            "suggestions skip entered tags and input cleans up optional hashes");
    }
}
