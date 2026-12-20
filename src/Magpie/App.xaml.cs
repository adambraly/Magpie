namespace Magpie;
public partial class App:Application {
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    internal static void StyleTitleBar(Window window){
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))return;
        var hwnd=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if(hwnd==IntPtr.Zero)return;
        int dark=Current.Resources["Paper"] is System.Windows.Media.SolidColorBrush color&&color.Color.R<100?1:0;
        DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
    }
    Mutex? gate;
    protected override void OnStartup(StartupEventArgs e){
        base.OnStartup(e);
        #if SELFTEST
        var test=Environment.GetEnvironmentVariable("MAGPIE_FIXTURE");
        bool verify=e.Args.Contains("--self-test")&&!string.IsNullOrWhiteSpace(test);
        if(verify)Util.Home=Path.Combine(test!,"profile");
        #else
        bool verify=false;
        #endif
        // Share the same lock with earlier versions that may own the open catalog.
        gate=new Mutex(true,@"Local\"+Util.LegacyProfile+".catalog."+(verify?"test":"user"),out var fresh);
        if(!fresh){MessageBox.Show("This library is already open. Let any encoding finish, then close the other window before opening Magpie.",Options.DefaultName);Shutdown();return;}
        DispatcherUnhandledException+=(_,ev)=>{
            #if SELFTEST
            if(verify){File.WriteAllText(Path.Combine(test!,"error.txt"),ev.Exception.ToString());Environment.Exit(1);}
            #endif
            ev.Handled=true;MessageBox.Show(ev.Exception.Message,Options.DefaultName,MessageBoxButton.OK,MessageBoxImage.Warning);
        };
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler((s,_)=>StyleTitleBar((Window)s)));
        try{
            var win=new Shell();
            #if SELFTEST
            if(verify){win.ShowActivated=false;win.ShowInTaskbar=false;win.Left=-3000;win.Top=0;win.WindowStartupLocation=WindowStartupLocation.Manual;win.Loaded+=async(_,_)=>await win.Verify(test!);}
            #endif
            win.Show();
        }catch(Exception ex){
            #if SELFTEST
            if(verify){File.WriteAllText(Path.Combine(test!,"error.txt"),ex.ToString());Environment.Exit(1);}
            #endif
            MessageBox.Show(ex.Message,Options.DefaultName);Shutdown(1);}
    }
    protected override void OnExit(ExitEventArgs e){gate?.Dispose();base.OnExit(e);}
}
