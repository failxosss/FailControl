using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Text;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
namespace FailDesk;

internal static class Local
{
    internal static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FailDesk3");
    internal static Prefs Load(){try{var p=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(Path.Combine(Root,"settings.json")))??new();p.Normalize();return p;}catch{return new();}}
    internal static void Save(Prefs p){p.Normalize();Directory.CreateDirectory(Root);string dst=Path.Combine(Root,"settings.json"),tmp=dst+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(p,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,dst,true);}
    internal static Stream Resource(string id,string extension)
    {
        if(!Library.Embedded.Any(x=>x.Id==id)||extension is not ("png" or "mp4"))throw new InvalidDataException("Neznámé médium.");
        return Assembly.GetExecutingAssembly().GetManifestResourceStream("FailDesk.Wallpapers."+id+"."+extension)??throw new InvalidDataException("Médium chybí: "+id);
    }
    internal static BitmapSource Thumb(Design d)
    {
        if(d.VideoId==null)return SceneRenderer.Bitmap(d,360,202);
        using var s=Resource(d.VideoId,"png");var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=s;b.EndInit();b.Freeze();return b;
    }
    internal static string Video(string id)
    {
        using var resource=Resource(id,"mp4");string dir=Path.Combine(Root,"Wallpapers");Directory.CreateDirectory(dir);string p=Path.Combine(dir,id+".mp4");
        if(!File.Exists(p)||new FileInfo(p).Length!=resource.Length){using var dst=File.Create(p);resource.CopyTo(dst);}return p;
    }
    internal static void Log(string stage,Exception exception)
    {try{Directory.CreateDirectory(Root);File.AppendAllText(Path.Combine(Root,"FailDesk.log"),DateTime.Now.ToString("O")+" "+stage+"\n"+exception+"\n\n");}catch{}}
    internal static void Open(string uri){using var p=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
}
internal static class Win
{
    internal const uint SWP_NOACTIVATE=0x10,SWP_SHOWWINDOW=0x40,SWP_NOMOVE=2,SWP_NOSIZE=1,SWP_NOZORDER=4;
    internal static readonly IntPtr Top=IntPtr.Zero,Bottom=new(1);
    [StructLayout(LayoutKind.Sequential)]internal struct RECT{public int Left,Top,Right,Bottom;public int Width=>Right-Left;public int Height=>Bottom-Top;}
    internal delegate bool EnumProc(IntPtr hwnd,IntPtr parameter);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern IntPtr FindWindow(string? cls,string? name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string? cls,string? name);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool EnumWindows(EnumProc fn,IntPtr parameter);
    [DllImport("user32.dll")]internal static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]internal static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")]internal static extern IntPtr GetWindow(IntPtr hwnd,uint cmd);
    [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll",SetLastError=true)]internal static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,UIntPtr wParam,IntPtr lParam,uint flags,uint timeout,out UIntPtr result);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern int GetClassName(IntPtr hwnd,StringBuilder name,int length);
    [DllImport("user32.dll")]internal static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [StructLayout(LayoutKind.Sequential)]internal struct MONITORINFO{public int Size;public RECT Monitor,Work;public uint Flags;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] [return:MarshalAs(UnmanagedType.Bool)]internal static extern bool GetMonitorInfo(IntPtr mon,ref MONITORINFO info);
    internal static uint Pid(IntPtr window){GetWindowThreadProcessId(window,out uint pid);return pid;}
    internal static uint ShellPid()=>Pid(GetShellWindow());
    internal static bool ShellOwned(IntPtr w,uint pid)=>pid!=0&&w!=IntPtr.Zero&&IsWindow(w)&&Pid(w)==pid;
    internal static bool Fullscreen()
    {
        try{
            var f=GetForegroundWindow();uint pid=Pid(f);if(pid==0||pid==ShellPid()||pid==Environment.ProcessId)return false;
            if(!GetWindowRect(f,out var r))return false;
            var mi=new MONITORINFO{Size=Marshal.SizeOf<MONITORINFO>()};if(!GetMonitorInfo(MonitorFromWindow(f,2),ref mi))return false;var s=mi.Monitor;
            return r.Left<=s.Left+2&&r.Top<=s.Top+2&&r.Right>=s.Right-2&&r.Bottom>=s.Bottom-2;
        }catch{return false;}
    }
}

