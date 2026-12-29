#if SELFTEST
namespace Magpie;

internal static class WebpChecks {
    // Lossless VP8L chunks for a red 3x1 strip, a green pixel and a half-transparent blue pixel.
    const string Red="5650384C0F0000002F020000000710FD8FFE0722A2FF0100";
    const string Green="5650384C0F0000002F0000000007D0FF88FE0722A2FF0100";
    const string Blue="5650384C0F0000002F000000100710D1FFFE0522A2FF0100";
    internal static byte[] Fixture(){
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write("RIFF"u8);w.Write(0);w.Write("WEBPVP8X"u8);w.Write(10);
        w.Write(new byte[]{0x12,0,0,0,2,0,0,0,0,0});
        w.Write("ANIM"u8);w.Write(6);w.Write(0);w.Write((ushort)0);
        void Frame(byte left,byte width,byte delay,byte flags,string chunk){
            byte[] data=Convert.FromHexString(chunk);
            w.Write("ANMF"u8);w.Write(16+data.Length);
            w.Write(new byte[]{(byte)(left/2),0,0,0,0,0,(byte)(width-1),0,0,0,0,0,delay,0,0,flags});
            w.Write(data);
        }
        Frame(0,3,80,2,Red);Frame(2,1,170,1,Green);Frame(0,1,50,2,Blue);
        stream.Position=4;w.Write((int)stream.Length-8);
        return stream.ToArray();
    }
    internal static async Task VerifyFile(string test,Action<bool,string> check){
        string path=Path.Combine(test,"animated.WEBP");
        await File.WriteAllBytesAsync(path,Fixture());
        var file=Asset.Read(path);
        var thumbnail=await Pictures.Load(file,true,default,2);
        check(thumbnail.IsFrozen&&thumbnail.PixelWidth==2&&thumbnail.PixelHeight==1,"WebP gallery thumbnail");
        await Task.Run(()=>{
            using var clip=WebpAnimation.Open(path,default);
            check(clip.Count==3&&clip.Compose(1,default)[2]==unchecked((int)0xff00ff00),"WebP animation from disk");
        });
    }
    internal static void Verify(Action<bool,string> check){
        const int red=unchecked((int)0xffff0000),green=unchecked((int)0xff00ff00);
        using var still=new WebpAnimation(Convert.FromHexString("524946461C00000057454250"+Red),default);
        check(still.Count==1&&still.Width==3&&still.Height==1&&still.Compose(0,default).SequenceEqual([red,red,red]),"WebP still image");
        using var clip=new WebpAnimation(Fixture(),default);
        check(clip.Count==3&&clip.Width==3&&clip.Height==1&&clip.Duration==300,"WebP canvas and duration");
        check(clip.FrameAt(79)==0&&clip.FrameAt(80)==1&&clip.FrameAt(249)==1&&clip.FrameAt(250)==2,"WebP variable frame delays");
        check(clip.Compose(0,default).SequenceEqual([red,red,red]),"WebP first frame");
        check(clip.Compose(1,default).SequenceEqual([red,red,green]),"WebP patch compositing");
        var last=clip.Compose(2,default);
        check((last[0]==0x7f00007f||last[0]==unchecked((int)0x80000080))&&last[1]==red&&last[2]==0,"WebP alpha, replacement and disposal");
        check(clip.Compose(0,default).SequenceEqual([red,red,red]),"WebP reset on loop");
        check(clip.Compose(2,default)[2]==0&&clip.Compose(1,default)[2]==green,"WebP seek and rewind");
        var clock=new AnimationClock(clip,()=>{});
        clock.Step();check(!clock.Playing&&clock.Next().Frame==1,"WebP single frame advance");
        clock.Seek(262);clock.Speed(1.5);clock.Repeat=false;
        check(clock.Next().Frame==2&&!clock.Repeat,"WebP seek, speed and loop toggle");
        try{clip.Compose(0,new CancellationToken(true));check(false,"WebP must cancel");}
        catch(OperationCanceledException){check(true,"WebP playback cancellation");}
        try{using var bad=new WebpAnimation(Fixture()[..28],default);check(false,"WebP must reject incomplete input");}
        catch(InvalidDataException){check(true,"WebP truncated file rejected");}
    }
}
#endif
