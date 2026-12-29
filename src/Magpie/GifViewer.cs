using System.Windows.Threading;
namespace Magpie;

public partial class Shell {
    AnimationClock? animation;
    void SeekCurrent(){
        if(animation!=null)animation.Seek(Seek.Value);
        else if(IsFilm&&player?.Active==true)player.Time=(long)Seek.Value;
    }
    void AnimationControls(){
        if(animation==null)return;
        double position=animation.Position;
        if(!seeking){
            adjusting=true;Seek.Maximum=animation.Duration;Seek.Value=position;adjusting=false;
        }
        times.Text=$"{Seek.Value/1000:0.0} / {animation.Duration/1000d:0.0} s";
        if(!Equals(play.Tag,animation.Playing)){
            play.Content=Glyph(animation.Playing?"\uE769":"\uE768","OnPrimary");play.Tag=animation.Playing;
        }
        MarkActive(loop,animation.Repeat);
    }
    Task ShowAnimation(Asset file,CancellationToken token)=>Task.Factory.StartNew(()=>{
        if(file.Ext=="webp"){
            using var webp=WebpAnimation.Open(file.FileName,token);
            PlayAnimation(webp,token);
            return;
        }
        using var stream=new FileStream(file.FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        // Read normal-sized network GIFs once. Larger files use WIC's on-demand stream.
        using var compressed=stream.Length<=96L*1024*1024?new MemoryStream((int)stream.Length):null;
        if(compressed!=null){
            stream.CopyToAsync(compressed,token).GetAwaiter().GetResult();
            compressed.Position=0;stream.Close();
        }
        using var clip=new GifAnimation((Stream?)compressed??stream,token);
        PlayAnimation(clip,token);
    },token,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    void PlayAnimation(ImageAnimation clip,CancellationToken token){
        using var changed=new AutoResetEvent(false);
        using var registration=token.Register(()=>changed.Set());
        var clock=new AnimationClock(clip,()=>changed.Set());
        WriteableBitmap? bitmap=null;
        int displayed=-1;
        while(true){
            token.ThrowIfCancellationRequested();
            int index=0,wait=0;
            if(displayed>=0){
                Dispatcher.Invoke(()=>{(index,wait)=clock.Next();},DispatcherPriority.Normal,token);
                if(displayed==index){changed.WaitOne(wait);continue;}
            }
            var pixels=clip.Compose(index,token);
            Dispatcher.Invoke(()=>{
                if(token.IsCancellationRequested)return;
                if(bitmap==null){
                    bitmap=new WriteableBitmap(clip.Width,clip.Height,96,96,clip.Format,null);
                    Photo.Source=bitmap;MediaError.Text="";slideStart=DateTime.UtcNow;
                    PathLabel.Text+=$"   ·   {clip.Width} × {clip.Height}";
                    if(clip.Count>1){animation=clock;DrawControls();clock.Toggle();AnimationControls();}
                }
                bitmap.WritePixels(new(0,0,clip.Width,clip.Height),pixels,clip.Width*4,0);
            },DispatcherPriority.Render,token);
            if(clip.Count==1)break;
            displayed=index;
        }
    }
}
