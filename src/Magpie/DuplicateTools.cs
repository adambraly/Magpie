using System.Windows.Threading;
using Microsoft.Win32;

namespace Magpie;
public partial class Shell {
    ScanReport? lastScan;
    CancellationTokenSource? scanning;
    Sheet? progressWindow;
    void DetectDuplicates(){
        if(progressWindow!=null){progressWindow.Show();progressWindow.Activate();return;}
        if(scanning!=null)return;
        if(library.Count==0){Alert("Add a folder with photos or videos before starting a scan.");return;}
        var d=new Sheet(this,"Find exact duplicates",645);
        var libraryFiles=library.ToList();var currentResults=view.ToList();
        var options=new[]{"Entire library","Current results · all pages","Chosen folders"};
        List<string> chosen=groupFolder(),excluded=[];
        List<string> groupFolder()=>scope.StartsWith("dir:")?[scope[4..]]:[];
        string? reference=null;
        d.Section("Scan location",true);
        var where=d.PickOne("Search in",options);
        var paths=d.Add(new StackPanel());
        var recursive=d.Check("Include subfolders",true);
        var scopeHint=d.Text("");
        d.Section("Folder rules");
        var rulesPanel=d.Add(new StackPanel());
        void PickFolders(List<string> target,string title){
            var picker=new OpenFolderDialog{Title=title,Multiselect=true};
            if(picker.ShowDialog(d)!=true)return;
            foreach(var path in picker.FolderNames){
                var norm=FolderImport.Normalize(path);
                if(!target.Contains(norm,CI))target.Add(norm);
            }
            Folders();
        }
        void Folders(){
            paths.Children.Clear();rulesPanel.Children.Clear();
            void PathRow(StackPanel place,string prefix,string path,Action remove){
                DockPanel line=new(){Margin=new(4,1,3,1)};
                var clear=IconBtn("\uE711","Remove "+prefix.ToLowerInvariant(),()=>{remove();Folders();});
                DockPanel.SetDock(clear,Dock.Right);line.Children.Add(clear);
                var txt=Label(prefix+"   ·   "+path,13);txt.ToolTip=path;line.Children.Add(txt);place.Children.Add(line);
            }
            foreach(var p in chosen)PathRow(paths,"Include",p,()=>chosen.Remove(p));
            paths.Children.Add(Btn("Choose folders…",()=>PickFolders(chosen,"Include indexed folders"),"\uE710"));
            foreach(var p in excluded)PathRow(rulesPanel,"Exclude",p,()=>excluded.Remove(p));
            if(reference!=null)PathRow(rulesPanel,"Reference",reference,()=>reference=null);
            var row=Row();
            row.Children.Add(Btn("Exclude folders…",()=>PickFolders(excluded,"Exclude these folders and their subfolders")));
            row.Children.Add(Btn(reference==null?"Set reference folder…":"Change reference…",()=>{
                var picker=new OpenFolderDialog{Title="Choose a reference folder inside this scan"};
                if(picker.ShowDialog(d)==true){reference=FolderImport.Normalize(picker.FolderName);Folders();}
            }));
            rulesPanel.Children.Add(row);
            Schedule();
        }
        var refHint=d.Text("A reference folder limits results to matches between that folder and the rest of the scan. Reference files stay out of the review grid.");
        d.Section("File filters");
        var fields=d.Add(new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new(0,7,0,0)});
        T Field<T>(string name,T element)where T:FrameworkElement{
            StackPanel cell=new(){Margin=new(3,1,3,5)};fields.Children.Add(cell);
            var caption=Label(name,12,"Muted",true);caption.Margin=new(3,1,0,5);
            cell.Children.Add(caption);element.Margin=new(2);cell.Children.Add(element);return element;
        }
        var mediaType=Field("Media",new ComboBox{ItemsSource=new[]{"All types","Photos","Videos"},SelectedIndex=0});
        var min=Field("Minimum MB",new TextBox{Text="0",MaxLength=12});
        var max=Field("Maximum MB (optional)",new TextBox{MaxLength=12});
        var ext=d.Input("File extensions (optional)");ext.ToolTip="For example, jpg, png, webm";
        var cross=d.Check("Only show matches in different folders");
        var summary=d.Text("Calculating scope…",true);summary.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
        d.Text("Checks size and short samples, then verifies full SHA-256 hashes. No files are moved or deleted.");
        var go=Btn("Start scan",()=>d.DialogResult=true,"","Primary");go.IsEnabled=false;
        d.Foot.Children.Add(go);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
        int version=0;bool closed=false;
        ScanRules? finalRules=null;List<Asset>? files=null;string description="";
        static bool Amount(string text,long fallback,out long result){
            result=fallback;if(string.IsNullOrWhiteSpace(text))return true;
            if(!decimal.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out var n)||n<0||n>long.MaxValue/1048576)return false;
            result=(long)(n*1048576);return true;
        }
        void Schedule(){
            version++;go.IsEnabled=false;summary.Text="Calculating scope…";
            paths.Visibility=Vis(where.SelectedIndex==2);recursive.Visibility=Vis(where.SelectedIndex!=1);
            scopeHint.Text=where.SelectedIndex switch{
                1=>"Uses the current filters, including the browser’s subfolder setting.",
                2=>"Only media already indexed in the chosen folders is included.",
                _=>$"{cfg.Roots.Count:N0} library {(cfg.Roots.Count==1?"folder":"folders")}. Browser search and filters do not apply."};
            refHint.Visibility=Vis(reference!=null);
            timer.Stop();timer.Start();
        }
        async Task Count(){
            timer.Stop();var id=version;
            if(where.SelectedIndex==2&&chosen.Count==0){summary.Text="Choose at least one indexed folder.";return;}
            if(!Amount(min.Text,0,out var low)||!Amount(max.Text,long.MaxValue,out var high)||low>high){
                summary.Text="Enter valid sizes with the minimum at or below the maximum.";return;
            }
            var extensions=ext.Text.Split([',',';',' '],StringSplitOptions.RemoveEmptyEntries).Select(s=>s.TrimStart('*','.')).Where(x=>x.Length>0).ToHashSet(CI);
            var rules=new ScanRules(where.SelectedIndex switch{2=>[..chosen],1=>[],_=>[..cfg.Roots]},[..excluded],reference,
                recursive.IsChecked==true,mediaType.SelectedItem as string??"All types",low,high,extensions,cross.IsChecked==true);
            var source=where.SelectedIndex==1?currentResults:libraryFiles;
            var (count,bytes,refs)=await Task.Run(()=>{
                int n=0,r=0;long length=0;
                foreach(var file in source){
                    if(!rules.Includes(file))continue;
                    n++;length+=file.Bytes;if(rules.ReferenceFile(file))r++;
                }
                return(n,length,r);
            });
            if(closed||id!=version)return;
            if(reference!=null&&(refs==0||refs==count)){summary.Text="Include files both inside and outside your reference folder.";return;}
            summary.Text=$"{count:N0} files in scope   ·   {Util.Size(bytes)}"+(refs==0?"":$"   ·   {refs:N0} reference files");
            if(count<2){summary.Text+="   ·   At least two files required";return;}
            finalRules=rules;files=source;description=options[where.SelectedIndex];go.IsEnabled=true;
        }
        timer.Tick+=async(_,_)=>await Count();
        d.Closed+=(_,_)=>{closed=true;timer.Stop();};
        where.SelectionChanged+=(_,_)=>Schedule();mediaType.SelectionChanged+=(_,_)=>Schedule();
        foreach(var box in new[]{min,max,ext})box.TextChanged+=(_,_)=>Schedule();
        recursive.Click+=(_,_)=>Schedule();cross.Click+=(_,_)=>Schedule();Folders();
        if(d.ShowDialog()==true&&finalRules!=null&&files!=null)_=StartScan(files,finalRules,description);
    }
    async Task StartScan(List<Asset> files,ScanRules rules,string description){
        if(scanning!=null||closing)return;
        using var source=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        scanning=source;
        var d=new Sheet(this,"Scanning for duplicates",525);progressWindow=d;
        var stage=d.Text("Grouping by size…",true);
        var bar=d.Add(new ProgressBar{Height=7,Maximum=1,Foreground=BrushOf("#1C9D85"),Margin=new(3,8,3,8)});
        var item=d.Text("");item.TextWrapping=TextWrapping.NoWrap;
        var hide=(Button)d.Foot.Children[0];hide.Content="Hide";
        var cancel=Btn("Cancel scan",()=>{source.Cancel();stage.Text="Canceling…";});
        d.Foot.Children.Add(cancel);
        d.Closing+=(_,e)=>{if(!closing&&scanning==source){e.Cancel=true;d.Hide();}};
        d.Show();
        var updates=new Progress<ScanProgress>(p=>{
            if(closing||scanning!=source||source.IsCancellationRequested)return;
            stage.Text=$"{p.Stage}   ·   {p.Count:N0} of {p.Total:N0}";bar.Value=p.Fraction;item.Text=p.Path;
            Note("Duplicate scan   ·   "+stage.Text+"    ·    Find duplicates to reopen");
        });
        bool show=false;
        try{
            var report=await Task.Run(()=>DuplicateScanner.Scan(files,rules,description,updates,source.Token),source.Token);
            if(closing||source.IsCancellationRequested)return;
            lastScan=report;duplicates=report.Reviewable;
            if(scope=="dupes")Filter();
            DrawNav();Note($"{report.Extras:N0} extra copies   ·   {report.Skipped:N0} skipped");
            show=d.IsVisible;
        }catch(OperationCanceledException){if(!closing)Note("Duplicate scan canceled. Previous results kept.");}
        catch(Exception ex){if(!closing)Alert("Duplicate scan failed. "+ex.Message);}
        finally{progressWindow=null;scanning=null;if(!closing)d.Close();}
        if(show&&lastScan!=null)ReviewDuplicates(lastScan);
    }
    void ReviewDuplicates(ScanReport report){
        if(report.Groups.Count==0){
            var d=new Sheet(this,"No identical copies found",510);
            d.Text($"{report.InScope:N0} in scope   ·   {report.Hashed:N0} fully hashed   ·   {report.Skipped:N0} skipped");
            if(report.Skipped>0)d.Text(string.Join("\n",report.Errors.Take(6)));
            d.Foot.Children.Add(Btn("New scan…",()=>{d.Close();DetectDuplicates();},"","Primary"));d.ShowDialog();return;
        }
        new DuplicateReview(this,report).ShowDialog();
    }
    internal void ScanAgain()=>DetectDuplicates();
    internal void RevealDuplicate(Asset a)=>Explore(a.FileName);
    internal void PairPreview(Window owner,Asset first,Asset second)=>ComparePair(owner,first,second);
    internal void OpenDuplicateGrid(MatchSet match){
        RememberFolder();
        duplicates=match.Members.Skip(match.ReferenceCount).Select(x=>x.FileName).ToHashSet(CI);
        hold=true;Sort.SelectedIndex=3;hold=false;grid=true;multi=false;gridAnchor=null;Browse("dupes",true);
    }
    internal string? SelectionInput(Window window,string title,string hint,string value){
        var d=new Sheet(this,title,475){Owner=window};
        d.Text(hint);var field=d.Input("",value,512);d.OK("Select",()=>field.Text.Trim().Length>0);
        d.Loaded+=(_,_)=>{field.Focus();field.SelectAll();};
        return d.ShowDialog()==true?field.Text.Trim():null;
    }
    internal bool ConfirmRemoval(Window window,List<RemovalSet> plans){
        if(busy||scanning!=null){MessageBox.Show(window,"Wait for the current file operation or scan to finish first.");return false;}
        var files=plans.SelectMany(p=>p.Chosen).ToList();
        var d=new Sheet(this,$"Delete {files.Count:N0} {(files.Count==1?"copy":"copies")}?",600){Owner=window};
        d.Text($"{Util.Size(files.Sum(f=>f.Bytes))} selected. One or more copies of each file will stay in place.",true);
        d.Text("These copies will move to Recently deleted. They can be restored there. To free disk space, you must empty them there separately.");
        foreach(var file in files.Take(5))d.Text(file.FileName);
        if(files.Count>5)d.Text($"Plus {files.Count-5:N0} more checked files.");
        d.OK("Move to Recently deleted");((Button)d.Foot.Children[1]).IsDefault=false;
        return d.ShowDialog()==true;
    }
    internal async Task<RemovalResult> RemoveDuplicates(ScanReport report,List<RemovalSet> plans,Action<int,int> progress){
        if(busy||scanning!=null)throw new IOException("Please wait for file operations to finish.");
        HashSet<string> removed=new(CI);List<string> issues=[];int n=0,total=plans.Sum(x=>x.Chosen.Count);
        try{
            StopForChange();
            foreach(var plan in plans){
                // Hold a confirmed survivor open while renaming its duplicates. This
                // prevents two network aliases of one file from leaving no copy.
                try{
                    using var keeper=await Task.Run(plan.OpenSurvivor);
                    foreach(var a in plan.Chosen){
                        if(n%8==0)progress(n+1,total);n++;
                        try{
                            if(IsPending(a))throw new IOException("Encoding or review is pending.");
                            await SaveOriginal(a,null);removed.Add(a.FileName);
                        }catch(Exception e){issues.Add(a.Name+"   ·   "+e.Message);}
                    }
                }catch(Exception e){issues.Add(plan.Match.Members[0].Name+"   ·   "+e.Message);n+=plan.Chosen.Count;}
            }
            lastScan=CopySelection.Remaining(report,removed);
            duplicates=lastScan.Reviewable;
            return new(lastScan,removed,issues);
        }finally{await FinishChange();}
    }
}
