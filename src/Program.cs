using System.Drawing;
using System.Windows.Forms;
namespace FailControl;
internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var mutex=new Mutex(true,@"Local\FailControl",out bool created);
        if(!created){MessageBox.Show("FailControl již běží.");return;}
        try{Application.Run(new MainForm());}finally{mutex.ReleaseMutex();}
    }
}
