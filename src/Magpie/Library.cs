using System.Security.Cryptography;
using System.Text;
namespace Magpie;

public sealed record Mark(long At,string Label);
public sealed class Info {
    public List<string> Tags {get;set;}=[];
    public bool Favorite {get;set;}
    public long Resume {get;set;}
    public int Rotation {get;set;}
    public List<Mark> Marks {get;set;}=[];
    public Info Copy()=>new(){Tags=[..Tags],Favorite=Favorite,Rotation=Rotation,Marks=[..Marks]};
}
public sealed record Transfer(string From,string To,long Bytes,long Stamp);
public sealed record Search(string Title,string Scope,string Query,string Kind,bool Recursive,string Order);
public sealed class Options {
    public const string DefaultName="Magpie";
    string name=DefaultName;
    public string Name {
        get=>name;
        set=>name=string.IsNullOrWhiteSpace(value)||value.Trim()=="Media Shelf"?DefaultName:value.Trim();
    }
    public List<string> Roots {get;set;}=[];
    public List<Search> Saved {get;set;}=[];
    public List<Transfer> Undo {get;set;}=[];
    public List<PendingReview> Pending {get;set;}=[];
    [System.Text.Json.Serialization.JsonIgnore]
    public List<OriginalBackup> Originals {get;set;}=[];
    public List<string> Quick {get;set;}=[];
    public bool Dark {get;set;}
    public double SidebarWidth {get;set;}=252;
    public double StripHeight {get;set;}=85;
    public int TileSize {get;set;}=180;
    public bool Watch {get;set;}=true;
    public bool VerifyOnStart {get;set;}=true;
    public bool Autoplay {get;set;}=false;
    public bool Loop {get;set;}
    public bool Deep {get;set;}=true;
    public int SlideSeconds {get;set;}=5;
    public int Volume {get;set;}=65;
    public string Ffmpeg {get;set;}="";
    public int ParallelJobs {get;set;}
    public bool AutoCpu {get;set;}
    public bool AutoAv1 {get;set;}
    public bool HardwareDecode {get;set;}=true;
    public string Last {get;set;}="";
}
public sealed class Asset {
    public required string FileName {get;init;}
    public string Name=>Path.GetFileName(FileName);
    public string Dir=>Path.GetDirectoryName(FileName)!;
    public string Ext=>Path.GetExtension(FileName).TrimStart('.').ToLowerInvariant();
    public bool Movie=>Video.Contains(Ext);
    public long Bytes {get;init;}
    public long Stamp {get;init;}
    public Info Data {get;set;}=new();
    public string Sub=>Ext.ToUpperInvariant()+"   ·   "+Size(Bytes);
    public string CacheKey=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{FileName}|{Bytes}|{Stamp}")));
    public static Asset Read(string path) {
        var f=new FileInfo(path);
        return new(){FileName=f.FullName,Bytes=f.Length,Stamp=f.LastWriteTimeUtc.Ticks};
    }
    public bool Matches(string term) {
        bool deny=term.StartsWith('-'); if(deny)term=term[1..];
        bool hit=term.StartsWith('#')?Data.Tags.Contains(term[1..],CI):
            term.StartsWith('.')?CI.Equals(term[1..],Ext):
            term.StartsWith('>') && double.TryParse(term[1..],out double min)?Bytes>min*1048576:
            term.StartsWith('<') && double.TryParse(term[1..],out double max)?Bytes<max*1048576:
            term=="is:favorite"?Data.Favorite:
            FileName.Contains(term,StringComparison.OrdinalIgnoreCase)||Data.Tags.Any(t=>t.Contains(term,StringComparison.OrdinalIgnoreCase));
        return hit!=deny;
    }
}
public static class Util {
    public static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    public static readonly HashSet<string> Photos=new("jpg jpeg jpe jfif png webp bmp gif tif tiff avif heic heif ico jxl tga".Split(' '),CI);
    public static readonly HashSet<string> Video=new("mp4 mkv webm avi mov wmv m4v flv mpg mpeg mpv ts mts m2ts 3gp ogv vob asf divx mxf".Split(' '),CI);
    // Upgrades keep the existing catalog in place. Never copy or rename a live database.
    internal const string LegacyProfile="MediaShelf";
    internal const string LegacyPrefix=".shelf-", FilePrefix=".magpie-";
    internal static bool IsInternalFile(string name)=>name.StartsWith(FilePrefix,CIComparison)||name.StartsWith(LegacyPrefix,CIComparison);
    const StringComparison CIComparison=StringComparison.OrdinalIgnoreCase;
    internal static string ProfileFolder(string local){
        string home=Path.Combine(local,"Magpie"),old=Path.Combine(local,LegacyProfile);
        return !File.Exists(Path.Combine(home,"catalog.sqlite"))&&File.Exists(Path.Combine(old,"catalog.sqlite"))?old:home;
    }
    public static string Home=ProfileFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    public static string Cache=>Path.Combine(Home,"Previews");
    public static string Size(long b)=>b switch{>=1073741824=>$"{b/1073741824d:0.##} GB",>=1048576=>$"{b/1048576d:0.##} MB",>=1024=>$"{b/1024d:0.#} KB",_=>$"{b} B"};
    public static string Clock(long ms)=>TimeSpan.FromMilliseconds(Math.Max(0,ms)).ToString(ms>=3600000?@"h\:mm\:ss":@"m\:ss");
    public static bool Under(string path,string dir){
        var root=Path.TrimEndingDirectorySeparator(dir.AsSpan());
        return path.AsSpan().StartsWith(root,StringComparison.OrdinalIgnoreCase)&&
            (path.Length==root.Length||Path.EndsInDirectorySeparator(root)||path[root.Length] is '\\' or '/');
    }
    public static bool Supported(string p){string ext=Path.GetExtension(p).TrimStart('.');return Photos.Contains(ext)||Video.Contains(ext);}
    public static string Fresh(string dir,string name) {
        var to=Path.Combine(dir,name); int n=2;
        while(File.Exists(to)||Directory.Exists(to))to=Path.Combine(dir,Path.GetFileNameWithoutExtension(name)+" ("+n+++ ")"+Path.GetExtension(name));
        return to;
    }
    public static (List<Asset> Files,List<string> Dirs,int Failed,Dictionary<string,string> Offline) Walk(IEnumerable<string> roots,CancellationToken ct,IProgress<string>? progress=null) {
        List<Asset> files=[];HashSet<string> seen=new(CI);int errors=0;
        var pending=new Stack<string>(roots.Reverse());
        HashSet<string> rootSet=new(roots,CI);
        Dictionary<string,string> offline=new(CI);
        var elapsed=Stopwatch.StartNew();
        void Failed(string d,Exception e){errors++;if(rootSet.Contains(d))offline[d]=e.Message;}
        while(pending.TryPop(out var d)) {
            ct.ThrowIfCancellationRequested();
            if(!seen.Add(d)||Under(d,Home))continue;
            try {
                foreach(var entry in new DirectoryInfo(d).EnumerateFileSystemInfos()) {
                    ct.ThrowIfCancellationRequested();
                    if(elapsed.ElapsedMilliseconds>450){
                        progress?.Report($"{files.Count:N0} files found   ·   {d}");
                        elapsed.Restart();
                    }
                    try{
                        if((entry.Attributes&(FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint))!=0)continue;
                        if(entry is DirectoryInfo)pending.Push(entry.FullName);
                        else if(Supported(entry.Name)&&!IsInternalFile(entry.Name))
                            files.Add(new Asset{FileName=entry.FullName,Bytes=((FileInfo)entry).Length,Stamp=entry.LastWriteTimeUtc.Ticks});
                    }catch(IOException){errors++;}catch(UnauthorizedAccessException){errors++;}
                }
            }catch(IOException e){Failed(d,e);}catch(UnauthorizedAccessException e){Failed(d,e);}
        }
        return (files,seen.Order(CI).ToList(),errors,offline);
    }
}
// Keep only user metadata in the database. The folder index is rebuilt without rewriting it.
public sealed class Library:IDisposable {
    const string Lib="winsqlite3";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)]string path,out IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int bytes,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_text16(IntPtr stmt,int i,[MarshalAs(UnmanagedType.LPWStr)]string value,int bytes,IntPtr destroy);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int i);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_errmsg16(IntPtr db);
    IntPtr db;
    readonly string table="magpie";
    public Options Settings=new();
    public readonly Dictionary<string,Info> Metadata=new(CI);
    public Library() {
        Directory.CreateDirectory(Cache);
        Check(sqlite3_open16(Path.Combine(Home,"catalog.sqlite"),out db));
        bool legacy=false;
        Run("SELECT name FROM sqlite_master WHERE type='table' AND name='shelf'",read:(_,_)=>legacy=true);
        if(legacy)table="shelf";
        Run($"CREATE TABLE IF NOT EXISTS {table} (k TEXT PRIMARY KEY COLLATE NOCASE, v TEXT NOT NULL)");
        List<OriginalBackup> recovery=[];
        Run($"SELECT k,v FROM {table}",read:(k,v)=>{
            if(k=="@settings")Settings=JsonSerializer.Deserialize<Options>(v)??new();
            else if(k.StartsWith("@backup:"))recovery.Add(JsonSerializer.Deserialize<OriginalBackup>(v)!);
            else Metadata[k]=JsonSerializer.Deserialize<Info>(v)??new();
        });
        Settings.Originals=recovery.OrderBy(r=>r.Created).ToList();
    }
    void Check(int rc){if(rc!=0)throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));}
    void Run(string sql,string? key=null,string? value=null,Action<string,string>? read=null) {
        Check(sqlite3_prepare16_v2(db,sql,-1,out var stmt,0));
        try{
            if(key!=null)Check(sqlite3_bind_text16(stmt,1,key,-1,-1));
            if(value!=null)Check(sqlite3_bind_text16(stmt,2,value,-1,-1));
            int code;while((code=sqlite3_step(stmt))==100)read?.Invoke(Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0))!,Marshal.PtrToStringUni(sqlite3_column_text16(stmt,1))!);
            if(code!=101)Check(code);
        }finally{sqlite3_finalize(stmt);}
    }
    public void Atomic(Action action) {
        Run("BEGIN IMMEDIATE");
        try{action();Run("COMMIT");}catch{Run("ROLLBACK");throw;}
    }
    void Write(string key,object value)=>Run($"INSERT OR REPLACE INTO {table}(k,v) VALUES(?,?)",key,JsonSerializer.Serialize(value));
    public void Save()=>Write("@settings",Settings);
    public void RecordRecovery(OriginalBackup record)=>Write("@backup:"+record.Id.ToString("N"),record);
    public void ForgetRecovery(OriginalBackup record)=>Run($"DELETE FROM {table} WHERE k=?","@backup:"+record.Id.ToString("N"));
    public void Put(string path,Info data){Write(path,data);Metadata[path]=data;}
    public void Put(Asset a)=>Put(a.FileName,a.Data);
    public void Forget(string path){Run($"DELETE FROM {table} WHERE k=?",path);Metadata.Remove(path);}
    public void Attach(Asset a){if(Metadata.TryGetValue(a.FileName,out var info))a.Data=info;}
    public void Relocate(string from,string to,Info data,bool copy) {
        Atomic(()=>{Put(to,copy?data.Copy():data);if(!copy)Forget(from);Save();});
    }
    public void Dispose(){if(db!=0){sqlite3_close(db);db=0;}}
}