internal sealed class DesktopEngine:IDisposable
{
    private HwndSource? host;
    private SceneView? scene;
    private MediaElement? video;
    private Grid? root;
    private IntPtr parent,icons;
    private int lastWidth,lastHeight;
    private readonly DispatcherTimer watch;
    private bool paused;
    private bool mediaReady;
    private string? pendingError;
    internal bool PauseFullscreen{get;set;}=true;
    internal event Action<string>? Status;
    internal bool Active=>host!=null&&!host.IsDisposed;
    internal DesktopEngine(){watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};watch.Tick+=(s,e)=>Watch();}
    private readonly record struct Host(IntPtr Parent,IntPtr Icons);
    private static Host? Locate()
    {
        uint pid=Win.ShellPid();IntPtr prog=Win.FindWindow("Progman",null);
        if(!Win.ShellOwned(prog,pid))return null;
        IntPtr def=Win.FindWindowEx(prog,IntPtr.Zero,"SHELLDLL_DefView",null);
        if(def!=IntPtr.Zero&&Win.ShellOwned(def,pid)){
            IntPtr worker=Win.FindWindowEx(prog,def,"WorkerW",null);
            if(Win.ShellOwned(worker,pid)&&Win.FindWindowEx(worker,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero)return new(worker,IntPtr.Zero);
            // Modern layout: a sibling directly after the icon window can be placed behind it.
            return new(prog,def);
        }
        Host? found=null;
        Win.EnumWindows((w,l)=>{
            if(!Win.ShellOwned(w,pid))return true;
            IntPtr icon=Win.FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null);
            if(icon==IntPtr.Zero)return true;
            IntPtr worker=Win.FindWindowEx(IntPtr.Zero,w,"WorkerW",null);
            if(Win.ShellOwned(worker,pid)&&Win.FindWindowEx(worker,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero){found=new(worker,IntPtr.Zero);return false;}
            return true;
        },IntPtr.Zero);return found;
    }
    private static Host Find()
    {
        var existing=Locate();if(existing is Host h&&h.Icons==IntPtr.Zero)return h;
        var prog=Win.FindWindow("Progman",null);
        if(!Win.ShellOwned(prog,Win.ShellPid()))throw new InvalidOperationException("Pracovní plocha Windows není dostupná.");
        // The shell wallpaper-layer request is an undocumented compatibility technique.
        // No process injection, Explorer restart, registry change or security override.
        Win.SendMessageTimeout(prog,0x052C,new UIntPtr(0xD),new IntPtr(1),2,700,out _);
        var first=Locate();if(first is Host ready)return ready;
        Win.SendMessageTimeout(prog,0x052C,UIntPtr.Zero,IntPtr.Zero,2,700,out _);
        return Locate()??throw new InvalidOperationException("Tato verze Windows nezpřístupnila bezpečně rozpoznanou vrstvu za ikonami. Zvol statickou tapetu.");
    }
    internal void Apply(Design design)
    {
        if(design.VideoId!=null){ApplyVideo(Local.Video(design.VideoId),Local.Thumb(design));return;}
        Stop();var visual=new SceneView(design,false);scene=visual;
        try{Attach(visual);scene.Animate(true);Status?.Invoke("Animace připojena k vrstvě plochy. Ověř její vzhled na ploše.");}
        catch{Stop();throw;}
    }
    internal void ApplyVideo(string path,BitmapSource? still=null)
    {
        if(!File.Exists(path))throw new FileNotFoundException("Video neexistuje.");
        Stop();var content=new Grid{Background=Brushes.Black,IsHitTestVisible=false};
        if(still!=null)content.Children.Add(new Image{Source=still,Stretch=Stretch.UniformToFill});
        var media=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Stretch=Stretch.UniformToFill,Volume=0,Source=new Uri(Path.GetFullPath(path))};
        video=media;media.MediaOpened+=(s,e)=>{if(ReferenceEquals(video,media)){mediaReady=true;if(!paused)media.Play();Status?.Invoke("Video načteno. Ověř jeho zobrazení na ploše.");}};
        media.MediaEnded+=(s,e)=>{if(ReferenceEquals(video,media)){media.Position=TimeSpan.Zero;if(!paused)media.Play();}};
        media.MediaFailed+=(s,e)=>{if(ReferenceEquals(video,media))pendingError="Video se nepodařilo přehrát: "+(e.ErrorException?.Message??"Nepodporovaný kodek.");};
        content.Children.Add(media);try{Attach(content);media.Play();Status?.Invoke("Čekám na přehrání videa Windows.");}catch{Stop();throw;}
    }
    private void Attach(FrameworkElement element)
    {
        Host h=Find();parent=h.Parent;icons=h.Icons;
        if(!Win.GetClientRect(parent,out var rect)||rect.Width<100||rect.Height<100||rect.Width>16384||rect.Height>16384)throw new InvalidOperationException("Neplatná velikost plochy.");
        if(icons!=IntPtr.Zero&&Win.GetParent(icons)!=parent)throw new InvalidOperationException("Vrstva ikon se změnila.");
        var parameters=new HwndSourceParameters("FailDesk Wallpaper"){ParentWindow=parent,WindowStyle=unchecked((int)0x46000000),ExtendedWindowStyle=0x08000000|0x20|0x80,PositionX=0,PositionY=0,Width=rect.Width,Height=rect.Height};
        var source=new HwndSource(parameters);host=source;
        if(Win.GetParent(source.Handle)!=parent)throw new InvalidOperationException("Windows nepřipojil tapetu za ikony.");
        source.AddHook((IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)=>{
            if(msg==0x84){handled=true;return new IntPtr(-1);}if(msg==0x21){handled=true;return new IntPtr(3);}return IntPtr.Zero;
        });
        root=new Grid{Background=Brushes.Black,ClipToBounds=true,IsHitTestVisible=false};root.Children.Add(element);
        source.RootVisual=root;
        if(!Win.SetWindowPos(source.Handle,icons!=IntPtr.Zero?icons:Win.Top,0,0,rect.Width,rect.Height,Win.SWP_NOACTIVATE|Win.SWP_SHOWWINDOW))throw new InvalidOperationException("Windows nepotvrdil umístění tapety.");
        if(icons!=IntPtr.Zero&&!Behind(source.Handle,icons))throw new InvalidOperationException("Vrstva tapety není prokazatelně za ikonami.");
        lastWidth=rect.Width;lastHeight=rect.Height;paused=false;watch.Start();
    }
    private static bool Behind(IntPtr target,IntPtr icon)
    {
        IntPtr w=icon;for(int i=0;i<256&&w!=IntPtr.Zero;i++){if(w==target)return true;w=Win.GetWindow(w,2);}return false;
    }
    private void Watch()
    {
        try{
            if(pendingError!=null){var error=pendingError;Stop();Status?.Invoke(error+" Původní pozadí zůstalo zachováno.");return;}
            if(host==null||host.IsDisposed||!Win.IsWindow(parent)||Win.GetParent(host.Handle)!=parent){Stop();Status?.Invoke("Vrstva plochy se změnila. Tapetu znovu použij.");return;}
            var current=Locate();
            if(current is not Host currentHost||currentHost.Parent!=parent||currentHost.Icons!=icons){
                Stop();Status?.Invoke("Uspořádání plochy se změnilo. Animace byla bezpečně vypnuta.");return;
            }
            if(icons!=IntPtr.Zero&&!Behind(host.Handle,icons)){
                if(!Win.IsWindow(icons)||!Win.SetWindowPos(host.Handle,icons,0,0,0,0,Win.SWP_NOACTIVATE|Win.SWP_NOMOVE|Win.SWP_NOSIZE)||!Behind(host.Handle,icons)){Stop();Status?.Invoke("Vrstva ikon se změnila; tapeta byla bezpečně ukončena.");return;}
            }
            if(Win.GetClientRect(parent,out var r)&&(r.Width!=lastWidth||r.Height!=lastHeight)){
                if(r.Width<100||r.Height<100||r.Width>16384||r.Height>16384){Stop();Status?.Invoke("Rozměry plochy se změnily; tapetu obnov ručně.");return;}
                if(!Win.SetWindowPos(host.Handle,icons!=IntPtr.Zero?icons:Win.Top,0,0,r.Width,r.Height,Win.SWP_NOACTIVATE)){Stop();return;}
                lastWidth=r.Width;lastHeight=r.Height;
            }
            bool next=PauseFullscreen&&Win.Fullscreen();
            if(next!=paused){paused=next;scene?.Animate(!paused);if(video!=null&&mediaReady){if(paused)video.Pause();else video.Play();}}
        }catch(Exception e){Local.Log("Wallpaper watch",e);Stop();Status?.Invoke("Animace byla ukončena; původní pozadí zůstalo zachováno.");}
    }
    internal void Stop()
    {
        watch.Stop();pendingError=null;paused=false;mediaReady=false;
        try{scene?.Dispose();}catch{}scene=null;
        try{if(video!=null){video.Stop();video.Close();video.Source=null;}}catch{}video=null;
        try{if(host!=null&&!host.IsDisposed){host.RootVisual=null;host.Dispose();}}catch{}host=null;root=null;parent=IntPtr.Zero;icons=IntPtr.Zero;
    }
    public void Dispose()=>Stop();
}

