using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
namespace FailDesk;
internal static class Local
{
    internal static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FailDeskStudio");
    private static string FileName=>Path.Combine(Root,"settings.json");
    internal static StudioPrefs Load(){try{var p=JsonSerializer.Deserialize<StudioPrefs>(File.ReadAllText(FileName))??new();p.Normalize();return p;}catch{return new();}}
    internal static void Save(StudioPrefs p){p.Normalize();Directory.CreateDirectory(Root);WriteAtomic(FileName,JsonSerializer.Serialize(p,new JsonSerializerOptions{WriteIndented=true}));}
    internal static void WriteAtomic(string path,string content)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,content,new UTF8Encoding(false));File.Move(tmp,path,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static Stream Resource(string id,string extension)
    {
        if(!Catalog.Contains(id)||extension is not ("png" or "mp4"))throw new InvalidDataException("Neplatná tapeta.");
        return Assembly.GetExecutingAssembly().GetManifestResourceStream("FailDesk.Wallpapers."+id+"."+extension)??throw new FileNotFoundException("Chybí vložená tapeta: "+id);
    }
    internal static BitmapImage Preview(string id)
    {
        using var s=Resource(id,"png");var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=s;image.EndInit();image.Freeze();return image;
    }
    internal static string Video(string id)
    {
        if(!Catalog.Contains(id))throw new InvalidDataException("Tapeta není v knihovně.");
        string folder=Path.Combine(Root,"Wallpapers");Directory.CreateDirectory(folder);string dest=Path.Combine(folder,id+".mp4");
        // Compare embedded bytes with cached file; never run or download anything.
        using var resource=Resource(id,"mp4");using var memory=new MemoryStream();resource.CopyTo(memory);
        var bytes=memory.ToArray();
        if(!File.Exists(dest)||new FileInfo(dest).Length!=bytes.Length||!SHA256.HashData(File.ReadAllBytes(dest)).SequenceEqual(SHA256.HashData(bytes))){
            string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllBytes(tmp,bytes);File.Move(tmp,dest,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        return dest;
    }
    internal static void Shell(string uri)
    {using var p=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
}
internal static class Lively
{
    internal static bool Valid(string? s)=>!string.IsNullOrWhiteSpace(s)&&File.Exists(s)&&(Path.GetFileName(s).Equals("Lively.exe",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(s).Equals("livelycu.exe",StringComparison.OrdinalIgnoreCase));
    internal static string? Find(string? chosen)
    {
        if(Valid(chosen))return chosen;
        foreach(var p in Process.GetProcessesByName("Lively"))using(p){try{if(Valid(p.MainModule?.FileName))return p.MainModule!.FileName;}catch{}}
        foreach(string folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")})
            foreach(string name in new[]{"Lively Wallpaper","Lively"}){string candidate=Path.Combine(folder,name,"Lively.exe");if(Valid(candidate))return candidate;}
        return null;
    }
    internal static async Task<string> Command(string? chosen,params string[] args)
    {
        string exe=Find(chosen)??throw new InvalidOperationException("Nejdřív nainstaluj oficiální Lively Wallpaper a spusť ho. Pokud se nenajde, vyber Lively.exe nebo jeho oficiální livelycu.exe v nastavení.");
        var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe)!};
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var p=Process.Start(start)??throw new InvalidOperationException("Lively se nepodařilo spustit.");
        var wait=p.WaitForExitAsync();if(await Task.WhenAny(wait,Task.Delay(1600))==wait&&p.ExitCode!=0)throw new InvalidOperationException("Lively vrátil kód "+p.ExitCode+". Zkus import přímo v Lively.");
        return "Příkaz předán Lively. Skutečné zobrazení tapety ověř na ploše.";
    }
    internal static bool VideoAllowed(string path)=>File.Exists(path)&&Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".webm" or ".gif" or ".mkv";
}
internal static class Translucent
{
    internal static string StoreFile=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Packages","28017CharlesMilette.TranslucentTB_v826wp6bftszj","RoamingState","settings.json");
    internal static bool Valid(string? path)
    {
        if(string.IsNullOrWhiteSpace(path)||!File.Exists(path)||!Path.GetFileName(path).Equals("settings.json",StringComparison.OrdinalIgnoreCase))return false;
        string full=Path.GetFullPath(path);return full.Equals(StoreFile,StringComparison.OrdinalIgnoreCase)||File.Exists(Path.Combine(Path.GetDirectoryName(full)!,"TranslucentTB.exe"));
    }
    internal static string? Find(string? path)=>Valid(path)?path:Valid(StoreFile)?StoreFile:null;
    private static bool Running(){var ps=Process.GetProcessesByName("TranslucentTB");try{return ps.Length>0;}finally{foreach(var p in ps)p.Dispose();}}
    private static string Backup(string path)
    {
        string folder=Path.Combine(Local.Root,"TaskbarBackups");Directory.CreateDirectory(folder);
        string id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));
        return Path.Combine(folder,id+".json");
    }
    internal static void Apply(string? chosen,TaskbarStyle style)
    {
        string path=Find(chosen)??throw new InvalidOperationException("TranslucentTB nastavení nebylo nalezeno. Nainstaluj a jednou spusť jeho oficiální aplikaci, pak ji ukonči. U portable verze vyber její settings.json.");
        if(Running())throw new InvalidOperationException("Nejdřív v oznamovací oblasti ručně ukonči TranslucentTB, aby nepřepsal nastavení při ukládání.");
        string original=File.ReadAllText(path);string updated=TaskbarProfile.Update(original,style);string backup=Backup(path);
        if(!File.Exists(backup))File.Copy(path,backup);
        Local.WriteAtomic(path,updated);
    }
    internal static void Restore(string? chosen)
    {
        string path=Find(chosen)??throw new InvalidOperationException("Původní umístění nastavení není dostupné.");
        if(Running())throw new InvalidOperationException("Nejdřív ručně ukonči TranslucentTB.");
        string backup=Backup(path);if(!File.Exists(backup))throw new InvalidOperationException("Záloha původního nastavení nebyla vytvořena.");
        Local.WriteAtomic(path,File.ReadAllText(backup));
    }
}
internal static class StaticWallpaper
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool Set(uint action,uint param,string value,uint flags);
    internal static void Apply(string image)
    {
        var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(image);bitmap.EndInit();
        if(bitmap.PixelWidth>8192||bitmap.PixelHeight>8192)throw new InvalidDataException("Maximální strana obrázku je 8192 px.");
        Directory.CreateDirectory(Local.Root);string file=Path.Combine(Local.Root,"static-"+Guid.NewGuid().ToString("N")+".bmp");
        var encoder=new BmpBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=new FileStream(file,FileMode.CreateNew))encoder.Save(stream);
        if(!Set(0x14,0,file,3))throw new InvalidOperationException("Windows změnu tapety nepovolil.");
    }
}
