using System.Windows.Controls.Primitives;
using System.Windows.Threading;
namespace Magpie;

public partial class Shell {
    static async Task<BitmapSource> PreviewFrame(string path,long ms,bool small,CancellationToken token,int edge=GalleryLayout.StandardPreview){
        var temp=Path.Combine(Cache,Guid.NewGuid().ToString("N")+".png");
        try {
            await Engine.Still(path,ms,temp,small,token,edge:edge);
            token.ThrowIfCancellationRequested();
            return await Task.Run(()=>Pictures.Read(temp,small?edge:1600),token);
        }finally{try{File.Delete(temp);}catch{}}
    }
    static void HoverPreview(Button b,Image im,Asset a,CancellationToken viewToken,int edge){
        CancellationTokenSource? hover=null;
        b.MouseLeave+=(_,_)=>hover?.Cancel();
        b.MouseEnter+=async(_,_)=>{
            if(viewToken.IsCancellationRequested)return;
            hover?.Cancel();
            var session=CancellationTokenSource.CreateLinkedTokenSource(viewToken);
            hover=session;var token=session.Token;
            ImageSource? original=null;
            try{
                await Task.Delay(620,token);
                original=im.Source;
                var meta=await Engine.Probe(a.FileName,token);
                if(meta.Seconds<=0)return;
                foreach(var t in new[]{.12,.32,.52,.72,.9}){
                    var frame=await PreviewFrame(a.FileName,(long)(meta.Seconds*t*1000),true,token,edge);
                    token.ThrowIfCancellationRequested();im.Source=frame;await Task.Delay(490,token);
                }
            }catch{}finally{
                if(hover==session){if(original!=null)im.Source=original;hover=null;}
                session.Dispose();
            }
        };
    }
    void Compare(Window owner,Job job){
        if(job.Output is not string file||!File.Exists(file)||!File.Exists(job.Source.FileName)){
            if(job.Review!=null){
                if(MessageBox.Show(owner,"The original or copy is unavailable. Dismiss this review and leave all files in place?","Review unavailable",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)KeepBoth(job);
            }else MessageBox.Show(owner,"The original or copy is no longer at its saved location.");
            return;
        }
        ComparePair(owner,job.Source,Asset.Read(file),job);
    }
    void ComparePair(Window owner,Asset original,Asset other,Job? job=null){
        bool video=original.Movie||other.Movie||original.Ext=="gif"||other.Ext=="gif";
        var d=new Sheet(this,job==null?"Compare matches":job.Review!=null?"Review replacement":"Compare frames",(int)Math.Min(1100,SystemParameters.WorkArea.Width-60)){Owner=owner};
        var pair=d.Add(new UniformGrid{Columns=2});
        Image AddSide(Asset file,string title){
            var box=new StackPanel{Margin=new(5)};pair.Children.Add(box);
            box.Children.Add(Label(title+"   ·   "+Util.Size(file.Bytes),14,"Ink",true));
            var name=Label(file.Name,14);name.ToolTip=file.FileName;box.Children.Add(name);
            var folder=Label(file.Dir,12,"Muted");folder.ToolTip=file.FileName;box.Children.Add(folder);
            var im=new Image{Stretch=Stretch.Uniform};box.Children.Add(new Border{Background=Brushes.Black,Child=im,Height=Math.Min(400,d.Width*.315),Margin=new(0,9,0,0)});
            return im;
        }
        Image left=AddSide(original,job==null?"First file":"Original"),right=AddSide(other,job==null?"Selected file":"Encoded copy");
        var status=d.Text("Loading previews…");var slider=d.Add(new Slider{Minimum=0,Maximum=1,Value=.35,Margin=new(6,7,6,0),IsMoveToPointEnabled=true,Visibility=Vis(video)});
        Button? replace=null;
        if(job?.Review is PendingReview review){
            d.Text("After approval   ·   "+review.FinalPath,true);
            d.Text("A recovery backup will keep using "+Util.Size(original.Bytes)+" until you remove it in Library tools.");
            d.Foot.Children.Add(Btn("Keep both",()=>{KeepBoth(job);d.Close();}));
            replace=Btn("Replace original…",async()=>{
                if(!d.IsEnabled)return;
                d.IsEnabled=false;
                try{
                    await ReplaceReviewed(d,job);d.IsEnabled=true;
                    if(job.Replaced)d.Close();
                }catch(Exception ex){d.IsEnabled=true;MessageBox.Show(d,ex.Message,"Replacement could not finish");}
            },"","Primary");
            replace.IsEnabled=false;d.Foot.Children.Add(replace);d.Closing+=(_,e)=>{if(!d.IsEnabled)e.Cancel=true;};
        }
        var lifetime=new CancellationTokenSource();
        CancellationTokenSource? req=null;double length=0;
        async void ShowPair(){
            req?.Cancel();req=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var token=req.Token;
            if(replace!=null)replace.IsEnabled=false;
            try{
                if(!video){
                    var photos=await Task.WhenAll(Pictures.Load(original,false,token),Pictures.Load(other,false,token));
                    token.ThrowIfCancellationRequested();left.Source=photos[0];right.Source=photos[1];
                    status.Text=$"{photos[0].PixelWidth} × {photos[0].PixelHeight}   ·   {photos[1].PixelWidth} × {photos[1].PixelHeight}";return;
                }
                if(length==0)length=(await Engine.Probe(other.FileName,token)).Seconds;
                var stamp=(long)(Math.Max(0,length-.2)*slider.Value*1000);
                status.Text="Loading "+Clock(stamp)+"…";
                await Task.Delay(160,token);
                var images=await Task.WhenAll(PreviewFrame(original.FileName,stamp+(long)((job?.Plan.Start??0)*1000),false,token),PreviewFrame(other.FileName,stamp,false,token));
                token.ThrowIfCancellationRequested();left.Source=images[0];right.Source=images[1];
                status.Text=Clock(stamp)+" / "+Clock((long)(length*1000))+"    ·    Drag to compare another moment.";
                if(replace!=null)replace.IsEnabled=true;
            }catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)status.Text=ex.Message;}
        }
        slider.ValueChanged+=(_,_)=>ShowPair();d.Loaded+=(_,_)=>ShowPair();d.Closed+=(_,_)=>lifetime.Cancel();d.ShowDialog();
    }
}
