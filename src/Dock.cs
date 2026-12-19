using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
namespace FailDesk;

internal static class Ui
{
    internal static readonly Color Bg=Color.FromArgb(15,15,20),Panel=Color.FromArgb(25,25,34),Ink=Color.FromArgb(239,239,247),Muted=Color.FromArgb(164,166,183),Violet=Color.FromArgb(181,155,255),Border=Color.FromArgb(50,49,65);
    internal static GraphicsPath Rounded(Rectangle r,int radius)
    {
        var path=new GraphicsPath();
        if(r.Width<1||r.Height<1){path.AddRectangle(new Rectangle(r.Location,new Size(1,1)));return path;}
        int d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        if(d<=1){path.AddRectangle(r);return path;}
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    internal static Button Button(string text,Action action,bool primary=false)
    {
        var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(92,34),FlatStyle=FlatStyle.Flat,BackColor=primary?Violet:Panel,ForeColor=primary?Bg:Ink,Font=new Font("Segoe UI",10,FontStyle.Bold),Margin=new Padding(0,4,8,4),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderColor=primary?Violet:Border;
        b.Click+=(s,e)=>{try{action();}catch(Exception ex){MessageBox.Show(b.FindForm(),ex.Message,"FailDesk",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};return b;
    }
    internal static Label Label(string text,int size=10,bool bold=false,Color? color=null)=>new(){Text=text,ForeColor=color??Ink,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),AutoSize=true,Margin=new Padding(0,4,0,5)};
    internal static bool Launch(string path)
    {
        if(!DockItem.ValidTarget(path)||!File.Exists(path))return false;
        using var p=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)!});return true;
    }
}
internal sealed class DockVisual:IDisposable
{
    internal DockItem Item{get;}
    internal SurfacePaint Background{get;}
    internal Image? IconImage{get;}
    private AnimatedImage? custom;
    internal DockVisual(DockItem item)
    {
        Item=item;Background=new(item.Background);
        try{
            if(Store.AssetPath(item.IconAsset) is string p&&File.Exists(p)){
                var info=new FileInfo(p);if(info.Length<=40L*1024*1024){custom=new AnimatedImage(File.ReadAllBytes(p));IconImage=custom.Image;}
            }
            if(IconImage==null&&File.Exists(item.Target)){using var icon=Icon.ExtractAssociatedIcon(item.Target);if(icon!=null)IconImage=icon.ToBitmap();}
        }catch{}
    }
    public void Dispose(){Background.Dispose();if(custom!=null)custom.Dispose();else IconImage?.Dispose();}
}
internal sealed class DockWindow:Form
{
    private DeskSettings config;
    private readonly Action openEditor;
    private readonly Action exit;
    private readonly List<DockVisual> items=new();
    private SurfacePaint? panel;
    private readonly ToolTip tooltip=new(){InitialDelay=450,ReshowDelay=150,AutoPopDelay=5000,ShowAlways=true};
    private readonly System.Windows.Forms.Timer timer=new();
    private DockLayout layout=new(100,70,50,5,10,10,0);
    private double phase;
    private int hovered=-1;
    private bool manualHidden,disposing;
    private long checkedAt;
    private Rectangle lastArea;
    private string? lastDevice;
    private readonly ContextMenuStrip menu;
    internal DockWindow(DeskSettings s,Action editor,Action onExit)
    {
        config=s;openEditor=editor;exit=onExit;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;DoubleBuffered=true;ResizeRedraw=true;
        BackColor=Ui.Bg;TopMost=s.StayOnTop;Text="FailDesk Dock";AutoScaleMode=AutoScaleMode.None;
        menu=new ContextMenuStrip();menu.Items.Add("Upravit FailDesk",null,(a,b)=>openEditor());menu.Items.Add("Skrýt panel",null,(a,b)=>SetVisible(false));
        menu.Items.Add("Ukončit FailDesk",null,(a,b)=>exit());ContextMenuStrip=menu;
        timer.Tick+=(a,b)=>Tick();Apply(s);timer.Start();
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
    internal void Apply(DeskSettings s)
    {
        config=s.Copy();config.Normalize();
        foreach(var item in items)item.Dispose();items.Clear();panel?.Dispose();
        panel=new(config.Panel);
        foreach(var app in config.Apps)items.Add(new(app));
        TopMost=config.StayOnTop;Opacity=config.Opacity/100d;timer.Interval=Math.Max(33,1000/config.AnimationFps);
        hovered=-1;tooltip.SetToolTip(this,"");Reposition(true);Invalidate();
    }
    internal void SetVisible(bool visible){manualHidden=!visible;UpdateVisibility();if(visible)Reposition(true);}
    internal bool IsManuallyHidden=>manualHidden;
    private Screen SelectedScreen()=>Screen.AllScreens.FirstOrDefault(x=>x.DeviceName==config.Monitor)??Screen.PrimaryScreen??Screen.AllScreens[0];
    private void Reposition(bool force=false)
    {
        Screen screen=SelectedScreen();var area=screen.WorkingArea;
        if(!force&&area==lastArea&&lastDevice==screen.DeviceName)return;
        lastArea=area;lastDevice=screen.DeviceName;
        double scale=DeviceDpi/96d;int inset=Math.Max(4,(int)Math.Round(10*scale));
        layout=LayoutMath.Fit(Math.Max(60,area.Width-inset*2),config.IconSize,config.Gap,items.Count+1,config.ShowNames,config.FullWidth,scale);
        int offset=(int)Math.Round(config.Offset*scale);
        int y=config.DockEdge=="Top"?area.Top+offset:area.Bottom-layout.Height-offset;
        Bounds=new(area.Left+(area.Width-layout.Width)/2,y,layout.Width,layout.Height);
        using var shape=Ui.Rounded(new Rectangle(0,0,Width,Height),(int)Math.Round(config.Radius*scale));
        var previous=Region;Region=new Region(shape);previous?.Dispose();
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e){base.OnDpiChanged(e);Reposition(true);}
    private Rectangle Tile(int i)=>new(layout.Start+i*(layout.Tile+layout.Gap),layout.Padding,layout.Tile,layout.Tile);
    private int Hit(Point pt)
    {
        for(int i=0;i<items.Count+1;i++){var r=Tile(i);r.Height+=layout.LabelSpace;if(r.Contains(pt))return i;}
        return -1;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(Width<3||Height<3)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        using(var path=Ui.Rounded(new Rectangle(0,0,Width,Height),(int)Math.Round(config.Radius*DeviceDpi/96d))){
            panel?.Draw(g,new Rectangle(0,0,Width,Height),path,phase);using var border=new Pen(Color.FromArgb(115,255,255,255));g.DrawPath(border,path);
        }
        for(int i=0;i<items.Count+1;i++){
            var rect=Tile(i);
            using var path=Ui.Rounded(rect,Math.Max(2,Math.Min(config.Radius/2,rect.Width/3)));
            if(i<items.Count)items[i].Background.Draw(g,rect,path,phase+i*.55);
            else{using var fill=new SolidBrush(Color.FromArgb(220,32,31,46));g.FillPath(fill,path);}
            if(i==hovered){using var hover=new SolidBrush(Color.FromArgb(43,255,255,255));g.FillPath(hover,path);using var outline=new Pen(Ui.Violet,1.5f);g.DrawPath(outline,path);}
            int margin=Math.Max(2,rect.Width/5);var ic=new Rectangle(rect.X+margin,rect.Y+margin,Math.Max(1,rect.Width-2*margin),Math.Max(1,rect.Height-2*margin));
            if(i<items.Count&&items[i].IconImage is Image icon){var state=g.Save();g.SetClip(path,CombineMode.Intersect);SurfacePaint.DrawImage(g,icon,ic,"Contain");g.Restore(state);}
            else{
                string glyph=i==items.Count?"⚙":items[i].Item.Name[..1].ToUpperInvariant();
                using var font=new Font("Segoe UI Symbol",Math.Max(6,rect.Width*.38f),FontStyle.Regular,GraphicsUnit.Pixel);
                TextRenderer.DrawText(g,glyph,font,rect,Ui.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPrefix);
            }
            if(config.ShowNames&&layout.LabelSpace>0){
                string text=i==items.Count?"Úpravy":items[i].Item.Name;
                using var font=new Font("Segoe UI",Math.Max(7,layout.LabelSpace*.63f),FontStyle.Bold,GraphicsUnit.Pixel);
                TextRenderer.DrawText(g,text,font,new Rectangle(rect.X-2,rect.Bottom+1,rect.Width+4,layout.LabelSpace),Ui.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
            }
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);int idx=Hit(e.Location);if(idx==hovered)return;hovered=idx;Cursor=idx>=0?Cursors.Hand:Cursors.Default;
        tooltip.SetToolTip(this,idx<0?"":idx==items.Count?"Otevřít nastavení FailDesk":items[idx].Item.Name);Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovered=-1;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;
        int idx=Hit(e.Location);if(idx<0)return;if(idx==items.Count){openEditor();return;}
        try{if(!Ui.Launch(items[idx].Item.Target))MessageBox.Show("Zkratka není dostupná. Uprav její cestu v nastavení.","FailDesk");}
        catch(Exception ex){MessageBox.Show(ex.Message,"FailDesk");}
    }
    private void Tick()
    {
        if(disposing)return;
        long now=Environment.TickCount64;
        if(now-checkedAt>=600){checkedAt=now;Reposition();UpdateVisibility();}
        if(!Visible)return;
        bool animate=config.Animate;panel?.Update(now,animate);foreach(var x in items)x.Background.Update(now,animate);
        if(animate&&(panel?.NeedsAnimation==true||items.Any(x=>x.Background.NeedsAnimation))){phase+=timer.Interval/1000d;if(phase>100000)phase=0;Invalidate();}
    }
    private void UpdateVisibility()
    {
        bool hidden=manualHidden||(config.HideInFullscreen&&Fullscreen.On(SelectedScreen()));
        if(hidden&&Visible)Hide();else if(!hidden&&!Visible)Show();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!this.disposing){this.disposing=true;timer.Stop();timer.Dispose();tooltip.Dispose();menu.Dispose();panel?.Dispose();foreach(var item in items)item.Dispose();items.Clear();}
        base.Dispose(disposing);
    }
}
internal static class Fullscreen
{
    [StructLayout(LayoutKind.Sequential)]private struct Rect{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]private static extern bool GetWindowRect(IntPtr hwnd,out Rect r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetClassName(IntPtr hwnd,StringBuilder name,int length);
    internal static bool On(Screen screen)
    {
        try{
            IntPtr hwnd=GetForegroundWindow();if(hwnd==IntPtr.Zero)return false;
            GetWindowThreadProcessId(hwnd,out uint pid);if(pid==Environment.ProcessId)return false;
            var name=new StringBuilder(128);GetClassName(hwnd,name,name.Capacity);
            if(name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return false;
            if(!GetWindowRect(hwnd,out var r))return false;
            var b=screen.Bounds;return r.Left<=b.Left+2&&r.Top<=b.Top+2&&r.Right>=b.Right-2&&r.Bottom>=b.Bottom-2;
        }catch{return false;}
    }
}
