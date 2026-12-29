namespace Magpie;

// Decode frame patches on one worker. WIC supplies uncomposited GIF frames, offsets
// and disposal instructions. Cache small patches, not a full canvas per frame.
internal sealed class GifAnimation:ImageAnimation {
    sealed record Patch(BitmapFrame Source,int X,int Y,int Disposal,int End,int Background){
        internal int[]? Saved;
    }
    readonly Patch[] frames;
    readonly int[] canvas;
    int[]? restore;
    int[] scratch=[];
    int current=-1;
    long cached;
    internal override int Width {get;}
    internal override int Height {get;}
    internal override int Count=>frames.Length;
    internal override int End(int index)=>frames[index].End;
    static int Query(BitmapMetadata? metadata,string name,int fallback=0){
        try{return metadata?.GetQuery(name) is object value?Convert.ToInt32(value):fallback;}
        catch(Exception ex)when(ex is NotSupportedException or ArgumentException or COMException){return fallback;}
    }
    internal GifAnimation(Stream input,CancellationToken ct){
        var decoder=new GifBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
        var meta=decoder.Metadata as BitmapMetadata;
        Width=Query(meta,"/logscrdesc/Width",decoder.Frames[0].PixelWidth);
        Height=Query(meta,"/logscrdesc/Height",decoder.Frames[0].PixelHeight);
        if(Width<1||Height<1||(long)Width*Height>40_000_000)throw new IOException("This GIF canvas is too large.");
        int background=0;
        int bg=Query(meta,"/logscrdesc/BackgroundColorIndex",-1);
        if(bg>=0&&decoder.Palette?.Colors is { } palette&&bg<palette.Count){
            var c=palette[bg];background=unchecked((int)0xff000000)|(c.R<<16)|(c.G<<8)|c.B;
        }
        frames=new Patch[decoder.Frames.Count];
        int elapsed=0;
        for(int i=0;i<Count;i++){
            ct.ThrowIfCancellationRequested();
            var frame=decoder.Frames[i];var m=frame.Metadata as BitmapMetadata;
            int x=Query(m,"/imgdesc/Left"),y=Query(m,"/imgdesc/Top");
            int delay=Query(m,"/grctlext/Delay");
            elapsed=checked(elapsed+(delay>0?delay*10:100));
            if(x<0||y<0||frame.PixelWidth>Width-x||frame.PixelHeight>Height-y)
                throw new IOException("GIF frame lies outside the image canvas.");
            frames[i]=new(frame,x,y,Query(m,"/grctlext/Disposal"),elapsed,
                Query(m,"/grctlext/TransparencyFlag")!=0?0:background);
        }
        canvas=new int[checked(Width*Height)];
    }
    int[] Pixels(Patch frame){
        if(frame.Saved!=null)return frame.Saved;
        var b=frame.Source;int n=b.PixelWidth*b.PixelHeight;
        bool keep=cached+n*4L<=64L*1024*1024;
        if(!keep&&scratch.Length<n)scratch=new int[n];
        var pixels=keep?new int[n]:scratch;
        var converted=new FormatConvertedBitmap(b,PixelFormats.Pbgra32,null,0);
        converted.CopyPixels(pixels,b.PixelWidth*4,0);
        if(keep){cached+=n*4L;frame.Saved=pixels;}
        return pixels;
    }
    internal override int[] Compose(int index,CancellationToken ct){
        if(index<current)current=-1;
        while(current<index){
            ct.ThrowIfCancellationRequested();
            if(current<0)Array.Fill(canvas,frames[0].Background);
            else {
                var prior=frames[current];
                if(prior.Disposal==2){
                    for(int row=0;row<prior.Source.PixelHeight;row++)
                        Array.Fill(canvas,prior.Background,(prior.Y+row)*Width+prior.X,prior.Source.PixelWidth);
                }else if(prior.Disposal==3&&restore!=null)Array.Copy(restore,canvas,canvas.Length);
            }
            var patch=frames[++current];
            if(patch.Disposal==3){
                restore??=new int[canvas.Length];Array.Copy(canvas,restore,canvas.Length);
            }
            int width=patch.Source.PixelWidth,height=patch.Source.PixelHeight;
            var pixels=Pixels(patch);
            for(int y=0;y<height;y++){
                int at=(patch.Y+y)*Width+patch.X;
                for(int x=0;x<width;x++){
                    int value=pixels[y*width+x];
                    if((value&0xff000000)!=0)canvas[at+x]=value;
                }
            }
        }
        return canvas;
    }
}

internal abstract class ImageAnimation:IDisposable {
    internal abstract int Width {get;}
    internal abstract int Height {get;}
    internal abstract int Count {get;}
    internal abstract int End(int index);
    internal abstract int[] Compose(int index,CancellationToken ct);
    internal virtual PixelFormat Format=>PixelFormats.Pbgra32;
    internal int Duration=>End(Count-1);
    internal int FrameAt(double ms){
        int low=0,high=Count-1;
        while(low<high){int mid=(low+high)/2;if(ms<End(mid))high=mid;else low=mid+1;}
        return low;
    }
    public virtual void Dispose(){}
}

// UI-owned playback clock. The worker wakes on the next frame boundary or a user command.
internal sealed class AnimationClock(ImageAnimation clip,Action wake){
    readonly Stopwatch watch=new();
    double origin,rate=1;
    bool repeat=true;
    internal bool Repeat{
        get=>repeat;
        set{
            if(repeat==value)return;
            // Rebase after any completed loops so disabling repeat finishes this loop.
            origin=Position;
            if(Playing)watch.Restart();
            repeat=value;wake();
        }
    }
    internal bool Playing=>watch.IsRunning;
    internal int Duration=>clip.Duration;
    internal double Position{
        get{
            double ms=origin+watch.Elapsed.TotalMilliseconds*rate;
            if(ms<Duration)return ms;
            if(Repeat)return ms%Duration;
            watch.Reset();origin=Duration;return Duration;
        }
    }
    internal void Toggle(){
        if(Playing){origin=Position;watch.Reset();}
        else {if(origin>=Duration)origin=0;watch.Restart();}
        wake();
    }
    internal void Seek(double ms){
        origin=Math.Clamp(ms,0,Duration-1);
        if(Playing)watch.Restart();else watch.Reset();wake();
    }
    internal void Speed(double factor){Seek(Position);rate=factor;}
    internal void Step(){
        int index=clip.FrameAt(Position);watch.Reset();
        Seek(index+1<clip.Count?clip.End(index):0);
    }
    internal (int Frame,int Wait) Next(){
        double pos=Position;int index=clip.FrameAt(pos);
        return (index,Playing?Math.Max(1,(int)Math.Ceiling((clip.End(index)-pos)/rate)):Timeout.Infinite);
    }
}
