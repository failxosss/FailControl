using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
namespace FailDesk;

internal sealed class Editor:Form
{
    private DeskSettings draft;
    private readonly Action<DeskSettings> apply;
    private readonly Action showDock;
    private readonly Action exit;
    private readonly Label status;
    private TabControl tabs=null!;
    private ListBox apps=null!;
    private Panel itemEditor=null!;
    private int selected=-1;
    private bool rebuilding;
    private static readonly string Images="Obrázky a GIF (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
    internal Editor(DeskSettings initial,Action<DeskSettings> applySettings,Action show,Action quit)
    {
        draft=initial;apply=applySettings;showDock=show;exit=quit;
        Text="FailDesk — Studio vzhledu";StartPosition=FormStartPosition.CenterScreen;
        Size=new Size(1110,790);MinimumSize=new Size(830,570);BackColor=Ui.Bg;ForeColor=Ui.Ink;Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Ui.Bg,Padding=new Padding(23,16,23,12),ColumnCount=1,RowCount=3};
        root.ColumnStyles.Add(new(SizeType.Percent,100));root.RowStyles.Add(new(SizeType.Absolute,76));root.RowStyles.Add(new(SizeType.Percent,100));root.RowStyles.Add(new(SizeType.Absolute,60));Controls.Add(root);
        var head=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false};
        head.Controls.Add(Ui.Label("FailDesk Studio",24,true));head.Controls.Add(Ui.Label("Vlastní dock • animace • motivy plochy",10,false,Ui.Muted));root.Controls.Add(head,0,0);
        tabs=new TabControl{Dock=DockStyle.Fill,Font=new Font("Segoe UI",11,FontStyle.Bold),DrawMode=TabDrawMode.OwnerDrawFixed,ItemSize=new Size(150,39),SizeMode=TabSizeMode.Fixed};
        tabs.DrawItem+=(s,e)=>{var b=e.Bounds;using var brush=new SolidBrush(e.Index==tabs.SelectedIndex?Ui.Panel:Ui.Bg);e.Graphics.FillRectangle(brush,b);TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,tabs.Font,b,e.Index==tabs.SelectedIndex?Ui.Violet:Ui.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);};
        root.Controls.Add(tabs,0,1);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,FlowDirection=FlowDirection.LeftToRight,Padding=new Padding(0,7,0,0)};
        bottom.Controls.Add(Ui.Button("Použít a uložit",Apply,true));bottom.Controls.Add(Ui.Button("Zobrazit panel",showDock));bottom.Controls.Add(Ui.Button("Zavřít studio",Close));
        status=Ui.Label("Změny se projeví po stisku Použít a uložit.",9,false,Ui.Muted);status.Margin=new Padding(12,13,0,0);bottom.Controls.Add(status);root.Controls.Add(bottom,0,2);
        BuildTabs(0);
    }
    private void Apply(){draft.Normalize();apply(draft.Copy());status.Text="Uloženo. Panel je aktualizovaný.";status.ForeColor=Ui.Violet;}
    private void Dirty(){status.Text="Připravené změny — stiskni Použít a uložit.";status.ForeColor=Ui.Muted;}
    private static TableLayoutPanel Stack(int padding=12)
    {
        var t=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,BackColor=Ui.Panel,Padding=new Padding(padding),Margin=Padding.Empty};
        t.ColumnStyles.Add(new(SizeType.Percent,100));return t;
    }
    private static void Add(TableLayoutPanel t,Control c,int margin=8)
    {
        int row=t.RowCount++;t.RowStyles.Add(new(SizeType.AutoSize));c.Dock=DockStyle.Top;c.Margin=new Padding(0,0,0,margin);t.Controls.Add(c,0,row);
    }
    private static void Info(TableLayoutPanel t,string message,int size=10,bool bold=false,Color? color=null)
    {
        var l=Ui.Label(message,size,bold,color);void Layout()=>l.MaximumSize=new Size(Math.Max(180,t.Width-t.Padding.Horizontal-10),0);
        t.SizeChanged+=(s,e)=>Layout();Layout();Add(t,l,5);
    }
    private static void Buttons(TableLayoutPanel t,params Control[] c)
    {
        var f=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Dock=DockStyle.Top,BackColor=Ui.Panel,Margin=Padding.Empty};f.Controls.AddRange(c);Add(t,f,4);
    }
    private static TabPage Page(string name)=>new(name){BackColor=Ui.Panel,Padding=new Padding(7),ForeColor=Ui.Ink,AutoScroll=true};
    private void BuildTabs(int tab)
    {
        rebuilding=true;
        while(tabs.TabPages.Count>0)tabs.TabPages[0].Dispose();
        var global=Page("Vzhled panelu");var g=Stack(14);global.Controls.Add(g);Important(g,"Pozadí celého panelu");SurfaceControls(g,draft.Panel);
        Important(g,"Rozměry a umístění");
        Number(g,"Velikost ikon (px)",36,90,draft.IconSize,v=>draft.IconSize=v);
        Number(g,"Mezery mezi ikonami (px)",3,24,draft.Gap,v=>draft.Gap=v);
        Number(g,"Zaoblení (px)",0,40,draft.Radius,v=>draft.Radius=v);
        Number(g,"Neprůhlednost celého panelu (%)",35,100,draft.Opacity,v=>draft.Opacity=v);
        Number(g,"Odstup od okraje pracovní plochy (px)",0,48,draft.Offset,v=>draft.Offset=v);
        Choice(g,"Umístění",new[]{("Bottom","Dole"),("Top","Nahoře")},draft.DockEdge,v=>draft.DockEdge=v);
        var monitors=new List<(string,string)>{("","Hlavní monitor")};monitors.AddRange(Screen.AllScreens.Select((screen,i)=>(screen.DeviceName,$"Monitor {i+1} ({screen.Bounds.Width} × {screen.Bounds.Height})")));
        Choice(g,"Monitor",monitors.ToArray(),draft.Monitor,v=>draft.Monitor=v);
        Toggle(g,"Panel přes celou šířku",draft.FullWidth,v=>draft.FullWidth=v);
        Toggle(g,"Zobrazit názvy aplikací",draft.ShowNames,v=>draft.ShowNames=v);
        Toggle(g,"Držet panel nad běžnými okny",draft.StayOnTop,v=>draft.StayOnTop=v);
        Toggle(g,"Skrýt při celoobrazovkovém okně",draft.HideInFullscreen,v=>draft.HideInFullscreen=v);
        Toggle(g,"Povolit animace",draft.Animate,v=>draft.Animate=v);
        Number(g,"Maximální frekvence překreslení (FPS)",10,30,draft.AnimationFps,v=>draft.AnimationFps=v);
        tabs.TabPages.Add(global);

        var appPage=Page("Ikony a aplikace");appPage.AutoScroll=false;
        var split=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Padding=new Padding(4),BackColor=Ui.Panel};
        split.ColumnStyles.Add(new(SizeType.Absolute,290));split.ColumnStyles.Add(new(SizeType.Percent,100));appPage.Controls.Add(split);
        var left=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Padding=new Padding(4,4,10,4)};
        left.RowStyles.Add(new(SizeType.Absolute,31));left.RowStyles.Add(new(SizeType.Percent,100));left.RowStyles.Add(new(SizeType.Absolute,148));
        left.Controls.Add(Ui.Label("Připnuté aplikace",12,true),0,0);
        apps=new ListBox{Dock=DockStyle.Fill,BackColor=Ui.Bg,ForeColor=Ui.Ink,BorderStyle=BorderStyle.FixedSingle,Font=new Font("Segoe UI",11),IntegralHeight=false};
        apps.SelectedIndexChanged+=(s,e)=>{if(!rebuilding){selected=apps.SelectedIndex;RenderApp();}};left.Controls.Add(apps,0,1);
        var add=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true};
        add.Controls.Add(Ui.Button("+ Přidat",AddApp,true));add.Controls.Add(Ui.Button("Import lišty",ImportPinned));add.Controls.Add(Ui.Button("↑ Nahoru",()=>MoveApp(-1)));add.Controls.Add(Ui.Button("↓ Dolů",()=>MoveApp(1)));add.Controls.Add(Ui.Button("Odebrat",RemoveApp));
        left.Controls.Add(add,0,2);split.Controls.Add(left,0,0);
        itemEditor=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=Ui.Panel,BorderStyle=BorderStyle.FixedSingle};split.Controls.Add(itemEditor,1,0);tabs.TabPages.Add(appPage);
        Repopulate(selected>=0?selected:0);RenderApp();

        var wall=Page("Tapeta plochy");var w=Stack(17);wall.Controls.Add(w);
        Important(w,"Tapeta Windows");
        Info(w,"Vyber vlastní obrázek pro skutečnou plochu Windows. Uloží se také cesta k původní statické tapetě, pokud je dostupná.",10,false,Ui.Muted);
        Buttons(w,Ui.Button("Nastavit tapetu",SetWallpaper,true),Ui.Button("Vrátit původní",()=>{DesktopWallpaper.Restore();MessageBox.Show(this,"Původní soubor tapety byl znovu nastaven.");}),Ui.Button("Nastavení Windows",()=>OpenUri("ms-settings:personalization-background")));
        Important(w,"Animované pozadí panelu");
        Info(w,"Animovaný GIF a barevná animace fungují na vlastním docku i za jednotlivými ikonami. Živá tapeta přímo pod ikonami plochy není v této verzi dostupná. Windows slideshow a motivy můžeš upravit v oficiálním nastavení.");
        Buttons(w,Ui.Button("Upravit animaci panelu",()=>tabs.SelectedIndex=0,true));
        Important(w,"Nativní hlavní panel");
        Info(w,"FailDesk ponechává původní hlavní panel Windows beze změny. Pokud chceš používat jen svůj dock, můžeš v Nastavení Windows ručně zapnout automatické skrývání hlavního panelu.");
        Buttons(w,Ui.Button("Nastavení hlavního panelu",()=>OpenUri("ms-settings:taskbar")));
        tabs.TabPages.Add(wall);

        var theme=Page("Motivy a nastavení");var t=Stack(17);theme.Controls.Add(t);
        Important(t,"Vlastní motivy");
        Info(t,"Motiv si uloží barvy, pozadí, uspořádání i zkratky. Importované obrázky zůstávají místně v knihovně FailDesk.");
        Buttons(t,Ui.Button("Uložit motiv",SaveTheme,true),Ui.Button("Načíst motiv",LoadTheme),Ui.Button("Obnovit výchozí dock",ResetDefaults));
        Important(t,"Chování");
        var launch=new CheckBox{Text="Spustit FailDesk při přihlášení do Windows",AutoSize=true,Checked=Startup.IsEnabled(),Enabled=Startup.Available,ForeColor=Ui.Ink};
        bool restore=false;launch.CheckedChanged+=(s,e)=>{if(restore)return;try{Startup.Change(launch.Checked);}catch(Exception ex){restore=true;launch.Checked=Startup.IsEnabled();restore=false;MessageBox.Show(this,ex.Message);}};Add(t,launch);
        Info(t,"Aplikace nepřepisuje Explorer, nemění systémové soubory a neshromažďuje historii aktivit. Nastavení si ukládá do místního uživatelského úložiště.",10,false,Ui.Muted);
        Buttons(t,Ui.Button("Ukončit FailDesk",exit));
        tabs.TabPages.Add(theme);tabs.SelectedIndex=Math.Clamp(tab,0,tabs.TabCount-1);
        rebuilding=false;
    }
    private static void Important(TableLayoutPanel t,string title)=>Info(t,title,15,true,Ui.Ink);
    private void Number(TableLayoutPanel t,string title,int min,int max,int value,Action<int> change)
    {
        var row=new TableLayoutPanel{Dock=DockStyle.Top,Height=34,ColumnCount=2,Margin=Padding.Empty};row.ColumnStyles.Add(new(SizeType.Percent,100));row.ColumnStyles.Add(new(SizeType.Absolute,104));
        row.Controls.Add(Ui.Label(title,10,false,Ui.Muted),0,0);
        var number=new NumericUpDown{Minimum=min,Maximum=max,Value=Math.Clamp(value,min,max),Dock=DockStyle.Fill,BackColor=Ui.Bg,ForeColor=Ui.Ink,Font=new Font("Segoe UI",11)};
        number.ValueChanged+=(s,e)=>{change((int)number.Value);Dirty();};row.Controls.Add(number,1,0);Add(t,row,1);
    }
    private void Toggle(TableLayoutPanel t,string title,bool value,Action<bool> change)
    {
        var cb=new CheckBox{Text=title,Checked=value,AutoSize=true,ForeColor=Ui.Ink,Font=new Font("Segoe UI",10)};
        cb.CheckedChanged+=(s,e)=>{change(cb.Checked);Dirty();};Add(t,cb,5);
    }
    private void Choice(TableLayoutPanel t,string title,(string Key,string Name)[] values,string current,Action<string> change)
    {
        Info(t,title,10,false,Ui.Muted);
        var combo=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,ForeColor=Ui.Ink,BackColor=Ui.Bg,Font=new Font("Segoe UI",10)};
        foreach(var val in values)combo.Items.Add(val.Name);
        int idx=Array.FindIndex(values,x=>x.Key==current);combo.SelectedIndex=idx<0?0:idx;
        combo.SelectedIndexChanged+=(s,e)=>{if(combo.SelectedIndex>=0){change(values[combo.SelectedIndex].Key);Dirty();}};Add(t,combo,7);
    }
    private void SurfaceControls(TableLayoutPanel t,Surface style)
    {
        Choice(t,"Typ pozadí",new[]{("Solid","Jedna barva"),("Gradient","Barevný přechod"),("Animated","Animovaný barevný přechod"),("Image","Obrázek / animovaný GIF")},style.Mode,v=>style.Mode=v);
        var colors=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,BackColor=Ui.Panel,WrapContents=true};
        Button ColorButton(string title,bool second)
        {
            var b=Ui.Button(title,()=>{});b.Click+=(s,e)=>{
                using var dialog=new ColorDialog{FullOpen=true,Color=ColorTranslator.FromHtml(second?style.Color2:style.Color1)};
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                string hex=$"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
                if(second)style.Color2=hex;else style.Color1=hex;b.BackColor=dialog.Color;b.ForeColor=dialog.Color.GetBrightness()>.55?Color.Black:Color.White;b.Text=(second?"Barva 2 ":"Barva 1 ")+hex;Dirty();
            };
            b.Text=title+" "+(second?style.Color2:style.Color1);b.BackColor=ColorTranslator.FromHtml(second?style.Color2:style.Color1);b.ForeColor=b.BackColor.GetBrightness()>.55?Color.Black:Color.White;return b;
        }
        colors.Controls.Add(ColorButton("Barva 1",false));colors.Controls.Add(ColorButton("Barva 2",true));Add(t,colors,4);
        var assetLabel=Ui.Label(style.Asset==null?"Bez vlastního obrázku":"Obrázek / GIF je načtený.",10,false,Ui.Muted);
        Add(t,assetLabel,3);
        Buttons(t,Ui.Button("Vybrat obrázek / GIF",()=>{var name=PickImage();if(name==null)return;style.Asset=name;style.Mode="Image";assetLabel.Text="Obrázek / GIF je načtený — zvolen režim Obrázek.";Dirty();RebuildSurfaceSelection();},true),
            Ui.Button("Odebrat obrázek",()=>{style.Asset=null;if(style.Mode=="Image")style.Mode="Solid";assetLabel.Text="Bez vlastního obrázku";Dirty();RebuildSurfaceSelection();}));
        Choice(t,"Přizpůsobení obrázku",new[]{("Cover","Vyplnit (oříznout)"),("Contain","Celý obrázek"),("Stretch","Roztáhnout")},style.Fit,v=>style.Fit=v);
    }
    private void RebuildSurfaceSelection()
    {
        // Refresh the mode dropdown without rebuilding the other controls or losing selection.
        int tab=tabs.SelectedIndex;if(tab==1){RenderApp();return;}BuildTabs(tab);
    }
    private string? PickImage()
    {
        using var dlg=new OpenFileDialog{Title="Vyber obrázek nebo animovaný GIF",Filter=Images,CheckFileExists=true};
        return dlg.ShowDialog(this)==DialogResult.OK?Store.ImportImage(dlg.FileName):null;
    }
    private void Repopulate(int index)
    {
        bool was=rebuilding;rebuilding=true;apps.Items.Clear();foreach(var item in draft.Apps)apps.Items.Add(item);
        selected=apps.Items.Count==0?-1:Math.Clamp(index,0,apps.Items.Count-1);apps.SelectedIndex=selected;rebuilding=was;
    }
    private void RenderApp()
    {
        while(itemEditor.Controls.Count>0)itemEditor.Controls[0].Dispose();
        var t=Stack(14);itemEditor.Controls.Add(t);
        if(selected<0||selected>=draft.Apps.Count){Info(t,"Přidej aplikaci nebo importuj existující zkratky z lišty.",11,false,Ui.Muted);return;}
        var item=draft.Apps[selected];Important(t,"Vzhled vybrané ikony");
        Info(t,"Název");var name=new TextBox{Text=item.Name,MaxLength=80,Dock=DockStyle.Top,BackColor=Ui.Bg,ForeColor=Ui.Ink,BorderStyle=BorderStyle.FixedSingle};
        name.TextChanged+=(s,e)=>{item.Name=name.Text;Dirty();};name.Leave+=(s,e)=>{if(!itemEditor.IsDisposed&&selected>=0&&!apps.IsDisposed){item.Normalize();Repopulate(selected);}};Add(t,name);
        Info(t,item.Target,9,false,Ui.Muted);
        Buttons(t,Ui.Button("Změnit cestu",()=>{string? target=PickApp();if(target!=null){item.Target=target;Dirty();RenderApp();}}));
        Important(t,"Pozadí této aplikace");SurfaceControls(t,item.Background);Important(t,"Vlastní ikona");
        Info(t,item.IconAsset==null?"Používá se ikona aplikace.":"Vlastní obrázek je nastavený.",10,false,Ui.Muted);
        Buttons(t,Ui.Button("Změnit obrázek ikony",()=>{string? asset=PickImage();if(asset!=null){item.IconAsset=asset;Dirty();RenderApp();}}),Ui.Button("Původní ikona",()=>{item.IconAsset=null;Dirty();RenderApp();}));
    }
    private string? PickApp()
    {
        using var dlg=new OpenFileDialog{Title="Vyber nainstalovaný program nebo zkratku",Filter="Aplikace a zkratky (*.exe;*.lnk)|*.exe;*.lnk",CheckFileExists=true};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return null;
        return DockItem.ValidTarget(dlg.FileName)?Path.GetFullPath(dlg.FileName):null;
    }
    private void AddApp()
    {
        if(draft.Apps.Count>=36)throw new InvalidOperationException("Nejvýše 36 aplikací.");
        string? path=PickApp();if(path==null)return;AddTarget(path);Repopulate(draft.Apps.Count-1);RenderApp();Dirty();
    }
    private bool AddTarget(string path)
    {
        if(!DockItem.ValidTarget(path)||!File.Exists(path)||draft.Apps.Count>=36||draft.Apps.Any(x=>x.Target.Equals(path,StringComparison.OrdinalIgnoreCase)))return false;
        draft.Apps.Add(new(){Name=Path.GetFileNameWithoutExtension(path),Target=path,Background=new(){Mode="Gradient",Color1="#292639",Color2="#51466E"}});return true;
    }
    private void ImportPinned()
    {
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Microsoft","Internet Explorer","Quick Launch","User Pinned","TaskBar");
        if(!Directory.Exists(folder)){MessageBox.Show(this,"Windows neposkytl místní soubory zkratek. Přidej aplikace ručně.");return;}
        int count=0;foreach(var path in Directory.EnumerateFiles(folder,"*.lnk").Take(100)){if(AddTarget(path))count++;if(draft.Apps.Count>=36)break;}
        Repopulate(0);RenderApp();Dirty();MessageBox.Show(this,$"Přidáno {count} zkratek. Moderní aplikace nemusí mít v této složce zkratku; chybějící přidej ručně. Původní hlavní panel se nezměnil.");
    }
    private void MoveApp(int delta)
    {
        int idx=selected+delta;if(selected<0||idx<0||idx>=draft.Apps.Count)return;
        (draft.Apps[selected],draft.Apps[idx])=(draft.Apps[idx],draft.Apps[selected]);Repopulate(idx);RenderApp();Dirty();
    }
    private void RemoveApp()
    {
        if(selected<0)return;draft.Apps.RemoveAt(selected);Repopulate(Math.Min(selected,draft.Apps.Count-1));RenderApp();Dirty();
    }
    private void SetWallpaper()
    {
        using var dlg=new OpenFileDialog{Filter="Statické obrázky (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",Title="Vyber tapetu Windows",CheckFileExists=true};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        if(MessageBox.Show(this,"Změnit aktuální tapetu Windows? Návrat obnoví předchozí soubor, nikoli celý motiv nebo slideshow.","Tapeta",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        DesktopWallpaper.SetImage(dlg.FileName);MessageBox.Show(this,"Windows přijal změnu tapety.");
    }
    private static void OpenUri(string uri){using var p=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
    private void SaveTheme()
    {
        Directory.CreateDirectory(Store.Themes);using var dlg=new SaveFileDialog{InitialDirectory=Store.Themes,Filter="Motiv FailDesk (*.json)|*.json",FileName="Muj-Motiv.json",OverwritePrompt=true,AddExtension=true};
        if(dlg.ShowDialog(this)==DialogResult.OK){Store.Save(draft,dlg.FileName);MessageBox.Show(this,"Motiv uložen. Na jiném PC musí být stejné obrázky a cesty k aplikacím.");}
    }
    private void LoadTheme()
    {
        Directory.CreateDirectory(Store.Themes);using var dlg=new OpenFileDialog{InitialDirectory=Store.Themes,Filter="Motiv FailDesk (*.json)|*.json",CheckFileExists=true};
        if(dlg.ShowDialog(this)==DialogResult.OK){draft=Store.ReadTheme(dlg.FileName);selected=-1;BuildTabs(3);Dirty();}
    }
    private void ResetDefaults()
    {
        if(MessageBox.Show(this,"Nahradit konfiguraci výchozím dockem? Aplikace se z počítače neodstraní.","FailDesk",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        draft=Store.Defaults();selected=-1;BuildTabs(0);Dirty();
    }
}
