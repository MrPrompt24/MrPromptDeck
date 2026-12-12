using System;
using System.Threading;
using System.Windows.Forms;

namespace MrPromptDock;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "MrPromptDock.Single", out bool first);
        if (!first) return;   // drugi egzemplarz: nic nie robimy, dok już działa
        ApplicationConfiguration.Initialize();
        Application.Run(new DockForm());
    }
}
