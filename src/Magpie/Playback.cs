using System.Windows.Interop;
using System.Reflection;
namespace Magpie;

public sealed class ScreenHost:HwndHost {
    // A STATIC rectangle uses the Windows frame colour. Give VLC a solid black
    // parent and keep its own child surface out of background paints on resize.
    const string ClassName="Magpie.VideoSurface";
    const int Child=0x40000000,Visible=0x10000000,ClipChildren=0x02000000,ClipSiblings=0x04000000;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct WindowClass {
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra,WindowExtra;
        public IntPtr Instance,Icon,Cursor,Background,Menu;
        public string Name;
    }
    [DllImport("kernel32",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string? module);
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)]static extern ushort RegisterClass(ref WindowClass cls);
    [DllImport("gdi32")]static extern IntPtr GetStockObject(int index);
    static readonly Lazy<IntPtr> surface=new(()=>{
        var cls=new WindowClass{
            Name=ClassName,Instance=GetModuleHandle(null),Background=GetStockObject(4), // BLACK_BRUSH
            Procedure=NativeLibrary.GetExport(GetModuleHandle("user32.dll"),"DefWindowProcW")
        };
        if(RegisterClass(ref cls)==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return cls.Instance;
    });
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string cls,string caption,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32")]static extern bool DestroyWindow(IntPtr h);
    protected override HandleRef BuildWindowCore(HandleRef parent)=>new(this,CreateWindowEx(0,ClassName,"",Child|Visible|ClipChildren|ClipSiblings,0,0,8,8,parent.Handle,0,surface.Value,0));
    protected override void DestroyWindowCore(HandleRef child)=>DestroyWindow(child.Handle);
}
// .NET allows one native resolver per assembly. Only load codecs from trusted install paths.
internal static class PlaybackLibraries {
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Register()=>NativeLibrary.SetDllImportResolver(typeof(PlaybackLibraries).Assembly,(name,assembly,_)=>{
        if(name=="libvlc")return Player.Library;
        if(name is not ("webp" or "webpdemux"))return 0;
        var path=Path.Combine(AppContext.BaseDirectory,"webp",name+".dll");
        if(!File.Exists(path))throw new FileNotFoundException("Extract the webp folder beside Magpie.exe to view WebP files.");
        return NativeLibrary.Load(path,assembly,DllImportSearchPath.UseDllDirectoryForDependencies|DllImportSearchPath.System32);
    });
}

