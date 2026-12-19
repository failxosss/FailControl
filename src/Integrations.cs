using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;
namespace FailControl;

internal sealed class Preferences
{
    public string? PresentMonPath {get;set;}
    public bool FpsEnabled {get;set;}=true;
    public string? BundledVersion {get;set;}
    public bool TempNotifications {get;set;}=true;
    public int CpuWarning {get;set;}=95;
    public int GpuWarning {get;set;}=90;
    public bool MonitorSensors {get;set;}=true;
    public List<AppShortcut> Shortcuts {get;set;}=new();
    public int IntervalSeconds {get;set;}=2;
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FailControl");
    public static Preferences Load(){
        Preferences p;
        try{p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(Folder,"settings.json")))??new();}
        catch{p=new();}
        p.Shortcuts=(p.Shortcuts??new()).Where(x=>x!=null&&!string.IsNullOrWhiteSpace(x.Name)&&!string.IsNullOrWhiteSpace(x.Path)).Take(100).ToList();
        p.IntervalSeconds=Math.Clamp(p.IntervalSeconds,2,10);
        p.CpuWarning=Math.Clamp(p.CpuWarning,60,105);p.GpuWarning=Math.Clamp(p.GpuWarning,55,100);
        bool newBundle=p.BundledVersion!=BundledPresentMon.Version;
        p.PresentMonPath=BundledPresentMon.Prepare();
        p.BundledVersion=BundledPresentMon.Version;
        if(!ValidPresentMon(p.PresentMonPath))p.FpsEnabled=false;
        else if(newBundle)p.FpsEnabled=true;
        try{p.Save();}catch{}
        return p;
    }
    public void Save(){Directory.CreateDirectory(Folder);File.WriteAllText(Path.Combine(Folder,"settings.json"),JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));}
    public static bool ValidPresentMon(string? path)=>BundledPresentMon.Valid(path);
}

