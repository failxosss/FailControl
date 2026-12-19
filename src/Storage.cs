using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace FailDesk;

internal static class Store
{
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FailDesk");
    internal static string Assets=>Path.Combine(Root,"assets");
    internal static string SettingsFile=>Path.Combine(Root,"settings.json");
    internal static string Themes=>Path.Combine(Root,"themes");
    internal static string? LastLoadNotice {get;private set;}
    internal static DeskSettings Load()
    {
        DeskSettings s;try{if(!File.Exists(SettingsFile))return Defaults();s=JsonSerializer.Deserialize<DeskSettings>(File.ReadAllText(SettingsFile))??new();s.Normalize();return s;}
        catch(Exception ex){LastLoadNotice="Nastavení se nepodařilo načíst. Původní soubor zůstává na disku. "+ex.Message;return Defaults();}
    }
    internal static DeskSettings Defaults()
    {
        var s=new DeskSettings();
        string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        void Add(string name,string path,string c1,string c2)
        {
            if(File.Exists(path))s.Apps.Add(new(){Name=name,Target=path,Background=new(){Mode="Gradient",Color1=c1,Color2=c2}});
        }
        Add("Průzkumník",Path.Combine(windows,"explorer.exe"),"#302B50","#7965B4");
        Add("Poznámkový blok",Path.Combine(Environment.SystemDirectory,"notepad.exe"),"#1B3546","#426D83");
        return s;
    }
    internal static void Save(DeskSettings s,string? filename=null)
    {
        s.Normalize();string path=filename??SettingsFile;Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(s,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,path,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static DeskSettings ReadTheme(string filename)
    {
        var s=JsonSerializer.Deserialize<DeskSettings>(File.ReadAllText(filename))??throw new InvalidDataException("Neplatný motiv.");s.Normalize();return s;
    }
    internal static string ImportImage(string source)
    {
        var info=new FileInfo(source);
        if(!info.Exists||info.Length>40L*1024*1024)throw new IOException("Obrázek musí existovat a mít nejvýše 40 MB.");
        string ext=info.Extension.ToLowerInvariant();
        if(ext is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp"))throw new InvalidDataException("Použij PNG, JPG, BMP nebo GIF.");
        byte[] bytes=File.ReadAllBytes(source);
        if(bytes.LongLength>40L*1024*1024)throw new InvalidDataException("Soubor je příliš velký.");
        using var asset=new AnimatedImage(bytes); // validates image, dimensions and animation size before copying
        Directory.CreateDirectory(Assets);
        string name=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()+ext;
        string path=Path.Combine(Assets,name);if(!File.Exists(path))File.WriteAllBytes(path,bytes);
        return name;
    }
    internal static string? AssetPath(string? name)=>Surface.ValidAsset(name)?Path.Combine(Assets,name!):null;
}
internal static class DesktopWallpaper
{
    private static string Previous=>Path.Combine(Store.Root,"previous-wallpaper.json");
    private static string Backup=>Path.Combine(Store.Root,"previous-wallpaper.bmp");
    private sealed record PreviousWallpaper(string Original,bool BackedUp);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool Set(uint action,uint param,string value,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool Get(uint action,uint param,StringBuilder value,uint flags);
    internal static string Current(){var b=new StringBuilder(32768);if(!Get(0x73,(uint)b.Capacity,b,0))throw new InvalidOperationException("Windows nevrátil aktuální tapetu.");return b.ToString();}
    internal static void Apply(string path)
    {
        if(!Set(0x14,0,path,3))throw new InvalidOperationException("Windows nepovolil změnu tapety.");
    }
    internal static void SetImage(string source)
    {
        string imported=Store.ImportImage(source);string path=Store.AssetPath(imported)!;
        Directory.CreateDirectory(Store.Root);
        if(!File.Exists(Previous)){
            string original=Current();bool copied=false;
            if(original.Length>0&&File.Exists(original)){
                try{using var before=Image.FromFile(original);using var bitmap=new Bitmap(before);bitmap.Save(Backup,ImageFormat.Bmp);copied=true;}catch{}
            }
            File.WriteAllText(Previous,JsonSerializer.Serialize(new PreviousWallpaper(original,copied)));
        }
        using var image=Image.FromFile(path);
        string bmp=Path.Combine(Store.Root,"wallpaper-"+Guid.NewGuid().ToString("N")+".bmp");
        using(var converted=new Bitmap(image))converted.Save(bmp,ImageFormat.Bmp);
        try{Apply(bmp);}catch{try{File.Delete(bmp);}catch{}throw;}
    }
    internal static void Restore()
    {
        if(!File.Exists(Previous))throw new InvalidOperationException("Původní tapeta zatím nebyla uložena.");
        var previous=JsonSerializer.Deserialize<PreviousWallpaper>(File.ReadAllText(Previous))??throw new InvalidDataException("Záloha tapety je nečitelná.");
        string p=previous.BackedUp&&File.Exists(Backup)?Backup:previous.Original;
        if(p.Length>0&&!File.Exists(p))throw new IOException("Původní soubor už není dostupný. Vyber tapetu ve Windows.");
        if(p==Backup){string restored=Path.Combine(Store.Root,"restored-"+Guid.NewGuid().ToString("N")+".bmp");File.Copy(Backup,restored);p=restored;}
        Apply(p);File.Delete(Previous);
    }
}
internal static class Startup
{
    private const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name="FailDesk";
    private static string? Command=>Environment.ProcessPath is string exe&&Path.GetFileName(exe).Equals("FailDesk.exe",StringComparison.OrdinalIgnoreCase)?$"\"{exe}\" --background":null;
    internal static bool Available=>Command!=null;
    internal static bool IsEnabled()
    {try{using var k=Registry.CurrentUser.OpenSubKey(Key);return Command is string c&&string.Equals(k?.GetValue(Name) as string,c,StringComparison.OrdinalIgnoreCase);}catch{return false;}}
    internal static void Change(bool enable)
    {
        string c=Command??throw new InvalidOperationException("Dostupné pouze v sestaveném FailDesk.exe.");
        using var k=Registry.CurrentUser.CreateSubKey(Key,true)??throw new InvalidOperationException("Windows nepovolil uložení.");
        if(enable)k.SetValue(Name,c,RegistryValueKind.String);
        else if(string.Equals(k.GetValue(Name) as string,c,StringComparison.OrdinalIgnoreCase))k.DeleteValue(Name,false);
        if(IsEnabled()!=enable)throw new InvalidOperationException("Změnu se nepodařilo potvrdit.");
    }
}
