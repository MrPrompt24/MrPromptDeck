using System;
using System.Drawing;
using System.Windows.Forms;

namespace MrPromptDeck;

// Pomoc dla laika: lista tematów po lewej, instrukcja po prawej. Otwiera się z menu, Ustawień i wyszukiwarki (F1).
class HelpForm : Form
{
    // linie: "# " nagłówek, "• " punkt listy, "1. " krok, reszta to zwykły akapit; pusta linia = odstęp
    static readonly (string title, string body)[] Topics =
    {
        ("Na początek", @"# Na początek
MrPrompt Deck to pasek z ikonami (dok) przy krawędzi ekranu oraz wirtualne pulpity, czyli zwykłe foldery, w których porządkujesz swoje pliki.

# Co dostajesz
• Pasek z ikonami: jedno kliknięcie uruchamia program, folder lub stronę.
• Pulpity: osobne „biurka” na pliki, np. Dokumenty, Grafika, Klient X.
• Wyszukiwarka: znajduje plik na dowolnym pulpicie w kilka sekund.
• Sprzątanie: program sam przenosi pliki z pulpitu Windows na właściwe pulpity.

# Najważniejsze
Nic nie jest kasowane. Pliki są tylko przenoszone, a każde przeniesienie możesz cofnąć.

Chcesz zacząć? Przeciągnij dowolny program lub folder z Eksploratora na pasek, a pojawi się tam jego ikona."),

        ("Pasek z ikonami", @"# Pasek z ikonami (dok)
• Kliknij ikonę, aby uruchomić program, otworzyć folder lub stronę.
• Kliknij prawym przyciskiem ikonę, aby ją edytować, zmienić jej obrazek albo usunąć.
• Przeciągnij plik, program lub folder z Eksploratora na pasek, aby dodać nową ikonę.
• Przeciągnij ikonę w bok, aby zmienić kolejność.
• Przeciągnij ikonę wysoko ponad pasek i puść, aby ją usunąć (pokaże się napis „Puść, aby usunąć”).
• Przeciągnij samo tło paska, aby przesunąć go na inną krawędź ekranu.
• Kropka pod ikoną oznacza, że program jest włączony.

# Ikony, których nie da się usunąć
Pulpity, Ustawienia oraz dwie ikony autora (GitHub i strona MrPrompt.eu) są stałe. Stoją z prawej strony, oddzielone kreską.

# Logo na wypustce
Logo MrPrompt Deck na wypustce pośrodku paska otwiera informacje o programie.

# Gdzie jest pasek?
Jeśli go nie widać, kliknij ikonę MrPrompt Deck przy zegarze (obok godziny) i wybierz „Pokaż / ukryj dok”."),

        ("Podpisy ikon", @"# Podpisy pod ikonami
Możesz wybrać, jak pokazywać nazwy ikon:
• Tylko po najechaniu myszą: czysty, minimalistyczny pasek. Nazwa pokazuje się, gdy najedziesz na ikonę.
• Zawsze widoczne: podpis stale stoi pod ikoną (przy pasku pionowym obok niej). Pasek robi się odrobinę wyższy.

# Jak to zmienić
1. Kliknij ikonę Ustawienia (zębatka) na pasku.
2. Zakładka „Dok”, sekcja „Wygląd”, pole „Podpisy ikon”.
Szybsza droga: prawy przycisk na pasku, potem „Podpisy ikon”.

Zbyt długie nazwy są skracane wielokropkiem. Przy stałych podpisach pełna nazwa i tak pokaże się po najechaniu."),

        ("Sejfy (PIN / hasło)", @"# Sejf, czyli pulpit pod kluczem
Sejf działa jak pulpit, ale jego pliki są zaszyfrowane. W Eksploratorze Windows ani na dysku ich nie zobaczysz. Otworzysz je tylko tutaj, po podaniu PIN-u lub hasła.

• Najedź na ikonę „Pulpity” i wybierz „Nowy sejf…” (albo ikona przy zegarze → Sejfy).
• Dodawanie: przeciągnij pliki do okna sejfu albo użyj „Dodaj pliki…”. Program zapyta, czy PRZENIEŚĆ (oryginały znikną z dysku), czy SKOPIOWAĆ.
• Dwuklik otwiera plik w jego programie. Zmiany wracają do sejfu, gdy zamkniesz okno sejfu.
• „Wyciągnij…” odszyfrowuje pliki do wskazanego folderu.
• „Kopia jawna” (w oknie sejfu) robi NIEZASZYFROWANĄ kopię plików w wybranym folderze, na wypadek awarii programu lub dysku. Można włączyć kopię automatyczną przy każdym zablokowaniu. Kopia jest czytelna dla każdego, więc trzymaj ją na pendrive lub dysku, który odłączasz.\n• Sejf blokuje się sam po zamknięciu okna, po zablokowaniu Windows i po 15 minutach bezczynności.

WAŻNE: nie ma odzyskiwania. Gdy zapomnisz PIN lub hasło, plików nie da się odczytać. Krótki PIN jest łatwiejszy do złamania, więc ważne rzeczy chroń hasłem.
Aktualizacje programu nie ruszają sejfów (leżą w %APPDATA%\MrPromptDeck\Vaults)."),
        ("Pulpity", @"# Co to jest pulpit
Pulpit to zwykły folder na dysku z własnym oknem. Pliki, które do niego wrzucisz, są PRZENOSZONE (nie kopiowane), więc nie zajmują miejsca drugi raz.

# Jak z nich korzystać
• Najedź myszą na ikonę „Pulpity” na pasku. Wysunie się lista pulpitów.
• Kliknij pulpit, aby otworzyć jego okno.
• Przeciągnij pliki na wybrany pulpit z tej listy, a trafią do niego.
• Przytrzymaj Ctrl przy upuszczaniu, aby zamiast przenosić dodać tylko odnośnik (plik zostaje na swoim miejscu).
• W Ustawieniach, zakładka „Pulpity”, dodasz, zmienisz nazwę lub usuniesz pulpit.

# Cofanie
Przeniesiony plik cofniesz w oknie pulpitu. Usunięcie pulpitu nigdy nie kasuje plików.

# Środowisko pracy
Do pulpitu możesz przypiąć listę programów, folderów i stron, które otwierają się jednym kliknięciem (przycisk „▶ Uruchom środowisko”). Ustawisz to w zakładce „Pulpity”, przycisk „Środowisko pracy…”."),

        ("Wyszukiwarka", @"# Jak szukać
1. Naciśnij Ctrl + Alt + F (działa wszędzie), albo wybierz „Szukaj na pulpitach…” z menu ikony przy zegarze.
2. Wpisz kawałek nazwy, np. „umowa” albo „faktura 2026”.
3. Wyniki pojawiają się same. Możesz też kliknąć „Szukaj” albo nacisnąć Enter.
4. Kliknij dwukrotnie wynik albo przycisk „Otwórz”.

# Przydatne
• Wielkość liter i polskie znaki nie mają znaczenia („zdjecia” znajdzie „Zdjęcia”).
• Kilka słów: w nazwie muszą być wszystkie naraz.
• Przycisk „Pokaż w Eksploratorze” otwiera folder z zaznaczonym plikiem.
• Strzałka w dół przenosi z pola do listy wyników, Esc zamyka okno.

# Czego nie robi
Szuka w nazwach plików, folderów i odnośników, nie w ich zawartości. Przeszukuje tylko Twoje pulpity MrPrompt Deck, nie cały dysk."),

        ("Sprzątanie pulpitu", @"# Posprzątaj pulpit Windows
Jeśli pulpit Windows jest zawalony plikami, program przeniesie je na właściwe pulpity według reguł (np. PDF-y do „Dokumentów”).

# Jednorazowo
Ustawienia, zakładka „Automatyka”, przycisk „Posprzątaj teraz”. Zobaczysz, ile elementów zostanie przeniesionych, i zatwierdzisz to.

# Automatycznie
Zaznacz „Automatycznie sprzątaj pulpit Windows”. Program sam przenosi pliki, które leżą na pulpicie dłużej niż ustawiona liczba minut. Nie rusza plików, które się jeszcze pobierają ani są otwarte w innym programie.

# Reguły
Reguła mówi: pliki o tych rozszerzeniach (np. pdf, docx) idą na ten pulpit. Przycisk „Gotowe reguły” dodaje typowy zestaw: Dokumenty, Grafika, Archiwa, Instalatory.

# Bezpieczeństwo
Pliki nigdy nie są kasowane. Każde przeniesienie da się cofnąć w oknie pulpitu."),

        ("Kopia zapasowa", @"# Kopia ustawień
Ustawienia, zakładka „Kopia”:
• Eksportuj kopię: zapisuje plik .mrdeck z Twoim paskiem, pulpitami, regułami i dziennikiem cofania.
• Importuj kopię: wczytuje taki plik (np. na nowym komputerze). Program najpierw sam zapisze obecny stan, więc można wrócić.

Same pliki z pulpitów nie wchodzą do kopii: leżą w swoich folderach na dysku. Kopię robi też sam program, raz dziennie (zostaje 7 ostatnich).

# Aktualizacja programu
Nowy instalator nie rusza Twoich ustawień, pulpitów ani plików. Wystarczy go uruchomić nad starą wersją."),

        ("Częste pytania", @"# Pasek zniknął
Kliknij ikonę MrPrompt Deck obok zegara i wybierz „Pokaż / ukryj dok”.

# Pliki zniknęły z pulpitu Windows
Zostały przeniesione na pulpit wirtualny (albo zadziałało sprzątanie). Znajdziesz je wyszukiwarką (Ctrl + Alt + F). Cofniesz to w oknie pulpitu.

# Chcę mieć inne ikony na pasku
Przeciągnij program lub folder na pasek. Nie podoba się ikona? Prawy przycisk, potem „Zmień ikonę…”.

# Pasek zasłania mi okna
Wyłącz „Zawsze na wierzchu” w Ustawieniach (zakładka „Dok”) albo przesuń pasek na inną krawędź.

# Jak odinstalować
„Aplikacje i funkcje” w Windows. Twoje ustawienia i pliki z pulpitów zostają na dysku.

# Gdzie szukać więcej
Ikona GitHub na pasku prowadzi do innych projektów autora, a ikona z globusem do strony MrPrompt.eu."),
    };

    readonly ListBox topics = new() { BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 38 };
    readonly RichTextBox body = new() { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Theme.Fg, DetectUrls = false, TabStop = false };

    public HelpForm(int topic = 0)
    {
        Text = "Pomoc – " + Brand.Product;
        Icon = Brand.AppIcon();
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Bg; ForeColor = Theme.Fg;
        FormBorderStyle = FormBorderStyle.Sizable; ShowInTaskbar = true; TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(880, 600); MinimumSize = new Size(640, 420);
        KeyPreview = true;

        var side = new Panel { Dock = DockStyle.Left, Width = 220, BackColor = Theme.Panel, Padding = new Padding(10, 14, 10, 10) };
        topics.Dock = DockStyle.Fill; topics.BackColor = Theme.Panel; topics.ForeColor = Theme.Fg;
        foreach (var t in Topics) topics.Items.Add(t.title);
        topics.DrawItem += DrawTopic;
        topics.SelectedIndexChanged += (_, _) => Render();
        side.Controls.Add(topics);
        var title = new Label { Text = "Pomoc", Dock = DockStyle.Top, Height = 44, Font = new Font("Segoe UI Semibold", 17f), ForeColor = Theme.Fg, BackColor = Theme.Panel, Padding = new Padding(8, 4, 0, 0) };
        side.Controls.Add(title);

        var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(34, 28, 28, 18) };
        body.Dock = DockStyle.Fill;
        wrap.Controls.Add(body);

        Controls.Add(wrap); Controls.Add(side);
        topics.SelectedIndex = Math.Max(0, Math.Min(Topics.Length - 1, topic));
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; } };
    }

    public void ShowTopic(int i) { topics.SelectedIndex = Math.Max(0, Math.Min(Topics.Length - 1, i)); Activate(); }

    void DrawTopic(object s, DrawItemEventArgs e)
    {
        var g = e.Graphics;
        g.FillRectangle(new SolidBrush(Theme.Panel), e.Bounds);
        if (e.Index < 0) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var r = new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 3, e.Bounds.Width - 4, e.Bounds.Height - 6);
        bool sel = (e.State & DrawItemState.Selected) != 0;
        if (sel) { using var p = Icons.Round(r, 9); using var br = new SolidBrush(Theme.Accent); g.FillPath(br, p); }
        using var f = new Font("Segoe UI", 10.5f, sel ? FontStyle.Bold : FontStyle.Regular);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var tb = new SolidBrush(sel ? Color.White : Theme.Fg);
        g.DrawString(Topics[e.Index].title, f, tb, new RectangleF(r.X + 12, r.Y, r.Width - 12, r.Height), sf);
    }

    void Render()
    {
        int i = topics.SelectedIndex; if (i < 0) return;
        body.SuspendLayout();
        body.Clear();
        var lines = Topics[i].body.Replace("\r\n", "\n").Split('\n');
        var heading = new Font("Segoe UI Semibold", 16f);
        var sub = new Font("Segoe UI Semibold", 12.5f);
        var normal = new Font("Segoe UI", 11f);
        bool first = true;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) { Add("\n", normal, Theme.Fg, 0, 0, 2); continue; }
            if (line.StartsWith("# "))
            {
                Add((first ? "" : "\n") + line.Substring(2) + "\n", first ? heading : sub, first ? Color.White : Color.FromArgb(150, 160, 255), 0, 0, 4);
                first = false;
            }
            else if (line.StartsWith("• ")) Add("•  " + line.Substring(2) + "\n", normal, Theme.Fg, 14, 34, 3);
            else if (line.Length > 2 && char.IsDigit(line[0]) && line[1] == '.') Add(line + "\n", normal, Theme.Fg, 14, 34, 3);
            else Add(line + "\n", normal, Theme.Fg, 0, 0, 3);
            first = false;
        }
        body.Select(0, 0);
        body.ResumeLayout();
    }

    void Add(string text, Font f, Color c, int indent, int hanging, int after)
    {
        int start = body.TextLength;
        body.AppendText(text);
        body.Select(start, text.Length);
        body.SelectionFont = f; body.SelectionColor = c;
        body.SelectionIndent = indent;
        body.SelectionHangingIndent = hanging > 0 ? 20 : 0;
        body.SelectionLength = 0;
    }
}
