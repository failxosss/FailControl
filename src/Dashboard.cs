using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Text;
namespace FailControl;

internal sealed partial class MainForm
{
    private UsageStrip? storageBar;
    private Sparkline? downloadGraph;
    private readonly Queue<double?> netTrail=new();
    private PlanState plans=new(new(),null,null);
    private ComboBox? planCombo;
    private bool planBusy;
    private ListBox? shortcutList;
    private string processQuery="";
    private bool recording;
    private DateTime recordStart;
    private readonly List<PerformanceSample> samples=new();
    private DateTime lastRecordedFps=DateTime.MinValue;
    private string recordNotice="Připraveno k měření.";
    private Button? recordButton;
    private bool checkBusy;
    private bool gameSession,gameOverlayCreated;

    // Compact original dashboard: all cards expose an actual measurement or action.
    private void NewHome(TableLayoutPanel t)
    {
        var top=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=3,RowCount=3,Height=503,Margin=Padding.Empty,BackColor=Bg};
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,36));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));
        top.RowStyles.Add(new RowStyle(SizeType.Absolute,178));
        top.RowStyles.Add(new RowStyle(SizeType.Absolute,167));
        top.RowStyles.Add(new RowStyle(SizeType.Absolute,158));
        Row(t,top,9);
        TableLayoutPanel Tile(int col,int row,string title)
        {
            var c=new RoundedTable{Dock=DockStyle.Fill,BackColor=PanelColor,Padding=new Padding(13,10,13,8),Margin=new Padding(0,0,8,8),ColumnCount=1,RowCount=0};
            c.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));top.Controls.Add(c,col,row);
            Line(c,title,11,Ink,true);return c;
        }
        var hero=Tile(0,0,"Můj počítač");
        Line(hero,Environment.MachineName,18,Ink,true,"deviceName");
        Line(hero,"●  Čekám na živá data",9,Green,true,"liveIndicator");
        Line(hero,"—",9,Muted,false,"powerBrief");
        Buttons(hero,ActionBtn("Zobrazit hardware",()=>ShowPage("hardware"),false,154));
        void Processor(bool cpu,int col)
        {
            var card=Tile(col,0,cpu?"Procesor":"Grafická karta");
            var metric=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=2,RowCount=1,Height=83,Margin=Padding.Empty,BackColor=Color.Transparent};
            metric.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));metric.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,88));
            var text=Stack(Color.Transparent);
            Line(text,"—",22,Ink,true,cpu?"cpu":"gpu");
            var name=Line(text,"Načítám model…",8,Muted,false,cpu?"cpuName":"gpuName");
            name.AutoSize=false;name.Height=30;name.AutoEllipsis=true;
            var gauge=new TemperatureGauge{Height=78,Dock=DockStyle.Fill,Accent=cpu?Cyan:Violet,BackColor=Color.Transparent};
            if(cpu)cpuGauge=gauge;else gpuGauge=gauge;metric.Controls.Add(text,0,0);metric.Controls.Add(gauge,1,0);Row(card,metric,2);
            var bar=new UsageStrip{Height=5,Accent=cpu?Cyan:Violet};if(cpu)cpuBar=bar;else gpuBar=bar;Row(card,bar,2);
        }
        Processor(true,1);Processor(false,2);
        var ram=Tile(0,1,"Paměť RAM");Line(ram,"—",23,Ink,true,"ram");Line(ram,"—",10,Muted,false,"ramDetail");ramBar=new UsageStrip{Height=5,Accent=Violet};Row(ram,ramBar,2);
        Buttons(ram,ActionBtn("Aktivní procesy",()=>ShowPage("apps"),false,147));
        var disk=Tile(1,1,"Úložiště");Line(disk,"—",23,Ink,true,"diskUsed");Line(disk,"—",9,Muted,false,"diskFree");storageBar=new UsageStrip{Height=5,Accent=Green};Row(disk,storageBar,2);
        Buttons(disk,AsyncBtn("Vyčistit soubory",CleanupDialog,false,150));
        var network=Tile(2,1,"Síť");Line(network,"—",19,Ink,true,"download");Line(network,"—",9,Muted,false,"upload");
        downloadGraph=new Sparkline{Height=45,Dock=DockStyle.Top,BackColor=PanelColor};Row(network,downloadGraph,0);
        var health=Tile(0,2,"Centrum diagnostiky");
        Line(health,"—",22,Green,true,"issueCount");
        Line(health,"Aktuální upozornění",9,Muted);
        Buttons(health,AsyncBtn("Spustit kontrolu",RunCheck,true,155));
        var game=Tile(1,2,"Herní panel");Line(game,"—",22,Green,true,"fps");var target=Line(game,"Čekám na hru",9,Muted,false,"fpsTarget");target.AutoSize=false;target.Height=24;target.AutoEllipsis=true;
        Buttons(game,ActionBtn("Herní panel",()=>ShowPage("gaming"),false,110),ActionBtn("Relace",ToggleGamingSession,true,90));
        var tools=Tile(2,2,"Nástroje");
        Line(tools,"—",10,Muted,false,"activePlan");
        Buttons(tools,ActionBtn("Napájení",()=>ShowPage("power"),false,102),ActionBtn("Chlazení",()=>ShowPage("fans"),false,102));
        Buttons(tools,ActionBtn("Záznam výkonu",()=>ShowPage("history"),false,150));

        var chart=Card(t,"Výkon v čase","CPU, GPU a RAM • posledních 60 skutečných vzorků");trend=new TrendGraph{Height=138,Dock=DockStyle.Top,BackColor=PanelColor};Row(chart,trend,2);
        var state=Card(t,"Upozornění");Line(state,"—",10,Muted,false,"notice");
        Line(state,diagnosticNotice,9,Muted,false,"diagNotice");
        Buttons(state,ActionBtn("Otevřít diagnostiku",()=>ShowPage("diagnostics"),false,190));
    }
    private void PowerControl(TableLayoutPanel t)
    {
        var c=Card(t,"Napájecí profil Windows","Změna použije pouze existující systémový profil. Žádné přetaktování, změna firmwaru ani tvorba skrytých plánů.");
        Line(c,"Načítám dostupné profily…",11,Green,true,"activePlan");
        planCombo=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Side,ForeColor=Ink,Font=F(11),Enabled=false};
        Row(c,planCombo,5);
        Buttons(c,AsyncBtn("Použít profil",ApplyPlan,true,160),AsyncBtn("Obnovit profily",LoadPlans,false,160));
        Line(c,"Vyšší výkon může zvýšit spotřebu a teplotu. Dostupnost profilů určuje Windows a výrobce.",9,Muted);
        PaintPlans();
    }
    private async Task LoadPlans()
    {
        if(planBusy||closed)return;planBusy=true;
        try{plans=await PowerPlans.Read(life.Token);if(!closed)PaintPlans();}
        catch(Exception ex){if(!closed){plans=new(new(),null,ex.Message);PaintPlans();}}
        finally{planBusy=false;}
    }
    private void PaintPlans()
    {
        var active=plans.Plans.FirstOrDefault(x=>x.Id==plans.Active);
        Set("activePlan",active!=null?"Aktivní: "+active.Name:plans.Error!=null?"Profil nedostupný: "+Integration.Short(plans.Error,100):"Aktivní profil: nezjištěno",active!=null?Green:Muted);
        var box=planCombo;if(box==null||box.IsDisposed)return;
        var selected=(box.SelectedItem as PowerPlan)?.Id;
        box.Items.Clear();foreach(var plan in plans.Plans)box.Items.Add(plan);
        box.Enabled=box.Items.Count>0;
        var desired=plans.Plans.FindIndex(x=>x.Id==(selected??plans.Active));
        box.SelectedIndex=desired>=0?desired:box.Items.Count>0?0:-1;
    }
    private async Task ApplyPlan()
    {
        if(planBusy||planCombo?.SelectedItem is not PowerPlan selected)return;
        if(MessageBox.Show(this,$"Aktivovat napájecí profil „{selected.Name}“? Změna platí i mimo FailControl.","Napájení",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        planBusy=true;
        try{
            var error=await PowerPlans.Apply(selected.Id,life.Token);
            plans=await PowerPlans.Read(life.Token);if(closed)return;
            PaintPlans();message=error==null?"Profil aktivován a ověřen.":"Profil nebyl potvrzen: "+error;UpdateFooter();
            MessageBox.Show(this,message,"Napájení",MessageBoxButtons.OK,error==null?MessageBoxIcon.Information:MessageBoxIcon.Warning);
        }finally{planBusy=false;}
    }
    private async Task RunCheck()
    {
        if(checkBusy||closed)return;checkBusy=true;
        try{
            ShowPage("diagnostics");await LoadDiagnostics();
            if(inventory.Count==0)await LoadInventory();
            if(snap==null)await ReadLive();
            if(!closed){message="Kontrola dokončena: "+diagnosticNotice;UpdateFooter();}
        }finally{checkBusy=false;}
    }
    private void Apps(TableLayoutPanel t)
    {
        var c=Card(t,"Moje knihovna","Vytvoř si vlastní zkratky ke hrám nebo aplikacím. Spuštění je vždy ruční.");
        shortcutList=new ListBox{Height=132,Dock=DockStyle.Top,BackColor=Side,ForeColor=Ink,Font=F(11),BorderStyle=BorderStyle.FixedSingle};
        Row(c,shortcutList,5);RefreshShortcuts();
        Buttons(c,ActionBtn("Přidat aplikaci",AddShortcut,true,153),ActionBtn("Spustit vybranou",LaunchShortcut,false,166),ActionBtn("Odebrat zkratku",RemoveShortcut,false,159));
        var processes=Card(t,"Běžící procesy","Až 250 dostupných procesů seřazených podle využití CPU. Vyber proces pro měření FPS.");
        var search=new TextBox{Dock=DockStyle.Top,PlaceholderText="Filtrovat název nebo PID…",Text=processQuery,BackColor=Side,ForeColor=Ink,Font=F(11),BorderStyle=BorderStyle.FixedSingle};
        search.TextChanged+=(s,e)=>{processQuery=search.Text;RefreshProcesses(snap);};Row(processes,search,6);
        var g=Grid(processes,"processes",345,"Proces / PID","CPU (%)","RAM (MiB)");
        g.Columns[0].FillWeight=54;g.Columns[1].FillWeight=23;g.Columns[2].FillWeight=23;
        Buttons(processes,ActionBtn("Měřit FPS vybraného",()=>{if(g.SelectedRows.Count==0){MessageBox.Show(this,"Nejprve vyber proces.");return;}if(g.SelectedRows[0].Tag is int pid){pinnedPid=pid;fps=null;ShowPage("gaming");if(!prefs.FpsEnabled)MessageBox.Show(this,"Měření FPS je vypnuté. Zapni ho v Nastavení.");}},true,205),ActionBtn("Automatický výběr FPS",()=>{pinnedPid=null;fps=null;ShowPage("gaming");},false,205));
    }
    private void RefreshProcesses(Snapshot? s)
    {
        if(s==null)return;
        var rows=s.Apps.Where(x=>string.IsNullOrWhiteSpace(processQuery)||x.Name.Contains(processQuery.Trim(),StringComparison.OrdinalIgnoreCase)||x.Id.ToString().Contains(processQuery.Trim())).ToList();
        if(grids.TryGetValue("processes",out var g)){
            Fill("processes",rows.Select(x=>new object?[]{x.Name+" ("+x.Id+")",Val(x.Cpu,"","0.0"),Val(x.MemoryMB,"","0")}));
            for(int i=0;i<g.Rows.Count&&i<rows.Count;i++)g.Rows[i].Tag=rows[i].Id;
        }
    }
    private void RefreshShortcuts()
    {
        var list=shortcutList;if(list==null||list.IsDisposed)return;
        list.Items.Clear();foreach(var item in prefs.Shortcuts)list.Items.Add(item);
    }
    private void AddShortcut()
    {
        if(prefs.Shortcuts.Count>=100){MessageBox.Show(this,"Limit je 100 zkratek.");return;}
        using var dlg=new OpenFileDialog{Title="Vyber spustitelný soubor své aplikace",Filter="Aplikace (*.exe)|*.exe",CheckFileExists=true,Multiselect=false};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        string path=Path.GetFullPath(dlg.FileName);
        if(!string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return;
        if(prefs.Shortcuts.Any(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase))){MessageBox.Show(this,"Tato zkratka už existuje.");return;}
        prefs.Shortcuts.Add(new(Path.GetFileNameWithoutExtension(path),path));SavePreferences();RefreshShortcuts();
    }
    private void RemoveShortcut(){if(shortcutList?.SelectedItem is AppShortcut item){prefs.Shortcuts.Remove(item);SavePreferences();RefreshShortcuts();}else MessageBox.Show(this,"Vyber zkratku. Odebrání nemaže soubor.");}
    private void LaunchShortcut()
    {
        if(shortcutList?.SelectedItem is not AppShortcut item){MessageBox.Show(this,"Vyber zkratku.");return;}
        if(!Path.IsPathFullyQualified(item.Path)||!File.Exists(item.Path)||!string.Equals(Path.GetExtension(item.Path),".exe",StringComparison.OrdinalIgnoreCase)){MessageBox.Show(this,"Soubor už není dostupný. Přidej novou zkratku.");return;}
        try{using var p=Process.Start(new ProcessStartInfo(item.Path){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(item.Path)!});message="Předán požadavek na spuštění: "+item.Name;UpdateFooter();}catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    private void ToggleGamingSession()
    {
        if(gameSession){
            gameSession=false;
            recording=false;recordNotice="Herní relace ukončena. Záznam můžeš exportovat.";
            if(gameOverlayCreated&&overlay is {IsDisposed:false}){overlay.Close();overlay=null;}
            gameOverlayCreated=false;message="Herní relace ukončena.";ShowPage("history");return;
        }
        if(recording){MessageBox.Show(this,"Nejdřív ukonči probíhající samostatný záznam.");return;}
        ToggleRecording();if(!recording)return;
        gameSession=true;gameOverlayCreated=overlay==null||overlay.IsDisposed;
        if(gameOverlayCreated)ToggleOverlay();
        if(!prefs.FpsEnabled)message="Relace běží, ale FPS měřič je vypnutý nebo nedostupný. Ostatní dostupné metriky se zaznamenávají.";
        else message="Herní relace běží. Přepni se do hry; ukončení je v Herním panelu.";
        RefreshPage(false);
    }
    private void History(TableLayoutPanel t)
    {
        var c=Card(t,"Herní / výkonnostní záznam","Začni měření před hraním a po skončení ulož CSV. Max. 30 minut nebo 900 vzorků. Sběr nic neodesílá.");
        Line(c,"—",24,Violet,true,"recordState");Line(c,recordNotice,10,Muted,false,"recordNotice");
        recordButton=ActionBtn(gameSession?"Ukončit relaci":recording?"Zastavit měření":"Spustit měření",ToggleRecording,true,175);
        Buttons(c,recordButton,ActionBtn("Exportovat CSV",ExportHistory,false,160),ActionBtn("Vymazat záznam",ClearHistory,false,160));
        if(gameSession)Buttons(c,ActionBtn("Ukončit herní relaci",ToggleGamingSession,true,190));
        var stats=Card(t,"Naměřené hodnoty","Graf posledních 60 zaznamenaných vzorků");Line(stats,"—",12,Ink,true,"recordStats");
        Line(stats,"—",11,Muted,false,"recordTemps");Line(stats,"FPS v CSV je pouze nový vzorek PresentMon, nikoli odhad FPS hry.",9,Muted);
        trend=new TrendGraph{Height=205,Dock=DockStyle.Top,BackColor=PanelColor};Row(stats,trend,0);
    }
    private void ToggleRecording()
    {
        if(gameSession){ToggleGamingSession();return;}
        if(recording){recording=false;recordNotice="Měření zastaveno. Záznam můžeš exportovat.";}
        else{
            if(samples.Count>0&&MessageBox.Show(this,"Nové měření nahradí předchozí neexportovaný záznam. Pokračovat?","Záznam",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            samples.Clear();recordStart=DateTime.Now;lastRecordedFps=DateTime.MinValue;recording=true;recordNotice="Probíhá měření. Přepni se do hry.";
        }
        RefreshPage(false);
    }
    private void RecordSample(Snapshot s)
    {
        if(!recording)return;
        if(samples.Count>=900||DateTime.Now-recordStart>=TimeSpan.FromMinutes(30)){recording=false;recordNotice="Dosažen limit měření. Exportuj záznam.";return;}
        double? fpsValue=null;
        if(fps!=null&&fps.Time>=recordStart&&fps.Time>lastRecordedFps&&prefs.FpsEnabled&&DateTime.Now-fps.Time<TimeSpan.FromSeconds(16)){lastRecordedFps=fps.Time;fpsValue=fps.Fps;}
        samples.Add(new(s.Time,s.Cpu,s.Gpu,s.Ram,s.CpuTemp,s.GpuTemp,s.DownloadMbps,s.UploadMbps,fpsValue));
    }
    private void ClearHistory(){if(recording){MessageBox.Show(this,"Nejdřív ukonči měření.");return;}if(samples.Count>0&&MessageBox.Show(this,"Vymazat naměřené vzorky z paměti?","Záznam",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;samples.Clear();recordNotice="Připraveno k měření.";RefreshPage(false);}
    private void ExportHistory()
    {
        if(samples.Count==0){MessageBox.Show(this,"Zatím není co exportovat. Spusť měření.");return;}
        using var d=new SaveFileDialog{Filter="CSV soubor (*.csv)|*.csv",FileName="FailControl-vykon-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".csv",OverwritePrompt=true,AddExtension=true};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        try{File.WriteAllText(d.FileName,PerformanceLog.Csv(samples.ToArray()),new UTF8Encoding(true));message="Záznam uložen: "+samples.Count+" vzorků.";UpdateFooter();MessageBox.Show(this,message);}catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    private void PersonalSettings(TableLayoutPanel t)
    {
        var c=Card(t,"Chování aplikace");
        var launch=new StudioToggle{Text="Spustit FailControl při přihlášení do Windows",AutoSize=true,Checked=OwnStartup.Enabled(),Enabled=OwnStartup.Available,ForeColor=Ink,Font=F(10)};
        bool reverting=false;
        launch.CheckedChanged+=(s,e)=>{if(reverting)return;try{OwnStartup.Set(launch.Checked);}catch(Exception ex){reverting=true;launch.Checked=OwnStartup.Enabled();reverting=false;MessageBox.Show(this,ex.Message);}};Row(c,launch,10);
        Line(c,"Interval živého měření (sekundy)",10,Muted);
        var interval=new NumericUpDown{Minimum=2,Maximum=10,Value=prefs.IntervalSeconds,Width=90,BackColor=Side,ForeColor=Ink,Font=F(11)};
        interval.ValueChanged+=(s,e)=>{prefs.IntervalSeconds=(int)interval.Value;liveTimer.Interval=prefs.IntervalSeconds*1000;SavePreferences();};Row(c,interval,4);
    }
    private void RefreshExtras(Snapshot? s,FpsResult? f)
    {
        var local=s?.Drives.FirstOrDefault(x=>x.Name.Equals(Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase))??s?.Drives.FirstOrDefault();
        double? used=local is {TotalGB:>0}?100*(1-local.FreeGB/local.TotalGB):null;
        Set("gameSession",gameSession?"Herní relace aktivní · záznam a overlay":"Herní relace vypnutá");
        Set("diskUsed",Val(used," %"));Set("diskFree",local!=null?local.Name+" · "+Val(local.FreeGB," GiB","0.0")+" volno":"Kapacita nedostupná");
        if(storageBar!=null)storageBar.Reading=used;
        downloadGraph?.Set(netTrail.ToArray());
        if(page=="home"){var active=plans.Plans.FirstOrDefault(x=>x.Id==plans.Active);Set("activePlan",active==null?"Napájení a chlazení":"Profil: "+active.Name);}
        if(page=="diagnostics"){
            Set("checkCooling","Chlazení: CPU "+Val(s?.CpuTemp," °C")+" · GPU "+Val(s?.GpuTemp," °C"));
            Set("checkDisk","Disky: "+(s?.Drives.Count>0?string.Join(" · ",s.Drives.Select(x=>x.Name+" "+Val(x.FreeGB," GiB","0.0")+" volno")):"nedostupné"));
            Set("checkBattery","Baterie: "+(s?.Battery.Note??"nedostupné"));
            var knownDisk=inventory.Where(x=>x.Category=="Stav disku").ToArray();
            Set("checkDevices",knownDisk.Length>0?"Stav fyzických disků: "+string.Join(" · ",knownDisk.Select(x=>x.Name+" "+x.Detail)):"Stav fyzických disků: nedostupný nebo zatím nenačtený.");
        }
        if(page=="history"){
            Set("recordState",recording?"●  Měření":samples.Count>0?"Ukončeno":"Připraveno",recording?Green:Ink);
            Set("recordNotice",recordNotice+"  •  "+samples.Count+" vzorků.");
            if(recordButton is {IsDisposed:false})recordButton.Text=gameSession?"Ukončit relaci":recording?"Zastavit měření":"Spustit měření";
            double? Avg(IEnumerable<double?> vals)=>vals.Where(x=>x.HasValue).DefaultIfEmpty(null).Average();
            double? Max(IEnumerable<double?> vals)=>vals.Where(x=>x.HasValue).DefaultIfEmpty(null).Max();
            Set("recordStats","Průměr CPU "+Val(Avg(samples.Select(x=>x.Cpu))," %","0.0")+"  ·  GPU "+Val(Avg(samples.Select(x=>x.Gpu))," %","0.0")+"  ·  RAM "+Val(Avg(samples.Select(x=>x.Ram))," %","0.0"));
            Set("recordTemps","Max. CPU "+Val(Max(samples.Select(x=>x.CpuTemp))," °C")+"  ·  GPU "+Val(Max(samples.Select(x=>x.GpuTemp))," °C")+"  ·  FPS vzorků "+samples.Count(x=>x.Fps.HasValue));
        }
    }
}
internal sealed class Sparkline:Control
{
    private double?[] samples=Array.Empty<double?>();
    internal Sparkline(){DoubleBuffered=true;ResizeRedraw=true;}
    internal void Set(double?[] s){samples=s;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(Width<4||Height<4)return;
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;double max=Math.Max(1,samples.Where(x=>x.HasValue).DefaultIfEmpty(1).Max()??1);
        using var pen=new Pen(MainForm.Violet,1.8f);using var fill=new LinearGradientBrush(ClientRectangle,Color.FromArgb(95,MainForm.Violet),Color.FromArgb(0,MainForm.Violet),LinearGradientMode.Vertical);
        var points=new List<PointF>();
        void Draw(){if(points.Count>=2){var polygon=new List<PointF>(points){new(points[^1].X,Height-2),new(points[0].X,Height-2)};e.Graphics.FillPolygon(fill,polygon.ToArray());e.Graphics.DrawLines(pen,points.ToArray());}points.Clear();}
        for(int i=0;i<samples.Length;i++){if(samples[i] is not double val){Draw();continue;}points.Add(new(Width-2-(samples.Length-1-i)*(Width-4)/59f,Height-3-(float)Math.Clamp(val/max,0,1)*(Height-7)));}Draw();
    }
}
internal sealed class StudioButton:Button
{
    private bool hovering;
    internal StudioButton(){DoubleBuffered=true;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hovering=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovering=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<3||Height<3)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor??MainForm.Bg);using var path=Shapes.Round(new Rectangle(0,0,Width-1,Height-1),8);
        var color=Enabled?(hovering?ControlPaint.Light(BackColor,.18f):BackColor):MainForm.Edge;
        using var b=new SolidBrush(color);e.Graphics.FillPath(b,path);
        if(FlatAppearance.BorderSize>0){using var p=new Pen(FlatAppearance.BorderColor);e.Graphics.DrawPath(p,path);}
        var rect=new Rectangle(Padding.Left,Padding.Top,Math.Max(1,Width-Padding.Horizontal),Math.Max(1,Height-Padding.Vertical));
        TextRenderer.DrawText(e.Graphics,Text,Font,rect,Enabled?ForeColor:MainForm.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|(TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(4,4,Width-8,Height-8));
    }
}
internal sealed class StudioToggle:CheckBox
{
    internal StudioToggle(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;AutoSize=true;}
    public override Size GetPreferredSize(Size proposedSize)=>new(TextRenderer.MeasureText(Text,Font).Width+55,Math.Max(30,Font.Height+8));
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor??MainForm.PanelColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var track=new Rectangle(2,(Height-18)/2,36,18);using var path=Shapes.Round(track,9);
        using var b=new SolidBrush(Checked&&Enabled?MainForm.Green:MainForm.Edge);e.Graphics.FillPath(b,path);
        using var knob=new SolidBrush(Enabled?MainForm.Ink:MainForm.Muted);e.Graphics.FillEllipse(knob,Checked?track.Right-16:track.Left+2,track.Top+2,14,14);
        TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(46,0,Math.Max(1,Width-46),Height),Enabled?ForeColor:MainForm.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(0,0,Width-1,Height-1));
    }
}
