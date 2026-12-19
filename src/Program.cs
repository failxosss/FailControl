using System;
using System.IO;
using System.Threading;
using System.Windows;
namespace FailDesk;

internal static class StartupDiagnostics
{
    internal static string? Log(string stage,Exception ex)
    {
        string text=DateTime.Now.ToString("O")+" | FailDesk 2.0.2 | "+stage+Environment.NewLine+ex+Environment.NewLine+Environment.NewLine;
        foreach(string root in new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FailDeskStudio"),Path.GetTempPath()})
        {
            try{Directory.CreateDirectory(root);string path=Path.Combine(root,"FailDesk-startup.log");File.AppendAllText(path,text);return path;}
            catch{}
        }
        return null;
    }
    internal static void Report(string stage,Exception ex)
    {
        string? path=Log(stage,ex);
        string reason=ex.GetBaseException().Message;
        MessageBox.Show("FailDesk se nepodařilo spustit nebo dokončit operaci.\n\n"+reason+(path!=null?"\n\nPodrobnosti: "+path:""),"FailDesk 2.0.2 – chyba",MessageBoxButton.OK,MessageBoxImage.Error);
    }
}
internal static class Program
{
    [STAThread]static int Main(string[] args)
    {
        bool smoke=Array.IndexOf(args,"--smoke-test")>=0;
        try{
            if(smoke)return Smoke();
            using var mutex=new Mutex(true,@"Local\FailDesk",out bool created);
            if(!created){MessageBox.Show("FailDesk už běží. Pokud používáš verzi 1.0, ukonči ji nejdřív přes ikonu v oznamovací oblasti.","FailDesk");return 0;}
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                app.DispatcherUnhandledException+=(s,e)=>{
                    e.Handled=true;
                    StartupDiagnostics.Report("Chyba rozhraní",e.Exception);
                    app.Shutdown(1);
                };
                var window=new Studio();
                return app.Run(window);
            }finally{mutex.ReleaseMutex();}
        }catch(Exception ex){
            if(smoke)StartupDiagnostics.Log("Smoke test",ex);else StartupDiagnostics.Report("Spuštění",ex);
            return 1;
        }
    }
    private static int Smoke()
    {
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        if(!Studio.CustomTemplateReady)throw new InvalidOperationException("Vlastní šablonu tlačítek nelze načíst.");
        foreach(var wall in Catalog.All){
            var image=Local.Preview(wall.Id);
            if(image.PixelWidth<=0||image.PixelHeight<=0)throw new InvalidDataException("Chybí náhled: "+wall.Id);
            using var media=Local.Resource(wall.Id,"mp4");
            if(media.Length<10000)throw new InvalidDataException("Chybí video: "+wall.Id);
        }
        var window=new Studio(true);
        // Verify creation, template loading, and initial WPF layout without playing media or changing Windows settings.
        window.Show();
        window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>window.UpdateLayout()));
        if(!window.IsVisible)throw new InvalidOperationException("Testovací okno se neotevřelo.");
        window.Close();
        app.Shutdown(0);
        return 0;
    }
}
