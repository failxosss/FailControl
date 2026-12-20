using System;
using System.Collections.Generic;
using System.Linq;
namespace FailDesk;

public record Collection(string Name,string Group,string Mode,string Dark,string Color,string Light);
public record Design(string Id,string Title,Collection Collection,int Seed,bool Animated,string? VideoId=null)
{
    public string Category=>Collection.Name;
    public string Type=>Animated?"Animovaná":"Statická";
}
public static class Library
{
    // Each collection is original artwork inspired by a broad theme; game names are descriptive references only.
    public static readonly Collection[] Collections={
        new("CS2","Hry","city","#101928","#3D8DCA","#F2AD63"),new("Minecraft","Hry","pixel","#122E28","#55A15A","#B3DE82"),new("Fortnite","Hry","islands","#221B43","#8B65D0","#FFC57A"),
        new("GTA V","Hry","city","#211B3C","#F27D8E","#FFCE87"),new("Valorant","Hry","geometry","#241821","#CC5674","#85DEDA"),new("Rocket League","Hry","grid","#0D1D33","#4788DF","#FF9C5F"),
        new("Roblox","Hry","geometry","#15263A","#4487C5","#BCE1FF"),new("Apex Legends","Hry","desert","#29212C","#C96654","#F0C28B"),new("Overwatch 2","Hry","islands","#152B3D","#3CB8D4","#FDCB7D"),
        new("League of Legends","Hry","castle","#152C35","#459FAD","#F4D597"),new("Dota 2","Hry","castle","#241B32","#B37472","#EBC389"),new("World of Warcraft","Hry","mountain","#172D37","#63934F","#F7CC7B"),
        new("Cyberpunk 2077","Hry","city","#160E32","#DA59BB","#6FE0F6"),new("Red Dead Redemption 2","Hry","desert","#2A1825","#C06A4C","#F5B977"),new("Elden Ring","Hry","castle","#172222","#8B9160","#E0C681"),
        new("Genshin Impact","Hry","anime","#21304A","#739CDD","#FFD9A2"),new("Honkai: Star Rail","Hry","space","#141731","#8874CF","#B8E5FF"),new("Terraria","Hry","pixel","#172B33","#5FAD74","#F5C78B"),
        new("No Man's Sky","Hry","space","#222344","#A273CD","#7BE8D3"),new("Subnautica","Hry","ocean","#09212D","#277F99","#75DDE1"),new("The Sims 4","Hry","islands","#173431","#5EBB9A","#F8D38B"),
        new("Forza Horizon 5","Hry","desert","#30223A","#CF845E","#FBDD99"),new("Gran Turismo 7","Hry","grid","#151D36","#4B82CC","#E8AEC5"),new("Need for Speed","Hry","city","#1B1730","#A66CDB","#F3A66D"),
        new("Euro Truck Simulator 2","Hry","mountain","#1A2C44","#6D96B4","#F9CE9D"),new("Farming Simulator","Hry","forest","#1C362C","#67A66B","#F4D38D"),new("Stardew Valley","Hry","pixel","#232C3C","#78B178","#F1C98A"),
        new("The Legend of Zelda","Hry","mountain","#1D3340","#6EA69A","#F4D79C"),new("Portal 2","Hry","geometry","#1A2035","#4C98DD","#F5BB84"),new("Destiny 2","Hry","space","#15192F","#749AC7","#E5B5E5"),
        new("Anime • Sakura","Anime","sakura","#352038","#C47DAB","#FFE1D5"),new("Anime • Město v noci","Anime","animecity","#191C40","#8D6ABF","#FBC8B3"),
        new("Anime • Letní obloha","Anime","anime","#17436B","#79B5E3","#FFF0C8"),new("Anime • Měsíční krajina","Anime","mountain","#151D3A","#6C84B5","#E1D2F2"),
        new("Anime • Deštivé Tokio","Anime","rain","#151A30","#5478A7","#E1A6CE"),new("Anime • Pohádková vesnice","Anime","castle","#233847","#79A2A6","#F5D6A9"),
        new("Anime • Kvetoucí zahrada","Anime","sakura","#23352F","#70AA87","#F9B8C6"),new("Anime • Ostrovy v oblacích","Anime","islands","#243953","#8DAEDD","#FFD8A2"),
        new("Aurora","Klasické","aurora","#11182D","#7762C5","#72D8CB"),new("Hluboký oceán","Klasické","ocean","#071D30","#2D87AD","#7BE3F2"),
        new("Vesmír a planety","Klasické","space","#11142D","#7071B5","#F2B1D7"),new("Hory","Klasické","mountain","#1B253A","#6E94BD","#FFD2A4"),
        new("Lesní krajina","Klasické","forest","#102D25","#4E9D7D","#CDE599"),new("Poušť","Klasické","desert","#342338","#D18B70","#FFE0A6"),
        new("Neonové město","Klasické","city","#140E2B","#A75FD2","#69DCEF"),new("Minimalismus","Klasické","geometry","#202232","#6F82A4","#D8DDF2"),
        new("Abstraktní vlny","Klasické","aurora","#1C1533","#965CC7","#F3A6C8"),new("Retro synthwave","Klasické","grid","#21133A","#B15ECF","#FFB878"),
        new("Déšť na okně","Klasické","rain","#152332","#557F9E","#AAD8E8"),new("Pixel art krajiny","Klasické","pixel","#1C3031","#6BA58D","#E4CE93")
    };
    public static readonly string[] Names={"Úsvit","Soumrak","Půlnoc","Polární záře","Tichá obloha","Zlatá hodina","Měsíční svit","Modrá noc","Mlha","Křišťál","Neon","Svítání","Snění","Horizont","Hvězdný prach","Nekonečno","Záblesk","Opar","Šero","Záře"};
    public static readonly Design[] Generated=Collections.SelectMany((c,i)=>Enumerable.Range(0,20).Select(j=>new Design($"c{i:00}-{j:00}",Names[j],c,1009+i*10007+j*31337,j>=10))).ToArray();
    public static readonly Collection Legacy=new("FailDesk Original","Klasické","aurora","#17182F","#B59BFF","#84CFDA");
    public static readonly (string Id,string Title)[] Embedded={("aurora","Aurora"),("cosmos","Cosmic Halo"),("ocean","Deep Ocean"),("sakura","Sakura Mist"),("grid","Neon Horizon"),("solstice","Golden Eclipse"),("forest","Emerald Drift"),("glacier","Glacier"),("ember","Ember"),("stars","Midnight Stars")};
    public static readonly Design[] All=Generated.Concat(Embedded.Select((w,i)=>new Design("v-"+w.Id,w.Title,Legacy,i,true,w.Id))).ToArray();
}
public sealed class Prefs
{
    public string? Selected {get;set;}="c00-00";
    public List<string> Favorites{get;set;}=new();
    public bool PauseFullscreen{get;set;}=true;
    public string TaskbarColor{get;set;}="#B59BFF";
    public int TaskbarOpacity{get;set;}=20;
    public void Normalize(){if(!Library.All.Any(x=>x.Id==Selected))Selected="c00-00";Favorites=(Favorites??new()).Where(x=>Library.All.Any(d=>d.Id==x)).Distinct().ToList();if(!Hex(TaskbarColor))TaskbarColor="#B59BFF";TaskbarOpacity=Math.Clamp(TaskbarOpacity,0,100);}
    public static bool Hex(string? value)=>value is {Length:7}&&value[0]=='#'&&value[1..].All(Uri.IsHexDigit);
}
