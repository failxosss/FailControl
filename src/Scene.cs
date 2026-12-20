using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
namespace FailDesk;

// Original vector artworks. The scene is deterministic; each seeded design has its own layout and palette.
internal sealed class SceneView:FrameworkElement,IDisposable
{
    private readonly Design art;
    private readonly DispatcherTimer timer;
    private double phase;
    internal SceneView(Design a,bool animate=false)
    {
        art=a;ClipToBounds=true;IsHitTestVisible=false;
        timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(50)};
        timer.Tick+=(s,e)=>{phase=(phase+0.035)%(Math.PI*2);InvalidateVisual();};
        if(animate&&a.Animated)timer.Start();
    }
    internal void Animate(bool value){if(value&&art.Animated)timer.Start();else timer.Stop();}
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);if(ActualWidth<1||ActualHeight<1)return;
        SceneRenderer.Draw(dc,art,ActualWidth,ActualHeight,phase);
    }
    public void Dispose()=>timer.Stop();
}
internal static class SceneRenderer
{
    private const double W=1280,H=720;
    private static Color C(string value)=>(Color)ColorConverter.ConvertFromString(value)!;
    private static Color Blend(Color a,Color b,double t)=>Color.FromRgb((byte)(a.R+(b.R-a.R)*Math.Clamp(t,0,1)),(byte)(a.G+(b.G-a.G)*Math.Clamp(t,0,1)),(byte)(a.B+(b.B-a.B)*Math.Clamp(t,0,1)));
    private static Brush B(Color c,double a=1){var b=new SolidColorBrush(Color.FromArgb((byte)(a*255),c.R,c.G,c.B));b.Freeze();return b;}
    private static Brush Grad(Color a,Color b,Point? start=null,Point? end=null){var v=new LinearGradientBrush(a,b,start??new Point(0,0),end??new Point(1,1));v.Freeze();return v;}
    private static void Poly(DrawingContext d,Brush b,params Point[] pts){if(pts.Length<3)return;var g=new StreamGeometry();using(var q=g.Open()){q.BeginFigure(pts[0],true,true);q.PolyLineTo(pts.Skip(1).ToArray(),true,false);}g.Freeze();d.DrawGeometry(b,null,g);}
    private static void Glow(DrawingContext d,Point center,double rx,double ry,Color color,byte alpha=150)
    {
        var b=new RadialGradientBrush(Color.FromArgb(alpha,color.R,color.G,color.B),Color.FromArgb(0,color.R,color.G,color.B));b.Freeze();d.DrawEllipse(b,null,center,rx,ry);
    }
    internal static void Draw(DrawingContext d,Design a,double width,double height,double phase)
    {
        double scale=Math.Max(width/W,height/H);
        d.DrawRectangle(Brushes.Black,null,new Rect(0,0,width,height));d.PushClip(new RectangleGeometry(new Rect(0,0,width,height)));
        d.PushTransform(new TranslateTransform((width-W*scale)/2,(height-H*scale)/2));d.PushTransform(new ScaleTransform(scale,scale));
        var rng=new Random(a.Seed);int j=a.Seed%20;
        Color dark=Blend(C(a.Collection.Dark),Color.FromRgb((byte)(18+j*3),(byte)(18+j*2),(byte)(40+j)),.2);
        Color mid=Blend(C(a.Collection.Color),C(a.Collection.Light),.15+.18*rng.NextDouble());Color light=C(a.Collection.Light);
        if(j%4==0)mid=Blend(mid,Color.FromRgb(117,98,208),.32);if(j%4==1)mid=Blend(mid,Color.FromRgb(226,126,133),.25);if(j%4==2)mid=Blend(mid,Color.FromRgb(76,197,173),.26);
        double t=phase+j*.19;
        d.DrawRectangle(Grad(dark,Blend(dark,mid,.39)),null,new Rect(0,0,W,H));
        Glow(d,new Point(350+rng.NextDouble()*580+Math.Sin(t)*35,210+rng.NextDouble()*180),640,440,mid,95);
        for(int i=0;i<58;i++){
            double x=rng.NextDouble()*W,y=rng.NextDouble()*H*.77,r=.5+rng.NextDouble()*1.7;
            d.DrawEllipse(B(light,.12+.38*(.5+.5*Math.Sin(t+i*1.73))),null,new Point(x,y),r,r);
        }
        switch(a.Collection.Mode){
            case "city":case "animecity":case "rain":City(d,rng,dark,mid,light,t,a.Collection.Mode);break;
            case "mountain":case "forest":case "castle":case "anime":case "desert":case "sakura":Landscape(d,rng,dark,mid,light,t,a.Collection.Mode);break;
            case "pixel":Pixel(d,rng,dark,mid,light,t);break;
            case "grid":Grid(d,rng,dark,mid,light,t);break;
            case "space":Space(d,rng,dark,mid,light,t);break;
            case "islands":Islands(d,rng,dark,mid,light,t);break;
            case "geometry":Geometry(d,rng,dark,mid,light,t);break;
            default:Waves(d,rng,dark,mid,light,t,a.Collection.Mode=="ocean");break;
        }
        d.Pop();d.Pop();d.Pop();
    }
    private static void Landscape(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t,string mode)
    {
        Point sun=new(300+rng.NextDouble()*660,130+rng.NextDouble()*160);Glow(d,sun,150,150,light,95);d.DrawEllipse(B(light,.83),null,sun,49,49);
        for(int layer=0;layer<5;layer++){
            double baseline=298+layer*75,amp=mode=="desert"?45:60+layer*8;
            var pts=new System.Collections.Generic.List<Point>{new(0,H)};
            double k=rng.NextDouble()*4;
            for(int x=0;x<=1280;x+=64){double y=baseline+Math.Sin(x/165d+k+t*.07)*amp+Math.Cos(x/52d+k)*amp*(mode=="desert"?.13:.36);pts.Add(new Point(x,y));}
            pts.Add(new(W,H));Poly(d,B(Blend(mid,dark,.31+layer*.13)),pts.ToArray());
        }
        if(mode is "forest" or "sakura"){
            for(int i=0;i<25;i++){
                double x=rng.NextDouble()*W,y=530+rng.NextDouble()*180,h=38+rng.NextDouble()*105,w=h*.52;
                d.DrawRectangle(B(dark,.9),null,new Rect(x-3,y-h*.45,6,h*.5));
                if(mode=="forest"){Poly(d,B(Blend(dark,mid,.17)),new Point(x,y-h),new Point(x-w/2,y),new Point(x+w/2,y));}
                else{d.DrawEllipse(B(Blend(mid,light,.53),.67),null,new Point(x,y-h*.72),w*.75,h*.30);}
            }
            if(mode=="sakura")for(int i=0;i<40;i++){double x=(rng.NextDouble()*W+40*Math.Sin(t+i))%W,y=(rng.NextDouble()*H+70*(Math.Sin(t+i)*.5+.5))%H;d.DrawEllipse(B(light,.7),null,new Point(x,y),4,2);}
        }else if(mode=="castle"){
            double xx=620+rng.NextDouble()*100;
            for(int i=0;i<5;i++){double h=55+rng.NextDouble()*120,x=xx+i*40;d.DrawRectangle(B(dark),null,new Rect(x,570-h,36,h));Poly(d,B(dark),new Point(x-6,570-h),new Point(x+18,545-h),new Point(x+42,570-h));d.DrawRectangle(B(light,.5),null,new Rect(x+15,585-h,6,12));}
        }
        if(mode=="anime"){for(int i=0;i<8;i++){double x=(rng.NextDouble()*W+22*Math.Sin(t+i))%W,y=80+rng.NextDouble()*180;for(int z=0;z<4;z++)d.DrawEllipse(B(light,.12),null,new Point(x+z*28,y+Math.Sin(z)*12),45,16);}}
    }
    private static void City(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t,string mode)
    {
        Point moon=new(880+rng.NextDouble()*180,120+rng.NextDouble()*100);Glow(d,moon,160,160,mid,140);d.DrawEllipse(B(light,.6),null,moon,42,42);
        for(int layer=0;layer<3;layer++){
            double bottom=530+layer*63;
            for(double x=-20;x<W;){
                double w=30+rng.NextDouble()*80,h=50+rng.NextDouble()*(160+layer*55);
                var rect=new Rect(x,bottom-h,w-5,h);
                d.DrawRectangle(B(Blend(mid,dark,.40+layer*.18)),null,rect);
                if(layer>0)for(double wx=x+10;wx<rect.Right-7;wx+=15)for(double wy=rect.Top+13;wy<rect.Bottom-9;wy+=19)if(rng.NextDouble()>.48)d.DrawRoundedRectangle(B(light,.22+.38*(.5+.5*Math.Sin(t*.5+wx+wy))),null,new Rect(wx,wy,5,8),1,1);
                x+=w;
            }
        }
        d.DrawRectangle(Grad(dark,Blend(dark,mid,.25)),null,new Rect(0,642,W,78));
        for(int i=0;i<13;i++){double x=(rng.NextDouble()*W+(Math.Sin(t+i)*.5+.5)*180)%W;Glow(d,new Point(x,674),72,14,mid,90);}
        if(mode=="rain"){var pen=new Pen(B(light,.22),1);for(int i=0;i<100;i++){double x=rng.NextDouble()*W,y=(rng.NextDouble()*H+80*(1+Math.Sin(t+i)))%H;d.DrawLine(pen,new Point(x,y),new Point(x-6,y+24));}}
    }
    private static void Pixel(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t)
    {
        d.DrawRectangle(B(light,.75),null,new Rect(870,115,78,78));
        for(int layer=0;layer<4;layer++){
            for(int x=0;x<W;x+=32){
                double y=Math.Round((320+layer*80+Math.Sin(x/150d+layer+t*.12)*65+Math.Cos(x/90d+layer)*32)/32)*32;
                d.DrawRectangle(B(Blend(mid,dark,.25+layer*.2)),null,new Rect(x,y,32,H-y));
            }
        }
        for(int i=0;i<12;i++){double x=rng.Next(0,40)*32,y=512+rng.Next(0,4)*32;d.DrawRectangle(B(dark),null,new Rect(x,y-38,14,50));d.DrawRectangle(B(Blend(dark,mid,.5)),null,new Rect(x-22,y-78,58,43));}
    }
    private static void Grid(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t)
    {
        Glow(d,new Point(640,350),480,165,mid,130);d.DrawEllipse(B(light,.65),null,new Point(640+Math.Sin(t)*30,250),86,86);
        d.DrawRectangle(Grad(dark,Blend(dark,mid,.18)),null,new Rect(0,390,W,330));
        var pen=new Pen(B(mid,.7),1.8);
        for(int i=-18;i<=18;i++)d.DrawLine(pen,new Point(640,390),new Point(640+i*100,720));
        for(int i=1;i<=13;i++){double q=(i+(.5+.5*Math.Sin(t)))/14d;double y=390+q*q*330;d.DrawLine(pen,new Point(0,y),new Point(W,y));}
    }
    private static void Space(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t)
    {
        var p=new Point(430+rng.NextDouble()*420,250+rng.NextDouble()*130);double r=90+rng.NextDouble()*85;
        Glow(d,p,r*2,r*2,mid,140);d.DrawEllipse(Grad(mid,dark),null,p,r,r);d.DrawEllipse(null,new Pen(B(light,.8),2),p,r+3,r+3);
        d.PushTransform(new RotateTransform(-18+5*Math.Sin(t),p.X,p.Y));
        d.DrawEllipse(null,new Pen(B(light,.6),6),p,r*1.6,r*.47);d.DrawEllipse(null,new Pen(B(mid,.6),2),p,r*1.85,r*.56);d.Pop();
        for(int i=0;i<5;i++){double x=rng.NextDouble()*W,y=rng.NextDouble()*H*.85,sz=4+rng.NextDouble()*12;d.DrawEllipse(B(light,.5),null,new Point(x+Math.Sin(t+i)*15,y),sz,sz);}
    }
    private static void Islands(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t)
    {
        for(int i=0;i<6;i++){
            double x=150+i*188+Math.Sin(t+i)*15,y=170+rng.NextDouble()*280,w=75+rng.NextDouble()*55;
            Glow(d,new Point(x,y),w*2,80,light,45);
            Poly(d,B(Blend(mid,dark,.45)),new Point(x-w,y),new Point(x+w,y),new Point(x+w*.4,y+65),new Point(x,y+105),new Point(x-w*.5,y+62));
            d.DrawEllipse(B(Blend(mid,light,.32)),null,new Point(x,y),w,18);d.DrawRectangle(B(dark),null,new Rect(x-8,y-48,8,48));d.DrawEllipse(B(mid),null,new Point(x-4,y-56),26,28);
        }
    }
    private static void Geometry(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t)
    {
        for(int i=0;i<8;i++){
            double x=rng.NextDouble()*W,y=rng.NextDouble()*H,r=50+rng.NextDouble()*160;Glow(d,new Point(x,y),r*1.7,r*1.7,mid,65);
            d.PushTransform(new RotateTransform(i*30+12*Math.Sin(t),x,y));
            d.DrawRoundedRectangle(Grad(Blend(dark,mid,.4),Blend(mid,light,.35)),new Pen(B(light,.3),1),new Rect(x-r,y-r,r*2,r*2),24,24);d.Pop();
        }
    }
    private static void Waves(DrawingContext d,Random rng,Color dark,Color mid,Color light,double t,bool ocean)
    {
        for(int i=0;i<7;i++){
            var geometry=new StreamGeometry();double y=190+i*67,k=rng.NextDouble()*6.28;
            using(var g=geometry.Open()){g.BeginFigure(new Point(-20,y),false,false);g.BezierTo(new Point(260,y+120*Math.Sin(t+k)),new Point(410,y-105),new Point(650,y+40*Math.Cos(t+k)),true,false);g.BezierTo(new Point(900,y+115),new Point(1030,y-90*Math.Cos(t)),new Point(W+20,y+Math.Sin(t)*60),true,false);}
            var color=Blend(mid,light,i/10d);
            d.DrawGeometry(null,new Pen(B(color,.08),19+i),geometry);d.DrawGeometry(null,new Pen(B(color,.6),1.7+i*.42),geometry);
        }
        if(ocean)for(int i=0;i<16;i++){double x=rng.NextDouble()*W,y=rng.NextDouble()*H;d.DrawEllipse(null,new Pen(B(light,.25),1),new Point(x,y+Math.Sin(t+i)*20),3+i%5,3+i%5);}
    }
    internal static BitmapSource Bitmap(Design art,int width,int height)
    {
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())Draw(dc,art,width,height,art.Seed%7*.4);
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(visual);bmp.Freeze();return bmp;
    }
    internal static void Export(Design art,string file)
    {
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(Bitmap(art,1920,1080)));using var stream=new FileStream(file,FileMode.Create);enc.Save(stream);
    }
}