public sealed class Player:IDisposable {
    const string Lib="libvlc";
    const CallingConvention C=CallingConvention.Cdecl;
    [DllImport(Lib,CallingConvention=C)]static extern IntPtr libvlc_new(int n,IntPtr argv);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_release(IntPtr v);
    [DllImport(Lib,CallingConvention=C)]static extern IntPtr libvlc_media_new_path(IntPtr v,[MarshalAs(UnmanagedType.LPUTF8Str)]string path);
    [DllImport(Lib,CallingConvention=C)]static extern IntPtr libvlc_media_new_location(IntPtr v,[MarshalAs(UnmanagedType.LPUTF8Str)]string uri);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_release(IntPtr m);
    [DllImport(Lib,CallingConvention=C)]static extern IntPtr libvlc_media_player_new(IntPtr v);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_release(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_set_media(IntPtr p,IntPtr m);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_set_hwnd(IntPtr p,IntPtr h);
    [DllImport(Lib,CallingConvention=C)]static extern int libvlc_media_player_play(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_pause(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_stop(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern long libvlc_media_player_get_time(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern long libvlc_media_player_get_length(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_set_time(IntPtr p,long ms);
    [DllImport(Lib,CallingConvention=C)]static extern int libvlc_media_player_get_state(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern int libvlc_media_player_set_rate(IntPtr p,float speed);
    [DllImport(Lib,CallingConvention=C)]static extern int libvlc_audio_set_volume(IntPtr p,int n);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_player_next_frame(IntPtr p);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_video_set_key_input(IntPtr p,uint val);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_video_set_mouse_input(IntPtr p,uint val);
    [DllImport(Lib,CallingConvention=C)]static extern void libvlc_media_add_option(IntPtr m,[MarshalAs(UnmanagedType.LPUTF8Str)]string opt);
    IntPtr vlc,p;
    internal static readonly IntPtr Library;
    static Player() {
        var dir=Path.Combine(AppContext.BaseDirectory,"libvlc");
        if(!File.Exists(Path.Combine(dir,"libvlc.dll")))
            dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"VideoLAN","VLC");
        var lib=Path.Combine(dir,"libvlc.dll");
        if(File.Exists(lib)) {
            Library=NativeLibrary.Load(lib,typeof(Player).Assembly,DllImportSearchPath.UseDllDirectoryForDependencies|DllImportSearchPath.System32);
        }
    }
    public Player() {
        if(Library==0)throw new FileNotFoundException("Extract the entire Magpie ZIP, including libvlc, or install 64-bit VLC 3 in Program Files.");
        string[] args=["--no-video-title-show","--no-osd","--quiet","--no-snapshot-preview","--no-metadata-network-access","--no-one-instance"];
        IntPtr[] argv=args.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
        var handle=GCHandle.Alloc(argv,GCHandleType.Pinned);
        try {vlc=libvlc_new(argv.Length,handle.AddrOfPinnedObject());}
        finally{handle.Free();foreach(var a in argv)Marshal.FreeCoTaskMem(a);}
        if(vlc==0)vlc=libvlc_new(0,0);
        if(vlc==0||(p=libvlc_media_player_new(vlc))==0)throw new IOException("VLC could not initialize.");
        libvlc_video_set_key_input(p,0);libvlc_video_set_mouse_input(p,0);
    }
    public int State=>libvlc_media_player_get_state(p);
    public bool Active {get;private set;}
    // VLC can report zero until the first clock update, indefinitely when opened paused.
    long initialTime;
    public long Time {
        get{
            long time=libvlc_media_player_get_time(p);
            if(time<=0)return initialTime;
            initialTime=0;return time;
        }
        set{initialTime=0;libvlc_media_player_set_time(p,Math.Max(0,value));}
    }
    public long Length=>Math.Max(0,libvlc_media_player_get_length(p));
    public void Start(string path,IntPtr hwnd,long ms,int volume,bool paused) {
        Stop();
        // Keep the UNC prefix inside the file path. In particular VLC can otherwise
        // interpret a server named localhost as a request for a local drive path.
        var m=path.StartsWith(@"\\")
            ?libvlc_media_new_location(vlc,"file://///"+string.Join("/",path[2..].Split('\\').Select(Uri.EscapeDataString)))
            :libvlc_media_new_path(vlc,path);
        if(m==0)throw new IOException("Could not open the video.");
        if(ms>0)libvlc_media_add_option(m,":start-time="+(ms/1000d).ToString("0.000",CultureInfo.InvariantCulture));
        if(paused)libvlc_media_add_option(m,":start-paused");
        libvlc_media_player_set_media(p,m);libvlc_media_release(m);
        libvlc_media_player_set_hwnd(p,hwnd);Volume(volume);
        if(libvlc_media_player_play(p)!=0)throw new IOException("VLC could not start playback.");
        initialTime=Math.Max(0,ms);Active=true;
    }
    public void Pause()=>libvlc_media_player_pause(p);
    public void Stop(){initialTime=0;if(Active){libvlc_media_player_stop(p);Active=false;}}
    public void Rate(float n)=>libvlc_media_player_set_rate(p,n);
    public void Volume(int n)=>libvlc_audio_set_volume(p,n);
    public void Step()=>libvlc_media_player_next_frame(p);
    public void Dispose(){Stop();if(p!=0)libvlc_media_player_release(p);if(vlc!=0)libvlc_release(vlc);p=vlc=0;}
}
public static class Pictures {
    static readonly SemaphoreSlim slots=new(3);
    static readonly Dictionary<string,BitmapSource> memory=[];
    // Keep the same decoded pixel budget when some previews are larger.
    const int MaxEntries=220,MaxPixels=MaxEntries*GalleryLayout.StandardPreview*GalleryLayout.StandardPreview;
    static int cachedPixels;
    static void RememberThumbnail(string key,BitmapSource image){
        int pixels=image.PixelWidth*image.PixelHeight;
        lock(memory){
            if(pixels>MaxPixels||memory.ContainsKey(key))return;
            while(memory.Count>=MaxEntries||cachedPixels+pixels>MaxPixels){
                var oldest=memory.First();
                memory.Remove(oldest.Key);
                cachedPixels-=oldest.Value.PixelWidth*oldest.Value.PixelHeight;
            }
            memory.Add(key,image);
            cachedPixels+=pixels;
        }
    }
    public static BitmapSource Read(string path,int width=0) {
        using var st=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        var decoder=BitmapDecoder.Create(st,BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
        var first=decoder.Frames[0];
        if(first.PixelWidth<=0||first.PixelHeight<=0||(long)first.PixelWidth*first.PixelHeight>180_000_000)throw new IOException("Image dimensions are too large.");
        int ori=1;
        try {if(first.Metadata is BitmapMetadata meta && meta.GetQuery("/app1/ifd/{ushort=274}") is ushort n)ori=n;}catch{}
        st.Position=0;
        BitmapImage img=new();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
        img.StreamSource=st;
        if(width>0&&Math.Max(first.PixelWidth,first.PixelHeight)>width) {
            if(first.PixelWidth>=first.PixelHeight)img.DecodePixelWidth=width;else img.DecodePixelHeight=width;
        }
        img.Rotation=ori switch{3=>Rotation.Rotate180,6=>Rotation.Rotate90,8=>Rotation.Rotate270,_=>Rotation.Rotate0};
        img.EndInit();img.Freeze();return img;
    }
    static BitmapSource WebpPreview(string path,int edge,CancellationToken token){
        using var clip=WebpAnimation.Open(path,token,firstOnly:true);
        var pixels=clip.Compose(0,token);
        var image=BitmapSource.Create(clip.Width,clip.Height,96,96,clip.Format,null,pixels,clip.Width*4);
        int longest=Math.Max(clip.Width,clip.Height);
        if(edge>0&&edge<longest){
            double ratio=(double)edge/longest;
            var resized=new TransformedBitmap(image,new ScaleTransform(ratio,ratio));
            // Detach the thumbnail from the full decoded canvas before caching it.
            int width=resized.PixelWidth,height=resized.PixelHeight;
            var small=new int[width*height];resized.CopyPixels(small,width*4,0);
            image=BitmapSource.Create(width,height,96,96,resized.Format,null,small,width*4);
        }
        image.Freeze();return image;
    }
    public static async Task<BitmapSource> Load(Asset a,bool small,CancellationToken token,int edge=GalleryLayout.StandardPreview) {
        string key=a.CacheKey;
        if(small&&edge!=GalleryLayout.StandardPreview)key+="-"+edge;
        if(small)lock(memory)if(memory.TryGetValue(key,out var cached))return cached;
        if(small)await slots.WaitAsync(token);
        try {
            return await Task.Run(async ()=>{
                var target=Path.Combine(Cache,key+".jpg");
                BitmapSource? img=null;
                if(small&&File.Exists(target))try {img=Read(target);}catch{}
                if(img==null){
                    if(a.Ext=="webp")img=WebpPreview(a.FileName,small?edge:0,token);
                    else if(!a.Movie)try{img=Read(a.FileName,small?edge:0);}catch{}
                    if(img==null){
                        string temp=Path.Combine(Cache,Guid.NewGuid().ToString("N")+".png");
                        try{
                            await Engine.Still(a.FileName,0,temp,small,token,edge:edge);
                            img=Read(temp);
                        }finally{try{File.Delete(temp);}catch{}}
                    }
                    if(small)try{
                        using var dst=new FileStream(target,FileMode.CreateNew,FileAccess.Write);
                        var enc=new JpegBitmapEncoder{QualityLevel=83};enc.Frames.Add(BitmapFrame.Create(img));enc.Save(dst);
                    }catch{}
                }
                if(small)RememberThumbnail(key,img);
                return img;
            },token);
        }finally{if(small)slots.Release();}
    }
}
