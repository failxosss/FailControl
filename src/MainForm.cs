using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;
namespace FailControl;

internal sealed class MainForm:Form
{
    internal static readonly Color Bg=Color.FromArgb(12,14,16), Side=Color.FromArgb(17,19,22), PanelColor=Color.FromArgb(23,25,29), Edge=Color.FromArgb(44,48,54),
        Ink=Color.FromArgb(241,243,250), Muted=Color.FromArgb(174,180,201), Violet=Color.FromArgb(181,155,255), Green=Color.FromArgb(65,218,162), Amber=Color.FromArgb(255,199,112), Red=Color.FromArgb(255,145,155), Cyan=Color.FromArgb(105,201,240);
    private static readonly Dictionary<string,Font> fonts=new();
    private readonly Preferences prefs=Preferences.Load();
    private readonly Telemetry telemetry=new();
    private readonly CancellationTokenSource life=new();
    private readonly System.Windows.Forms.Timer liveTimer=new(){Interval=2000};
    private readonly System.Windows.Forms.Timer fpsTimer=new(){Interval=4500};
    private readonly Dictionary<string,Button> nav=new();
    private readonly Dictionary<string,Label> values=new();
    private readonly Dictionary<string,DataGridView> grids=new();
    private readonly Queue<double?> cpuTrail=new(),gpuTrail=new(),ramTrail=new();
    private readonly Panel content;
    private readonly Label heading,subheading,footer;
    private readonly NotifyIcon tray;
    private List<InventoryItem> inventory=new(),startup=new();
    private List<DiagnosticItem> diagnostics=new();
    private string inventoryNotice="Dosud nenačteno.", diagnosticNotice="Dosud nenačteno.",startNotice="Dosud nenačteno.";
    private Snapshot? snap;private FpsResult? fps;
    private Task<Snapshot>? readTask;
    private bool capturing,invLoading,diagLoading,startLoading,closed;
    private int? pinnedPid;private int lastTarget;
    private string page="home",message="";
    private DateTime lastAlert=DateTime.MinValue;
    private TrendGraph? trend;
    private TemperatureGauge? cpuGauge,gpuGauge;private UsageStrip? cpuBar,gpuBar,ramBar;
    private OverlayWindow? overlay;
    private bool initialized;
    internal static Font F(float size,bool bold=false){string key=size.ToString(System.Globalization.CultureInfo.InvariantCulture)+(bold?"b":"r");if(!fonts.TryGetValue(key,out var f)){f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular);fonts[key]=f;}return f;}

    internal MainForm()
    {
        Text="FailControl • Správa počítače";Font=F(10);BackColor=Bg;ForeColor=Ink;Size=new Size(1250,830);MinimumSize=new Size(960,680);
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Bg,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,212));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(root);
        var side=new Panel{Dock=DockStyle.Fill,BackColor=Side,Padding=new Padding(12,21,12,16),Margin=Padding.Empty};root.Controls.Add(side,0,0);
        var menu=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};
        side.Controls.Add(menu);
        var brand=LabelOf("FailControl",23,Violet,true);brand.Margin=new Padding(6,0,0,0);menu.Controls.Add(brand);
        var label=LabelOf("Centrum výkonu PC",10,Muted);label.Margin=new Padding(7,1,0,23);menu.Controls.Add(label);
        AddNav(menu,"home","Přehled");
        AddNav(menu,"hardware","Hardware a zařízení");
        AddNav(menu,"gaming","Hraní a FPS");
        AddNav(menu,"fans","Ventilátory");
        AddNav(menu,"power","Napájení a baterie");
        AddNav(menu,"diagnostics","Diagnostika");
        AddNav(menu,"storage","Úložiště a start");
        AddNav(menu,"settings","Nastavení");
        var ver=LabelOf("v1.1.0 • portable",9,Muted);ver.AutoSize=false;ver.Height=25;ver.Dock=DockStyle.Bottom;side.Controls.Add(ver);

        var main=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(24,22,24,12),Margin=Padding.Empty,BackColor=Bg};
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute,46));main.RowStyles.Add(new RowStyle(SizeType.Absolute,34));main.RowStyles.Add(new RowStyle(SizeType.Percent,100));main.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
        root.Controls.Add(main,1,0);
        heading=LabelOf("",24,Ink,true);heading.Dock=DockStyle.Fill;main.Controls.Add(heading,0,0);
        subheading=LabelOf("",10,Muted);subheading.Dock=DockStyle.Fill;main.Controls.Add(subheading,0,1);
        content=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=Bg,Margin=Padding.Empty};main.Controls.Add(content,0,2);
        footer=LabelOf("Načítání...",9,Muted);footer.AutoSize=false;footer.Dock=DockStyle.Fill;footer.TextAlign=ContentAlignment.MiddleLeft;footer.AutoEllipsis=true;main.Controls.Add(footer,0,3);
        tray=new NotifyIcon{Icon=SystemIcons.Information,Text="FailControl",Visible=true};
        tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();};
        var menuTray=new ContextMenuStrip();menuTray.Items.Add("Otevřít FailControl",null,(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();});menuTray.Items.Add("Ukončit",null,(s,e)=>Close());tray.ContextMenuStrip=menuTray;
        liveTimer.Tick+=async(s,e)=>await ReadLive();fpsTimer.Tick+=async(s,e)=>await ReadFps();
        Shown+=async(s,e)=>{if(initialized)return;initialized=true;liveTimer.Start();fpsTimer.Start();await ReadLive();_ = LoadInventory();};
        FormClosed+=(s,e)=>{closed=true;liveTimer.Stop();fpsTimer.Stop();life.Cancel();tray.Visible=false;tray.Dispose();overlay?.Close();if(readTask is {IsCompleted:false} task)_=task.ContinueWith(_=>telemetry.Dispose());else telemetry.Dispose();liveTimer.Dispose();fpsTimer.Dispose();};
        ShowPage("home");
    }
    private static Label LabelOf(string text,float size,Color color,bool bold=false)=>new(){Text=text,AutoSize=true,ForeColor=color,BackColor=Color.Transparent,Font=F(size,bold),Margin=Padding.Empty};
    private Button Btn(string caption,bool primary=false, int width=175){
        var b=new Button{Text=caption,Width=width,Height=39,Font=F(10),FlatStyle=FlatStyle.Flat,BackColor=primary?Violet:PanelColor,ForeColor=primary?Bg:Ink,Margin=new Padding(0,4,8,2),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderColor=primary?Violet:Edge;
        void Round(){if(b.Width<4||b.Height<4)return;using var path=Shapes.Round(new Rectangle(0,0,b.Width,b.Height),7);var old=b.Region;b.Region=new Region(path);old?.Dispose();}
        b.SizeChanged+=(s,e)=>Round();Round();return b;
    }
    private Button ActionBtn(string caption,Action action,bool primary=false,int width=175){var b=Btn(caption,primary,width);b.Click+=(s,e)=>action();return b;}
    private Button AsyncBtn(string caption,Func<Task> action,bool primary=false,int width=175){var b=Btn(caption,primary,width);b.Click+=async(s,e)=>{b.Enabled=false;try{await action();}catch(Exception ex){if(!closed)MessageBox.Show(this,ex.Message);}finally{if(!b.IsDisposed)b.Enabled=true;}};return b;}
    private void AddNav(FlowLayoutPanel parent,string id,string caption){
        var b=Btn(caption,false,188);b.Height=43;b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(10,0,0,0);b.FlatAppearance.BorderSize=0;b.Margin=new Padding(0,1,0,2);
        b.Click+=async(s,e)=>{ShowPage(id);if(id=="hardware"&&inventory.Count==0)await LoadInventory();if(id=="diagnostics"&&diagnostics.Count==0&&diagnosticNotice=="Dosud nenačteno.")await LoadDiagnostics();if(id=="storage"&&startup.Count==0&&startNotice=="Dosud nenačteno.")await LoadStartup();};nav[id]=b;parent.Controls.Add(b);
    }
    private static TableLayoutPanel Stack(Color color,int padding=0){
        var t=color==PanelColor&&padding>0?new RoundedTable():new TableLayoutPanel();
        t.Dock=DockStyle.Top;t.AutoSize=true;t.AutoSizeMode=AutoSizeMode.GrowAndShrink;t.ColumnCount=1;t.RowCount=0;t.BackColor=color;t.Padding=new Padding(padding);t.Margin=Padding.Empty;
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));return t;
    }
    private static void Row(TableLayoutPanel t,Control c,int margin=11){int r=t.RowCount++;t.RowStyles.Add(new RowStyle(SizeType.AutoSize));c.Dock=DockStyle.Top;c.Margin=new Padding(0,0,0,margin);t.Controls.Add(c,0,r);}
    private Label Line(TableLayoutPanel t,string text,float size=10,Color? color=null,bool bold=false,string? key=null)
    {
        var l=LabelOf(text,size,color??Muted,bold);l.Margin=new Padding(0,0,0,5);Row(t,l,5);
        void Resize(){if(!l.IsDisposed)l.MaximumSize=new Size(Math.Max(160,t.ClientSize.Width-t.Padding.Horizontal-5),0);}
        t.SizeChanged+=(s,e)=>Resize();Resize();if(key!=null)values[key]=l;return l;
    }
    private TableLayoutPanel Card(TableLayoutPanel parent,string title,string? desc=null){var t=Stack(PanelColor,16);Line(t,title,14,Ink,true);if(desc!=null)Line(t,desc,10);Row(parent,t,12);return t;}
    private static void Buttons(TableLayoutPanel t,params Control[] c){
        var f=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,Margin=Padding.Empty};f.Controls.AddRange(c);Row(t,f,0);
    }
    private DataGridView Grid(TableLayoutPanel t,string key,int height,params string[] columns)
    {
        var g=new DataGridView{Dock=DockStyle.Top,Height=height,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,BackgroundColor=PanelColor,BorderStyle=BorderStyle.None,GridColor=Edge,
            SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,EnableHeadersVisualStyles=false,ColumnHeadersHeight=34,RowTemplate={Height=31},
            DefaultCellStyle=new DataGridViewCellStyle{BackColor=PanelColor,ForeColor=Ink,SelectionBackColor=Color.FromArgb(48,44,61),SelectionForeColor=Ink,Font=F(9)},
            ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Side,ForeColor=Muted,Font=F(9,true)}};
        for(int i=0;i<columns.Length;i++)g.Columns.Add("c"+i,columns[i]);
        foreach(DataGridViewColumn column in g.Columns)column.SortMode=DataGridViewColumnSortMode.NotSortable;
        grids[key]=g;Row(t,g,10);return g;
    }
    private void ShowPage(string id){
        if(closed)return;page=id;content.SuspendLayout();values.Clear();grids.Clear();trend=null;cpuGauge=null;gpuGauge=null;cpuBar=null;gpuBar=null;ramBar=null;
        foreach(var pair in nav){pair.Value.BackColor=pair.Key==id?Color.FromArgb(30,34,41):Side;pair.Value.ForeColor=pair.Key==id?Violet:Muted;}
        while(content.Controls.Count>0)content.Controls[0].Dispose();
        var t=Stack(Bg);t.Padding=new Padding(0,0,12,0);content.Controls.Add(t);
        switch(id){
            case "hardware":Head("Hardware a zařízení","Rozpoznané komponenty a dostupné senzory počítače");Hardware(t);break;
            case "gaming":Head("Hraní a FPS","Měření skutečných Present událostí z grafické aplikace");Gaming(t);break;
            case "fans":Head("Ventilátory","Otáčky a teploty z dostupných hardwarových senzorů");Fans(t);break;
            case "power":Head("Napájení a baterie","Stav adaptéru, nabíjení a opotřebení podle systému");Power(t);break;
            case "diagnostics":Head("Diagnostika","Události Windows a aktuální upozornění");Diagnostics(t);break;
            case "storage":Head("Úložiště a start","Disky, dočasné soubory a automatické spouštění");Storage(t);break;
            case "settings":Head("Nastavení","Zdroje měření, oznámení a soukromí");Settings(t);break;
            default:Head("Přehled počítače","Živá telemetrie • skutečné hodnoty z Windows a dostupných senzorů");Home(t);break;
        }
        content.ResumeLayout(true);RefreshPage(true);
    }
    private void Head(string h,string sub){heading.Text=h;subheading.Text=sub;}
    private void Home(TableLayoutPanel t)
    {
        var top=Stack(PanelColor,13);
        var statusRow=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=2,RowCount=1,BackColor=PanelColor,Margin=Padding.Empty};
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));
        var device=LabelOf("Tento počítač",15,Ink,true);values["deviceName"]=device;device.Dock=DockStyle.Fill;
        var state=LabelOf("●  Načítám",10,Green,true);state.Dock=DockStyle.Fill;state.TextAlign=ContentAlignment.MiddleRight;values["liveIndicator"]=state;
        statusRow.Controls.Add(device,0,0);statusRow.Controls.Add(state,1,0);Row(top,statusRow,2);Line(top,"Místní diagnostika a výkon",9,Muted);Row(t,top,10);

        var performance=new TableLayoutPanel{ColumnCount=2,RowCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,BackColor=Bg};
        performance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));performance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        for(int i=0;i<2;i++){
            bool isCpu=i==0;var card=Stack(PanelColor,14);card.Margin=new Padding(i==0?0:5,0,i==0?5:0,0);
            var pair=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=2,RowCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,BackColor=PanelColor,Margin=Padding.Empty};
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));pair.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));
            var text=Stack(PanelColor,0);Line(text,isCpu?"Procesor":"Grafika",13,Ink,true);
            Line(text,"Nezjištěný model",9,Muted,false,isCpu?"cpuName":"gpuName");Line(text,"—",24,Ink,true,isCpu?"cpu":"gpu");
            Line(text,isCpu?"Celkové vytížení":"Nejvyšší dostupné vytížení GPU",9,Muted);
            var gauge=new TemperatureGauge{Size=new Size(112,100),Dock=DockStyle.Top,Accent=isCpu?Cyan:Violet};
            if(isCpu)cpuGauge=gauge;else gpuGauge=gauge;
            pair.Controls.Add(text,0,0);pair.Controls.Add(gauge,1,0);Row(card,pair,1);
            var bar=new UsageStrip{Height=5,Accent=isCpu?Cyan:Violet};if(isCpu)cpuBar=bar;else gpuBar=bar;Row(card,bar,2);
            performance.Controls.Add(card,i,0);
        }
        Row(t,performance,10);
        var metrics=new TableLayoutPanel{ColumnCount=3,RowCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,BackColor=Bg};
        for(int i=0;i<3;i++)metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        string[] labels={"Paměť RAM","Herní FPS","Přenos sítě"};string[] keys={"ram","fps","download"};string[] descriptions={"ramDetail","fpsTarget","upload"};
        for(int i=0;i<3;i++){
            var c=Stack(PanelColor,13);Line(c,labels[i],11,Ink,true);Line(c,"—",23,i==1?Green:Ink,true,keys[i]);Line(c,"Nezjištěno",9,Muted,false,descriptions[i]);c.Margin=new Padding(i==0?0:5,0,i==2?0:5,0);
            if(i==0){ramBar=new UsageStrip{Height=5,Accent=Green};Row(c,ramBar,2);}
            metrics.Controls.Add(c,i,0);
        }
        Row(t,metrics,10);
        var activity=Card(t,"Vytížení v čase","Poslední 2 minuty podle dostupných vzorků");trend=new TrendGraph{Height=147,Dock=DockStyle.Top,BackColor=PanelColor};Row(activity,trend,2);
        var quick=Card(t,"Stav počítače");Line(quick,"—",11,Ink,true,"powerBrief");Line(quick,"—",10,Amber,false,"notice");
        var proc=Card(t,"Aktivní procesy","Aktuální využití; bez sledování obsahu.");var g=Grid(proc,"apps",218,"Proces","CPU (%)","RAM (MiB)");g.Columns[0].FillWeight=50;
    }
    private void Hardware(TableLayoutPanel t){
        var card=Card(t,"Komponenty z Windows");Line(card,inventoryNotice,10,Muted,false,"invNotice");Buttons(card,AsyncBtn("Obnovit zařízení",LoadInventory));
        var g=Grid(card,"inventory",295,"Kategorie","Zařízení","Podrobnosti");g.Columns[0].FillWeight=22;g.Columns[1].FillWeight=40;g.Columns[2].FillWeight=38;
        var sensors=Card(t,"Všechny dostupné senzory");Line(sensors,"—",10,Muted,false,"sensorStatus");Grid(sensors,"sensors",300,"Komponenta","Senzor","Hodnota");
        Buttons(sensors,ActionBtn("Správce zařízení",()=>OpenWindows("devmgmt.msc"),false,180));
    }
    private void Gaming(TableLayoutPanel t){
        var c=Card(t,"Aktuální snímková frekvence","Průměr z posledního třísekundového vzorku dominantního swap chainu cílového procesu. Nejde o Hz monitoru.");
        Line(c,"—",30,Green,true,"fps");Line(c,"—",11,Muted,false,"fpsTarget");Line(c,"—",11,Muted,false,"fpsStats");
        Buttons(c,ActionBtn("Vybrat proces",ChooseProcess),ActionBtn("Automatický výběr",()=>{pinnedPid=null;fps=null;RefreshPage(false);}),ActionBtn("Zapnout/vypnout overlay",ToggleOverlay,false,205));
        var pm=Card(t,"Vestavěné měření FPS","Měřič PresentMon je součástí tohoto EXE. Některé hry, režimy zobrazení a oprávnění mohou měření omezit.");
        Line(pm,BundledPresentMon.Status,10,Muted,false,"pmPath");Buttons(pm,ActionBtn("Ověřit vestavěný měřič",VerifyBundle,true,210));
        var windows=Card(t,"Herní režim Windows","Otevře oficiální nastavení, kde lze herní režim upravit. FailControl nemění priority procesů ani nezastavuje ochranné služby.");
        Buttons(windows,ActionBtn("Herní režim",()=>OpenUri("ms-settings:gaming-gamemode"),false),ActionBtn("Nastavení grafiky",()=>OpenUri("ms-settings:display-advancedgraphics"),false));
    }
    private void Fans(TableLayoutPanel t){
        var c=Card(t,"Chlazení");Line(c,"—",12,Ink,true,"tempPair");Line(c,"—",10,Muted,false,"sensorStatus");Grid(c,"fans",226,"Komponenta","Ventilátor / senzor","Otáčky / údaj");
        var acer=Card(t,"Acer NitroSense","Otáčky lze bezpečně měnit prostřednictvím podporovaných režimů NitroSense (Auto / Max / Custom, pokud je model nabízí). FailControl neprovádí přímé zápisy do řídicího čipu notebooku.");
        Buttons(acer,AsyncBtn("Otevřít NitroSense",async()=>{message=await Integration.OpenNitroSense(life.Token);if(!closed){UpdateFooter();MessageBox.Show(this,message,"NitroSense");}},true,210),ActionBtn("Podpora Acer",()=>OpenUri("https://www.acer.com/support"),false));
    }
    private void Power(TableLayoutPanel t){
        var c=Card(t,"Baterie a adaptér");Line(c,"—",27,Violet,true,"battery");Line(c,"—",12,Ink,true,"powerBrief");Line(c,"—",11,Muted,false,"health");Line(c,"—",11,Amber,false,"powerNote");
        Buttons(c,AsyncBtn("Export baterie HTML",BatteryReport,true,205),ActionBtn("Napájení Windows",()=>OpenUri("ms-settings:powersleep"),false));
        var d=Card(t,"Diagnostika napájení","Nenabíjení při připojeném adaptéru nemusí být porucha. Výrobce může používat limit nabití nebo dočasnou ochranu. Aplikace sama neměří elektrické parametry nabíječky.");
        Buttons(d,ActionBtn("Zobrazit systémové chyby",async()=>{ShowPage("diagnostics");await LoadDiagnostics();},false,220));
    }
    private void Diagnostics(TableLayoutPanel t){
        var c=Card(t,"Systémová upozornění");Line(c,"—",11,Amber,false,"notice");Line(c,diagnosticNotice,10,Muted,false,"diagNotice");
        Buttons(c,AsyncBtn("Načíst chyby Windows",LoadDiagnostics,true,210),ActionBtn("Historie spolehlivosti",()=>OpenWindows("perfmon.exe","/rel"),false,200),ActionBtn("Prohlížeč událostí",()=>OpenWindows("eventvwr.msc"),false,190));
        var g=Grid(c,"diagnostics",338,"Čas","Zdroj","Kód","Úroveň","Popis");g.Columns[0].FillWeight=20;g.Columns[1].FillWeight=23;g.Columns[2].FillWeight=10;g.Columns[3].FillWeight=13;g.Columns[4].FillWeight=55;
        g.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&g.Rows[e.RowIndex].Tag is DiagnosticItem d)MessageBox.Show(this,d.Message,$"{d.Provider} – {d.Id}");};
        Buttons(c,ActionBtn("Uložit diagnostiku TXT",ExportDiag,false,205));
    }
    private void Storage(TableLayoutPanel t){
        var c=Card(t,"Místní disky");Line(c,"—",11,Muted,false,"diskIo");Grid(c,"drives",180,"Disk","Kapacita","Volné místo","Systém");
        Buttons(c,ActionBtn("Úložiště Windows",()=>OpenUri("ms-settings:storagesense")));
        var clean=Card(t,"Bezpečné čištění","Náhled nejvýše 200 souborů přímo v LocalAppData\\Temp, starších než 7 dní. Žádné automatické mazání, žádné složky, systémové ani skryté soubory.");
        Buttons(clean,AsyncBtn("Náhled čištění",CleanupDialog,true),ActionBtn("Dočasné soubory Windows",()=>OpenUri("ms-settings:storagesense"),false,220));
        var start=Card(t,"Programy po spuštění");Line(start,startNotice,10,Muted,false,"startNotice");Grid(start,"startup",230,"Název","Umístění");
        Buttons(start,AsyncBtn("Obnovit seznam",LoadStartup),ActionBtn("Aplikace po spuštění",()=>OpenUri("ms-settings:startupapps"),false,198));
    }
    private void Settings(TableLayoutPanel t){
        var c=Card(t,"Automatické měření");
        var sensors=new CheckBox{Text="Číst dostupné pokročilé senzory LibreHardwareMonitor",AutoSize=true,Checked=prefs.MonitorSensors,ForeColor=Ink,Font=F(10)};
        sensors.CheckedChanged+=(s,e)=>{prefs.MonitorSensors=sensors.Checked;SavePreferences();};Row(c,sensors,10);
        var auto=new CheckBox{Text="Automaticky měřit FPS cílové aplikace (PresentMon)",AutoSize=true,Checked=prefs.FpsEnabled,ForeColor=Ink,Font=F(10)};
        auto.CheckedChanged+=(s,e)=>{if(auto.Checked&&!Preferences.ValidPresentMon(prefs.PresentMonPath)){auto.Checked=false;MessageBox.Show(this,BundledPresentMon.Status);return;}prefs.FpsEnabled=auto.Checked;if(!auto.Checked)fps=null;SavePreferences();};Row(c,auto,10);
        Buttons(c,ActionBtn("Ověřit vestavěný měřič",VerifyBundle,false,210),ActionBtn("Licence součástí",ShowLicenses,false,180));
        var n=Card(t,"Oznámení o teplotě","Upozornění je pouze uživatelská hranice, nikoli pevně stanovený bezpečnostní limit komponenty.");
        var cb=new CheckBox{Text="Oznámit překročení hranice",AutoSize=true,Checked=prefs.TempNotifications,ForeColor=Ink,Font=F(10)};
        cb.CheckedChanged+=(s,e)=>{prefs.TempNotifications=cb.Checked;SavePreferences();};Row(n,cb,8);
        var thresholds=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Margin=new Padding(0,2,0,0)};
        thresholds.Controls.Add(LabelOf("CPU °C",10,Muted));var cpu=new NumericUpDown{Minimum=60,Maximum=105,Value=prefs.CpuWarning,Width=75,BackColor=Side,ForeColor=Ink};thresholds.Controls.Add(cpu);
        thresholds.Controls.Add(LabelOf("GPU °C",10,Muted));var gpu=new NumericUpDown{Minimum=55,Maximum=100,Value=prefs.GpuWarning,Width=75,BackColor=Side,ForeColor=Ink};thresholds.Controls.Add(gpu);
        cpu.ValueChanged+=(s,e)=>{prefs.CpuWarning=(int)cpu.Value;SavePreferences();};gpu.ValueChanged+=(s,e)=>{prefs.GpuWarning=(int)gpu.Value;SavePreferences();};Row(n,thresholds);
        Card(t,"Soukromí","Měření probíhá místně během běhu programu. Nesledujeme stisknuté klávesy, obsah oken, obrazovku ani navštívené stránky. Program neodesílá telemetrii. Exporty vznikají pouze na vyžádání.");
    }

    private async Task ReadLive(){
        if(closed||readTask is {IsCompleted:false})return;
        try{
            bool sensors=prefs.MonitorSensors;
            readTask=Task.Run(()=>telemetry.Read(sensors));
            var value=await readTask;if(closed)return;snap=value;
            Push(cpuTrail,value.Cpu);Push(gpuTrail,value.Gpu);Push(ramTrail,value.Ram);
            if(prefs.TempNotifications&&DateTime.Now-lastAlert>TimeSpan.FromMinutes(5)){
                string? notice=null;
                if(value.CpuTemp is double cpu&&cpu>=prefs.CpuWarning)notice=$"CPU překročilo zvolenou hranici: {cpu:0} °C.";
                if(value.GpuTemp is double gpu&&gpu>=prefs.GpuWarning)notice=(notice==null?"":notice+" ") + $"GPU: {gpu:0} °C.";
                if(notice!=null){lastAlert=DateTime.Now;tray.ShowBalloonTip(5000,"Upozornění na teplotu",notice,ToolTipIcon.Warning);}
            }
            RefreshPage(true);
        }catch(Exception e){if(!closed){message="Chyba měření: "+e.Message;UpdateFooter();}}
    }
    private static void Push(Queue<double?> q,double? v){q.Enqueue(v);while(q.Count>60)q.Dequeue();}
    private async Task ReadFps()
    {
        if(closed||capturing||!prefs.FpsEnabled||!Preferences.ValidPresentMon(prefs.PresentMonPath))return;
        int target=pinnedPid??Telemetry.ForegroundPid();
        if(pinnedPid==null&&(target==Environment.ProcessId||target<=0||SkipProcess(target)))target=lastTarget;
        if(target<=0){fps=null;RefreshPage(false);return;}
        string name;
        try{using var p=Process.GetProcessById(target);name=p.ProcessName;if(p.HasExited)throw new Exception();}
        catch{if(pinnedPid.HasValue)pinnedPid=null;lastTarget=0;fps=null;RefreshPage(false);return;}
        lastTarget=target;capturing=true;
        try{
            var result=await Integration.Capture(prefs.PresentMonPath,target,name,life.Token);
            if(closed)return;if(prefs.FpsEnabled&&(!pinnedPid.HasValue||pinnedPid==target))fps=result;
        }catch(Exception e){if(!closed)fps=FpsResult.Unknown(target,name,e.Message);}
        finally{capturing=false;if(!closed)RefreshPage(false);}
    }
    private static bool SkipProcess(int pid){try{using var p=Process.GetProcessById(pid);return new[]{"explorer","dwm","StartMenuExperienceHost","SearchHost","ShellExperienceHost","FailControl"}.Contains(p.ProcessName,StringComparer.OrdinalIgnoreCase);}catch{return true;}}
    private void ChooseProcess(){
        using var form=new Form{Text="Vybrat sledovaný proces",StartPosition=FormStartPosition.CenterParent,Size=new Size(500,530),BackColor=Bg,ForeColor=Ink,Font=F(10)};
        var list=new ListBox{Dock=DockStyle.Fill,BackColor=PanelColor,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle};
        var choices=new List<(int pid,string name)>();
        foreach(var p in Process.GetProcesses()){using(p){try{if(p.Id!=Environment.ProcessId)choices.Add((p.Id,p.ProcessName));}catch{}}}
        choices=choices.OrderBy(x=>x.name,StringComparer.OrdinalIgnoreCase).ToList();foreach(var p in choices)list.Items.Add($"{p.name}  •  PID {p.pid}");
        var b=Btn("Sledovat vybraný",true,200);b.Dock=DockStyle.Bottom;b.Click+=(s,e)=>{if(list.SelectedIndex>=0){pinnedPid=choices[list.SelectedIndex].pid;fps=null;form.DialogResult=DialogResult.OK;}};
        form.Controls.Add(list);form.Controls.Add(b);form.ShowDialog(this);RefreshPage(false);
    }
    private void VerifyBundle(){
        prefs.PresentMonPath=BundledPresentMon.Prepare();
        prefs.FpsEnabled=Preferences.ValidPresentMon(prefs.PresentMonPath);
        fps=null;SavePreferences();ShowPage(page);
        MessageBox.Show(this,BundledPresentMon.Status,"Vestavěný měřič",MessageBoxButtons.OK,prefs.FpsEnabled?MessageBoxIcon.Information:MessageBoxIcon.Warning);
    }
    private void ShowLicenses(){
        using var form=new Form{Text="Licence součástí FailControl",Size=new Size(740,540),StartPosition=FormStartPosition.CenterParent,BackColor=Bg};
        var text=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,BackColor=PanelColor,ForeColor=Ink,Font=F(10),Text=BundledPresentMon.Notices()};
        form.Controls.Add(text);form.ShowDialog(this);
    }
    private void ToggleOverlay(){
        if(overlay is {IsDisposed:false}){overlay.Close();overlay=null;return;}
        overlay=new OverlayWindow();overlay.Show();RefreshPage(false);
    }
    private void SavePreferences(){try{prefs.Save();}catch(Exception e){message="Nastavení se nepodařilo uložit: "+e.Message;UpdateFooter();}}
    private async Task LoadInventory(){if(invLoading||closed)return;invLoading=true;inventoryNotice="Načítám zařízení…";Set("invNotice",inventoryNotice);try{var r=await Task.Run(Telemetry.Inventory);if(closed)return;inventory=r.Items;inventoryNotice=$"Rozpoznáno {r.Items.Count} záznamů."+(r.Errors.Count>0?" Některé zdroje nedostupné: "+Integration.Short(string.Join("; ",r.Errors),330):"");RefreshPage(true);}finally{invLoading=false;}}
    private async Task LoadDiagnostics(){if(diagLoading||closed)return;diagLoading=true;diagnosticNotice="Načítám systémové události…";Set("diagNotice",diagnosticNotice);try{var r=await Task.Run(Telemetry.Diagnostics);if(closed)return;diagnostics=r.Items;diagnosticNotice=r.Error!=null?"Zdroj nedostupný nebo neúplný: "+Integration.Short(r.Error,200):$"{r.Items.Count} vybraných událostí z posledních 7 dní (omezený přehled). Samotná událost nepotvrzuje hardwarovou závadu.";RefreshPage(true);}finally{diagLoading=false;}}
    private async Task LoadStartup(){if(startLoading||closed)return;startLoading=true;startNotice="Načítání…";Set("startNotice",startNotice);try{var r=await Task.Run(Integration.StartupItems);if(closed)return;startup=r.Items;startNotice=r.Errors.Count>0?Integration.Short(string.Join(";",r.Errors),250):$"{startup.Count} záznamů WMI. Správa je dostupná v nastavení Windows.";RefreshPage(true);}finally{startLoading=false;}}
    private async Task BatteryReport(){
        using var dlg=new SaveFileDialog{Title="Uložit místní report baterie",FileName="FailControl-battery-report.html",Filter="HTML soubor (*.html)|*.html",OverwritePrompt=true,AddExtension=true};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        var r=await Integration.BatteryReport(dlg.FileName,life.Token);if(closed)return;
        message=r.ExitCode==0&&File.Exists(dlg.FileName)?"Report baterie uložen.":"Report se nepodařilo uložit: "+Integration.Short(r.Error.Length>0?r.Error:r.Output,350);UpdateFooter();MessageBox.Show(this,message);
    }
    private async Task CleanupDialog(){
        List<TempCandidate> preview;try{preview=await Task.Run(Cleanup.Preview);}catch(Exception e){if(!closed)MessageBox.Show(this,e.Message);return;}
        if(closed)return;if(preview.Count==0){MessageBox.Show(this,"Žádné vhodné soubory k čištění.");return;}
        using var form=new Form{Text="Vyberte dočasné soubory k odstranění",StartPosition=FormStartPosition.CenterParent,Size=new Size(680,530),BackColor=Bg,ForeColor=Ink,Font=F(10)};
        var list=new CheckedListBox{Dock=DockStyle.Fill,BackColor=PanelColor,ForeColor=Ink,CheckOnClick=true,BorderStyle=BorderStyle.FixedSingle};
        foreach(var item in preview)list.Items.Add(Path.GetFileName(item.Path)+"   •   "+(item.Bytes/1048576d).ToString("0.00")+" MiB",false);
        var top=LabelOf("Zaškrtněte pouze soubory, které nepotřebujete. Odstranění je trvalé.",10,Amber);top.Dock=DockStyle.Top;top.AutoSize=false;top.Height=34;
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=50,BackColor=Bg};var all=Btn("Vybrat všechny");all.Click+=(s,e)=>{for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,true);};bottom.Controls.Add(all);
        var confirm=Btn("Potvrdit výběr",true);confirm.Click+=(s,e)=>{if(list.CheckedIndices.Count>0)form.DialogResult=DialogResult.OK;};bottom.Controls.Add(confirm);
        form.Controls.Add(list);form.Controls.Add(top);form.Controls.Add(bottom);
        if(form.ShowDialog(this)!=DialogResult.OK)return;
        var selected=list.CheckedIndices.Cast<int>().Select(i=>preview[i]).ToArray();
        if(MessageBox.Show(this,$"Trvale odstranit {selected.Length} vybraných dočasných souborů?","Čištění",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
        var r=await Task.Run(()=>Cleanup.Clean(selected));if(closed)return;
        message=$"Odstraněno {r.Count} souborů ({r.Bytes/1048576d:0.00} MiB), přeskočeno {r.Skipped}.";UpdateFooter();MessageBox.Show(this,message);
    }
    private void ExportDiag(){
        using var dialog=new SaveFileDialog{Title="Uložit lokální diagnostiku",FileName="FailControl-diagnostika.txt",Filter="Text (*.txt)|*.txt",OverwritePrompt=true};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        try{
            var b=new StringBuilder("FailControl 1.1.0 • "+DateTime.Now.ToString("g")+"\r\n");
            b.AppendLine("Stav událostí: "+diagnosticNotice);
            foreach(var r in diagnostics)b.AppendLine($"{r.Time:g} | {r.Provider} | {r.Id} | {r.Level} | {r.Message}");
            File.WriteAllText(dialog.FileName,b.ToString(),Encoding.UTF8);MessageBox.Show(this,"Diagnostika byla uložena místně. Obsahuje systémové záznamy; před sdílením jej zkontrolujte.");
        }catch(Exception e){MessageBox.Show(this,e.Message);}
    }
    private void OpenWindows(string file,string? args=null){if(!Integration.Shell(Path.Combine(Environment.SystemDirectory,file),args))MessageBox.Show(this,"Nástroj Windows se nepodařilo otevřít.");}
    private void OpenUri(string uri){if(!Integration.Shell(uri))MessageBox.Show(this,"Odkaz se nepodařilo otevřít.");}
    private void Set(string key,string text,Color? color=null){if(values.TryGetValue(key,out var l)&&!l.IsDisposed){if(l.Text!=text)l.Text=text;if(color.HasValue)l.ForeColor=color.Value;}}
    private void Fill(string key,IEnumerable<object?[]> rows){
        if(!grids.TryGetValue(key,out var g)||g.IsDisposed)return;
        int scroll=g.FirstDisplayedScrollingRowIndex;
        g.SuspendLayout();try{g.Rows.Clear();foreach(var r in rows)g.Rows.Add(r);if(scroll>=0&&scroll<g.Rows.Count)g.FirstDisplayedScrollingRowIndex=scroll;g.ClearSelection();}finally{g.ResumeLayout();}
    }
    private static string Val(double? n,string unit="",string fmt="0")=>n is double v&&double.IsFinite(v)?v.ToString(fmt)+unit:"—";
    private static string Yes(bool? b,string yes,string no)=>b==true?yes:b==false?no:"Nezjištěno";
    private void RefreshPage(bool full)
    {
        if(closed)return;
        bool fresh=snap!=null&&(DateTime.Now-snap.Time).TotalSeconds<15;var s=fresh?snap:null;
        bool fpsFresh=prefs.FpsEnabled&&fps!=null&&(DateTime.Now-fps.Time).TotalSeconds<16;
        var f=fpsFresh?fps:null;
        Set("cpu",Val(s?.Cpu," %"));Set("gpu",Val(s?.Gpu," %"));Set("ram",Val(s?.Ram," %"));Set("fps",Val(f?.Fps," FPS"));
        Set("deviceName",inventory.FirstOrDefault(x=>x.Category=="Počítač")?.Name??"Tento počítač");
        Set("cpuName",inventory.FirstOrDefault(x=>x.Category=="CPU")?.Name??"Nezjištěný model");
        var gpuNames=inventory.Where(x=>x.Category=="GPU").Select(x=>x.Name).Distinct().ToArray();Set("gpuName",gpuNames.Length>0?Integration.Short(string.Join(" · ",gpuNames),100):"Nezjištěný model");
        Set("liveIndicator",fresh?"●  Živá data":"●  Čekám na data",fresh?Green:Amber);
        Set("download","↓ "+Val(s?.DownloadMbps," Mb/s","0.0"));
        Set("upload","↑ "+Val(s?.UploadMbps," Mb/s","0.0"));
        if(cpuGauge!=null)cpuGauge.Reading=s?.CpuTemp;if(gpuGauge!=null)gpuGauge.Reading=s?.GpuTemp;
        if(cpuBar!=null)cpuBar.Reading=s?.Cpu;if(gpuBar!=null)gpuBar.Reading=s?.Gpu;if(ramBar!=null)ramBar.Reading=s?.Ram;

        Set("cpuTemp",Val(s?.CpuTemp," °C"));Set("gpuTemp",Val(s?.GpuTemp," °C"));Set("ramDetail",Val(s?.RamUsedGB," GiB","0.0")+" / "+Val(s?.RamTotalGB," GiB","0.0"));
        Set("fpsTarget",!prefs.FpsEnabled?"Měření FPS vypnuto nebo nedostupné":f==null?"Čekám na snímky cílového procesu":f.Name+" · PID "+f.Pid+(f.Error==null?"":" · "+f.Error));
        Set("fpsStats",f==null?"—":"Vzorky: "+f.Frames+"   •   P95 frametime: "+Val(f.P95Ms," ms","0.0")+"   •   1% low: "+Val(f.Low1," FPS"));
        Set("pmPath",BundledPresentMon.Status);
        Set("tempPair","CPU "+Val(s?.CpuTemp," °C")+"   •   GPU "+Val(s?.GpuTemp," °C"));Set("sensorStatus",s?.SensorStatus??"Senzory zatím nedostupné.");
        var b=s?.Battery;
        string power=b==null||!b.Known?"Napájení: nezjištěno":b.Present==false?"Zařízení bez baterie · "+Yes(b.Ac,"Napájení ze sítě","Bez AC"):Yes(b.Ac,"Adaptér připojen","Napájení z baterie")+" · "+Yes(b.Charging,"Nabíjí","Nenabíjí")+" · "+Val(b.Percent," %");
        Set("powerBrief",power);Set("battery",Val(b?.Percent," %"));Set("health","Odhad zdraví baterie podle údajů výrobce: "+Val(b?.Health," %","0.0"));Set("powerNote",b?.Note??"Nezjištěno.");
        Set("diskIo","Čtení: "+Val(s?.DiskReadMBps," MB/s","0.0")+"   •   Zápis: "+Val(s?.DiskWriteMBps," MB/s","0.0"));
        Set("network","Síť ↓ "+Val(s?.DownloadMbps," Mb/s","0.0")+"   ↑ "+Val(s?.UploadMbps," Mb/s","0.0")+" (součet dostupných adaptérů)");
        var warnings=new List<string>();
        if(s?.CpuTemp is double cpu&&cpu>=prefs.CpuWarning)warnings.Add("CPU překročilo nastavenou hranici teploty.");
        if(s?.GpuTemp is double gpu&&gpu>=prefs.GpuWarning)warnings.Add("GPU překročilo nastavenou hranici teploty.");
        if(b!=null&&Metrics.ChargingNotice(b.Ac,b.Present,b.Charging,b.Percent) is string issue)warnings.Add(issue);
        if(s?.Drives.Any(d=>d.TotalGB>0&&d.FreeGB/d.TotalGB<0.08)==true)warnings.Add("Na některém disku je méně než 8 % volného místa.");
        if(!fresh)warnings.Add("Čekám na čerstvá data.");
        Set("notice",warnings.Count==0?"Žádné upozornění z dostupných aktuálních měření.":string.Join(" ",warnings),warnings.Count==0?Green:Amber);
        Set("invNotice",inventoryNotice);Set("diagNotice",diagnosticNotice);Set("startNotice",startNotice);
        if(trend!=null)trend.SetSeries(cpuTrail.ToArray(),gpuTrail.ToArray(),ramTrail.ToArray());
        if(full){
            if(s!=null){
                Fill("apps",s.Apps.Select(x=>new object?[]{x.Name+" ("+x.Id+")",Val(x.Cpu,"","0.0"),Val(x.MemoryMB,"","0")}));
                Fill("sensors",s.Sensors.Select(x=>new object?[]{x.Device,x.Name,SensorText(x)}));
                Fill("fans",s.Sensors.Where(x=>x.Type=="Fan"||x.Type=="Control").Select(x=>new object?[]{x.Device,x.Name,SensorText(x)}));
                Fill("drives",s.Drives.Select(x=>new object?[]{x.Name,Val(x.TotalGB," GiB","0.0"),Val(x.FreeGB," GiB","0.0"),x.Format}));
            }else{Fill("apps",Array.Empty<object?[]>());Fill("sensors",Array.Empty<object?[]>());Fill("fans",Array.Empty<object?[]>());Fill("drives",Array.Empty<object?[]>());}
            // Static tables are modest; keep their scroll positions while updating.
            Fill("inventory",inventory.Select(x=>new object?[]{x.Category,x.Name,x.Detail}));
            Fill("startup",startup.Select(x=>new object?[]{x.Name,x.Detail}));
            if(grids.TryGetValue("diagnostics",out var g)){
                Fill("diagnostics",diagnostics.Select(x=>new object?[]{x.Time?.ToString("g"),x.Provider,x.Id,x.Level,x.Message}));
                for(int i=0;i<g.Rows.Count;i++)g.Rows[i].Tag=diagnostics[i];
            }
        }
        if(overlay is {IsDisposed:false})overlay.UpdateText(Val(f?.Fps," FPS")+"  "+(f?.Name??"") , "CPU "+Val(s?.Cpu," %")+" / "+Val(s?.CpuTemp," °C")+"   GPU "+Val(s?.Gpu," %")+" / "+Val(s?.GpuTemp," °C"));
        UpdateFooter();
    }
    private static string SensorText(SensorReading x){
        string unit=x.Type switch{"Temperature"=>" °C","Fan"=>" RPM","Load"=>" %","Control"=>" % (údaj řízení)","Voltage"=>" V","Clock"=>" MHz","Power"=>" W","Data"=>" GiB","SmallData"=>" MiB","Current"=>" A","Frequency"=>" Hz",_=>" ["+x.Type+"]"};
        return x.Value.ToString(x.Type=="Voltage"?"0.000":"0.0")+unit;
    }
    private void UpdateFooter(){footer.Text=(snap==null?"Načítání Windows…":"Poslední měření: "+snap.Time.ToString("HH:mm:ss"))+(capturing?"  •  FPS měření probíhá":"")+(string.IsNullOrEmpty(message)?"":"  •  "+message);}
}

