using System.Reflection;
using System.Security.Cryptography;
using System.Text;
namespace FailControl;

internal static class BundledPresentMon
{
    internal const string Version = "2.5.1";
    internal const string Sha256 = "9bec3083069f58f911e6a512f4806db51a27bd096103087bc1d05ef54c80a191";
    private const string ResourceName = "FailControl.Embedded.PresentMon";
    private static readonly object Gate=new();
    private static string? executable;
    internal static string Status {get;private set;}="Dosud nepřipraveno.";
    private static string Folder => Path.Combine(Preferences.Folder,"bundled",Version);
    private static string FilePath => Path.Combine(Folder,"PresentMon.exe");
    private static Stream? Resource(string name)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    internal static string? Prepare()
    {
        lock(Gate)
        {
            try
            {
                using var resource=Resource(ResourceName)??throw new InvalidOperationException("V této sestavě chybí vložený PresentMon. Vytvořte kompletní portable sestavení.");
                using var data=new MemoryStream();resource.CopyTo(data);var bytes=data.ToArray();
                if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Vložený FPS měřič neprošel ověřením integrity.");
                Directory.CreateDirectory(Folder);
                if(!SafeFolder())throw new InvalidDataException("Cílová složka měřiče je neplatná.");
                string dest=FilePath;
                if(File.Exists(dest))
                {
                    if(!Valid(dest))throw new InvalidDataException("Uložený měřič neprošel ověřením integrity. Nebude spuštěn; použijte novou ověřenou instalaci.");
                }
                else
                {
                    string tmp=Path.Combine(Folder,"staging-"+Guid.NewGuid().ToString("N")+".tmp");
                    try
                    {
                        using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes);output.Flush(true);}
                        File.Move(tmp,dest,false);
                    }
                    finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
                    if(!Valid(dest))throw new InvalidDataException("Extrahovaný měřič neprošel ověřením integrity.");
                }
                executable=dest;Status="Vestavěný PresentMon "+Version+" • integrita ověřena";return executable;
            }
            catch(Exception e){executable=null;Status=e.Message;return null;}
        }
    }
    private static bool SafeFolder()
    {
        try{
            for(var d=new DirectoryInfo(Folder);d!=null;d=d.Parent)
                if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }catch{return false;}
    }
    internal static bool Valid(string? path)
    {
        try
        {
            if(string.IsNullOrWhiteSpace(path)||!Path.GetFullPath(path).Equals(Path.GetFullPath(FilePath),StringComparison.OrdinalIgnoreCase)||!File.Exists(path)||!SafeFolder())return false;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
            using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            string actual=Convert.ToHexString(SHA256.HashData(stream));
            return actual.Equals(Sha256,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    internal static string Notices()
    {
        var b=new StringBuilder("FailControl – součásti třetích stran\r\n\r\n");
        foreach(var name in new[]{"FailControl.Embedded.Notices","FailControl.Embedded.PresentMonLicense","FailControl.Embedded.PresentMonThirdParty"})
        {
            using var stream=Resource(name);
            if(stream==null)continue;using var reader=new StreamReader(stream);b.AppendLine(reader.ReadToEnd());b.AppendLine();
        }
        return b.ToString();
    }
}
