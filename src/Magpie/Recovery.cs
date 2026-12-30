namespace Magpie;
public partial class Shell {
    void LoadReviews(){
        foreach(var review in cfg.Pending){
            var src=review.Original.Asset();db.Attach(src);
            jobs.Add(new(src,review.Plan){Review=review,Done=true,Progress=1,Output=review.Copy.Path,OutputBytes=review.Copy.Bytes,
                Status="Ready for review   ·   "+Util.Size(review.Original.Bytes)+" → "+Util.Size(review.Copy.Bytes)});
        }
        UpdateQueueLabel();
    }
    void UpdateQueueLabel(){
        if(running)return;
        string label=paused?"Queue paused":cfg.Pending.Count>0?$"Review encodes ({cfg.Pending.Count})":"Encoding queue";
        Jobs.Content=Caption("\uE9D9",label);
    }
    void KeepBoth(Job job){
        if(job.Review==null)return;
        cfg.Pending.Remove(job.Review);job.Review=null;job.Status="Kept both files";db.Save();UpdateQueueLabel();
    }
    bool LockedFile(string path)=>jobs.Any(j=>!j.Done&&CI.Equals(j.Source.FileName,path));
    void StopForChange(bool stopPlayback=true){
        busy=true;scan.Cancel();scan=new();fullReading=false;refresh.Stop();sliding=false;
        if(stopPlayback){StopMedia();current=null;}
    }
    async Task FinishChange(string? focus=null,VideoPosition? playback=null){
        busy=false;selected.Clear();refresh.Stop();multi=false;
        await FlushChanges(focus,true,playback);UpdateQueueLabel();
    }
    async Task<OriginalBackup> SaveOriginal(Asset file,PendingReview? pair){
        if(LockedFile(file.FileName)||pair!=null&&LockedFile(pair.Copy.Path))throw new IOException("This file is in the encoding queue.");
        var stored=new OriginalBackup(Guid.NewGuid(),FileSnapshot.Of(file),pair==null?null:pair.Copy with{Path=pair.FinalPath},DateTime.UtcNow){MagpieName=true};
        var info=db.Metadata.GetValueOrDefault(file.FileName)??file.Data;
        var snapshot=info.Copy();snapshot.Resume=info.Resume;
        // Commit the recovery location before changing a file so it survives a restart.
        db.Atomic(()=>{db.Put(stored.Storage,snapshot);db.RecordRecovery(stored);});
        cfg.Originals.Add(stored);
        try{await Task.Run(()=>stored.Store(pair));}
        catch{
            if(File.Exists(file.FileName)&&!File.Exists(stored.Storage)){
                db.Atomic(()=>{db.Forget(stored.Storage);db.ForgetRecovery(stored);});cfg.Originals.Remove(stored);
            }
            throw;
        }
        ChangedPath(file.FileName,true);
        if(pair!=null){cfg.Pending.Remove(pair);ChangedPath(pair.Copy.Path,true);ChangedPath(pair.FinalPath);}
        bool last=CI.Equals(cfg.Last,file.FileName);
        if(last)cfg.Last=pair?.FinalPath??"";
        db.Atomic(()=>{
            db.Forget(file.FileName);
            if(pair!=null){
                if(!CI.Equals(pair.Copy.Path,pair.FinalPath))db.Forget(pair.Copy.Path);
                db.Put(pair.FinalPath,info);
            }
            if(last||pair!=null)db.Save();
        });
        return stored;
    }
    async Task ReplaceReviewed(Window owner,Job job){
        if(busy||job.Review is not PendingReview pair)return;
        string target=pair.FinalPath;
        string message="Replace the original with this reviewed encode?\n\n"+pair.Original.Path+"\n→ "+target+
            "\n\nA recoverable .bak file stays beside the video. Manage original backups in Library tools to restore it or free the space.";
        if(MessageBox.Show(owner,message,"Replace original",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        StopForChange();
        try{
            await SaveOriginal(job.Source,pair);
            job.Output=target;job.Replaced=true;job.Review=null;job.Status="Replaced   ·   Original backed up";
        }finally{await FinishChange(target);}
    }
    async void DeleteMedia(List<Asset> files){
        if(busy||files.Count==0)return;
        if(files.Any(IsPending)){
            Alert("Wait for queued files or finish reviewing their encodes before deleting them.");return;
        }
        var dialog=new Sheet(this,files.Count==1?"Delete file?":$"Delete {files.Count:N0} files?",570);
        dialog.Text("The selected files will be renamed to recoverable .bak files in their current folders. To free the space, delete them permanently from Recently deleted.");
        if(scope=="dupes"&&lastScan!=null){
            var removing=files.Select(f=>f.FileName).ToHashSet(CI);
            int complete=lastScan.Groups.Count(g=>g.Members.All(m=>removing.Contains(m.FileName)));
            if(complete>0)dialog.Text($"Your selection includes every copy in {complete:N0} duplicate {(complete==1?"group":"groups")}. No copy from those groups will remain in the library.",true);
        }
        dialog.Text($"{files.Count:N0} selected    ·    {Util.Size(files.Sum(f=>f.Bytes))}",true);
        foreach(var file in files.Take(5))dialog.Text(file.FileName);
        if(files.Count>5)dialog.Text($"And {files.Count-5:N0} more selected files across all pages.");
        dialog.OK("Move to Recently deleted");
        // Only the single-file Viewer confirmation accepts Enter by default.
        bool viewing=!grid&&!multi&&files.Count==1&&CI.Equals(current?.FileName,files[0].FileName);
        var confirm=(Button)dialog.Foot.Children[1];
        confirm.IsDefault=viewing;
        if(viewing)dialog.Loaded+=(_,_)=>confirm.Focus();
        if(dialog.ShowDialog()!=true)return;
        StopForChange();IsEnabled=false;int count=0;var errors=new List<string>();
        try{
            foreach(var file in files){
                try{await SaveOriginal(file,null);count++;}catch(Exception ex){errors.Add(file.Name+" — "+ex.Message);}
                Note($"Moving {count+errors.Count:N0} / {files.Count:N0} to Recently deleted…");
            }
        }finally{IsEnabled=true;await FinishChange();}
        Note($"Moved {count:N0} to Recently deleted.");
        if(errors.Count>0)Alert($"{errors.Count} files could not be moved.\n"+string.Join("\n",errors.Take(5)));
    }
    async Task Recover(OriginalBackup entry,bool purge){
        if(LockedFile(entry.Source.Path)||entry.Replacement!=null&&LockedFile(entry.Replacement.Path))
            throw new IOException("Wait for the encoding queue to release this file.");
        var source=entry.Source.Path;
        string? aside=null;
        if(purge)await Task.Run(entry.Purge);
        else aside=await Task.Run(entry.Restore);
        db.Atomic(()=>{
            if(!purge){
                if(aside!=null&&db.Metadata.TryGetValue(source,out var currentInfo))db.Put(aside,currentInfo);
                db.Put(source,db.Metadata.GetValueOrDefault(entry.Storage)??new());
            }
            db.Forget(entry.Storage);db.ForgetRecovery(entry);
        });
        cfg.Originals.Remove(entry);
        if(!purge){ChangedPath(source);if(aside!=null)ChangedPath(aside);}
        foreach(var j in jobs.Where(j=>j.Replaced&&CI.Equals(j.Output,source)&&aside!=null)){
            j.Output=aside;j.Status="Original restored   ·   Copy kept";
        }
    }
    void ShowOriginals(Window owner,bool deleted=false){
        if(busy)return;
        var d=new Sheet(this,deleted?"Recently deleted":"Original backups",715){Owner=owner};
        var caption=d.Text("");
        var list=d.Add(new StackPanel());int part=0;
        List<OriginalBackup> records=[];
        const int pageSize=25;
        var previous=new Button{Content="Previous"};
        var next=new Button{Content="Next"};
        var pageLabel=Label("",12,"Muted");pageLabel.Margin=new(8,0,8,0);
        d.FootLeft.Children.Add(previous);d.FootLeft.Children.Add(pageLabel);d.FootLeft.Children.Add(next);
        var empty=new Button{Content=deleted?"Empty Recently deleted…":"Delete all original backups…"};
        d.Foot.Children.Insert(0,empty);
        previous.Click+=(_,_)=>ChangePage(-1);
        next.Click+=(_,_)=>ChangePage(1);
        empty.Click+=(_,_)=>Act(records,true);
        void ChangePage(int delta){
            part+=delta;Render();d.Scroll.ScrollToTop();
        }
        async void Act(List<OriginalBackup> records,bool purge){
            if(busy||records.Count==0)return;
            var summary=string.Join("\n",records.Take(4).Select(x=>x.Source.Path))+(records.Count>4?$"\n…and {records.Count-4:N0} more":"");
            var prompt=purge?$"Permanently delete {records.Count:N0} {(deleted?"deleted files":"original backups")} ({Util.Size(records.Sum(e=>e.Source.Bytes))})? This cannot be undone.":
                "Restore the original file? If a replacement has the same name it will be kept as a numbered copy.";
            if(MessageBox.Show(d,prompt+"\n\n"+summary,d.Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            d.IsEnabled=false;StopForChange();var errors=new List<string>();
            try{foreach(var rec in records)try{await Recover(rec,purge);}catch(Exception e){errors.Add(e.Message);}}
            finally{await FinishChange();d.IsEnabled=true;Render();}
            if(errors.Count>0)MessageBox.Show(d,string.Join("\n",errors.Take(5)),"Unable to complete every change");
        }
        d.Closing+=(_,e)=>{if(!d.IsEnabled)e.Cancel=true;};
        void Render(){
            list.Children.Clear();records=cfg.Originals.Where(r=>(r.Replacement==null)==deleted).Reverse().ToList();
            caption.Text=records.Count==0?"Nothing here.":$"{records.Count:N0} files    ·    {Util.Size(records.Sum(r=>r.Source.Bytes))} retained on disk";
            int pages=Math.Max(1,(records.Count+pageSize-1)/pageSize);
            part=Math.Clamp(part,0,pages-1);
            d.FootLeft.Visibility=Vis(pages>1);
            previous.IsEnabled=part>0;next.IsEnabled=part+1<pages;
            pageLabel.Text=$"{part+1:N0} of {pages:N0}";
            empty.Visibility=Vis(records.Count>1);
            foreach(var r in records.Skip(part*pageSize).Take(pageSize)){
                var line=new DockPanel{Margin=new(3,7,3,7)};var controls=Row();
                controls.Children.Add(Btn("Restore",()=>Act([r],false)));
                controls.Children.Add(Btn("Delete permanently…",()=>Act([r],true)));
                DockPanel.SetDock(controls,Dock.Right);line.Children.Add(controls);
                var panel=new StackPanel{Margin=new(0,0,8,0)};
                panel.Children.Add(Label(Path.GetFileName(r.Source.Path),14,"Ink",true));
                panel.Children.Add(Label(Util.Size(r.Source.Bytes)+"   ·   "+r.Created.ToLocalTime().ToString("g"),12,"Muted"));
                var p=Label(Path.GetDirectoryName(r.Source.Path)!,12,"Muted");p.TextWrapping=TextWrapping.Wrap;panel.Children.Add(p);
                panel.ToolTip=r.Storage;line.Children.Add(panel);list.Children.Add(line);
            }
        }
        Render();d.ShowDialog();
    }
}
