using System.Globalization;
using System.Text;
namespace FailControl;

internal record SensorReading(string Device, string DeviceType, string Name, string Type, double Value);
internal record DriveReading(string Name, string Format, double TotalGB, double FreeGB);
internal record BatteryReading(bool Known, bool? Ac, bool? Present, bool? Charging, double? Percent, double? Health, string Note);
internal record AppReading(int Id, string Name, double MemoryMB, double? Cpu);
internal record InventoryItem(string Category, string Name, string Detail);
internal record DiagnosticItem(DateTime? Time, string Provider, int Id, string Level, string Message);
internal record InventoryResult(List<InventoryItem> Items, List<string> Errors);
internal record DiagnosticsResult(List<DiagnosticItem> Items, string? Error);
internal sealed class Snapshot
{
    internal DateTime Time {get;init;} = DateTime.Now;
    internal double? Cpu {get;set;}
    internal double? Ram {get;set;}
    internal double? RamUsedGB {get;set;}
    internal double? RamTotalGB {get;set;}
    internal double? Gpu {get;set;}
    internal double? CpuTemp {get;set;}
    internal double? GpuTemp {get;set;}
    internal double? DownloadMbps {get;set;}
    internal double? UploadMbps {get;set;}
    internal double? DiskReadMBps {get;set;}
    internal double? DiskWriteMBps {get;set;}
    internal List<SensorReading> Sensors {get;init;} = new();
    internal List<DriveReading> Drives {get;init;} = new();
    internal List<AppReading> Apps {get;init;} = new();
    internal BatteryReading Battery {get;set;} = new(false,null,null,null,null,null,"Nezjištěno");
    internal string? SensorStatus {get;set;}
    internal string? Error {get;set;}
}
internal sealed record FpsResult(int Pid,string Name,double? Fps,double? P95Ms,double? Low1,int Frames,DateTime Time,string? Error)
{
    internal static FpsResult Unknown(int pid,string name,string error)=>new(pid,name,null,null,null,0,DateTime.Now,error);
}
internal static class Metrics
{
    internal static double? CpuPercent(ulong idle0,ulong kernel0,ulong user0,ulong idle1,ulong kernel1,ulong user1)
    {
        if(idle1<idle0||kernel1<kernel0||user1<user0)return null;
        double total=(double)(kernel1-kernel0)+(user1-user0), idle=idle1-idle0;
        if(total<=0||idle>total)return null;
        return Math.Clamp(100*(total-idle)/total,0,100);
    }
    internal static double? BatteryHealth(double design,double full)
    {
        if(!double.IsFinite(design)||!double.IsFinite(full)||design<=0||full<=0||design>1e7||full>1e7)return null;
        return 100*full/design;
    }
    internal static string? ChargingNotice(bool? ac,bool? present,bool? charging,double? percent)
    {
        if(present==true&&ac==true&&charging==false&&percent is < 80)
            return "Síť je připojená, ale Windows nehlásí nabíjení. Může jít o nabíjecí limit nebo dočasnou ochranu baterie; nejde o potvrzenou závadu nabíječky.";
        return null;
    }
    internal static List<string> CsvFields(string line)
    {
        var result=new List<string>();var b=new StringBuilder();bool quoted=false;
        for(int i=0;i<line.Length;i++){
            char c=line[i];
            if(c=='"'){if(quoted&&i+1<line.Length&&line[i+1]=='"'){b.Append('"');i++;}else quoted=!quoted;}
            else if(c==','&&!quoted){result.Add(b.ToString());b.Clear();}else b.Append(c);
        }
        result.Add(b.ToString());return result;
    }
    internal static FpsResult ParsePresentMon(string csv,int pid,string name)
    {
        using var reader=new StringReader(csv);int idxPid=-1,idxMs=-1,idxChain=-1;var groups=new Dictionary<string,List<double>>();
        string? line;
        while((line=reader.ReadLine())!=null)
        {
            if(string.IsNullOrWhiteSpace(line))continue;
            var fields=CsvFields(line);
            if(idxMs<0){
                idxPid=fields.FindIndex(x=>x.Trim().TrimStart('\ufeff').Equals("ProcessID",StringComparison.OrdinalIgnoreCase));
                idxMs=fields.FindIndex(x=>x.Trim().TrimStart('\ufeff').Equals("MsBetweenPresents",StringComparison.OrdinalIgnoreCase));
                idxChain=fields.FindIndex(x=>x.Trim().Equals("SwapChainAddress",StringComparison.OrdinalIgnoreCase));
                if(idxPid<0||idxMs<0){idxMs=-1;continue;}
                continue;
            }
            if(fields.Count<=Math.Max(idxPid,idxMs))continue;
            if(!int.TryParse(fields[idxPid],out int p)||p!=pid)continue;
            if(!double.TryParse(fields[idxMs],NumberStyles.Float,CultureInfo.InvariantCulture,out double ms)||!double.IsFinite(ms)||ms<=0||ms>10000)continue;
            string chain=idxChain>=0&&idxChain<fields.Count?fields[idxChain]:"default";
            if(!groups.TryGetValue(chain,out var list))groups[chain]=list=new();
            list.Add(ms);
        }
        if(idxMs<0)return FpsResult.Unknown(pid,name,"PresentMon nevrátil očekávaný CSV formát.");
        var frames=groups.Values.OrderByDescending(x=>x.Count).FirstOrDefault();
        if(frames==null||frames.Count<5)return FpsResult.Unknown(pid,name,"V měřeném okně nebylo dostatek snímků.");
        double mean=frames.Average();var sorted=frames.OrderBy(x=>x).ToArray();
        double p95=sorted[(int)Math.Ceiling(sorted.Length*0.95)-1];
        double? low=sorted.Length>=100?1000/sorted.TakeLast(Math.Max(1,(int)Math.Ceiling(sorted.Length*.01))).Average():null;
        return new FpsResult(pid,name,1000/mean,p95,low,frames.Count,DateTime.Now,null);
    }
}
