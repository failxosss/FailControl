using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
namespace FailDesk;
internal static class Program
{
    [STAThread]private static int Main(string[] args)
    {
        bool smoke=Array.IndexOf(args,"--smoke-test")>=0;
        try{
            if(smoke){
                var testApp=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                if(Library.Generated.Length!=1000||Library.All.Length!=1010)throw new InvalidOperationException("Neúplná knihovna.");
                foreach(var c in Library.Collections){var d=Library.Generated.First(x=>x.Collection.Name==c.Name);var bmp=SceneRenderer.Bitmap(d,360,202);if(bmp.PixelWidth!=360)throw new InvalidOperationException("Render selhal.");}
                foreach(var w in Library.Embedded){using var p=Local.Resource(w.Id,"mp4");if(p.Length<10000)throw new InvalidOperationException("Chybí video.");}
                var studio=new Studio(true);studio.Show();studio.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>studio.UpdateLayout()));if(!studio.IsVisible)throw new InvalidOperationException("Okno nebylo otevřeno.");studio.Close();testApp.Shutdown(0);return 0;
            }
            using var mutex=new Mutex(true,@"Local\FailDesk",out bool created);
            if(!created){MessageBox.Show("Nejdřív ukonči už spuštěnou verzi FailDesk.","FailDesk");return 0;}
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                app.DispatcherUnhandledException+=(s,e)=>{Local.Log("UI",e.Exception);e.Handled=true;MessageBox.Show("Chyba: "+e.Exception.GetBaseException().Message+"\nPodrobnosti: %LOCALAPPDATA%\\FailDesk3\\FailDesk.log","FailDesk");app.Shutdown(1);};
                return app.Run(new Studio());
            }finally{mutex.ReleaseMutex();}
        }catch(Exception e){Local.Log("Startup",e);if(!smoke)MessageBox.Show("FailDesk se nepodařilo spustit: "+e.GetBaseException().Message+"\nPodrobnosti: %LOCALAPPDATA%\\FailDesk3\\FailDesk.log","FailDesk");return 1;}
    }
}
