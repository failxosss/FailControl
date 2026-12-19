using System.Windows;
namespace FailDesk;
internal static class Program
{
    [STAThread]static void Main()
    {
        using var mutex=new Mutex(true,@"Local\FailDesk",out bool created);
        if(!created){MessageBox.Show("FailDesk už běží. Pokud používáš verzi 1.0, ukonči ji nejdřív přes ikonu v oznamovací oblasti.","FailDesk");return;}
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        try{app.Run(new Studio());}finally{mutex.ReleaseMutex();}
    }
}
