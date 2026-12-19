using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
namespace FailDesk;

internal sealed class AnimatedImage:IDisposable
{
    private readonly MemoryStream stream;
    internal Image Image {get;}
    private readonly FrameDimension? dimension;
    private readonly int[] delays;
    private int frame;
    private long next;
    internal bool IsAnimated=>delays.Length>1;
    internal AnimatedImage(byte[] bytes)
    {
        stream=new MemoryStream(bytes,false);
        Image? loaded=null;
        try{
            loaded=System.Drawing.Image.FromStream(stream,true,true);
            if(loaded.Width>4096||loaded.Height>4096||loaded.Width<1||loaded.Height<1)throw new InvalidDataException("Maximální rozměr obrázku je 4096 × 4096.");
            Image=loaded;
            if(Image.FrameDimensionsList.Contains(FrameDimension.Time.Guid)){dimension=FrameDimension.Time;}
            int count=dimension!=null?Image.GetFrameCount(dimension):1;
            if(count>300||(long)Image.Width*Image.Height*count>140_000_000)throw new InvalidDataException("GIF je příliš velký nebo má více než 300 snímků.");
            delays=new int[Math.Max(1,count)];Array.Fill(delays,100);
            if(count>1){
                try{byte[] data=Image.GetPropertyItem(0x5100)?.Value??Array.Empty<byte>();for(int i=0;i<delays.Length&&i*4+3<data.Length;i++){long ms=(long)BitConverter.ToUInt32(data,i*4)*10;delays[i]=(int)Math.Clamp(ms,34,10000);}}catch{}
            }
            next=Environment.TickCount64+delays[0];
        }catch{loaded?.Dispose();stream.Dispose();throw;}
    }
    internal bool Advance(long now,bool animate)
    {
        if(!IsAnimated||dimension==null)return false;
        if(!animate){next=now+delays[frame];return false;}
        if(now<next)return false;
        frame=(frame+1)%delays.Length;Image.SelectActiveFrame(dimension,frame);next=now+delays[frame];return true;
    }
    public void Dispose(){Image.Dispose();stream.Dispose();}
}
internal sealed class SurfacePaint:IDisposable
{
    private readonly Surface style;
    private readonly AnimatedImage? media;
    internal bool NeedsAnimation=>style.Mode=="Animated"||media?.IsAnimated==true;
    internal SurfacePaint(Surface s)
    {
        style=s;
        if(s.Mode=="Image"&&Store.AssetPath(s.Asset) is string p&&File.Exists(p))
            try{var info=new FileInfo(p);if(info.Length<=40L*1024*1024)media=new AnimatedImage(File.ReadAllBytes(p));}catch{}
    }
    internal void Update(long now,bool animate)=>media?.Advance(now,animate);
    internal void Draw(Graphics g,Rectangle bounds,GraphicsPath clip,double phase)
    {
        if(bounds.Width<1||bounds.Height<1)return;
        var state=g.Save();g.SetClip(clip,CombineMode.Intersect);
        try{
            Color a=ColorTranslator.FromHtml(style.Color1),b=ColorTranslator.FromHtml(style.Color2);
            using(var solid=new SolidBrush(a))g.FillRectangle(solid,bounds);
            if(style.Mode is "Gradient" or "Animated"){
                if(style.Mode=="Animated"){
                    double blend=(Math.Sin(phase)+1)/2;
                    a=Mix(a,b,blend*.78);b=Mix(b,ColorTranslator.FromHtml(style.Color1),blend*.78);
                }
                using var gradient=new LinearGradientBrush(bounds,a,b,style.Mode=="Animated"?(float)((Math.Sin(phase*.47)+1)*90):35f);
                g.FillRectangle(gradient,bounds);
            }else if(style.Mode=="Image"&&media!=null)DrawImage(g,media.Image,bounds,style.Fit);
        }finally{g.Restore(state);}
    }
    private static Color Mix(Color a,Color b,double x)=>Color.FromArgb((int)(a.R+(b.R-a.R)*x),(int)(a.G+(b.G-a.G)*x),(int)(a.B+(b.B-a.B)*x));
    internal static void DrawImage(Graphics g,Image image,Rectangle rect,string fit)
    {
        if(rect.Width<1||rect.Height<1)return;
        if(fit=="Stretch"){g.DrawImage(image,rect);return;}
        double scale=fit=="Contain"?Math.Min(rect.Width/(double)image.Width,rect.Height/(double)image.Height):Math.Max(rect.Width/(double)image.Width,rect.Height/(double)image.Height);
        float w=(float)(image.Width*scale),h=(float)(image.Height*scale);
        g.DrawImage(image,new RectangleF(rect.X+(rect.Width-w)/2,rect.Y+(rect.Height-h)/2,w,h));
    }
    public void Dispose()=>media?.Dispose();
}
