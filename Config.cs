using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MrPromptDeck;

public class Item
{
    public string Kind = "app";      // app | file | folder | url | sep
    public string Name = "";
    public string Path = "";
    public string Args = "";
    public string Folder = "";       // folder projektu (menu: "Otwórz folder projektu")
    public string Icon = "";         // własny plik ikony (png/ico/jpg)
    public string Color = "";        // kolor ikony folderu, np. #e0a030

    // stan w czasie działania (nie zapisujemy)
    [JsonIgnore] public float Scale = 1f;
    [JsonIgnore] public Bitmap Img;
    [JsonIgnore] public bool Running;
    [JsonIgnore] public DateTime BounceStart = DateTime.MinValue;
    [JsonIgnore] public float U0, U1, Base;   // położenie na osi docka (okno), dolna krawędź ikony od brzegu
    [JsonIgnore] public float Size;

    [JsonIgnore] public bool IsSep => Kind == "sep";
}

public class LinkRef
{
    public string Path = "";
    public string Name = "";
    public long Size = -1;     // rozmiar pliku w chwili dodania (do odszukania po przeniesieniu), -1 dla folderu
    public bool IsDir;
}

public class LaunchRef
{
    public string Name = "";
    public string Path = "";     // plik, program, folder lub adres http(s)
    public string Args = "";
}

// Reguła automatycznego sprzątania: pliki o podanych rozszerzeniach trafiają na wskazany pulpit.
public class CleanRule
{
    public string Exts = "";     // np. "pdf, docx, xlsx"
    public string DeskId = "";
}

public class Desk
{
    public string Id = Guid.NewGuid().ToString("N");
    public string Name = "";
    public string Folder = "";                       // prawdziwy folder na dysku: tu leżą pliki pulpitu
    public List<LinkRef> Links = new();              // odnośniki do plików, które zostają na swoim miejscu
    public int X = int.MinValue, Y, W = 960, H = 640;
    public bool Max;
    public string View = "icons";                    // icons | details
    public List<LaunchRef> Launch = new();           // "środowisko pracy": co otworzyć jednym kliknięciem
    public bool LaunchOpenDesk = true;               // czy przy uruchomieniu środowiska otworzyć też okno pulpitu
}

public class Config
{
    public string Edge = "bottom";   // bottom | top | left | right
    public int Offset = 0;           // przesunięcie wzdłuż krawędzi względem środka (px)
    public string ScreenName = "";
    public int IconSize = 56;
    public bool Zoom = true;
    public bool Topmost = true;
    public List<Item> Items = new();
    public string DesksRoot = "";
    public bool DesksInit;
    public List<Desk> Desks = new();

    // automatyczne sprzątanie pulpitu Windows
    public bool AutoClean;
    public int AutoMinAgeMin = 15;                   // plik musi leżeć na pulpicie co najmniej tyle minut
    public bool AutoShortcuts;                       // czy ruszać skróty (.lnk, .url)
    public string AutoDefaultDeskId = "";            // dokąd trafia reszta (puste = zostaje na pulpicie Windows)
    public List<CleanRule> Rules = new();
    // skróty i integracje
    public bool SearchHotkey = true;                 // Ctrl+Alt+F: wyszukiwarka po pulpitach
    public bool ExplorerMenu;                        // „Przenieś na pulpit MrPrompt Deck” w menu Eksploratora