internal sealed class TrendGraph:Control
{
    private double?[] cpu=Array.Empty<double?>(),gpu=Array.Empty<double?>(),ram=Array.Empty<double?>();
    internal TrendGraph(){DoubleBuffered=true;ResizeRedraw=true;}
    internal void SetSeries(double?[] a,double?[] b,double?[] c){cpu=a;gpu=b;ram=c;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;var rect=new Rectangle(38,12,Math.Max(1,Width-50),Math.Max(1,Height-40));
        using var grid=new Pen(MainForm.Edge);using var muted=new SolidBrush(MainForm.Muted);
        for(int i=0;i<=4;i++){float y=rect.Top+rect.Height*i/4f;g.DrawLine(grid,rect.Left,y,rect.Right,y);g.DrawString((100-i*25)+"%",MainForm.F(8),muted,2,y-7);}
        void Draw(double?[] data,Color color){using var pen=new Pen(color,2f);PointF? previous=null;for(int i=0;i<data.Length;i++){if(data[i] is not double v){previous=null;continue;}float x=rect.Right-(data.Length-1-i)*rect.Width/59f;float y=rect.Bottom-(float)Math.Clamp(v,0,100)*rect.Height/100f;var p=new PointF(x,y);if(previous is PointF prev)g.DrawLine(pen,prev,p);previous=p;}}
        Draw(cpu,MainForm.Violet);Draw(gpu,MainForm.Cyan);Draw(ram,MainForm.Green);
        int x=38;foreach(var entry in new[]{("CPU",MainForm.Violet),("GPU",MainForm.Cyan),("RAM",MainForm.Green)}){using var brush=new SolidBrush(entry.Item2);g.FillRectangle(brush,x,Height-18,9,9);g.DrawString(entry.Item1,MainForm.F(8),muted,x+14,Height-22);x+=65;}
    }
}