internal static class StaticWallpaper
{
    private static string Backup=>Path.Combine(Local.Root,"previous-wallpaper.json");
    private record Previous(string Path);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")] [return:MarshalAs(UnmanagedType.Bool)]private static extern bool Set(uint action,uint param,string value,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")] [return:MarshalAs(UnmanagedType.Bool)]private static extern bool Get(uint action,uint param,StringBuilder value,uint flags);
    private static void Remember()
    {
        if(File.Exists(Backup))return;
        var b=new StringBuilder(32768);if(!Get(0x73,(uint)b.Capacity,b,0))throw new InvalidOperationException("Původní tapetu nelze zaznamenat.");
        string original=b.ToString();Directory.CreateDirectory(Local.Root);
        if(original.Length>0&&!File.Exists(original))throw new IOException("Původní statickou tapetu nelze bezpečně zálohovat. Změň ji přes Nastavení Windows.");
        if(original.Length>0&&File.Exists(original)){
            // Keep a private copy because Windows may overwrite its cached wallpaper.
            string save=Path.Combine(Local.Root,"previous-"+Guid.NewGuid().ToString("N")+".bmp");
            using(var src=File.OpenRead(original)){
                var decoder=BitmapDecoder.Create(src,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var encoder=new BmpBitmapEncoder();encoder.Frames.Add(decoder.Frames[0]);
                using var output=File.Create(save);encoder.Save(output);
            }
            original=save;
        }
        File.WriteAllText(Backup,JsonSerializer.Serialize(new Previous(original)));
    }
    internal static void Apply(BitmapSource image)
    {
        Directory.CreateDirectory(Local.Root);Remember();
        string file=Path.Combine(Local.Root,"static-"+Guid.NewGuid().ToString("N")+".bmp");
        var encoder=new BmpBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var stream=new FileStream(file,FileMode.CreateNew))encoder.Save(stream);
        if(!Set(0x14,0,file,3))throw new InvalidOperationException("Windows nepovolil změnu statické tapety.");
    }
    internal static void Restore()
    {
        if(!File.Exists(Backup))return;
        var original=JsonSerializer.Deserialize<Previous>(File.ReadAllText(Backup))??throw new InvalidDataException("Záloha není čitelná.");
        if(original.Path.Length>0&&!File.Exists(original.Path))throw new IOException("Původní tapeta už není dostupná.");
        if(!Set(0x14,0,original.Path,3))throw new InvalidOperationException("Windows nezměnil tapetu.");
        File.Delete(Backup);
    }
}

