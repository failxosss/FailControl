using System.Windows.Forms;
using System.Drawing;
namespace FailDesk;
internal static class Program
{
    [STAThread]private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var mutex=new Mutex(true,@"Local\FailDesk",out bool created);
        if(!created){MessageBox.Show("FailDesk už běží. Nastavení otevřeš ikonou v oznamovací oblasti.");return;}
        using var context=new DeskContext(args.Contains("--background"));
        try{Application.Run(context);}finally{mutex.ReleaseMutex();}
    }
}
internal sealed class DeskContext:ApplicationContext
{
    private DeskSettings settings;
    private readonly DockWindow dock;
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu;
    private Editor? editor;
    private bool closing;
    internal DeskContext(bool background)
    {
        settings=Store.Load();
        dock=new DockWindow(settings,OpenEditor,Exit);
        trayMenu=new ContextMenuStrip();
        trayMenu.Items.Add("Nastavení FailDesk",null,(s,e)=>OpenEditor());
        trayMenu.Items.Add("Zobrazit / skrýt panel",null,(s,e)=>dock.SetVisible(dock.IsManuallyHidden));
        trayMenu.Items.Add("Ukončit",null,(s,e)=>Exit());
        tray=new NotifyIcon{Icon=SystemIcons.Application,Text="FailDesk — vlastni panel",Visible=true,ContextMenuStrip=trayMenu};
        tray.DoubleClick+=(s,e)=>OpenEditor();dock.Show();
        if(!background)OpenEditor();
        if(Store.LastLoadNotice is string notice)MessageBox.Show(notice,"FailDesk");
    }
    private void OpenEditor()
    {
        if(closing)return;
        if(editor!=null&&!editor.IsDisposed){editor.Show();editor.WindowState=FormWindowState.Normal;editor.Activate();return;}
        editor=new Editor(settings.Copy(),Apply,ResetDock,Exit);editor.Show();editor.Activate();
    }
    private void Apply(DeskSettings updated)
    {
        updated.Normalize();Store.Save(updated);settings=updated.Copy();dock.Apply(settings);dock.SetVisible(true);
    }
    private void ResetDock()=>dock.SetVisible(true);
    private void Exit()
    {
        if(closing)return;closing=true;editor?.Close();tray.Visible=false;dock.Close();ExitThread();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){tray.Dispose();trayMenu.Dispose();editor?.Dispose();dock.Dispose();}
        base.Dispose(disposing);
    }
}
