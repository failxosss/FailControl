using System.Text.Json;
namespace FailDesk;

public sealed class Surface
{
    public string Mode { get; set; } = "Solid";
    public string Color1 { get; set; } = "#232334";
    public string Color2 { get; set; } = "#B59BFF";
    public string? Asset { get; set; }
    public string Fit { get; set; } = "Cover";
    public void Normalize()
    {
        if(Mode is not ("Solid" or "Gradient" or "Animated" or "Image"))Mode="Solid";
        Color1=SafeHex(Color1,"#232334");Color2=SafeHex(Color2,"#B59BFF");
        if(!ValidAsset(Asset))Asset=null;
        if(Fit is not ("Cover" or "Contain" or "Stretch"))Fit="Cover";
    }
    public static string SafeHex(string? value,string fallback)=>value is {Length:7}&&value[0]=='#'&&value[1..].All(Uri.IsHexDigit)?value:fallback;
    public static bool ValidAsset(string? name)=>name is {Length:>0 and <100}&&name==Path.GetFileName(name)&&!name.Contains('/')&&!name.Contains('\\')&&name.All(c=>char.IsAsciiLetterOrDigit(c)||c=='.'||c=='-'||c=='_')&&Path.GetExtension(name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp";
}
public sealed class DockItem
{
    public string Name { get; set; } = "Aplikace";
    public string Target { get; set; } = "";
    public string? IconAsset { get; set; }
    public Surface Background { get; set; } = new();
    public void Normalize()
    {
        Name=string.IsNullOrWhiteSpace(Name)?"Aplikace":Name.Trim()[..Math.Min(Name.Trim().Length,80)];
        Target=Target??"";
        if(!Surface.ValidAsset(IconAsset))IconAsset=null;
        Background??=new();Background.Normalize();
    }
    public override string ToString()=>Name;
    public static bool ValidTarget(string? path)=>!string.IsNullOrWhiteSpace(path)&&Path.IsPathFullyQualified(path)&&Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk";
}
public sealed class DeskSettings
{
    public Surface Panel { get; set; } = new(){Mode="Gradient",Color1="#16151F",Color2="#35304D"};
    public List<DockItem> Apps { get; set; } = new();
    public int IconSize { get; set; } = 54;
    public int Gap { get; set; } = 8;
    public int Radius { get; set; } = 18;
    public int Opacity { get; set; } = 100;
    public int Offset { get; set; } = 8;
    public int AnimationFps { get; set; } = 24;
    public bool FullWidth { get; set; }
    public bool ShowNames { get; set; }
    public bool StayOnTop { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    public bool Animate { get; set; } = true;
    public string Monitor { get; set; } = "";
    public string DockEdge { get; set; } = "Bottom";
    public void Normalize()
    {
        Panel??=new();Panel.Normalize();
        Apps=(Apps??new()).Where(x=>x!=null&&ValidTargetForConfig(x.Target)).Take(36).ToList();
        foreach(var app in Apps)app.Normalize();
        IconSize=Math.Clamp(IconSize,36,90);Gap=Math.Clamp(Gap,3,24);Radius=Math.Clamp(Radius,0,40);
        Opacity=Math.Clamp(Opacity,35,100);Offset=Math.Clamp(Offset,0,48);AnimationFps=Math.Clamp(AnimationFps,10,30);
        Monitor??=""; if(DockEdge is not ("Bottom" or "Top"))DockEdge="Bottom";
    }
    private static bool ValidTargetForConfig(string? x)=>DockItem.ValidTarget(x);
    public DeskSettings Copy()=>JsonSerializer.Deserialize<DeskSettings>(JsonSerializer.Serialize(this))??new();
}
public record DockLayout(int Width,int Height,int Tile,int Gap,int Padding,int Start,int LabelSpace);
public static class LayoutMath
{
    public static DockLayout Fit(int availableWidth,int size,int gap,int count,bool names,bool fullWidth,double scale)
    {
        scale=Math.Clamp(scale,.8,3);
        int Sc(int x)=>Math.Max(1,(int)Math.Round(x*scale));
        int pad=Sc(10);count=Math.Max(1,count);
        int width=Math.Max(60,availableWidth);
        int tile=Sc(size),g=Sc(gap);
        int maxTile=(width-2*pad-(count-1)*g)/count;
        if(maxTile<Sc(18)){g=Math.Max(1,Math.Min(g,(width-2*pad-count*Sc(18))/Math.Max(1,count-1)));maxTile=(width-2*pad-(count-1)*g)/count;}
        tile=Math.Max(1,Math.Min(tile,maxTile));int needed=tile*count+g*(count-1)+2*pad;
        int actual=fullWidth?width:Math.Min(width,needed);
        int labels=names?Sc(20):0;
        return new(actual,tile+pad*2+labels,tile,g,pad,Math.Max(0,(actual-(tile*count+g*(count-1)))/2),labels);
    }
}
