using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using Microsoft.Win32;
namespace FailDesk;

internal sealed class Studio:Window
{
    private static readonly Brush Bg=BrushOf("#101018"),Side=BrushOf("#181821"),PanelColor=BrushOf("#20202B"),BorderColor=BrushOf("#363645"),Ink=BrushOf("#F6F4FC"),Muted=BrushOf("#AEAFC2"),Purple=BrushOf("#B59BFF"),Green=BrushOf("#83E5B8");
    private static Brush BrushOf(string s)=>(Brush)new BrushConverter().ConvertFromString(s)!;
    private static ControlTemplate? MakeTemplate()
    {
        try{return (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'><Border x:Name='surface' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='11' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.84'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.65'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");}
        catch(Exception ex){Local.Log("Template",ex);return null;}
    }
    private static readonly ControlTemplate? CustomTemplate=MakeTemplate();
    private readonly Prefs prefs;
    private readonly DesktopEngine? engine;
    private readonly TaskbarEngine? taskbar;
    private readonly bool smoke;
    private readonly Dictionary<string,Button> nav=new();
    private readonly Dictionary<string,BitmapSource> thumbnails=new();
    private readonly ScrollViewer scroll;
    private readonly TextBlock heading,caption,status;
    private Design selection;
    private string group="Hry",collection="CS2",kind="Vše",query="";
    private SceneView? livePreview;
    private MediaElement? videoPreview;
    private bool previewOn;
    private bool favoriteOnly;
    private int pageIndex;
    private const int PageSize=20;
    private const string Images="PNG/JPG/BMP (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
    internal Studio(bool test=false)
    {
        smoke=test;prefs=test?new():Local.Load();prefs.Normalize();selection=Library.All.First(x=>x.Id==prefs.Selected);
        group=selection.Collection.Group;collection=selection.Collection.Name;
        if(!test){engine=new DesktopEngine{PauseFullscreen=prefs.PauseFullscreen};taskbar=new TaskbarEngine();engine.Status+=SetStatus;}
        Title="FailDesk Studio";Width=1360;Height=865;MinWidth=950;MinHeight=680;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Bg;Foreground=Ink;FontFamily=new FontFamily("Segoe UI");
        var root=new Grid();root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(200)});root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});Content=root;
        var left=new DockPanel{Background=Side,LastChildFill=true};root.Children.Add(left);
        var brand=new StackPanel{Margin=new Thickness(19,23,15,28)};brand.Children.Add(T("FailDesk",27,true));brand.Children.Add(T("Studio 3.0",12,true,Purple));DockPanel.SetDock(brand,Dock.Top);left.Children.Add(brand);
        var foot=new StackPanel{Margin=new Thickness(17,12,17,17)};foot.Children.Add(Button("Minimalizovat",()=>WindowState=WindowState.Minimized));foot.Children.Add(T("Při minimalizaci animace běží dál.",11,false,Muted));DockPanel.SetDock(foot,Dock.Bottom);left.Children.Add(foot);
        var menu=new StackPanel{Margin=new Thickness(11,0,11,0)};left.Children.Add(menu);
        AddNav(menu,"gallery","▧  Tapety");AddNav(menu,"favorites","♡  Oblíbené");AddNav(menu,"taskbar","▱  Dolní lišta");AddNav(menu,"desktop","◈  Moje plocha");AddNav(menu,"more","↗  Další tapety");AddNav(menu,"settings","⚙  Nastavení");
        var main=new Grid{Margin=new Thickness(26,17,18,8)};main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(72)});main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(43)});Grid.SetColumn(main,1);root.Children.Add(main);
        var titles=new StackPanel{Margin=new Thickness(0,5,0,0)};heading=T("",28,true);caption=T("",13,false,Muted);titles.Children.Add(heading);titles.Children.Add(caption);main.Children.Add(titles);
        scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(0,0,10,0)};Grid.SetRow(scroll,1);main.Children.Add(scroll);
        status=T("Připraveno.",12,false,Green);status.VerticalAlignment=VerticalAlignment.Center;status.TextTrimming=TextTrimming.CharacterEllipsis;status.TextWrapping=TextWrapping.NoWrap;Grid.SetRow(status,2);main.Children.Add(status);
        Closed+=(s,e)=>{StopPreview();engine?.Dispose();taskbar?.Dispose();};
        StateChanged+=(s,e)=>{try{bool active=WindowState!=WindowState.Minimized&&previewOn;livePreview?.Animate(active);if(videoPreview!=null){if(active)videoPreview.Play();else videoPreview.Pause();}}catch{}};

        ShowPage("gallery");
    }
    private static TextBlock T(string text,double size=13,bool bold=false,Brush? color=null)=>new(){Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=color??Ink,Margin=new Thickness(0,0,0,5),TextWrapping=TextWrapping.Wrap};
    private static Border Card(UIElement element,Thickness? p=null)=>new(){Child=element,Padding=p??new Thickness(16),Background=PanelColor,CornerRadius=new CornerRadius(14),BorderBrush=BorderColor,BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,12)};
    private Button Button(string text,Action action,bool primary=false)
    {
        var b=new Button{Content=text,Foreground=primary?Bg:Ink,Background=primary?Purple:PanelColor,BorderBrush=primary?Purple:BorderColor,BorderThickness=new Thickness(1),Padding=new Thickness(14,9,14,9),FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,3,7,5),Cursor=System.Windows.Input.Cursors.Hand,MinHeight=38,HorizontalContentAlignment=HorizontalAlignment.Center};
        if(CustomTemplate!=null)b.Template=CustomTemplate;
        b.Click+=(s,e)=>{try{action();}catch(Exception ex){Local.Log("Akce "+text,ex);Alert(ex.Message);}};return b;
    }
    private void AddNav(StackPanel menu,string id,string label){var b=Button(label,()=>ShowPage(id));b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Background=Side;b.BorderThickness=new Thickness(0);b.Padding=new Thickness(14,13,9,13);menu.Children.Add(b);nav[id]=b;}
    private static WrapPanel Row(params UIElement[] elems){var r=new WrapPanel{Margin=new Thickness(0,3,0,3)};foreach(var e in elems)r.Children.Add(e);return r;}
    private void SetStatus(string s){status.Text=s.Replace("\n"," ");status.ToolTip=s;}
    private void Alert(string s){SetStatus(s);MessageBox.Show(this,s,"FailDesk",MessageBoxButton.OK,MessageBoxImage.Information);}
    private void Save(){if(!smoke)Local.Save(prefs);}
    private void StopPreview(){try{livePreview?.Dispose();}catch{}livePreview=null;try{videoPreview?.Stop();videoPreview?.Close();if(videoPreview!=null)videoPreview.Source=null;}catch{}videoPreview=null;}
    private BitmapSource Thumb(Design d)
    {
        if(thumbnails.TryGetValue(d.Id,out var b))return b;
        var bitmap=Local.Thumb(d);
        if(thumbnails.Count>=80)thumbnails.Clear();
        thumbnails[d.Id]=bitmap;return bitmap;
    }
    private Image ImageOf(Design d)=>new(){Source=Thumb(d),Stretch=Stretch.UniformToFill,SnapsToDevicePixels=true};
    private void ShowPage(string page)
    {
        StopPreview();foreach(var p in nav){p.Value.Background=p.Key==page?BrushOf("#352D4D"):Side;p.Value.Foreground=p.Key==page?Purple:Muted;}
        var body=new StackPanel();scroll.Content=body;scroll.ScrollToTop();
        switch(page){
            case "taskbar":heading.Text="Dolní lišta";caption.Text="Změň barvu skutečného hlavního panelu Windows.";Taskbar(body);break;
            case "desktop":heading.Text="Moje plocha";caption.Text="Použij vlastní obrázek nebo video a vrať se k původnímu vzhledu.";Desktop(body);break;
            case "more":heading.Text="Další tapety";caption.Text="Stažená videa a obrázky použiješ přímo v aplikaci.";Sources(body);break;
            case "settings":heading.Text="Nastavení";caption.Text="Jednoduché ovládání, bez dalších programů.";Settings(body);break;
            default:if(page=="favorites"&&!favoriteOnly){group="Vše";collection="Vše";kind="Vše";query="";pageIndex=0;}favoriteOnly=page=="favorites";heading.Text=favoriteOnly?"Oblíbené tapety":"Vyber si tapetu";caption.Text=favoriteOnly?"Tvé uložené motivy.":"1 000 originálních motivů + 10 animovaných MP4 jako bonus.";Gallery(body);break;
        }
    }
    private void ApplySelected()
    {
        if(smoke)return;
        if(selection.Animated){engine!.Apply(selection);SetStatus("Tapeta byla odeslána do vrstvy plochy. Minimalizuj studio a ověř výsledek.");}
        else{engine!.Stop();StaticWallpaper.Apply(SceneRenderer.Bitmap(selection,1920,1080));SetStatus("Statická tapeta byla nastavena.");}
        prefs.Selected=selection.Id;Save();WindowState=WindowState.Minimized;
    }
    private void Gallery(StackPanel body)
    {
        var hero=new Grid{Height=295};hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(245)});
        var preview=new Grid{Background=Brushes.Black,ClipToBounds=true};preview.Children.Add(ImageOf(selection));
        if(previewOn&&selection.Animated&&!smoke){
            if(selection.VideoId==null){livePreview=new SceneView(selection,true);preview.Children.Add(livePreview);}
            else{
                try{var media=new MediaElement{Source=new Uri(Local.Video(selection.VideoId)),LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Volume=0,Stretch=Stretch.UniformToFill};videoPreview=media;
                    media.Loaded+=(s,e)=>{if(ReferenceEquals(videoPreview,media))media.Play();};
                    media.MediaEnded+=(s,e)=>{if(ReferenceEquals(videoPreview,media)){media.Position=TimeSpan.Zero;media.Play();}};
                    media.MediaFailed+=(s,e)=>{media.Visibility=Visibility.Collapsed;SetStatus("Náhled videa není dostupný, zůstává snímek.");};preview.Children.Add(media);
                }catch(Exception e){Local.Log("Video preview",e);}
            }
        }
        hero.Children.Add(new Border{Child=preview,ClipToBounds=true,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,15,0)});
        var detail=new StackPanel{VerticalAlignment=VerticalAlignment.Center};detail.Children.Add(T(selection.Category,12,true,Purple));detail.Children.Add(T(selection.Title,24,true));detail.Children.Add(T(selection.Type+(selection.VideoId!=null?" · MP4":" · originální výtvarný motiv"),12,false,Muted));
        detail.Children.Add(Button("Použít na ploše",ApplySelected,true));
        if(selection.Animated)detail.Children.Add(Button(previewOn?"Zastavit náhled":"Přehrát náhled",()=>{previewOn=!previewOn;ShowPage(favoriteOnly?"favorites":"gallery");}));
        detail.Children.Add(Button(prefs.Favorites.Contains(selection.Id)?"♥ Odebrat z oblíbených":"♡ Přidat do oblíbených",()=>{if(!prefs.Favorites.Remove(selection.Id))prefs.Favorites.Add(selection.Id);Save();ShowPage(favoriteOnly?"favorites":"gallery");}));
        detail.Children.Add(Button(selection.VideoId!=null?"Uložit MP4":"Uložit obrázek PNG",Export));
        Grid.SetColumn(detail,1);hero.Children.Add(detail);body.Children.Add(Card(hero,new Thickness(11)));
        var heading=T("Knihovna",19,true);body.Children.Add(heading);
        var filter=new WrapPanel();
        var groupChoice=new ComboBox{Width=140,Height=34,Margin=new Thickness(0,0,7,5),ItemsSource=new[]{"Vše","Hry","Anime","Klasické"},SelectedItem=group};
        var collectionChoice=new ComboBox{Width=210,Height=34,Margin=new Thickness(0,0,7,5)};
        var kindChoice=new ComboBox{Width=128,Height=34,Margin=new Thickness(0,0,7,5),ItemsSource=new[]{"Vše","Statická","Animovaná"},SelectedItem=kind};
        var search=new TextBox{Width=175,Text=query,Background=PanelColor,Foreground=Ink,BorderBrush=BorderColor,Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,0,7,5),Height=34,ToolTip="Hledat hru nebo tapetu"};
        filter.Children.Add(groupChoice);filter.Children.Add(collectionChoice);filter.Children.Add(kindChoice);filter.Children.Add(search);
        filter.Children.Add(Button("Vymazat filtry",()=>{group="Vše";collection="Vše";kind="Vše";query="";pageIndex=0;ShowPage(favoriteOnly?"favorites":"gallery");}));
        body.Children.Add(filter);
        body.Children.Add(T("Hry a anime jsou vlastní tematické ilustrace, nikoliv oficiální obrázky nebo postavy.",11,false,Muted));
        var wrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Left};body.Children.Add(wrap);
        var paging=new WrapPanel();var count=T("",12,true,Muted);paging.Children.Add(count);
        Button? prev=null,next=null;
        prev=Button("‹ Předchozí",()=>{if(pageIndex>0){pageIndex--;Refill();}});next=Button("Další ›",()=>{pageIndex++;Refill();});paging.Children.Add(prev);paging.Children.Add(next);body.Children.Add(paging);
        bool changing=false;
        void SetCollections(){
            changing=true;var names=new[]{"Vše"}.Concat(Library.Collections.Append(Library.Legacy).Where(x=>group=="Vše"||x.Group==group).Select(x=>x.Name)).ToArray();collectionChoice.ItemsSource=names;
            if(!names.Contains(collection))collection="Vše";collectionChoice.SelectedItem=collection;changing=false;
        }
        void Refill()
        {
            wrap.Children.Clear();
            var items=Library.All.Where(x=>(!favoriteOnly||prefs.Favorites.Contains(x.Id))&&(group=="Vše"||x.Collection.Group==group)&&(collection=="Vše"||x.Category==collection)&&(kind=="Vše"||x.Type==kind)&&(string.IsNullOrWhiteSpace(query)||x.Category.Contains(query,StringComparison.OrdinalIgnoreCase)||x.Title.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
            int pages=Math.Max(1,(items.Length+PageSize-1)/PageSize);pageIndex=Math.Clamp(pageIndex,0,pages-1);
            foreach(var d in items.Skip(pageIndex*PageSize).Take(PageSize)){
                var column=new StackPanel();column.Children.Add(new Border{Child=ImageOf(d),Height=103,CornerRadius=new CornerRadius(8),ClipToBounds=true});
                var title=T(d.Title,13,true);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;title.Margin=new Thickness(0,7,0,2);column.Children.Add(title);
                var meta=T(d.Category+" · "+d.Type,10,false,Muted);meta.TextWrapping=TextWrapping.NoWrap;meta.TextTrimming=TextTrimming.CharacterEllipsis;column.Children.Add(meta);
                var tile=new Button{Content=column,Width=207,Height=155,Padding=new Thickness(7),BorderBrush=d.Id==selection.Id?Purple:BorderColor,BorderThickness=new Thickness(d.Id==selection.Id?2:1),Background=PanelColor,Foreground=Ink,HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=System.Windows.Input.Cursors.Hand,Margin=new Thickness(0,0,8,9)};
                if(CustomTemplate!=null)tile.Template=CustomTemplate;
                tile.Click+=(s,e)=>{try{selection=d;prefs.Selected=d.Id;Save();previewOn=false;ShowPage(favoriteOnly?"favorites":"gallery");}catch(Exception ex){Alert(ex.Message);}};wrap.Children.Add(tile);
            }
            if(items.Length==0)wrap.Children.Add(T("Žádné tapety. Zkus jiné vyhledávání.",13,false,Muted));
            count.Text=$"{items.Length} tapet  •  Strana {pageIndex+1}/{pages}";count.Margin=new Thickness(0,12,14,0);if(prev!=null)prev.IsEnabled=pageIndex>0;if(next!=null)next.IsEnabled=pageIndex+1<pages;
        }
        SetCollections();
        groupChoice.SelectionChanged+=(s,e)=>{if(groupChoice.SelectedItem is string v){group=v;collection="Vše";pageIndex=0;SetCollections();Refill();}};
        collectionChoice.SelectionChanged+=(s,e)=>{if(!changing&&collectionChoice.SelectedItem is string v){collection=v;pageIndex=0;Refill();}};
        kindChoice.SelectionChanged+=(s,e)=>{if(kindChoice.SelectedItem is string v){kind=v;pageIndex=0;Refill();}};
        search.TextChanged+=(s,e)=>{query=search.Text;if(query.Length>0){group="Vše";collection="Vše";groupChoice.SelectedItem=group;SetCollections();}pageIndex=0;Refill();};
        // Favorite view uses all categories so saved selections remain easy to find.
        if(favoriteOnly){group="Vše";collection="Vše";kind="Vše";query="";groupChoice.SelectedItem=group;kindChoice.SelectedItem=kind;SetCollections();}
        Refill();
    }
    private void Export()
    {
        bool video=selection.VideoId!=null;var dialog=new SaveFileDialog{FileName="FailDesk-"+selection.Id+(video?".mp4":".png"),Filter=video?"Video MP4 (*.mp4)|*.mp4":"Obrázek PNG (*.png)|*.png",OverwritePrompt=true,AddExtension=true};
        if(dialog.ShowDialog(this)!=true)return;
        if(video){using var data=Local.Resource(selection.VideoId!,"mp4");using var f=File.Create(dialog.FileName);data.CopyTo(f);}
        else SceneRenderer.Export(selection,dialog.FileName);
        SetStatus("Uloženo: "+dialog.FileName);
    }
    private void Taskbar(StackPanel body)
    {
        var content=new StackPanel();content.Children.Add(T("Barva dolní lišty",21,true));content.Children.Add(T("Vyber barvu a průhlednost. Tato změna je experimentální – některé verze Windows barvu nativního panelu nepřevezmou.",13,false,Muted));
        var demo=new Grid{Height=155,ClipToBounds=true};demo.Children.Add(ImageOf(selection));var strip=new Border{VerticalAlignment=VerticalAlignment.Bottom,Height=43};demo.Children.Add(strip);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,8)};
        foreach(var c in new[]{"#7EC3FF","#B59BFF","#8AE9BE","#FFD18E","#EA9EDD"})buttons.Children.Add(new Border{Width=27,Height=27,Background=BrushOf(c),CornerRadius=new CornerRadius(6),Margin=new Thickness(5,0,5,0)});
        demo.Children.Add(buttons);content.Children.Add(demo);content.Children.Add(T("Schematický náhled efektu",11,false,Muted));
        var textbox=new TextBox{Text=prefs.TaskbarColor,Width=120,Height=34,Padding=new Thickness(7),Foreground=Ink,Background=Bg,BorderBrush=BorderColor,Margin=new Thickness(0,8,8,3),MaxLength=7};
        var alpha=T("Krytí barvy: "+prefs.TaskbarOpacity+" %",13,true,Muted);
        var slider=new Slider{Minimum=0,Maximum=100,Value=prefs.TaskbarOpacity,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,4,0,10)};
        void Preview(){if(!Prefs.Hex(textbox.Text))return;var c=(Color)ColorConverter.ConvertFromString(textbox.Text)!;strip.Background=new SolidColorBrush(Color.FromArgb((byte)(slider.Value*255/100),c.R,c.G,c.B));alpha.Text="Krytí barvy: "+(int)slider.Value+" %";}
        var colors=new WrapPanel();
        foreach(var h in new[]{"#B59BFF","#57DDBF","#60A7F2","#F499C5","#F2AD63","#222330","#FFFFFF","#000000"}){var b=Button("●",()=>{textbox.Text=h;Preview();});b.Background=BrushOf(h);b.Foreground=Bg;colors.Children.Add(b);}
        content.Children.Add(Row(textbox,colors));content.Children.Add(alpha);content.Children.Add(slider);textbox.TextChanged+=(s,e)=>Preview();slider.ValueChanged+=(s,e)=>Preview();Preview();
        void Apply(string mode){if(!Prefs.Hex(textbox.Text))throw new InvalidDataException("Použij barvu #RRGGBB.");prefs.TaskbarColor=textbox.Text;prefs.TaskbarOpacity=(int)slider.Value;Save();if(!smoke)SetStatus(taskbar!.Apply(textbox.Text,(int)slider.Value,mode));}
        content.Children.Add(Row(Button("Použít průhlednost",()=>Apply("clear"),true),Button("Použít plnou barvu",()=>Apply("opaque")),Button("Vrátit původní",()=>{taskbar?.Restore();SetStatus("Zadané efekty lišty obnoveny.");})));
        content.Children.Add(T("FailDesk nemění systémové soubory ani nenahrazuje lištu. Pozadí jednotlivých nativních ikon Windows neposkytuje spolehlivě ovladatelným rozhraním.",12,false,Muted));
        content.Children.Add(Row(Button("Barvy Windows",()=>Local.Open("ms-settings:colors")),Button("Nastavení lišty",()=>Local.Open("ms-settings:taskbar"))));body.Children.Add(Card(content));
    }
    private void Desktop(StackPanel body)
    {
        var c=new StackPanel();c.Children.Add(T("Vlastní tapeta",21,true));c.Children.Add(T("Máš obrázek nebo video v počítači? Použij ho rovnou. Nepotřebuješ další tapetovací program.",13,false,Muted));
        c.Children.Add(Row(Button("Vybrat obrázek",()=>{
            var d=new OpenFileDialog{Title="Vyber obrázek",Filter=Images,CheckFileExists=true};if(d.ShowDialog(this)!=true)return;
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(d.FileName);bitmap.EndInit();
            if(bitmap.PixelWidth>8192||bitmap.PixelHeight>8192)throw new InvalidDataException("Obrázek je příliš velký.");engine?.Stop();StaticWallpaper.Apply(bitmap);SetStatus("Obrázek nastaven.");
        },true),Button("Vybrat video MP4",()=>{
            var d=new OpenFileDialog{Title="Vyber video",Filter="Video (*.mp4;*.wmv)|*.mp4;*.wmv",CheckFileExists=true};if(d.ShowDialog(this)==true){engine?.ApplyVideo(d.FileName);SetStatus("Video se načítá v okně za ikonami.");}
        })));
        c.Children.Add(T("Animace plochy běží, dokud běží FailDesk. Minimalizuj okno, pokud chceš nechat animaci zapnutou. Ukončením aplikace se vlastní animační vrstva zavře.",12,false,Muted));
        c.Children.Add(Row(Button("Zastavit animaci",()=>{engine?.Stop();SetStatus("Animace ukončena.");}),Button("Obnovit předchozí statickou tapetu",()=>{engine?.Stop();StaticWallpaper.Restore();SetStatus("Původní pozadí obnoveno, pokud existovala záloha.");},true)));
        c.Children.Add(Button("Nastavení plochy Windows",()=>Local.Open("ms-settings:personalization-background")));body.Children.Add(Card(c));
    }
    private void Settings(StackPanel body)
    {
        var c=new StackPanel();c.Children.Add(T("Chování",20,true));var cb=new CheckBox{Content="Pozastavit animaci při celoobrazovkovém okně",Foreground=Ink,IsChecked=prefs.PauseFullscreen,Margin=new Thickness(0,9,0,10)};
        cb.Checked+=(s,e)=>{prefs.PauseFullscreen=true;if(engine!=null)engine.PauseFullscreen=true;Save();};cb.Unchecked+=(s,e)=>{prefs.PauseFullscreen=false;if(engine!=null)engine.PauseFullscreen=false;Save();};c.Children.Add(cb);
        c.Children.Add(T("Aplikace nepoužívá jiný program pro tapety ani pro lištu. Animace je vlastní vykreslování a videa používají dekodér Windows. Připojení animované vrstvy a barev hlavního panelu závisí na sestavení Windows.",13,false,Muted));
        c.Children.Add(Button("Ukončit FailDesk",Close,true));body.Children.Add(Card(c));
    }
    private void Sources(StackPanel body)
    {
        foreach(var item in new[]{("Pexels","Videa a klasické fotografie ke stažení.","https://www.pexels.com/search/videos/animated%20background/"),("Pixabay","Animace, fotografie a ilustrace.","https://pixabay.com/videos/search/animated%20background/"),("Unsplash","Fotografie pro statické tapety.","https://unsplash.com/wallpapers")}){
            var s=new StackPanel();s.Children.Add(T(item.Item1,20,true));s.Children.Add(T(item.Item2,13,false,Muted));s.Children.Add(Button("Otevřít web",()=>Local.Open(item.Item3),true));body.Children.Add(Card(s));
        }
        body.Children.Add(T("Stahuj pouze obrázky a videa, dodrž licenci autora. Není potřeba instalovat další aplikaci.",12,false,Muted));
    }
}
