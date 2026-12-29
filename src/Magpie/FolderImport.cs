using System.Text;
using System.Runtime.InteropServices.ComTypes;
using ShellData=System.Runtime.InteropServices.ComTypes.IDataObject;
using WpfData=System.Windows.IDataObject;
namespace Magpie;

// Capture the paths while the drag object is valid. Do directory IO after returning
// from the drop event so Windows Explorer can release its data object and continue.
internal static class FolderImport {
    static readonly string[] TextFormats=["FileNameW","UniformResourceLocatorW","UniformResourceLocator","UnicodeText","Text","FileName"];
    static object? Get(WpfData data,string type){
        try{return data.GetDataPresent(type,false)?data.GetData(type,false):null;}
        catch(Exception e) when(e is COMException or ExternalException or IOException or InvalidOperationException or ArgumentException or NotSupportedException){return null;}
    }
    public static DragDropEffects Effect(WpfData data,DragDropEffects allowed){
        try{
            if(!data.GetDataPresent(DataFormats.FileDrop)&&!data.GetDataPresent("Shell IDList Array",false)&&!TextFormats.Any(f=>data.GetDataPresent(f,false)))return DragDropEffects.None;
            // A library reference never gives the source permission to remove anything.
            return allowed.HasFlag(DragDropEffects.Link)?DragDropEffects.Link:allowed&DragDropEffects.Copy;
        }catch(ExternalException){return DragDropEffects.None;}
    }
    public static string[] Paths(WpfData data){
        if(Get(data,DataFormats.FileDrop) is string[] files&&files.Length>0)return files;
        if(data.GetDataPresent("Shell IDList Array",false)&&data is ShellData ole){
            try{
                var paths=ShellPaths(ole);
                if(paths.Count>0)return paths.ToArray();
            }catch(Exception e) when(e is COMException or InvalidCastException or ArgumentException or NotSupportedException){}
        }
        foreach(var fmt in TextFormats){
            var payload=Get(data,fmt);
            if(payload is string[] array&&array.Length>0)return array;
            if(payload is MemoryStream m&&m.Length<=131072)
                payload=(fmt.EndsWith("W")?Encoding.Unicode:Encoding.UTF8).GetString(m.ToArray());
            if(payload is string s){
                string[] lines=s.Trim('\0','\uFEFF').Split(['\r','\n','\0'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
                if(lines.Length>0)return lines;
            }
        }
        return [];
    }
    // Ask the Windows shell to interpret its own item list. Only accept filesystem
    // names. Virtual locations without a filesystem path need a share path instead.
    [ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IItems {
        void BindToHandler();void GetPropertyStore();void GetPropertyDescriptionList();void GetAttributes();
        void GetCount(out uint count);
        void GetItemAt(uint i,out IItem item);
    }
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IItem {
        void BindToHandler();void GetParent();
        [PreserveSig]int GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string name);
    }
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHCreateShellItemArrayFromDataObject([MarshalAs(UnmanagedType.Interface)] ShellData data,in Guid iid,out IItems items);
    static List<string> ShellPaths(ShellData data){
        List<string> paths=[];
        SHCreateShellItemArrayFromDataObject(data,typeof(IItems).GUID,out var items);
        try{
            items.GetCount(out uint count);
            for(uint i=0;i<count;i++){
                items.GetItemAt(i,out var item);
                try{if(item.GetDisplayName(0x80058000,out string path)>=0&&!string.IsNullOrWhiteSpace(path))paths.Add(path);}
                finally{Marshal.ReleaseComObject(item);}
            }
        }finally{Marshal.ReleaseComObject(items);}
        return paths;
    }
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink {
        [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder name,int length,IntPtr findData,uint flags);
    }
    static string LinkTarget(string path){
        var obj=Activator.CreateInstance(System.Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"),true)!)!;
        try{
            // Read the destination only. Never execute the shortcut or any arguments.
            ((IPersistFile)obj).Load(path,0);
            var buf=new StringBuilder(32768);
            if(((IShellLink)obj).GetPath(buf,buf.Capacity,IntPtr.Zero,4)<0||buf.Length==0)
                throw new IOException("This shortcut has no folder path. Paste its network path instead.");
            return Normalize(Environment.ExpandEnvironmentVariables(buf.ToString()));
        }finally{Marshal.ReleaseComObject(obj);}
    }
    internal static string Normalize(string raw){
        string p=raw.Trim().Trim('"');
        if(p.StartsWith("file:",StringComparison.OrdinalIgnoreCase)&&Uri.TryCreate(p,UriKind.Absolute,out var uri)&&uri.IsFile)p=uri.LocalPath;
        p=p.Replace('/','\\');
        if(p.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))p=@"\\"+p[8..];
        else if(p.StartsWith(@"\\?\")&&p.Length>6&&p[5]==':')p=p[4..];
        if(p.StartsWith(@"\\.\")||p.StartsWith(@"\\?\")||!Path.IsPathFullyQualified(p)||p.IndexOfAny(Path.GetInvalidPathChars())>=0)
            throw new ArgumentException(@"Enter a folder path such as \\server\share\Photos or Z:\Photos.");
        if(p.StartsWith(@"\\")&&p[2..].Split('\\',StringSplitOptions.RemoveEmptyEntries).Length<2)
            throw new ArgumentException(@"Include a share name after the server, for example \\server\share.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
    }
    internal static (string Path,bool IsFile) Resolve(string raw){
        string path=Normalize(raw);
        if(path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)&&File.Exists(path))path=LinkTarget(path);
        else{
            string hood=Environment.GetFolderPath(Environment.SpecialFolder.NetworkShortcuts);
            if(hood.Length>0&&Under(path,hood)&&File.Exists(Path.Combine(path,"target.lnk")))
                path=LinkTarget(Path.Combine(path,"target.lnk"));
        }
        if(Supported(path)&&File.Exists(path))return (path,true);
        // A UNC share root may be enumerable even when a file attribute query fails.
        // Enumerating also distinguishes an empty folder from an access error.
        using var entries=Directory.EnumerateFileSystemEntries(path).GetEnumerator();
        entries.MoveNext();
        return (path,false);
    }
}

public partial class Shell {
    void DragHover(object sender,DragEventArgs e){
        if(HandleMediaDrag(e,false))return;
        e.Effects=busy?DragDropEffects.None:FolderImport.Effect(e.Data,e.AllowedEffects);
        e.Handled=true;
    }
    async void ReceiveDrop(object sender,DragEventArgs e){
        if(HandleMediaDrag(e,true))return;
        DragHover(sender,e);
        if(e.Effects==DragDropEffects.None)return;
        try{
            var paths=FolderImport.Paths(e.Data);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            await ImportPaths(paths);
        }catch(Exception ex){if(!closing)ImportProblem(ex.Message);}
    }
    void ImportProblem(string message){
        Note("Folder not added. "+message);
        if(Welcome.IsVisible){WelcomeTitle.Text="Couldn’t add that folder";WelcomeText.Text=message;}
        else Alert(message);
    }
    async void PastePath(){
        var d=new Sheet(this,"Add folder by path",550);
        d.Text(@"Paste a folder address from File Explorer. You can use a share such as \\server\share\Photos or a mapped drive such as Z:\Photos.");
        var box=d.Input("Folder path","",32767);
        d.OK("Add folder",()=>!string.IsNullOrWhiteSpace(box.Text));
        d.Loaded+=(_,_)=>box.Focus();
        if(d.ShowDialog()==true)await ImportPaths([box.Text]);
    }
    async Task ImportPaths(IEnumerable<string> input){
        if(closing||busy)return;
        var paths=input.Distinct(CI).ToArray();
        if(paths.Length==0){ImportProblem("Windows didn’t provide a folder address. Use Paste folder path and enter the address shown in File Explorer.");return;}
        var folders=new List<string>();var failures=new List<string>();string? mediaPath=null;
        foreach(string raw in paths){
            if(closing)return;
            string message="Checking "+raw;
            Note(message);
            if(Welcome.IsVisible){WelcomeTitle.Text="Checking folder…";WelcomeText.Text=raw;}
            try{
                string[] roots=[..cfg.Roots,..folders];
                var hit=await Task.Run(()=>{
                    var item=FolderImport.Resolve(raw);
                    return (Path:LibraryFolders.InLibrary(item.Path,roots),item.IsFile);
                },life.Token).WaitAsync(TimeSpan.FromSeconds(20),life.Token);
                if(hit.IsFile)mediaPath??=hit.Path;else folders.Add(hit.Path);
            }
            catch(OperationCanceledException)when(closing){return;}
            catch(Exception ex){
                string reason=ex switch{
                    TimeoutException=>"Windows took too long to respond.",
                    DirectoryNotFoundException=>"Windows couldn’t find this folder.",
                    UnauthorizedAccessException=>"Windows denied access to this folder.",
                    _=>ex.Message
                };
                failures.Add(reason.Contains(raw,StringComparison.OrdinalIgnoreCase)?reason:reason+Environment.NewLine+raw);
            }
        }
        if(closing)return;
        if(folders.Count==0&&mediaPath!=null){
            var parent=Path.GetDirectoryName(mediaPath)!;
            if(Confirm("Add the containing folder and its subfolders?\n\n"+parent))folders.Add(parent);
            else{Filter();Note("Folder import canceled.");return;}
        }
        if(folders.Count>0){
            if(Welcome.IsVisible){WelcomeTitle.Text="Reading folders…";WelcomeText.Text=folders[0];}
            await AddRoots(folders,mediaPath!=null&&folders.Any(d=>Under(mediaPath,d))?mediaPath:null);
        }
        if(failures.Count>0&&!closing){
            string message=string.Join("\n\n",failures.Take(Welcome.IsVisible?1:3))+
                (Welcome.IsVisible&&failures.Count>1?$"\n{failures.Count-1} other locations failed.":"")+
                "\n\nFor a network folder, open it in File Explorer to reconnect or sign in, then use Paste folder path.";
            if(folders.Count==0)ImportProblem(message);else Alert("Some locations could not be added.\n\n"+message);
        }
    }
}
