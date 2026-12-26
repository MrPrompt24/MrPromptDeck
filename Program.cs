using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace MrPromptDeck;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // polecenia pomocnicze (instalator, menu Eksploratora)
        if (args.Length > 0 && args[0] == "--cleanup")       // odinstalowanie: sprzątamy wpisy w rejestrze (dane użytkownika zostają)
        {
            DockForm.RemoveAutostart(); ShellMenu.Set(false);
            return;
        }
        if (args.Length > 0 && args[0] == "--quit")          // instalator prosi o zamknięcie programu
        {
            if (Ipc.Send("QUIT"))
                for (int i = 0; i < 40; i++)
                {
                    if (!Mutex.TryOpenExisting("MrPromptDeck.Single", out var m)) break;
                    m.Dispose(); Thread.Sleep(250);
                }
            return;
        }
        var move = new List<string>();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--move") move.Add(args[i + 1]);

        using var mutex = new Mutex(true, "MrPromptDeck.Single", out bool first);
        if (!first)
        {
            // program już działa: przekazujemy mu polecenie i kończymy
            if (move.Count > 0) foreach (var p in move) Ipc.Send("MOVE|" + p);
            else Ipc.Send("SHOW");
            return;
        }
        ApplicationConfiguration.Initialize();
        Vault.CleanStaleTemp();   // po awarii mogły zostać odszyfrowane kopie: usuwamy je
        if (Mutex.TryOpenExisting("MrPromptDock.Single", out var old))
        {
            old.Dispose();
            MessageBox.Show("Działa jeszcze stary „MrPrompt Dock”. Zamknij go (ikona w zasobniku → Zamknij dok) i uruchom MrPrompt Deck ponownie.", Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        DockForm.MigrateAutostart();
        Application.Run(new DockForm(move));
    }
}
