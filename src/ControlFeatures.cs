using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FailControl;

internal static class PowerPlans
{
    private static string Exe=>Path.Combine(Environment.SystemDirectory,"powercfg.exe");
    internal static async Task<PlanState> Read(CancellationToken token)
    {
        var list=await Integration.Run(Exe,new[]{"/list"},10,token);
        if(list.ExitCode!=0)return new(new(),null,Integration.Short(list.Error+" "+list.Output,300));
        var active=await Integration.Run(Exe,new[]{"/getactivescheme"},10,token);
        Guid? id=active.ExitCode==0?PowerPlanParser.Parse(active.Output).FirstOrDefault()?.Id:null;
        return new(PowerPlanParser.Parse(list.Output),id,active.ExitCode==0?null:"Aktivní profil se nepodařilo načíst.");
    }
    internal static async Task<string?> Apply(Guid id,CancellationToken token)
    {
        var state=await Read(token);
        if(!state.Plans.Any(x=>x.Id==id))return "Profil není v systému dostupný.";
        var r=await Integration.Run(Exe,new[]{"/setactive",id.ToString("D")},10,token);
        if(r.ExitCode!=0)return Integration.Short(r.Error+" "+r.Output,300);
        var after=await Read(token);
        return after.Active==id?null:"Windows nepotvrdil aktivaci vybraného profilu.";
    }
}
internal static class OwnStartup
{
    private const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name="FailControl";
    private static string? Expected=>Environment.ProcessPath is string exe&&string.Equals(Path.GetFileName(exe),"FailControl.exe",StringComparison.OrdinalIgnoreCase)?$"\"{exe}\"":null;
    internal static bool Available=>Expected!=null;
    internal static bool Enabled(){try{using var key=Registry.CurrentUser.OpenSubKey(Key);return Expected is string s&&string.Equals(key?.GetValue(Name) as string,s,StringComparison.OrdinalIgnoreCase);}catch{return false;}}
    internal static void Set(bool enabled)
    {
        string expected=Expected??throw new InvalidOperationException("Automatické spuštění je dostupné pouze v sestaveném FailControl.exe.");
        using var key=Registry.CurrentUser.CreateSubKey(Key,true)??throw new InvalidOperationException("Windows nepovolil změnu spuštění.");
        if(enabled)key.SetValue(Name,expected,RegistryValueKind.String);
        else if(string.Equals(key.GetValue(Name) as string,expected,StringComparison.OrdinalIgnoreCase))key.DeleteValue(Name,false);
        if(Enabled()!=enabled)throw new InvalidOperationException("Windows změnu nepotvrdil.");
    }
}
