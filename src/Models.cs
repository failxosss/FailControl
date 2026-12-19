using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace FailDesk;
public record Wallpaper(string Id,string Title,string Category,string Accent);
public static class Catalog
{
    public static readonly Wallpaper[] All={
        new("aurora","Aurora","Fialová · abstrakce","#A28BFF"),new("cosmos","Cosmic Halo","Vesmír · modrofialová","#998CFF"),
        new("ocean","Deep Ocean","Abstrakce · modrá","#4BD9F3"),new("sakura","Sakura Mist","Růžová · jemná","#ED9ACA"),
        new("grid","Neon Horizon","Retro · neon","#AD8FFF"),new("solstice","Golden Eclipse","Vesmír · zlatá","#FFBC64"),
        new("forest","Emerald Drift","Zelená · abstrakce","#72E6BA"),new("glacier","Glacier","Ledová · modrá","#7AD9FF"),
        new("ember","Ember","Teplá · červená","#FF8C59"),new("stars","Midnight Stars","Vesmír · noční","#C6D6FF")
    };
    public static bool Contains(string id)=>All.Any(w=>w.Id==id);
}
public sealed class TaskbarStyle
{
    public string Accent {get;set;}="clear";
    public string Color {get;set;}="#B59BFF";
    public int Opacity {get;set;}=15;
    public bool ShowLine {get;set;}
    public bool AllStates {get;set;}=true;
    public void Normalize(){if(Accent is not ("normal" or "opaque" or "clear" or "acrylic"))Accent="clear";if(!ValidHex(Color))Color="#B59BFF";Opacity=Math.Clamp(Opacity,0,100);}
    public static bool ValidHex(string? value)=>value is {Length:7}&&value[0]=='#'&&value[1..].All(Uri.IsHexDigit);
    public string RGBA(){Normalize();return Color.ToUpperInvariant()+((int)Math.Round(Opacity*255d/100)).ToString("X2");}
}
public static class TaskbarProfile
{
    public static readonly string[] States={"desktop_appearance","visible_window_appearance","maximized_window_appearance","start_opened_appearance","search_opened_appearance","task_view_opened_appearance","battery_saver_appearance"};
    public static string Update(string? current,TaskbarStyle style)
    {
        style.Normalize();JsonObject root;
        if(string.IsNullOrWhiteSpace(current))root=new JsonObject();
        else root=JsonNode.Parse(current,documentOptions:new JsonDocumentOptions{AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip}) as JsonObject??throw new InvalidDataException("Neplatný konfigurační soubor.");
        if(root["$schema"]==null)root["$schema"]="https://TranslucentTB.github.io/settings.schema.json";
        foreach(string state in (style.AllStates?States:States.Take(1).ToArray())){
            JsonObject obj;
            if(root[state] is JsonObject existing)obj=existing;else if(root[state]==null){obj=new();root[state]=obj;}else throw new InvalidDataException("Neplatná sekce: "+state);
            obj["accent"]=style.Accent;obj["color"]=style.RGBA();obj["show_line"]=style.ShowLine;
            if(state!="desktop_appearance")obj["enabled"]=true;
        }
        return root.ToJsonString(new JsonSerializerOptions{WriteIndented=true});
    }
}
public sealed class StudioPrefs
{
    public string Selected {get;set;}="aurora";
    public List<string> Favorites {get;set;}=new();
    public string? LivelyExe {get;set;}
    public string? TtbFile {get;set;}
    public TaskbarStyle Taskbar {get;set;}=new();
    public bool PreviewAnimation {get;set;}=true;
    public void Normalize(){if(!Catalog.Contains(Selected))Selected="aurora";Favorites=(Favorites??new()).Where(Catalog.Contains).Distinct().ToList();Taskbar??=new();Taskbar.Normalize();}
}
