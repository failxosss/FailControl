using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using Microsoft.Win32;
namespace FailDesk;

internal sealed class Studio:Window
{
    private static readonly Brush Base=BrushOf("#101019"), Side=BrushOf("#171722"), Card=BrushOf("#1C1C29"), Stroke=BrushOf("#333345"), Ink=BrushOf("#F4F3FA"), Muted=BrushOf("#A1A2B5"), Accent=BrushOf("#B59BFF"), Mint=BrushOf("#76E3BA");
    private readonly StudioPrefs prefs=Local.Load();
    private readonly Dictionary<string,Button> nav=new();
    private readonly ScrollViewer scroll;
    private readonly TextBlock heading,caption,status;
    private MediaElement? video;
    private bool favoriteOnly;
    private string search="";
    private string page="gallery";
    private static Brush BrushOf(string s)=>(Brush)new BrushConverter().ConvertFromString(s)!;
    private static Color ColorOf(string s)=>(Color)ColorConverter.ConvertFromString(s)!;
    private static readonly ControlTemplate? ButtonTemplate=BuildButtonTemplate();
    private static ControlTemplate? BuildButtonTemplate()
    {
        try{return (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'><Border x:Name='surface' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='9' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.84'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.65'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='surface' Property='Opacity' Value='.38'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");}
        catch(Exception ex){StartupDiagnostics.Log("Šablona tlačítek",ex);return null;}
    }
    private bool previewActive;
    private readonly bool smokeMode;
    internal static bool CustomTemplateReady=>ButtonTemplate!=null;
    internal Studio(bool smoke=false)
    {
        smokeMode=smoke;
        Title="FailDesk Studio";Width=1350;Height=870;MinWidth=960;MinHeight=640;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Base;Foreground=Ink;FontFamily=new FontFamily("Segoe UI");
        var root=new Grid();root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(218)});root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});Content=root;
        var side=new DockPanel{Background=Side,LastChildFill=true,Margin=new Thickness(0)};
        Grid.SetColumn(side,0);root.Children.Add(side);
        var branding=new StackPanel{Margin=new Thickness(21,27,18,24)};
        branding.Children.Add(T("FailDesk",26,true,Ink));branding.Children.Add(T("STUDIO VZHLEDU",10,true,Accent));DockPanel.SetDock(branding,Dock.Top);side.Children.Add(branding);
        var bottom=new StackPanel{Margin=new Thickness(20,12,16,19)};
        bottom.Children.Add(T("Verze 2.0.2",11,true,Muted));bottom.Children.Add(T("Bez náhradního docku",11,false,Muted));DockPanel.SetDock(bottom,Dock.Bottom);side.Children.Add(bottom);
        var menu=new StackPanel{Margin=new Thickness(12,0,12,0)};side.Children.Add(menu);
        AddNav(menu,"gallery","▧   Knihovna tapet");AddNav(menu,"taskbar","▱   Hlavní panel");AddNav(menu,"desktop","◈   Plocha Windows");AddNav(menu,"discover","↗   Další tapety");AddNav(menu,"settings","⚙   Propojení");
        var main=new Grid{Margin=new Thickness(26,17,25,11)};main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(81)});main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(35)});
        Grid.SetColumn(main,1);root.Children.Add(main);
        var titles=new StackPanel{Margin=new Thickness(0,5,0,0)};heading=T("",28,true,Ink);caption=T("",13,false,Muted);titles.Children.Add(heading);titles.Children.Add(caption);main.Children.Add(titles);
        scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(0,0,12,0)};Grid.SetRow(scroll,1);main.Children.Add(scroll);
        status=T("Připraveno.",11,false,Muted);status.VerticalAlignment=VerticalAlignment.Center;status.TextTrimming=TextTrimming.CharacterEllipsis;status.TextWrapping=TextWrapping.NoWrap;Grid.SetRow(status,2);main.Children.Add(status);
        Closed+=(s,e)=>ClosePreview();ShowPage("gallery");
    }
    private static TextBlock T(string text,double size=13,bool bold=false,Brush? color=null)=>new(){Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=color??Ink,Margin=new Thickness(0,0,0,4),TextWrapping=TextWrapping.Wrap};
    private static Border Panel(UIElement child,Thickness? padding=null,Brush? color=null)=>new(){Child=child,Background=color??Card,BorderBrush=Stroke,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=padding??new Thickness(17),Margin=new Thickness(0,0,0,12)};
    private Button Btn(string text,Action action,bool primary=false)
    {
        var b=new Button{Content=text,Background=primary?Accent:Card,Foreground=primary?Base:Ink,Padding=new Thickness(14,10,14,10),BorderBrush=primary?Accent:Stroke,BorderThickness=new Thickness(1),FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,4,8,4),Cursor=System.Windows.Input.Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Center,MinHeight=40};
        if(ButtonTemplate!=null)b.Template=ButtonTemplate;
        b.Click+=(s,e)=>{try{action();}catch(Exception ex){Alert(ex.Message);}};return b;
    }
    private Button AsyncBtn(string text,Func<Task> action,bool primary=false)
    {
        var b=Btn(text,()=>{},primary);b.Click+=async(s,e)=>{b.IsEnabled=false;try{await action();}catch(Exception ex){Alert(ex.Message);}finally{b.IsEnabled=true;}};return b;
    }
    private static WrapPanel Row(params UIElement[] controls){var r=new WrapPanel{Margin=new Thickness(0,3,0,2)};foreach(var c in controls)r.Children.Add(c);return r;}
    private void AddNav(StackPanel menu,string id,string label)
    {
        var b=Btn(label,()=>ShowPage(id));b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(0,0,0,6);b.Padding=new Thickness(14,12,10,12);b.BorderThickness=new Thickness(0);nav[id]=b;menu.Children.Add(b);
    }
    private void Alert(string text){status.Text=text.Replace("\r"," ").Replace("\n"," ");MessageBox.Show(this,text,"FailDesk",MessageBoxButton.OK,MessageBoxImage.Information);}
    private void SetStatus(string text){status.Text=text;}
    private void Save(){Local.Save(prefs);}
    private void ClosePreview(){if(video!=null){try{video.Stop();video.Close();video.Source=null;}catch{}video=null;}}
    private void ShowPage(string id)
    {
        ClosePreview();page=id;
        foreach(var p in nav){p.Value.Background=p.Key==id?BrushOf("#302846"):Side;p.Value.Foreground=p.Key==id?Accent:Muted;}
        var body=new StackPanel();scroll.Content=body;scroll.ScrollToTop();
        switch(id){
            case "taskbar":heading.Text="Hlavní panel";caption.Text="Uprav skutečný hlavní panel Windows, nikoli náhradní lištu.";Taskbar(body);break;
            case "desktop":heading.Text="Plocha Windows";caption.Text="Statické obrázky a vlastní animované video tapety.";Desktop(body);break;
            case "discover":heading.Text="Objevuj další tapety";caption.Text="Další videa od tvůrců a ověřené zdroje.";Discover(body);break;
            case "settings":heading.Text="Propojení";caption.Text="Připoj volitelné nástroje pro živou plochu a nativní hlavní panel.";Settings(body);break;
            default:heading.Text="Knihovna tapet";caption.Text="10 originálních animovaných scén vytvořených pro FailDesk.";Gallery(body);break;
        }
    }
    private Image Thumb(string id)
    {
        var image=new Image{Stretch=Stretch.UniformToFill,SnapsToDevicePixels=true};
        try{image.Source=Local.Preview(id);}
        catch(Exception ex){StartupDiagnostics.Log("Náhled "+id,ex);SetStatus("Některé snímky tapet se nepodařilo načíst.");}
        return image;
    }
    private void Gallery(StackPanel body)
    {
        Wallpaper selected=Catalog.All.FirstOrDefault(x=>x.Id==prefs.Selected)??Catalog.All[0];
        var hero=new Grid{Height=340};
        hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(270)});
        var preview=new Grid{ClipToBounds=true,Background=BrushOf("#0B0B11")};preview.Children.Add(Thumb(selected.Id));
        if(previewActive&&prefs.PreviewAnimation&&!smokeMode){
            try{
                var media=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Stretch=Stretch.UniformToFill,Volume=0,Source=new Uri(Local.Video(selected.Id))};
                video=media;media.MediaOpened+=(s,e)=>{if(ReferenceEquals(video,media))media.Play();};
                media.MediaEnded+=(s,e)=>{if(ReferenceEquals(video,media)){media.Position=TimeSpan.Zero;media.Play();}};
                media.MediaFailed+=(s,e)=>{media.Visibility=Visibility.Collapsed;SetStatus("Náhled videa není dostupný; zobrazuji skutečný snímek.");};
                media.Loaded+=(s,e)=>{if(ReferenceEquals(video,media))media.Play();};preview.Children.Add(media);
            }catch{SetStatus("Náhled videa není dostupný.");}
        }
        var previewBorder=new Border{Child=preview,CornerRadius=new CornerRadius(12),ClipToBounds=true,Margin=new Thickness(0,0,17,0)};
        hero.Children.Add(previewBorder);
        var right=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        right.Children.Add(T(selected.Category.ToUpperInvariant(),10,true,Accent));
        right.Children.Add(T(selected.Title,25,true));right.Children.Add(T("MP4  ·  960 × 540  ·  20 FPS\n6sekundová smyčka bez zvuku",12,false,Muted));
        var apply=AsyncBtn("Použít na ploše",async()=>SetStatus(await Lively.Command(prefs.LivelyExe,"setwp","--file",Local.Video(selected.Id))),true);
        right.Children.Add(apply);right.Children.Add(Btn(previewActive?"Zastavit náhled":"Přehrát náhled",()=>{previewActive=!previewActive;if(previewActive){prefs.PreviewAnimation=true;Save();}ShowPage("gallery");}));right.Children.Add(Btn("Uložit MP4",()=>ExportVideo(selected)));
        right.Children.Add(Btn(prefs.Favorites.Contains(selected.Id)?"♥  Odebrat z oblíbených":"♡  Přidat do oblíbených",()=>{if(!prefs.Favorites.Remove(selected.Id))prefs.Favorites.Add(selected.Id);Save();ShowPage("gallery");}));
        right.Children.Add(T(Lively.Find(prefs.LivelyExe)!=null?"● Lively nalezen":"○ Animovaná plocha vyžaduje Lively",11,false,Lively.Find(prefs.LivelyExe)!=null?Mint:Muted));
        Grid.SetColumn(right,1);hero.Children.Add(right);body.Children.Add(Panel(hero,new Thickness(12)));
        var toolbar=new Grid{Margin=new Thickness(0,4,0,8)};toolbar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});toolbar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var left=new StackPanel();left.Children.Add(T("Tvá galerie",19,true));left.Children.Add(T("Vyber scénu a použij ji na skutečné ploše.",12,false,Muted));toolbar.Children.Add(left);
        var filter=Row(Btn(favoriteOnly?"Všechny tapety":"Oblíbené",()=>{favoriteOnly=!favoriteOnly;ShowPage("gallery");}),Btn("+ Vlastní video",ImportVideo,true));Grid.SetColumn(filter,1);toolbar.Children.Add(filter);body.Children.Add(toolbar);
        var box=new TextBox{Text=search,Background=Card,Foreground=Ink,BorderBrush=Stroke,FontSize=13,Padding=new Thickness(11,7,11,7),Margin=new Thickness(0,0,0,10),ToolTip="Hledat tapetu podle názvu nebo barvy"};
        body.Children.Add(box);var wrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Left};body.Children.Add(wrap);
        void Fill()
        {
            wrap.Children.Clear();
            foreach(var wall in Catalog.All.Where(x=>(!favoriteOnly||prefs.Favorites.Contains(x.Id))&&(string.IsNullOrWhiteSpace(search)||x.Title.Contains(search,StringComparison.OrdinalIgnoreCase)||x.Category.Contains(search,StringComparison.OrdinalIgnoreCase))))
            {
                var image=new Border{Height=116,Child=Thumb(wall.Id),CornerRadius=new CornerRadius(8),ClipToBounds=true};
                var inner=new StackPanel();inner.Children.Add(image);
                var title=T(wall.Title+(prefs.Favorites.Contains(wall.Id)?"  ♥":""),14,true);title.Margin=new Thickness(0,9,0,3);inner.Children.Add(title);inner.Children.Add(T(wall.Category,11,false,Muted));
                var tile=new Button{Content=inner,Width=236,Height=181,Background=Card,BorderBrush=wall.Id==selected.Id?Accent:Stroke,BorderThickness=new Thickness(wall.Id==selected.Id?2:1),Padding=new Thickness(9),Margin=new Thickness(0,0,9,10),HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=System.Windows.Input.Cursors.Hand};
                if(ButtonTemplate!=null)tile.Template=ButtonTemplate;
                tile.Click+=(s,e)=>{try{prefs.Selected=wall.Id;Save();ShowPage("gallery");}catch(Exception ex){Alert(ex.Message);}};wrap.Children.Add(tile);
            }
            if(wrap.Children.Count==0)wrap.Children.Add(T("Žádné tapety neodpovídají výběru.",13,false,Muted));
        }
        box.TextChanged+=(s,e)=>{search=box.Text;Fill();};Fill();
    }
    private void ExportVideo(Wallpaper w)
    {
        var d=new SaveFileDialog{FileName="FailDesk-"+w.Id+".mp4",Filter="Video MP4 (*.mp4)|*.mp4",OverwritePrompt=true,AddExtension=true};if(d.ShowDialog(this)!=true)return;
        using var source=Local.Resource(w.Id,"mp4");using var destination=new FileStream(d.FileName,FileMode.Create,FileAccess.Write);source.CopyTo(destination);SetStatus("Video uloženo: "+d.FileName);
    }
    private async void ImportVideo()
    {
        try{var d=new OpenFileDialog{Title="Vyber vlastní video",Filter="Video nebo GIF (*.mp4;*.webm;*.mkv;*.gif)|*.mp4;*.webm;*.mkv;*.gif",CheckFileExists=true};
            if(d.ShowDialog(this)!=true)return;if(!Lively.VideoAllowed(d.FileName))throw new InvalidDataException("Nepodporovaný typ videa.");
            SetStatus(await Lively.Command(prefs.LivelyExe,"setwp","--file",d.FileName));}
        catch(Exception ex){Alert(ex.Message);}
    }
    private void Taskbar(StackPanel body)
    {
        var style=prefs.Taskbar;style.Normalize();
        var sample=new Grid{Height=143,ClipToBounds=true};sample.Children.Add(Thumb(prefs.Selected));
        var strip=new Border{Height=45,VerticalAlignment=VerticalAlignment.Bottom,BorderThickness=new Thickness(0,1,0,0),BorderBrush=BrushOf("#7B7B92")};sample.Children.Add(strip);
        var glyphs=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,8)};
        foreach(var c in new[]{"#76B8FF","#8876FF","#6DE6BA","#FFA86E","#DB91FF","#B8B8DD"})glyphs.Children.Add(new Border{Width=27,Height=27,Background=BrushOf(c),CornerRadius=new CornerRadius(5),Margin=new Thickness(4,0,4,0)});
        sample.Children.Add(glyphs);
        var demo=new StackPanel();demo.Children.Add(T("Náhled barvy panelu",18,true));demo.Children.Add(T("Schematický náhled průhlednosti, nikoli kopie skutečné lišty.",11,false,Muted));demo.Children.Add(sample);body.Children.Add(Panel(demo));
        var controls=new StackPanel();
        controls.Children.Add(T("Efekt a barva skutečného hlavního panelu",19,true));
        controls.Children.Add(T("Používá dokumentovaný motiv TranslucentTB. Průhlednost může zobrazit pozadí za panelem; záleží na verzi Windows a otevřených oknech.",12,false,Muted));
        var mode=T("",12,true,Accent);controls.Children.Add(mode);
        void Preview()
        {
            style.Normalize();mode.Text="Vybraný efekt: "+style.Accent;
            Color c=ColorOf(style.Color);byte alpha=style.Accent=="normal"?(byte)245:style.Accent=="opaque"?(byte)255:(byte)Math.Round(style.Opacity*255d/100);
            if(style.Accent=="normal")c=ColorOf("#202020");
            strip.Background=new SolidColorBrush(Color.FromArgb(alpha,c.R,c.G,c.B));strip.BorderThickness=new Thickness(0,style.ShowLine?1:0,0,0);
        }
        controls.Children.Add(Row(Btn("Windows",()=>{style.Accent="normal";Preview();}),Btn("Plná barva",()=>{style.Accent="opaque";Preview();}),Btn("Průhledná",()=>{style.Accent="clear";Preview();},true),Btn("Acrylic",()=>{style.Accent="acrylic";Preview();})));
        var hex=new TextBox{Text=style.Color,Width=124,Foreground=Ink,Background=Base,BorderBrush=Stroke,FontSize=14,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,4,9,4),MaxLength=7};
        hex.TextChanged+=(s,e)=>{if(TaskbarStyle.ValidHex(hex.Text)){style.Color=hex.Text;Preview();}};
        var colors=new WrapPanel();
        foreach(var c in new[]{"#B59BFF","#3DD9BC","#65ABFF","#F99ABA","#F8A55D","#181C26","#FFFFFF","#000000"}){
            var b=Btn("●",()=>{hex.Text=c;style.Color=c;Preview();});b.Background=BrushOf(c);b.Foreground=Base;b.Padding=new Thickness(12,7,12,7);colors.Children.Add(b);
        }
        controls.Children.Add(T("Barva",12,true,Muted));controls.Children.Add(Row(hex,colors));
        var alpha=T("Průhlednost / krytí: "+style.Opacity+" %",12,true,Muted);controls.Children.Add(alpha);
        var slider=new Slider{Minimum=0,Maximum=100,Value=style.Opacity,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,3,0,12)};
        slider.ValueChanged+=(s,e)=>{style.Opacity=(int)slider.Value;alpha.Text="Krytí barvy: "+style.Opacity+" %";Preview();};controls.Children.Add(slider);
        var all=new CheckBox{Content="Použít ve všech situacích (plocha, otevřená / maximalizovaná okna, Start…)",IsChecked=style.AllStates,Foreground=Ink,Margin=new Thickness(0,4,0,7)};all.Checked+=(s,e)=>style.AllStates=true;all.Unchecked+=(s,e)=>style.AllStates=false;controls.Children.Add(all);
        var line=new CheckBox{Content="Zobrazit horní linku panelu",IsChecked=style.ShowLine,Foreground=Ink,Margin=new Thickness(0,4,0,7)};line.Checked+=(s,e)=>{style.ShowLine=true;Preview();};line.Unchecked+=(s,e)=>{style.ShowLine=false;Preview();};controls.Children.Add(line);
        void Validate(){if(!TaskbarStyle.ValidHex(hex.Text))throw new InvalidDataException("Zadej barvu ve formátu #RRGGBB.");style.Color=hex.Text;Save();}
        controls.Children.Add(Row(Btn("Použít na skutečné liště",()=>{Validate();if(MessageBox.Show(this,"Uložit změnu do nastavení TranslucentTB? Původní nastavení bude zálohováno. TranslucentTB musí být ukončený.","Hlavní panel",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;Translucent.Apply(prefs.TtbFile,style);Alert("Motiv uložen. Znovu spusť TranslucentTB a ověř výsledek na hlavním panelu.");},true),
            Btn("Exportovat motiv JSON",()=>{Validate();var d=new SaveFileDialog{FileName="FailDesk-taskbar.json",Filter="JSON (*.json)|*.json",OverwritePrompt=true};if(d.ShowDialog(this)==true){File.WriteAllText(d.FileName,TaskbarProfile.Update(null,style));SetStatus("Motiv exportován.");}}),
            Btn("Obnovit zálohu",()=>{if(MessageBox.Show(this,"Obnovit původní konfiguraci TranslucentTB?","Hlavní panel",MessageBoxButton.YesNo)==MessageBoxResult.Yes){Translucent.Restore(prefs.TtbFile);Alert("Záloha obnovena. Spusť TranslucentTB.");}})));
        controls.Children.Add(T(Translucent.Find(prefs.TtbFile)!=null?"● Konfigurační soubor nalezen":"○ TranslucentTB není připojený. Otevři Propojení.",12,false,Translucent.Find(prefs.TtbFile)!=null?Mint:Muted));
        controls.Children.Add(Row(Btn("Propojit TranslucentTB",()=>ShowPage("settings")),Btn("Barvy Windows",()=>Local.Shell("ms-settings:colors")),Btn("Nastavení hlavního panelu",()=>Local.Shell("ms-settings:taskbar"))));
        controls.Children.Add(T("Pozadí každé jednotlivé nativní připnuté ikony ani vlastní animaci přímo uvnitř lišty Windows toto rozhraní nepodporuje. Transparentní lišta může ukázat animovanou tapetu pod ní.",12,false,Muted));body.Children.Add(Panel(controls));Preview();
    }
    private void Desktop(StackPanel body)
    {
        var c=new StackPanel();c.Children.Add(T("Animované video",21,true));c.Children.Add(T("Použij libovolnou vestavěnou scénu nebo importuj vlastní video/GIF. Živou tapetu vykresluje Lively na skutečné ploše Windows.",13,false,Muted));
        c.Children.Add(Row(Btn("Otevřít knihovnu",()=>ShowPage("gallery"),true),Btn("Importovat video",ImportVideo),AsyncBtn("Ukončit živé tapety",async()=>{if(MessageBox.Show(this,"Ukončit všechny animované tapety spravované Lively?","Plocha",MessageBoxButton.YesNo)==MessageBoxResult.Yes)SetStatus(await Lively.Command(prefs.LivelyExe,"closewp","--monitor","-1"));})));
        body.Children.Add(Panel(c));var s=new StackPanel();s.Children.Add(T("Statická tapeta Windows",19,true));s.Children.Add(T("Použije běžné systémové rozhraní Windows bez další aplikace. Pokud běží živá tapeta, ukonči ji nejdřív v Lively.",12,false,Muted));
        s.Children.Add(Row(Btn("Vybrat obrázek",()=>{var d=new OpenFileDialog{Filter="Obrázky (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true};if(d.ShowDialog(this)==true&&MessageBox.Show(this,"Změnit statickou tapetu Windows?","Plocha",MessageBoxButton.YesNo)==MessageBoxResult.Yes){StaticWallpaper.Apply(d.FileName);SetStatus("Windows přijal změnu statické tapety.");}},true),Btn("Nastavení tapety Windows",()=>Local.Shell("ms-settings:personalization-background"))));body.Children.Add(Panel(s));
    }
    private void Discover(StackPanel body)
    {
        var sources=new[]{
            ("Pexels Videos","Videa přírody, měst, abstrakcí a smyček. Stáhni soubor MP4.","https://www.pexels.com/search/videos/animated%20background/"),
            ("Pixabay Videos","Další animované pozadí a bezplatná stock videa; ověř licenci konkrétního souboru.","https://pixabay.com/videos/search/animated%20background/"),
            ("Lively Wallpaper","Oficiální projekt, vestavěná knihovna a informace o živých tapetách.","https://www.rocksdanister.com/lively/")};
        foreach(var x in sources){var stack=new StackPanel();stack.Children.Add(T(x.Item1,20,true));stack.Children.Add(T(x.Item2,13,false,Muted));stack.Children.Add(Btn("Otevřít zdroj",()=>Local.Shell(x.Item3),true));body.Children.Add(Panel(stack));}
        body.Children.Add(T("Stahuj obrazové a video soubory, ne neznámé EXE. Pro osobní či obchodní použití respektuj licenci autora.",12,false,Muted));
    }
    private void Settings(StackPanel body)
    {
        var l=new StackPanel();l.Children.Add(T("Lively Wallpaper",21,true));l.Children.Add(T("Potřebný pro skutečné animované pozadí plochy. FailDesk používá oficiální příkazy Lively a nepřepisuje Explorer.",13,false,Muted));l.Children.Add(T(Lively.Find(prefs.LivelyExe)??"Lively zatím není nalezen.",12,false,Lively.Find(prefs.LivelyExe)!=null?Mint:Muted));
        l.Children.Add(Row(Btn("Oficiální stažení",()=>Local.Shell("https://www.rocksdanister.com/lively/"),true),Btn("Vybrat Lively.exe",()=>{var d=new OpenFileDialog{Filter="Lively / příkazový nástroj (Lively.exe;livelycu.exe)|Lively.exe;livelycu.exe",CheckFileExists=true};if(d.ShowDialog(this)==true){if(!Lively.Valid(d.FileName))throw new InvalidDataException("Vyber oficiální Lively.exe nebo livelycu.exe.");prefs.LivelyExe=d.FileName;Save();ShowPage("settings");}}),Btn("Znovu vyhledat",()=>ShowPage("settings"))));body.Children.Add(Panel(l));
        var t=new StackPanel();t.Children.Add(T("TranslucentTB",21,true));t.Children.Add(T("Upravuje skutečný hlavní panel. Po první instalaci ho spusť, poté před změnou motivu v FailDesk ukonči ručně z oznamovací oblasti.",13,false,Muted));t.Children.Add(T(Translucent.Find(prefs.TtbFile)??"Konfigurační soubor nenalezen.",12,false,Translucent.Find(prefs.TtbFile)!=null?Mint:Muted));
        t.Children.Add(Row(Btn("Oficiální stažení",()=>Local.Shell("https://translucenttb.github.io/"),true),Btn("Vybrat settings.json",()=>{var d=new OpenFileDialog{Filter="Nastavení TranslucentTB (settings.json)|settings.json",CheckFileExists=true};if(d.ShowDialog(this)==true){if(!Translucent.Valid(d.FileName))throw new InvalidDataException("Vyber settings.json z oficiální složky TranslucentTB (Store, nebo vedle TranslucentTB.exe).");prefs.TtbFile=d.FileName;Save();ShowPage("settings");}}),Btn("Otevřít editor panelu",()=>ShowPage("taskbar"))));body.Children.Add(Panel(t));
        var p=new StackPanel();p.Children.Add(T("Studio",19,true));var cb=new CheckBox{Foreground=Ink,IsChecked=prefs.PreviewAnimation,Content="Povolit ruční přehrání animovaného náhledu",Margin=new Thickness(0,4,0,7)};cb.Checked+=(s,e)=>{prefs.PreviewAnimation=true;Save();};cb.Unchecked+=(s,e)=>{prefs.PreviewAnimation=false;previewActive=false;Save();};p.Children.Add(cb);
        p.Children.Add(T("Bez vlastního docku, bez sledování, bez automatického stahování. Integrace s Lively a TranslucentTB jsou volitelné a instalují se samostatně.",12,false,Muted));body.Children.Add(Panel(p));
    }
}
