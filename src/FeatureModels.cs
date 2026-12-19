using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace FailControl;
internal record PowerPlan(Guid Id,string Name)
{
    public override string ToString()=>Name;
}
internal record PlanState(List<PowerPlan> Plans,Guid? Active,string? Error);
internal sealed record AppShortcut(string Name,string Path)
{
    public override string ToString()=>Name;
}
internal record PerformanceSample(DateTime Time,double? Cpu,double? Gpu,double? Ram,double? CpuTemp,double? GpuTemp,double? Download,double? Upload,double? Fps);
internal static class PerformanceLog
{
    internal static string Csv(IEnumerable<PerformanceSample> samples)
    {
        static string Num(double? x)=>x is double d&&double.IsFinite(d)?d.ToString("0.###",CultureInfo.InvariantCulture):"";
        var b=new StringBuilder("timestamp,cpu_percent,gpu_percent,ram_percent,cpu_c,gpu_c,download_mbps,upload_mbps,fps_sample\r\n");
        foreach(var x in samples)b.AppendLine(string.Join(",",new[]{x.Time.ToString("O",CultureInfo.InvariantCulture),Num(x.Cpu),Num(x.Gpu),Num(x.Ram),Num(x.CpuTemp),Num(x.GpuTemp),Num(x.Download),Num(x.Upload),Num(x.Fps)}));
        return b.ToString();
    }
}
internal static class PowerPlanParser
{
    private static readonly Regex GuidPattern=new(@"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static List<PowerPlan> Parse(string text)
    {
        var result=new List<PowerPlan>();var seen=new HashSet<Guid>();
        foreach(string line in text.Split('\n')){
            var match=GuidPattern.Match(line);
            if(!match.Success||!Guid.TryParse(match.Value,out var id)||!seen.Add(id))continue;
            string tail=line[(match.Index+match.Length)..].Trim().TrimEnd('*').Trim();
            if(tail.StartsWith("(")&&tail.EndsWith(")"))tail=tail[1..^1];
            result.Add(new(id,string.IsNullOrWhiteSpace(tail)?id.ToString():tail));
        }
        return result;
    }
}
