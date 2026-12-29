#if SELFTEST
namespace Magpie;

internal static class GifChecks {
    // A three-pixel canvas with transparent, restore-previous and restore-background frames.
    internal static byte[] Fixture(){
        using MemoryStream stream=new();
        using var w=new BinaryWriter(stream);
        w.Write("GIF89a"u8);w.Write((ushort)3);w.Write((ushort)1);
        w.Write(new byte[]{0x81,0,0,0,0,0,255,0,0,0,255,0,0,0,255});
        void Add(int x,int delay,int disposal,params byte[] indices){
            w.Write(new byte[]{0x21,0xf9,4,(byte)(disposal*4+1),(byte)delay,0,0,0,0x2c});
            w.Write((ushort)x);w.Write((ushort)0);w.Write((ushort)indices.Length);w.Write((ushort)1);
            w.Write((byte)0);w.Write((byte)2);
            int bits=0,count=0;
            foreach(int index in indices){
                bits|=4<<count;count+=3;
                bits|=index<<count;count+=3;
            }
            bits|=5<<count;count+=3;
            w.Write((byte)((count+7)/8));
            for(int i=0;i<count;i+=8)w.Write((byte)(bits>>i));
            w.Write((byte)0);
        }
        Add(0,5,1,1,1,1);
        Add(1,12,3,2);
        Add(1,3,2,0,3);
        Add(0,8,1,2);
        w.Write((byte)0x3b);w.Flush();return stream.ToArray();
    }
    internal static void Verify(Action<bool,string> check){
        using var input=new MemoryStream(Fixture());
        var gif=new GifAnimation(input,default);
        check(gif.Count==4&&gif.Width==3&&gif.Height==1,"GIF logical canvas");
        check(gif.Duration==280&&gif.FrameAt(49)==0&&gif.FrameAt(50)==1&&gif.FrameAt(169)==1&&gif.FrameAt(170)==2,"individual GIF frame delays");
        const int red=unchecked((int)0xffff0000),green=unchecked((int)0xff00ff00),blue=unchecked((int)0xff0000ff);
        check(gif.Compose(0,default).SequenceEqual([red,red,red]),"GIF base frame");
        check(gif.Compose(1,default).SequenceEqual([red,green,red]),"GIF patch position");
        check(gif.Compose(2,default).SequenceEqual([red,red,blue]),"GIF restore previous and transparent pixel");
        check(gif.Compose(3,default).SequenceEqual([green,0,0]),"GIF restore background");
        check(gif.Compose(1,default).SequenceEqual([red,green,red]),"GIF seek backwards recomposes");
        var clock=new AnimationClock(gif,()=>{});
        clock.Step();check(clock.Next().Frame==1&&!clock.Playing,"GIF step once and pause");
        clock.Seek(185);clock.Speed(.5);check(clock.Next().Frame==2,"GIF seek and rate");
        clock.Toggle();check(clock.Playing,"GIF resume");clock.Toggle();
    }
}
#endif