internal sealed class OverlayWindow:Form
{
    private readonly Label first,second;
    internal OverlayWindow(){
        Text="FailControl Overlay";BackColor=MainForm.Bg;ForeColor=MainForm.Ink;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;Size=new Size(405,64);Opacity=.92;
        var bounds=Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,1024,768);Location=new Point(bounds.Left+15,bounds.Top+15);
        first=new Label{Dock=DockStyle.Top,Height=32,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(10,0,0,0),Font=MainForm.F(15,true),ForeColor=MainForm.Green,Text="— FPS"};
        second=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(10,0,0,0),Font=MainForm.F(9),ForeColor=MainForm.Ink};
        Controls.Add(second);Controls.Add(first);
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
    internal void UpdateText(string a,string b){first.Text=a;second.Text=b;}
}

internal static class Shapes
{
    internal static GraphicsPath Round(Rectangle r,int radius)
    {
        var p=new GraphicsPath();int d=Math.Max(2,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
        p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
}
internal sealed class RoundedTable:TableLayoutPanel
{
    internal RoundedTable(){DoubleBuffered=true;ResizeRedraw=true;}
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if(Width<3||Height<3){base.OnPaintBackground(e);return;}
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.Clear(Parent?.BackColor??MainForm.Bg);
        var rect=new Rectangle(0,0,Width-1,Height-1);
        using var path=Shapes.Round(rect,11);
        using var brush=new LinearGradientBrush(rect,Color.FromArgb(27,29,33),Color.FromArgb(19,21,24),LinearGradientMode.ForwardDiagonal);
        using var border=new Pen(MainForm.Edge);e.Graphics.FillPath(brush,path);e.Graphics.DrawPath(border,path);
    }
}
internal sealed class UsageStrip:Control
{
    private double? reading;
    internal Color Accent {get;set;}=MainForm.Violet;
    internal double? Reading{get=>reading;set{reading=value;Invalidate();}}
    internal UsageStrip(){DoubleBuffered=true;ResizeRedraw=true;}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<2||Height<2)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var rail=new SolidBrush(MainForm.Edge);using var path=Shapes.Round(new Rectangle(0,0,Width-1,Height-1),3);e.Graphics.FillPath(rail,path);
        if(reading is double v&&v>0){int w=Math.Max(1,(int)Math.Round((Width-1)*Math.Clamp(v,0,100)/100));using var brush=new SolidBrush(Accent);e.Graphics.FillRectangle(brush,0,1,w,Math.Max(1,Height-2));}
    }
}
internal sealed class TemperatureGauge:Control
{
    private double? reading;
    internal Color Accent{get;set;}=MainForm.Cyan;
    internal double? Reading{get=>reading;set{reading=value;Invalidate();}}
    internal TemperatureGauge(){DoubleBuffered=true;ResizeRedraw=true;}
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;int size=Math.Min(Width-16,Height-13);if(size<20)return;
        var arc=new Rectangle((Width-size)/2,4,size,size);
        using(var rail=new Pen(MainForm.Edge,6){StartCap=LineCap.Round,EndCap=LineCap.Round})e.Graphics.DrawArc(rail,arc,135,270);
        if(reading is double v&&v>0){using var p=new Pen(Accent,6){StartCap=LineCap.Round,EndCap=LineCap.Round};e.Graphics.DrawArc(p,arc,135,(float)(270*Math.Clamp(v,0,110)/110));}
        using var ink=new SolidBrush(MainForm.Ink);using var muted=new SolidBrush(MainForm.Muted);using var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
        e.Graphics.DrawString(reading is double n?n.ToString("0")+"°":"—",MainForm.F(19,true),ink,new RectangleF(0,arc.Top+size*.22f,Width,size*.40f),sf);
        e.Graphics.DrawString("°C",MainForm.F(9),muted,new RectangleF(0,arc.Top+size*.61f,Width,20),sf);
    }
}
