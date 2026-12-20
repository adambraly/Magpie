using System.Windows.Threading;
namespace Magpie;

public partial class Shell {
    GifClock? gif;
    void SeekCurrent(){
        if(gif!=null)gif.Seek(Seek.Value);
        else if(IsFilm&&player?.Active==true)player.Time=(long)Seek.Value;
    }
    void GifControls(){
        if(gif==null)return;
        double position=gif.Position;
        if(!seeking){
            adjusting=true;Seek.Maximum=gif.Duration;Seek.Value=position;adjusting=false;
        }
        times.Text=$"{Seek.Value/1000:0.0} / {gif.Duration/1000d:0.0} s";
        if(!Equals(play.Tag,gif.Playing)){
            play.Content=Glyph(gif.Playing?"\uE769":"\uE768","OnPrimary");play.Tag=gif.Playing;
        }
        MarkActive(loop,gif.Repeat);
    }
    Task ShowGif(Asset file,CancellationToken token)=>Task.Factory.StartNew(()=>{
        using var stream=new FileStream(file.FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        // Read normal-sized network GIFs once. Larger files use WIC's on-demand stream.
        using var compressed=stream.Length<=96L*1024*1024?new MemoryStream((int)stream.Length):null;
        if(compressed!=null){
            stream.CopyToAsync(compressed,token).GetAwaiter().GetResult();
            compressed.Position=0;stream.Close();
        }
        var clip=new GifAnimation((Stream?)compressed??stream,token);
        using var changed=new AutoResetEvent(false);
        using var registration=token.Register(()=>changed.Set());
        var clock=new GifClock(clip,()=>changed.Set());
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
                    bitmap=new WriteableBitmap(clip.Width,clip.Height,96,96,PixelFormats.Pbgra32,null);
                    Photo.Source=bitmap;MediaError.Text="";slideStart=DateTime.UtcNow;
                    PathLabel.Text+=$"   ·   {clip.Width} × {clip.Height}";
                    if(clip.Count>1){gif=clock;DrawControls();clock.Toggle();GifControls();}
                }
                bitmap.WritePixels(new(0,0,clip.Width,clip.Height),pixels,clip.Width*4,0);
            },DispatcherPriority.Render,token);
            if(clip.Count==1)break;
            displayed=index;
        }
    },token,TaskCreationOptions.LongRunning,TaskScheduler.Default);
}
