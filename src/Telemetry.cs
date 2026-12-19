using LibreHardwareMonitor.Hardware;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Globalization;

namespace FailControl;

internal sealed class Telemetry : IDisposable
{
    private Computer? computer;
    private bool triedSensors;
    private string? sensorFailure;
    private (ulong idle,ulong kernel,ulong user)? previousCpu;
    private (long received,long sent,long tick)? previousNetwork;
    private readonly Dictionary<int,(TimeSpan Cpu,long Tick)> processPrevious=new();
    private DateTime lastBatteryCheck=DateTime.MinValue;
    private double? batteryHealth;
    private List<DriveReading> drives=new();
    private DateTime lastDriveCheck=DateTime.MinValue;
    private DateTime lastDiskIoCheck=DateTime.MinValue;private double? diskRead,diskWrite;

    [StructLayout(LayoutKind.Sequential)] internal struct FileTime { public uint Low,High; internal ulong Value=>((ulong)High<<32)|Low; }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemTimes(out FileTime idle,out FileTime kernel,out FileTime user);
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Length,Load;public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual; }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [StructLayout(LayoutKind.Sequential)] private struct PowerStatus { public byte ACLineStatus,BatteryFlag,BatteryLifePercent,SystemStatusFlag;public uint BatteryLifeTime,BatteryFullLifeTime; }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);

    internal static int ForegroundPid(){try{var window=GetForegroundWindow();GetWindowThreadProcessId(window,out uint pid);return (int)pid;}catch{return 0;}}
    internal Snapshot Read(bool sensorsEnabled)
    {
        var s=new Snapshot();
        try{
            if(GetSystemTimes(out var idle,out var kernel,out var user)){
                if(previousCpu is {} old)s.Cpu=Metrics.CpuPercent(old.idle,old.kernel,old.user,idle.Value,kernel.Value,user.Value);
                previousCpu=(idle.Value,kernel.Value,user.Value);
            }
            var mem=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
            if(GlobalMemoryStatusEx(ref mem)&&mem.TotalPhysical>0&&mem.AvailablePhysical<=mem.TotalPhysical){
                s.RamUsedGB=(mem.TotalPhysical-mem.AvailablePhysical)/1073741824d;s.RamTotalGB=mem.TotalPhysical/1073741824d;
                s.Ram=100d*(mem.TotalPhysical-mem.AvailablePhysical)/mem.TotalPhysical;
            }
        }catch(Exception e){s.Error=e.Message;}
        if(sensorsEnabled)ReadHardware(s);
        else{if(computer!=null){try{computer.Close();}catch{}computer=null;}triedSensors=false;s.SensorStatus="Čtení pokročilých senzorů je vypnuté.";}
        try{
            if(DateTime.Now-lastBatteryCheck>TimeSpan.FromMinutes(3)){lastBatteryCheck=DateTime.Now;batteryHealth=ReadHealth();}
            s.Battery=ReadBattery(batteryHealth);
        }catch(Exception e){s.Battery=new(false,null,null,null,null,null,e.Message);}
        try{
            if(DateTime.Now-lastDriveCheck>TimeSpan.FromSeconds(15)){
                lastDriveCheck=DateTime.Now;drives=ReadDrives();
            }
            s.Drives.AddRange(drives);
            if(DateTime.Now-lastDiskIoCheck>TimeSpan.FromSeconds(5)){
                lastDiskIoCheck=DateTime.Now;diskRead=null;diskWrite=null;
                try{var row=Query("root\\cimv2","SELECT DiskReadBytesPersec, DiskWriteBytesPersec FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name='_Total'").FirstOrDefault();if(row!=null){diskRead=D(row,"DiskReadBytesPersec")/1e6;diskWrite=D(row,"DiskWriteBytesPersec")/1e6;}}catch{}
            }
            s.DiskReadMBps=diskRead;s.DiskWriteMBps=diskWrite;
        }catch{}
        try{
            long received=0,sent=0;
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback||nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
                try{var stats=nic.GetIPStatistics();received+=stats.BytesReceived;sent+=stats.BytesSent;}catch{}
            }
            long now=Stopwatch.GetTimestamp();
            if(previousNetwork is {} prev&&now>prev.tick&&received>=prev.received&&sent>=prev.sent){
                double sec=(now-prev.tick)/(double)Stopwatch.Frequency;
                if(sec>=0.2 && sec<30){s.DownloadMbps=(received-prev.received)*8/sec/1e6;s.UploadMbps=(sent-prev.sent)*8/sec/1e6;}
            }
            previousNetwork=(received,sent,now);
        }catch{}
        try{s.Apps.AddRange(ReadProcesses());}catch{}
        s.Time=DateTime.Now;return s;
    }

    private void ReadHardware(Snapshot s)
    {
        if(!triedSensors){
            triedSensors=true;
            try{
                computer=new Computer{IsCpuEnabled=true,IsGpuEnabled=true,IsMemoryEnabled=true,IsMotherboardEnabled=true,IsStorageEnabled=true,IsControllerEnabled=true,IsNetworkEnabled=true};
                computer.Open();
            }catch(Exception e){sensorFailure=e.Message;try{computer?.Close();}catch{}computer=null;}
        }
        if(computer!=null){
            try{
                foreach(var hardware in computer.Hardware) ReadNode(hardware,hardware.HardwareType.ToString(),s.Sensors);
                s.SensorStatus=s.Sensors.Count>0?"LibreHardwareMonitor – dostupné senzory":"Žádné aktivní senzory nebyly zpřístupněny.";
            }catch(Exception e){s.SensorStatus="Část senzorů není dostupná: "+e.Message;}
        }else s.SensorStatus="Senzory nedostupné: "+(sensorFailure??"neznámý důvod");
        s.CpuTemp=MaxSensor(s.Sensors.Where(x=>x.DeviceType=="Cpu"&&x.Type=="Temperature"&&(x.Name.Contains("Package",StringComparison.OrdinalIgnoreCase)||x.Name.Contains("Tctl",StringComparison.OrdinalIgnoreCase))));
        s.CpuTemp??=MaxSensor(s.Sensors.Where(x=>x.DeviceType=="Cpu"&&x.Type=="Temperature"));
        s.GpuTemp=MaxSensor(s.Sensors.Where(x=>x.DeviceType.StartsWith("Gpu",StringComparison.OrdinalIgnoreCase)&&x.Type=="Temperature"&&x.Name.Contains("Core",StringComparison.OrdinalIgnoreCase)));
        s.GpuTemp??=MaxSensor(s.Sensors.Where(x=>x.DeviceType.StartsWith("Gpu",StringComparison.OrdinalIgnoreCase)&&x.Type=="Temperature"));
        s.Gpu=MaxSensor(s.Sensors.Where(x=>x.DeviceType.StartsWith("Gpu",StringComparison.OrdinalIgnoreCase)&&x.Type=="Load"&&(x.Name.Contains("Core",StringComparison.OrdinalIgnoreCase)||x.Name.Contains("D3D 3D",StringComparison.OrdinalIgnoreCase))&&x.Value>=0&&x.Value<=100));
    }
    private static double? MaxSensor(IEnumerable<SensorReading> readings)=>readings.Select(x=>(double?)x.Value).DefaultIfEmpty(null).Max();
    private static void ReadNode(IHardware h,string top,List<SensorReading> output)
    {
        try{
            h.Update();
            foreach(var sensor in h.Sensors){
                if(sensor.Value is float value&&float.IsFinite(value))output.Add(new(h.Name,top,sensor.Name,sensor.SensorType.ToString(),value));
            }
        }catch{}
        foreach(var child in h.SubHardware)ReadNode(child,top,output);
    }
    private static BatteryReading ReadBattery(double? health)
    {
        if(!GetSystemPowerStatus(out var p))return new(false,null,null,null,null,health,"Windows nevrátil stav napájení.");
        bool? ac=p.ACLineStatus switch{0=>false,1=>true,_=>null};
        bool? present=p.BatteryFlag==255?null:(p.BatteryFlag&128)==0;
        bool? charging=present==true&&p.BatteryFlag!=255?(p.BatteryFlag&8)!=0:null;
        double? percent=present==true&&p.BatteryLifePercent<=100?p.BatteryLifePercent:null;
        string note=Metrics.ChargingNotice(ac,present,charging,percent)??(present==false?"Windows hlásí zařízení bez baterie.":ac==true&&charging==true?"Windows hlásí nabíjení.":ac==false?"Napájení z baterie podle Windows.":"Stav je uveden tak, jak jej hlásí Windows.");
        return new(true,ac,present,charging,percent,health,note);
    }
    private static double? ReadHealth()
    {
        try{
            var designs=Query("root\\wmi","SELECT InstanceName, DesignedCapacity FROM BatteryStaticData").ToDictionary(x=>S(x,"InstanceName"),x=>D(x,"DesignedCapacity"),StringComparer.OrdinalIgnoreCase);
            var full=Query("root\\wmi","SELECT InstanceName, FullChargedCapacity FROM BatteryFullChargedCapacity");
            double sum=0,baseSum=0;
            foreach(var row in full)if(designs.TryGetValue(S(row,"InstanceName"),out var design)&&design is double dd&&D(row,"FullChargedCapacity") is double ff&&Metrics.BatteryHealth(dd,ff)!=null){baseSum+=dd;sum+=ff;}
            return Metrics.BatteryHealth(baseSum,sum);
        }catch{return null;}
    }
    private static List<DriveReading> ReadDrives()
    {
        var result=new List<DriveReading>();
        foreach(var d in DriveInfo.GetDrives()){
            try{if(d.IsReady&&(d.DriveType==DriveType.Fixed||d.DriveType==DriveType.Removable))result.Add(new(d.Name,d.DriveFormat,d.TotalSize/1073741824d,d.AvailableFreeSpace/1073741824d));}catch{}
        }
        return result;
    }
    private List<AppReading> ReadProcesses()
    {
        var rows=new List<AppReading>();var next=new Dictionary<int,(TimeSpan Cpu,long Tick)>();long tick=Stopwatch.GetTimestamp();
        foreach(var p in Process.GetProcesses()){
            using(p){
                try{
                    int id=p.Id;var cpu=p.TotalProcessorTime;double? load=null;
                    if(processPrevious.TryGetValue(id,out var old)&&tick>old.Tick&&cpu>=old.Cpu){
                        var sec=(tick-old.Tick)/(double)Stopwatch.Frequency;
                        if(sec>0.2&&sec<30)load=Math.Clamp((cpu-old.Cpu).TotalSeconds/sec/Environment.ProcessorCount*100,0,100);
                    }
                    next[id]=(cpu,tick);rows.Add(new(id,p.ProcessName,p.WorkingSet64/1048576d,load));
                }catch{}
            }
        }
        processPrevious.Clear();foreach(var kv in next)processPrevious[kv.Key]=kv.Value;
        return rows.OrderByDescending(x=>x.Cpu??0).ThenByDescending(x=>x.MemoryMB).Take(250).ToList();
    }

    internal static List<Dictionary<string,object?>> Query(string scope,string query)
    {
        using var search=new ManagementObjectSearcher(scope,query,new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(5),ReturnImmediately=true});
        using var results=search.Get();
        var rows=new List<Dictionary<string,object?>>();
        foreach(ManagementObject obj in results){using(obj){var d=new Dictionary<string,object?>(StringComparer.OrdinalIgnoreCase);foreach(PropertyData p in obj.Properties)d[p.Name]=p.Value;rows.Add(d);}}
        return rows;
    }
    private static string S(Dictionary<string,object?> row,string field,string fallback="Nezjištěno")=>row.TryGetValue(field,out var v)&&v!=null&&!string.IsNullOrWhiteSpace(Convert.ToString(v,CultureInfo.InvariantCulture))?Convert.ToString(v,CultureInfo.InvariantCulture)??fallback:fallback;
    private static double? D(Dictionary<string,object?> row,string field)=>row.TryGetValue(field,out var v)&&v!=null&&double.TryParse(Convert.ToString(v,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:null;
    internal static InventoryResult Inventory()
    {
        var items=new List<InventoryItem>();var errors=new List<string>();
        void Read(string cat,string q,Func<Dictionary<string,object?>,InventoryItem> map,string scope="root\\cimv2"){
            try{foreach(var row in Query(scope,q))items.Add(map(row));}catch(Exception ex){errors.Add(cat+": "+ex.Message);}
        }
        Read("Počítač","SELECT Manufacturer,Model FROM Win32_ComputerSystem",r=>new("Počítač",S(r,"Manufacturer")+" "+S(r,"Model"),"Model zařízení"));
        Read("Windows","SELECT Caption,Version,BuildNumber FROM Win32_OperatingSystem",r=>new("Windows",S(r,"Caption"),"Build "+S(r,"BuildNumber")));
        Read("Procesor","SELECT Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor",r=>new("CPU",S(r,"Name"),S(r,"NumberOfCores")+" jader / "+S(r,"NumberOfLogicalProcessors")+" vláken"));
        Read("Grafika","SELECT Name,DriverVersion FROM Win32_VideoController",r=>new("GPU",S(r,"Name"),"Ovladač "+S(r,"DriverVersion")));
        Read("Paměť","SELECT Manufacturer,Capacity,Speed FROM Win32_PhysicalMemory",r=>new("RAM",S(r,"Manufacturer"),(D(r,"Capacity") is double cap?(cap/1073741824).ToString("0.#")+" GiB":"Nezjištěná kapacita")+" / "+S(r,"Speed")+" MT/s (WMI)"));
        Read("Disk","SELECT Model,Size,Status FROM Win32_DiskDrive",r=>new("Disk",S(r,"Model"),(D(r,"Size") is double sz?(sz/1e9).ToString("0.#")+" GB":"Nezjištěná velikost")+" / WMI stav "+S(r,"Status")));
        Read("Disk health","SELECT FriendlyName,HealthStatus,OperationalStatus FROM MSFT_PhysicalDisk",r=>new("Stav disku",S(r,"FriendlyName"),"HealthStatus: "+(S(r,"HealthStatus") switch{"0"=>"Healthy","1"=>"Warning","2"=>"Unhealthy",_=>"Unknown"})),"root\\Microsoft\\Windows\\Storage");
        Read("Základní deska","SELECT Manufacturer,Product FROM Win32_BaseBoard",r=>new("Deska",S(r,"Manufacturer"),S(r,"Product")));
        Read("Připojená zařízení","SELECT Name,PNPClass,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present=True",r=>new("Zařízení: "+S(r,"PNPClass"),S(r,"Name"),"Kód zařízení: "+S(r,"ConfigManagerErrorCode")));
        return new(items,errors);
    }
    internal static DiagnosticsResult Diagnostics()
    {
        var result=new List<DiagnosticItem>();
        try{
            var query=new EventLogQuery("System",PathType.LogName,"*[System[(Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= 604800000]]]"){ReverseDirection=true};
            using var reader=new EventLogReader(query);
            var allowed=new[]{"WHEA","Kernel-Power","ACPI","Kernel-PnP","Disk","Ntfs","storahci","stornvme","volmgr","Display","nvlddmkm","amdwddmg","iaStor","Kernel-Processor-Power","Battery","DriverFrameworks"};
            for(int i=0;i<800&&result.Count<100;i++){
                using var ev=reader.ReadEvent(TimeSpan.FromSeconds(2));if(ev==null)break;
                string provider=ev.ProviderName??"";
                if(!allowed.Any(prefix=>provider.Contains(prefix,StringComparison.OrdinalIgnoreCase)))continue;
                string msg;try{msg=ev.FormatDescription()??"Popis není k dispozici.";}catch{msg="Popis není k dispozici.";}
                msg=msg.Replace("\r"," ").Replace("\n"," ");if(msg.Length>700)msg=msg[..700]+"…";
                result.Add(new(ev.TimeCreated,provider,ev.Id,ev.Level switch{1=>"Kritická",2=>"Chyba",3=>"Varování",_=>"Jiná"},msg));
            }
            return new(result,null);
        }catch(Exception ex){return new(result,ex.Message);}
    }
    public void Dispose(){try{computer?.Close();}catch{}computer=null;}
}
