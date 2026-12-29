#if SELFTEST
namespace Magpie;
public partial class Shell {
    public async Task Verify(string test){
        void log(string text)=>File.AppendAllText(Path.Combine(test,"results.txt"),text+Environment.NewLine);
        void check(bool ok,string task){if(!ok)throw new Exception("Failed "+task);log("OK "+task);}
        void Shot(string name){
            UpdateLayout();var host=(FrameworkElement)Content;
            var bmp=new RenderTargetBitmap((int)host.ActualWidth,(int)host.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(host);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using var stream=File.Create(Path.Combine(test,name+".png"));enc.Save(stream);
        }
        try{
            GifChecks.Verify(check);
            WebpChecks.Verify(check);
            await WebpChecks.VerifyFile(test,check);
            cfg.Watch=false;cfg.Autoplay=true;cfg.Volume=0;
            if(Environment.GetCommandLineArgs().Contains("--interface")){
                await VerifyBrowser(test,check,Shot);log("PASSED");Close();return;
            }
            log("ffmpeg "+Engine.Tools);await Task.Delay(220);Shot("blank");
            string folder=Path.Combine(test,"in");
            var remote=Environment.GetEnvironmentVariable("MAGPIE_UNC_TEST");
            if(!string.IsNullOrEmpty(remote)){
                var data=new DataObject(DataFormats.FileDrop,new[]{remote+@"\"});
                check(FolderImport.Effect(data,DragDropEffects.Link)==DragDropEffects.Link,"link-only drops supported");
                check(FolderImport.Effect(data,DragDropEffects.Move)==DragDropEffects.None,"never request a source move");
                var url=new DataObject("UniformResourceLocatorW",new MemoryStream(System.Text.Encoding.Unicode.GetBytes(new Uri(remote).AbsoluteUri+"\0")));
                check(CI.Equals(FolderImport.Normalize(FolderImport.Paths(url).Single()),remote),"file URI with spaces");
                var text=new DataObject(DataFormats.UnicodeText,"\""+remote+"\"");
                check(CI.Equals(FolderImport.Normalize(FolderImport.Paths(text).Single()),remote),"quoted UNC address");
                check(FolderImport.Normalize(@"Z:\Media\Trip\")==@"Z:\Media\Trip","mapped drive syntax");
                check(FolderImport.Normalize(@"\\example\photos\")==@"\\example\photos","UNC share root");
                var shortcut=Path.Combine(test,"Network folder.lnk");
                if(File.Exists(shortcut))check(CI.Equals((await Task.Run(()=>FolderImport.Resolve(shortcut))).Path,remote),"network shortcut target");
                await ImportPaths([Path.Combine(remote,"missing")]);
                check(cfg.Roots.Count==0&&WelcomeTitle.Text.Contains("Couldn’t"),"missing network path reported and not saved");Shot("missing");
                cfg.Watch=true;
                await DropOnWelcome(data);
                check(cfg.Roots.Count==1&&CI.Equals(cfg.Roots[0],remote)&&library.Count==5,"network drop on welcome text");
                await ImportPaths([remote]);check(cfg.Roots.Count==1,"duplicate path ignored");
                await Task.Delay(450);check(Photo.Source!=null,"load image over SMB");
                Browse("dir:"+Path.Combine(remote,"Places"));
                check(view.Count==3,"network subfolders");
                Browse("all");
                var movie=library.Single(a=>a.Ext=="webm");
                ChooseItem(view.IndexOf(movie));
                for(int i=0;i<45&&(player?.State!=3||player.Time==0);i++)await Task.Delay(100);
                check(player?.State==3&&player.Time>0,"network WebM playback");
                check((await PreviewFrame(movie.FileName,1000,true,life.Token)).PixelWidth>0,"network WebM thumbnail");
                cfg.Watch=false;cfg.Roots.Clear();await Rescan();Shot("reset");
            }
            await DropOnWelcome(new DataObject(DataFormats.FileDrop,new[]{folder}));await Task.Delay(700);
            async Task DropOnWelcome(DataObject payload){
                var ctor=typeof(DragEventArgs).GetConstructors(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Single(x=>x.GetParameters().Length==5);
                foreach(var ev in new[]{DragDrop.PreviewDragEnterEvent,DragDrop.PreviewDragOverEvent,DragDrop.PreviewDropEvent}){
                    var e=(DragEventArgs)ctor.Invoke([payload,DragDropKeyStates.LeftMouseButton,DragDropEffects.Copy|DragDropEffects.Link,WelcomeText,new Point(10,10)]);
                    e.RoutedEvent=ev;WelcomeText.RaiseEvent(e);
                    check(e.Handled&&e.Effects==DragDropEffects.Link,"accepted "+ev.Name);
                }
                for(int i=0;i<180&&library.Count==0;i++)await Task.Delay(100);
                if(library.Count==0)throw new Exception(Status.Text+" "+WelcomeText.Text);
            }
            check(library.Count==5&&view.Count==5,"recursive scan");
            check(Photo.Source!=null,"image decoding");
            var item=view[0];ApplyTags([item],["Summer","Trip"],false);Favorite();await Task.Delay(250);Shot("viewer");
            using(var db2=new Library())check(db2.Metadata[item.FileName].Tags.Count==2&&db2.Metadata[item.FileName].Favorite,"SQLite save/reopen");
            Browse("tag:Trip");check(view.Count==1,"tag filter");
            Browse("all");FindBox.Text="Summer .png";await Task.Delay(320);check(view.Count==1,"search");
            Browse("all");SetLayout(true,true);selected.UnionWith(view.Select(a=>a.FileName));DrawGrid();await Task.Delay(550);Shot("grid");
            var rules=new ScanRules([],[],null,true,"All types",0,long.MaxValue,new(CI),false);
            var report=await DuplicateScanner.Scan(library,rules,"Test folder",null,life.Token);
            check(report.Groups.Count==1&&report.Extras==1&&report.Reviewable.Count==2,"exact duplicate group");
            string destination=Path.Combine(folder,"Places","Sea");
            string moved=Path.Combine(destination,item.Name);
            var move=new FolderMove(item,view,selected,false);
            await MoveToFolder(move,destination);
            check(cfg.Roots.SequenceEqual([folder])&&cfg.RecentFolders.First()==destination,"drop adds a recent shortcut only");
            RecentMode.IsChecked=true;UpdateLayout();
            var recentRow=Nav.Children.OfType<Button>().Single(b=>Equals(b.Tag,"dir:"+destination));
            var point=recentRow.TranslatePoint(new Point(recentRow.ActualWidth/2,recentRow.ActualHeight/2),NavScroll);
            check(FolderAt(point)==recentRow,"Recents rows accept folder drops");
            FolderMode.IsChecked=true;
            check(File.Exists(moved)&&db.Metadata[moved].Favorite,"move with tags");
            await TransferFiles([library.First(x=>x.FileName==moved)],[item.FileName],false,true);
            check(File.Exists(item.FileName)&&db.Metadata[item.FileName].Tags.Count==2,"reverse move");
            SetLayout(false,false);
            foreach(var v in library.Where(a=>a.Movie).ToArray()){
                ChooseItem(view.IndexOf(v));await Task.Delay(1400);
                log($"{v.Name} player {player?.State} len {player?.Length} pos {player?.Time} error {MediaError.Text}");
                check(player?.Length>500&&player.State==3&&player.Time>0,"play "+v.Ext);
                TogglePlay();await Task.Delay(300);check(player?.State==4,"pause");player!.Time=1650;await Task.Delay(190);check(player.Time>1000,"seek");
            }
            var mp4=library.First(a=>a.Ext=="mp4");var webm=library.First(a=>a.Ext=="webm");
            cfg.Autoplay=false;ChooseItem(view.IndexOf(mp4),true);
            await Task.Delay(1250);log("start paused state "+player?.State+" "+MediaError.Text);
            check(player?.State==4,"autoplay disabled");TogglePlay();await Task.Delay(350);check(player?.State==3,"resume playback");
            await DialogCheck("automatic",()=>Compress([mp4]));
            await DialogCheck("manual",()=>Compress([mp4]),true);
            ChooseItem(0);
            string outDir=Path.Combine(test,"encoded");
            var auto=new Recipe(Folder:outDir);
            jobs.Add(new(mp4,auto));jobs.Add(new(webm,new Recipe(false,"H.264","MP4",22,120,24,"Compress",Folder:outDir)));
            await Drain();
            foreach(var j in jobs){log("encode "+j.Status);check(j.Output!=null&&File.Exists(j.Output),j.Plan.Codec+" encode and verify");}
            await DialogCheck("compare",()=>Compare(this,jobs[0]));
            check((await PreviewFrame(webm.FileName,1000,true,life.Token)).PixelWidth>0,"hover preview");
            using(var canceled=new CancellationTokenSource()){
                try{
                    await Engine.Encode(mp4,auto with{Auto=false,Codec="H.264",Format="MP4"},(_,msg)=>{if(msg.StartsWith("Encoding"))canceled.Cancel();},canceled.Token);
                    throw new Exception("Cancel was ignored");
                }catch(OperationCanceledException){check(!Directory.EnumerateFiles(outDir,FilePrefix+"*").Any(),"cancel and clean temporary output");}
            }
            var skipped=await Engine.Encode(Asset.Read(jobs.First().Output!),auto with {Minimum=95},(_,_)=>{},life.Token);
            check(skipped.Output==null,"skip small savings");
            var cut=await Engine.Encode(mp4,new Recipe(false,"VP9","WebM",32,0,0,"Remove",Folder:outDir,Start:1,End:2),(_,_)=>{},life.Token);
            check(cut.Output!=null,"WebM clip");
            Width=950;Height=680;cfg.Dark=true;SetTheme();await Task.Delay(150);Shot("dark");
            await DialogCheck("preferences",Preferences);await DialogCheck("jobs",ShowQueue);
            log("PASSED");Close();
            async Task DialogCheck(string name,Action open,bool manual=false){
                var inspect=Task.Run(async()=>{
                    await Task.Delay(name=="compare"?1350:400);
                    await Dispatcher.InvokeAsync(()=>{
                        if(OwnedWindows.Count==0)throw new Exception("Missing dialog "+name);
                        var w=OwnedWindows[0];
                        if(name=="preferences"&&w.Content is PreferencesPanel prefs){
                            var original=cfg.Name;prefs.AppName.Text="Unsaved";
                            var testCfg=new Options();
                            prefs.SlideDelay.Text="999";
                            check(!prefs.TrySave(testCfg)&&prefs.SectionTitle.Text=="Playback"&&testCfg.Name==Options.DefaultName,"settings reject invalid edits without partial saves");
                            prefs.SlideDelay.Text="20";prefs.Codec.SelectedIndex=1;
                            var shortcuts=prefs.TagSlots.Children.Cast<DockPanel>().Select(r=>(TextBox)r.Children[1]).ToArray();
                            shortcuts[5].Text="Trip";
                            check(prefs.TrySave(testCfg)&&testCfg.Quick[5]=="Trip"&&testCfg.SlideSeconds==20&&testCfg.AutoAv1,"settings save across sections");
                            check(cfg.Name==original,"unsaved preferences stay local");
                            ((RadioButton)prefs.CategoryList.Children[0]).IsChecked=true;
                        }
                        if(manual&&w is Sheet d){
                            var form=d.Panel.Children.OfType<EncodeOptions>().Single();
                            form.Manual.IsChecked=true;
                            var codecs=((StackPanel)form.Advanced.Children[0]).Children.OfType<ComboBox>().Single();
                            codecs.SelectedIndex=2;form.Hardware.SelectedIndex=2;
                            check(form.Plan("",0,0) is {Auto:false,Codec:"AV1",Hardware:"nvenc",Format:"MKV"},"Manual AV1 enables NVENC");
                            codecs.SelectedIndex=3;
                            check(form.Plan("",0,0) is {Codec:"VP9",Hardware:"CPU",Format:"MKV"},"VP9 switch resets encoder and keeps MKV");
                            codecs.SelectedIndex=0;
                        }
                        w.UpdateLayout();
                        var el=(FrameworkElement)w.Content;
                        var bmp=new RenderTargetBitmap((int)el.ActualWidth+50,(int)el.ActualHeight+40,96,96,PixelFormats.Pbgra32);
                        bmp.Render(el);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using var stream=File.Create(Path.Combine(test,name+".png"));enc.Save(stream);
                        w.Close();
                    });
                });
                open();await inspect;
            }
        }catch(Exception ex){File.WriteAllText(Path.Combine(test,"error.txt"),ex.ToString());Environment.Exit(1);}
    }
}
#endif