internal sealed class TaskbarEngine:IDisposable
{
    [StructLayout(LayoutKind.Sequential)]private struct AccentPolicy{public int State,Flags;public uint Color;public int Animation;}
    [StructLayout(LayoutKind.Sequential)]private struct Attr{public int Attribute;public IntPtr Data;public UIntPtr Size;}
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] [return:MarshalAs(UnmanagedType.Bool)]private delegate bool Composition(IntPtr hwnd,ref Attr data);
    private readonly Dictionary<IntPtr,(uint Pid,AccentPolicy Original)> backup=new();
    private readonly Composition? setter,getter;
    private IntPtr library;
    internal TaskbarEngine()
    {
        try{
            if(NativeLibrary.TryLoad("user32.dll",out library)){
                if(NativeLibrary.TryGetExport(library,"GetWindowCompositionAttribute",out var g))getter=Marshal.GetDelegateForFunctionPointer<Composition>(g);
                if(NativeLibrary.TryGetExport(library,"SetWindowCompositionAttribute",out var s))setter=Marshal.GetDelegateForFunctionPointer<Composition>(s);
            }
        }catch(Exception e){Local.Log("Taskbar API",e);}
    }
    private bool Access(IntPtr window,Composition? call,ref AccentPolicy p)
    {
        if(call==null)return false;IntPtr memory=Marshal.AllocHGlobal(Marshal.SizeOf<AccentPolicy>());
        try{Marshal.StructureToPtr(p,memory,false);var attribute=new Attr{Attribute=19,Data=memory,Size=new UIntPtr((uint)Marshal.SizeOf<AccentPolicy>())};
            if(!call(window,ref attribute))return false;p=Marshal.PtrToStructure<AccentPolicy>(memory);return true;}finally{Marshal.FreeHGlobal(memory);}
    }
    internal string Apply(string hex,int opacity,string mode)
    {
        if(!Prefs.Hex(hex))throw new InvalidDataException("Barva musí být #RRGGBB.");
        if(mode=="normal"){Restore();return "Původní efekt lišty obnoven.";}
        if(getter==null||setter==null)throw new InvalidOperationException("Tato verze Windows nezpřístupňuje přímý efekt hlavního panelu.");
        var color=(Color)ColorConverter.ConvertFromString(hex)!;var alpha=(uint)(Math.Clamp(opacity,0,100)*255/100);
        int state=mode=="opaque"?1:2;if(mode=="opaque")alpha=255;
        uint packed=(alpha<<24)|((uint)color.B<<16)|((uint)color.G<<8)|color.R;
        var windows=new List<IntPtr>();uint pid=Win.ShellPid();
        Win.EnumWindows((w,l)=>{if(Win.ShellOwned(w,pid)){var s=new StringBuilder(128);Win.GetClassName(w,s,s.Capacity);if(s.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")windows.Add(w);}return true;},IntPtr.Zero);
        int count=0;
        foreach(var w in windows){
            AccentPolicy old=default;if(!Access(w,getter,ref old))continue;
            if(!backup.ContainsKey(w))backup.Add(w,(pid,old));
            var changed=new AccentPolicy{State=state,Flags=old.Flags,Color=packed,Animation=old.Animation};
            if(!Access(w,setter,ref changed))continue;
            AccentPolicy verify=default;
            if(Access(w,getter,ref verify)&&verify.State==state){count++;}
            else{Access(w,setter,ref old);}
        }
        if(count==0)throw new InvalidOperationException("Windows nepřijal nebo nepotvrdil efekt lišty. Použij jeho vestavěné nastavení barev.");
        return $"Windows přijal změnu na {count} lištách. Na některých sestaveních Windows se vzhled přesto nemusí změnit; ověř ho.";
    }
    internal void Restore()
    {
        foreach(var item in backup.ToArray()){if(Win.ShellOwned(item.Key,item.Value.Pid)){var original=item.Value.Original;try{Access(item.Key,setter,ref original);}catch{}}}
        backup.Clear();
    }
    public void Dispose(){Restore();if(library!=IntPtr.Zero){NativeLibrary.Free(library);library=IntPtr.Zero;}}
}
