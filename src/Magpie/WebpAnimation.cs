namespace Magpie;

// libwebp owns compositing (alpha, partial rectangles and disposal). Keep only the
// compressed input, the decoder and one output frame, even for long animations.
internal sealed class WebpAnimation:ImageAnimation {
    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Data(IntPtr Bytes,nuint Size);
    [StructLayout(LayoutKind.Sequential,Size=40)]
    struct Features {internal int Width,Height,Alpha,Animated,Format;}
    [StructLayout(LayoutKind.Sequential,Size=36)]
    struct Options {internal int ColorMode,Threads;}
    [StructLayout(LayoutKind.Sequential,Size=36)]
    struct Info {internal int Width,Height,Loops,Background,Count;}
    // WebPIterator from webp/demux.h (64-bit ABI). Only the duration is consumed.
    [StructLayout(LayoutKind.Explicit,Size=80)]
    struct Iterator {[FieldOffset(24)]internal int Duration;}
    const string Webp="webp",Demux="webpdemux";
    const int DecoderAbi=0x0210,DemuxAbi=0x0107,PremultipliedBgra=8;
    [DllImport(Webp)]static extern int WebPGetFeaturesInternal(IntPtr bytes,nuint length,out Features features,int abi);
    [DllImport(Webp)]static extern IntPtr WebPDecodeBGRAInto(IntPtr bytes,nuint length,[Out] int[] pixels,nuint size,int stride);
    [DllImport(Demux)]static extern IntPtr WebPAnimDecoderNewInternal(in Data input,in Options options,int abi);
    [DllImport(Demux)]static extern int WebPAnimDecoderGetInfo(IntPtr decoder,out Info info);
    [DllImport(Demux)]static extern IntPtr WebPAnimDecoderGetDemuxer(IntPtr decoder);
    [DllImport(Demux)]static extern int WebPDemuxGetFrame(IntPtr demux,int index,out Iterator frame);
    [DllImport(Demux)]static extern int WebPDemuxNextFrame(ref Iterator frame);
    [DllImport(Demux)]static extern void WebPDemuxReleaseIterator(ref Iterator frame);
    [DllImport(Demux)]static extern int WebPAnimDecoderGetNext(IntPtr decoder,out IntPtr pixels,out int timestamp);
    [DllImport(Demux)]static extern void WebPAnimDecoderReset(IntPtr decoder);
    [DllImport(Demux)]static extern void WebPAnimDecoderDelete(IntPtr decoder);

    GCHandle pinned;
    IntPtr decoder;
    readonly int[] canvas,ends;
    int current=-1;
    internal override int Width {get;}
    internal override int Height {get;}
    internal override int Count=>ends.Length;
    internal override int End(int index)=>ends[index];
    internal override PixelFormat Format=>decoder==0?PixelFormats.Bgra32:PixelFormats.Pbgra32;
    static InvalidDataException Invalid()=>new("The WebP image is damaged or incomplete.");

    internal static WebpAnimation Open(string path,CancellationToken ct,bool firstOnly=false){
        ct.ThrowIfCancellationRequested();
        using var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        long size=source.Length;
        if(size<12)throw Invalid();
        if(size>512L*1024*1024)throw new IOException("This WebP file exceeds the 512 MB decoder limit.");
        byte[] data=GC.AllocateUninitializedArray<byte>((int)size);
        source.ReadExactlyAsync(data,ct).AsTask().GetAwaiter().GetResult();
        return new(data,ct,firstOnly);
    }

    internal WebpAnimation(byte[] data,CancellationToken ct,bool firstOnly=false){
        ct.ThrowIfCancellationRequested();
        pinned=GCHandle.Alloc(data,GCHandleType.Pinned);
        try{
            var input=new Data(pinned.AddrOfPinnedObject(),(nuint)data.Length);
            if(WebPGetFeaturesInternal(input.Bytes,input.Size,out var f,DecoderAbi)!=0)throw Invalid();
            Width=f.Width;Height=f.Height;
            if(Width<=0||Height<=0||(long)Width*Height>(f.Animated!=0?40_000_000:180_000_000))
                throw new IOException("This WebP canvas is too large.");
            if(f.Animated==0){
                canvas=new int[Width*Height];ends=[100];
                if(WebPDecodeBGRAInto(input.Bytes,input.Size,canvas,(nuint)canvas.Length*4,Width*4)==0)throw Invalid();
                pinned.Free();current=0;
            }else{
                var options=new Options{ColorMode=PremultipliedBgra,Threads=1};
                decoder=WebPAnimDecoderNewInternal(input,options,DemuxAbi);
                if(decoder==0||WebPAnimDecoderGetInfo(decoder,out var info)==0||
                   info.Width!=Width||info.Height!=Height||info.Count<=0)throw Invalid();
                ends=firstOnly?[100]:FrameEnds(info.Count,ct);
                canvas=new int[Width*Height];
            }
            ct.ThrowIfCancellationRequested();
        }catch{Dispose();throw;}
    }

    int[] FrameEnds(int count,CancellationToken ct){
        var result=new int[count];
        if(WebPDemuxGetFrame(WebPAnimDecoderGetDemuxer(decoder),1,out var frame)==0)throw Invalid();
        try{
            long elapsed=0;
            for(int i=0;i<count;i++){
                ct.ThrowIfCancellationRequested();
                if(i>0&&WebPDemuxNextFrame(ref frame)==0)throw Invalid();
                elapsed+=frame.Duration>0?frame.Duration:100;
                if(elapsed>int.MaxValue)throw new IOException("This WebP animation is too long.");
                result[i]=(int)elapsed;
            }
        }finally{WebPDemuxReleaseIterator(ref frame);}
        return result;
    }

    internal override int[] Compose(int index,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if((uint)index>=(uint)Count)throw new ArgumentOutOfRangeException(nameof(index));
        if(index==current)return canvas;
        ObjectDisposedException.ThrowIf(decoder==0,this);
        if(index<current){WebPAnimDecoderReset(decoder);current=-1;}
        IntPtr pixels=0;
        while(current<index){
            ct.ThrowIfCancellationRequested();
            if(WebPAnimDecoderGetNext(decoder,out pixels,out _)==0||pixels==0)throw Invalid();
            current++;
        }
        Marshal.Copy(pixels,canvas,0,canvas.Length);
        return canvas;
    }

    public override void Dispose(){
        if(decoder!=0){WebPAnimDecoderDelete(decoder);decoder=0;}
        if(pinned.IsAllocated)pinned.Free();
    }
}
