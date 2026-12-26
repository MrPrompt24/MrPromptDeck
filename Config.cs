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
    public int IconPx = 32;                          // rozmiar ikon: 16 | 32 | 48 | 64
    public string SortBy = "name";                   // name | type | size | date
    public bool SortDesc;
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
    public string Labels = "hover";  // hover = nazwa po najechaniu | always = stały podpis pod ikoną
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

    public const string GitHubUrl = "https://MrPrompt24.github.io/";
    const string OldGitHubUrl = "https://github.com/MrPrompt24/";
    public const string SiteUrl = "https://mrprompt.eu/";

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
        if (EnsureBrand()) ch = true;
        if (Labels != "always") Labels = "hover";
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

    // Stałe ikony autora (GitHub i strona): zawsze są w doku, odseparowane od reszty, nie da się ich usunąć ani zmienić
    public static List<Item> BrandItems() => new()
    {
        new Item { Kind = "brand", Name = "GitHub", Path = GitHubUrl },
        new Item { Kind = "brand", Name = "Strona autora", Path = SiteUrl },
    };

    bool EnsureBrand()
    {
        bool ch = false, added = false;
        // wcześniejsza wersja kierowała ikonę GitHub na profil: przestawiamy ją na nową stronę (bez dublowania ikony)
        foreach (var o in Items.FindAll(i => i.Kind == "brand" && string.Equals(i.Path, OldGitHubUrl, StringComparison.OrdinalIgnoreCase))) { o.Path = GitHubUrl; ch = true; }
        foreach (var b in BrandItems())
        {
            var have = Items.Find(i => i.Kind == "brand" && string.Equals(i.Path, b.Path, StringComparison.OrdinalIgnoreCase));
            if (have == null)
            {
                if (!added && Items.Count > 0 && Items[^1].Kind != "sep") Items.Add(new Item { Kind = "sep" });
                Items.Add(b); added = true; ch = true;
            }
            else if (have.Name != b.Name || have.Icon != "" || have.Args != "") { have.Name = b.Name; have.Icon = ""; have.Args = ""; ch = true; }
        }
        return ch;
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

    // Lista domyślna: bez żadnych aplikacji i folderów (te dodaje użytkownik albo wczytuje z kopii).
    // Ikony GitHub i strony autora dokłada EnsureBrand() w Migrate().
    public static List<Item> Seed()
    {
        var list = new List<Item>
        {
            new Item { Kind = "desks", Name = "Pulpity" },
            new Item { Kind = "settings", Name = "Ustawienia" },
        };
        list.Add(new Item { Kind = "sep" });
        list.AddRange(BrandItems());
        return list;
    }
}