    internal static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = true };

    public static string Dir
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("MRPROMPT_DECK_DATA");
            if (string.IsNullOrWhiteSpace(env)) env = Environment.GetEnvironmentVariable("MRPROMPT_DOCK_DATA");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MrPromptDeck");
        }
    }
    static string FilePath => System.IO.Path.Combine(Dir, "dock.json");

    public const string PanelUrl = "http://centrumwymiany.localhost:8080/index.php";

    // porządki w zapisanej liście: stary skrót do start-panel.bat -> adres panelu; ikona Ustawień zawsze jest
    void Migrate()
    {
        bool ch = false;
        foreach (var it in Items)
            if (it.Path != null && it.Path.EndsWith("start-panel.bat", StringComparison.OrdinalIgnoreCase))
            { it.Kind = "url"; it.Path = PanelUrl; it.Name = "Panel Centrum wymiany"; it.Args = ""; ch = true; }
        if (!Items.Exists(i => i.Kind == "settings"))
        {
            if (Items.Count > 0 && Items[^1].Kind != "sep") Items.Add(new Item { Kind = "sep" });
            Items.Add(new Item { Kind = "settings", Name = "Ustawienia" });
            ch = true;
        }
        if (!Items.Exists(i => i.Kind == "desks"))
        {
            int at = Items.FindIndex(i => i.Kind == "settings");
            Items.Insert(at < 0 ? Items.Count : at, new Item { Kind = "desks", Name = "Pulpity" });
            ch = true;
        }
        foreach (var it in Items) if (it.Kind == "settings" && it.Name == "Ustawienia docka") { it.Name = "Ustawienia"; ch = true; }
        if (string.IsNullOrWhiteSpace(DesksRoot))
        {
            DesksRoot = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pulpity");
            ch = true;
        }
        if (!DesksInit)
        {
            DesksInit = true;
            if (Desks.Count == 0) Desks.Add(new Desk { Name = "Pulpit 1", Folder = System.IO.Path.Combine(DesksRoot, "Pulpit 1") });
            ch = true;
        }
        if (ch) Save();
    }

    public static Config Load()
    {
        try
        {
            if (!File.Exists(FilePath) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MRPROMPT_DECK_DATA")))
            {
                // pierwszy start po zmianie nazwy z MrPrompt Dock: przenosimy dotychczasowe ustawienia (stary plik zostaje)
                var old = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MrPromptDock", "dock.json");
                if (File.Exists(old)) { Directory.CreateDirectory(Dir); File.Copy(old, FilePath, false); }
            }
            if (File.Exists(FilePath))
            {
                var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Opt);
                if (c != null && c.Items != null) { c.Migrate(); return c; }
            }
        }
        catch { /* uszkodzony plik: zaczynamy od domyślnych */ }
        var d = new Config();
        d.Items = Seed();
        d.Migrate();
        d.Save();
        return d;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opt));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }

    public static List<Item> Seed()
    {
        var progs = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        var list = new List<Item>();
        void App(string name, string rel, string folder)
        {
            var p = System.IO.Path.Combine(progs, rel);
            if (File.Exists(p)) list.Add(new Item { Kind = "app", Name = name, Path = p, Folder = Directory.Exists(folder) ? folder : "" });
        }
        App("MrPrompt Flow Studio", @"MrPrompt Flow Studio\MrPromptFlowStudio.exe", @"C:\MrPromptFlow");
        App("MrPrompt Flow Business Studio", @"MrPromptFlowBusinessStudio\MrPromptFlowBusinessStudio.exe", @"C:\MrPromptFlowBusiness");
        App("MrPrompt CMS Pro", @"MrPromptCmsPro\MrPromptCmsPro.exe", @"C:\MrPromptCMS_P");
        App("MrPrompt CMS Lite", @"MrPromptCmsLite\MrPromptCmsLite.exe", @"C:\MrPromptCMS_L");
        App("MrBookly Studio", @"MrBooklyStudio\MrBooklyStudio.exe", @"C:\MrBookly");
        App("MrPrompt Notatnik", @"MrPrompt Notatnik\MrPromptNotatnik.exe", "");
        if (list.Count > 0) list.Add(new Item { Kind = "sep" });
        void Dir(string name, string path, string color)
        {
            if (Directory.Exists(path)) list.Add(new Item { Kind = "folder", Name = name, Path = path, Color = color });
        }
        Dir("Folder: Flow Studio", @"C:\MrPromptFlow", "#e0a030");
        Dir("Folder: Flow Business", @"C:\MrPromptFlowBusiness", "#d9822b");
        Dir("Folder: CMS Pro", @"C:\MrPromptCMS_P", "#4aa3df");
        Dir("Folder: CMS Lite", @"C:\MrPromptCMS_L", "#5bc0a0");
        Dir("Folder: MrBookly", @"C:\MrBookly", "#b06ad8");
        if (Directory.Exists(@"C:\MrPromptCentrumWymiany"))
        {
            list.Add(new Item { Kind = "sep" });
            Dir("Folder: Centrum wymiany", @"C:\MrPromptCentrumWymiany", "#4caf7a");
            list.Add(new Item { Kind = "url", Name = "Panel Centrum wymiany", Path = PanelUrl });
        }
        list.Add(new Item { Kind = "sep" });
        list.Add(new Item { Kind = "desks", Name = "Pulpity" });
        list.Add(new Item { Kind = "settings", Name = "Ustawienia" });
        return list;
    }
}
