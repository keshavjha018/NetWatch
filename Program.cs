using System.Threading;
using System.Windows.Forms;

namespace NetWatch;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "NetWatch_SingleInstance_v1", out bool created);
        if (!created)
        {
            MessageBox.Show("NetWatch is already running in the system tray.",
                "NetWatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrayApp());
    }
}
