using FailDesk;
int count=0;
void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);count++;}
Check(Library.Collections.Length==50,"50 collections");
Check(Library.Collections.Count(c=>c.Group=="Hry")==30,"30 selected game inspirations");
Check(Library.Collections.Count(c=>c.Group=="Anime")==8,"8 anime-style collections");
Check(Library.Collections.Count(c=>c.Group=="Klasické")==12,"12 classic collections");
Check(Library.Generated.Length==1000,"1000 generated designs");
Check(Library.Generated.Count(x=>x.Animated)==500&&Library.Generated.Count(x=>!x.Animated)==500,"500 animated and 500 static");
Check(Library.All.Length==1010,"ten original MP4 bonus wallpapers");
Check(Library.All.Select(x=>x.Id).Distinct().Count()==1010,"all unique IDs");
Check(Library.Generated.Select(x=>x.Seed).Distinct().Count()==1000,"unique generation seeds");
foreach(var c in Library.Collections){
    var g=Library.Generated.Where(x=>x.Collection.Name==c.Name).ToArray();
    Check(g.Length==20&&g.Count(x=>x.Animated)==10,"20 per collection, 10 live: "+c.Name);
}
Check(Prefs.Hex("#B59BFF")&&!Prefs.Hex("red"),"valid color validation");
var p=new Prefs{Selected="unknown",Favorites=new(){"c00-00","c00-00","unknown"},TaskbarOpacity=120};p.Normalize();Check(p.Selected=="c00-00"&&p.Favorites.Count==1&&p.TaskbarOpacity==100,"preference normalization");
Console.WriteLine($"Passed {count} validation tests.");