internal record ExecResult(int ExitCode,string Output,string Error);
internal static class Integration
{
    internal static async Task<ExecResult> Run(string exe,IEnumerable<string> args,int seconds,CancellationToken cancel)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        linked.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var p=new Process{StartInfo=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(exe)??Environment.SystemDirectory}};
        foreach(var arg in args)p.StartInfo.ArgumentList.Add(arg);
        try{
            if(!p.Start())return new(-1,"","Proces nebyl spuštěn.");
            var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
            try{await p.WaitForExitAsync(linked.Token).ConfigureAwait(false);}
            catch(OperationCanceledException){try{if(!p.HasExited)p.Kill(true);}catch{}return new(-1,"",cancel.IsCancellationRequested?"Akce byla ukončena.":"Vypršel čas čekání na odpověď.");}
            return new(p.ExitCode,await output.ConfigureAwait(false),await error.ConfigureAwait(false));
        }catch(Exception e){return new(-1,"",e.Message);}
    }
    internal static async Task<FpsResult> Capture(string? exe,int pid,string name,CancellationToken token)
    {
        if(!Preferences.ValidPresentMon(exe))return FpsResult.Unknown(pid,name,BundledPresentMon.Status);
        if(pid<=0)return FpsResult.Unknown(pid,name,"Není vybrán proces.");
        var args=new[]{"--process_id",pid.ToString(CultureInfo.InvariantCulture),"--timed","3","--terminate_after_timed","--output_stdout","--no_console_stats","--no_track_input","--v1_metrics","--session_name","FailControl-"+Environment.ProcessId+"-"+Guid.NewGuid().ToString("N")};
        var r=await Run(exe!,args,18,token).ConfigureAwait(false);
        if(r.ExitCode!=0)return FpsResult.Unknown(pid,name,"PresentMon: "+Short(string.IsNullOrWhiteSpace(r.Error)?r.Output:r.Error,350));
        return Metrics.ParsePresentMon(r.Output,pid,name);
    }
    internal static string Short(string? text,int n)=>string.IsNullOrWhiteSpace(text)?"Bez podrobností":text.Length>n?text[..n]+"…":text;
    internal static bool Shell(string target,string? args=null)
    {
        try{Process.Start(new ProcessStartInfo(target,args??""){UseShellExecute=true});return true;}catch{return false;}
    }
    internal static async Task<string> OpenNitroSense(CancellationToken token)
    {
        // Use the official installed app shortcut, never an embedded-controller command.
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)}){
            if(!Directory.Exists(root))continue;
            try{
                var link=Directory.EnumerateFiles(root,"NitroSense.lnk",SearchOption.AllDirectories).FirstOrDefault();
                if(link!=null&&Shell(link))return "NitroSense byl otevřen.";
            }catch{}
        }
        string ps=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
        var r=await Run(ps,new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command","Get-StartApps | Where-Object { $_.Name -eq 'NitroSense' } | Select-Object -ExpandProperty AppID"},10,token);
        var appId=r.Output.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim())
            .FirstOrDefault(x=>Regex.IsMatch(x,@"^[A-Za-z0-9._-]+![A-Za-z0-9._-]+$"));
        string explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
        if(appId!=null&&Shell(explorer,"shell:AppsFolder\\"+appId))return "NitroSense byl otevřen.";
        if(Shell(explorer,"shell:AppsFolder"))return "Otevřel jsem seznam aplikací. Vyberte NitroSense.";
        return "NitroSense se nepodařilo otevřít. Spusťte jej z nabídky Start.";
    }
    internal static Task<ExecResult> BatteryReport(string path,CancellationToken token)=>Run(Path.Combine(Environment.SystemDirectory,"powercfg.exe"),new[]{"/batteryreport","/output",path},30,token);
    internal static InventoryResult StartupItems()
    {
        try{
            var items=Telemetry.Query("root\\cimv2","SELECT Name,Location FROM Win32_StartupCommand").Select(d=>new InventoryItem("Po spuštění",d.TryGetValue("Name",out var a)?a?.ToString()??"Neznámý":"Neznámý",d.TryGetValue("Location",out var b)?b?.ToString()??"":"")).ToList();
            return new(items,new());
        }catch(Exception e){return new(new(),new(){e.Message});}
    }
}
internal record TempCandidate(string Path,long Bytes,DateTime LastWriteUtc);
internal record CleanResult(int Count,long Bytes,int Skipped);
internal static class Cleanup
{
    private static string Root => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp"));
    private static bool SafeRoot(){
        try{
            if(!Directory.Exists(Root))return false;
            for(var d=new DirectoryInfo(Root);d!=null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }catch{return false;}
    }
    private static bool Eligible(FileInfo f,DateTime cutoff)
    {
        try{
            return f.Exists&&string.Equals(f.DirectoryName,Root,StringComparison.OrdinalIgnoreCase)&&
              (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReadOnly|FileAttributes.Directory))==0&&f.LastWriteTimeUtc<cutoff;
        }catch{return false;}
    }
    internal static List<TempCandidate> Preview()
    {
        if(!SafeRoot())throw new InvalidOperationException("Bezpečná složka LocalAppData\\Temp není dostupná.");
        var result=new List<TempCandidate>();var cutoff=DateTime.UtcNow.AddDays(-7);
        foreach(var file in Directory.EnumerateFiles(Root,"*",SearchOption.TopDirectoryOnly).Take(10000)){
            var f=new FileInfo(file);
            try{if(Eligible(f,cutoff))result.Add(new(f.FullName,f.Length,f.LastWriteTimeUtc));if(result.Count>=200)break;}catch{}
        }
        return result;
    }
    internal static CleanResult Clean(IEnumerable<TempCandidate> preview)
    {
        int count=0,skip=0;long bytes=0;var cutoff=DateTime.UtcNow.AddDays(-7);
        if(!SafeRoot())return new(0,0,preview.Count());
        foreach(var item in preview)
        {
            try{
                var f=new FileInfo(item.Path);
                // Only exact previously previewed direct files; skip if changed since preview.
                if(!SafeRoot()||!Eligible(f,cutoff)||f.Length!=item.Bytes||f.LastWriteTimeUtc!=item.LastWriteUtc){skip++;continue;}
                // If the file cannot be opened alone, leave it alone. Do not remove any subdirectory.
                using(var fs=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.None)){if(fs.Length!=item.Bytes){skip++;continue;}}
                File.Delete(f.FullName);count++;bytes+=item.Bytes;
            }catch{skip++;}
        }
        return new(count,bytes,skip);
    }
}
