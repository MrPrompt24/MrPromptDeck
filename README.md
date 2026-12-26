<div align="center">

# MrPrompt Deck

**Centrum Otwartych Innowacji**

Dok w stylu macOS dla Windows oraz wirtualne pulpity do sprzątania prawdziwego pulpitu: ikony aplikacji i folderów pod ręką, a pliki z pulpitu Windows trafiają na nazwane pulpity bez kopiowania.
<br>A macOS-style dock for Windows plus virtual desktops that clean up your real desktop: apps and project folders at hand, files moved (never copied) onto named desktops.

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
![Version 2.4.0](https://img.shields.io/badge/version-2.4.0-6366f1)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Platform: Windows](https://img.shields.io/badge/platform-Windows-0078D6)

**[Polski](#-polski) | [English](#-english)**

</div>

---

## 🇵🇱 Polski

### Spis treści
- [O projekcie](#o-projekcie)
- [Funkcje](#funkcje)
- [Stack technologiczny](#stack-technologiczny)
- [Wymagania](#wymagania)
- [Instalacja](#instalacja)
- [Uruchomienie](#uruchomienie)
- [Konfiguracja](#konfiguracja)
- [Użycie](#użycie)
- [Struktura projektu](#struktura-projektu)
- [Testy](#testy)
- [Współtworzenie](#współtworzenie)
- [Licencja](#licencja)
- [Kontakt](#kontakt)

### O projekcie
MrPrompt Deck to mała, samodzielna aplikacja Windows działająca jak launcher: półprzezroczysty pasek z ikonami, które uruchamiają zainstalowane programy i otwierają foldery projektów. Powstała dla osób, które mają kilka projektów w różnych miejscach na dysku i kilka zainstalowanych z nich aplikacji, a chcą mieć do wszystkiego jedno okienko niezależne od serwerów i przeglądarki.

### Funkcje
- **Wirtualne pulpity**: dowolna liczba nazwanych pulpitów (Ustawienia → Pulpity). Najedź myszą na ikonę „Pulpity” w doku, a wysunie się lista; kliknięcie otwiera okno pulpitu (zmienny rozmiar, maksymalizacja, pełny ekran F11).
- **Bez klonowania plików**: pulpit to zwykły folder (`%USERPROFILE%\Pulpity\<nazwa>`), a przeciągnięte pliki i foldery są *przenoszone*. Na tym samym dysku to zmiana miejsca bez kopiowania danych. Między dyskami: kopia, weryfikacja rozmiaru i SHA-256, dopiero potem usunięcie oryginału.
- **Bezpieczeństwo plików**: nigdy nie nadpisuje (przy kolizji dopisuje numer), dziennik przenosin z przyciskiem „Cofnij” i „Przywróć na pierwotne miejsce”, usuwanie tylko do Kosza, foldery systemowe i dyski są chronione, usunięcie pulpitu nie kasuje plików.
- **Odnośniki**: Ctrl + przeciągnięcie dodaje odnośnik zamiast przenosić; plik zostaje na miejscu. Brakujący plik można odszukać po nazwie i rozmiarze.
- **Sprzątanie pulpitu Windows**: jedno okno, w którym wybierasz elementy i docelowy pulpit.
- **Automatyczne sprzątanie** (Ustawienia → Automatyka): reguły „rozszerzenie → pulpit” (np. `pdf, docx` → Dokumenty). Program przenosi pliki dopiero po zadanym czasie leżenia na pulpicie, pomija otwarte i pobierane pliki, wszystko trafia do dziennika i można to cofnąć. Są gotowe zestawy reguł.
- **Podpisy ikon**: nazwa po najechaniu albo stale widoczna pod ikoną (Ustawienia → Dok → Wygląd). Logo na wypustce pośrodku krawędzi paska, stałe ikony GitHub i strony autora, okno **Pomocy** z instrukcją dla początkujących.
- **Wyszukiwarka po pulpitach** (Ctrl + Alt + F): szuka po nazwach plików, folderów i odnośników na wszystkich pulpitach, także bez polskich znaków.
- **Sejfy (od 2.3.0)**: pulpity zabezpieczone PIN-em lub hasłem. Pliki są szyfrowane (AES-256-GCM, klucz z PBKDF2, wykrywanie uszkodzeń) i leżą w `%APPDATA%\MrPromptDeck\Vaults` pod losowymi nazwami, więc nie widać ich w Eksploratorze ani na dysku. Otwierasz je tylko w programie po podaniu PIN-u/hasła. Dane sejfów leżą poza instalacją, więc aktualizacja ich nie rusza.
  - Tworzenie: ikona „Pulpity” → „Nowy sejf…” albo menu ikony przy zegarze → „Sejfy”.
  - Dodawanie plików i folderów przez przeciągnięcie lub przyciski; do wyboru PRZENIEŚ (oryginały znikają z dysku) albo SKOPIUJ.
  - Dwuklik otwiera plik w jego programie, zmiany wracają do sejfu przy blokowaniu. „Wyciągnij…” odszyfrowuje pliki do wybranego folderu.
  - Podfoldery, zmiana nazwy, usuwanie, zmiana PIN-u/hasła bez ponownego szyfrowania, usuwanie całego sejfu.
  - Automatyczne blokowanie: zamknięcie okna, zamknięcie programu, blokada Windows, 15 minut bezczynności. Odszyfrowane kopie tymczasowe są czyszczone (także po awarii, przy starcie).
  - Ochrona przed zgadywaniem: coraz dłuższa przerwa po błędnych próbach. **Nie ma odzyskiwania**: zapomniany PIN/hasło oznacza utratę plików. Krótki PIN jest słabszy niż hasło.
- **Jawna kopia sejfu (od 2.4.0)**: przycisk „Kopia jawna” zapisuje NIEZASZYFROWANE pliki do wybranego folderu (na wypadek awarii programu lub dysku). Kopia ręczna albo automatyczna przy każdym zablokowaniu; kolejne kopie dopisują tylko zmiany i niczego nie kasują. Kopia jest czytelna dla każdego, więc trzymaj ją na pendrive lub dysku, który odłączasz.
- **Widok i sortowanie (od 2.3.1)**: w menu prawego przycisku pulpitów i sejfów: rozmiar ikon (małe, średnie, duże, bardzo duże, lista ze szczegółami) oraz sortowanie (nazwa, typ, rozmiar, data; rosnąco/malejąco). Ustawienia pamiętane osobno dla każdego pulpitu i sejfu.
- **Szybkie wrzucanie**: przeciągnij pliki na ikonę „Pulpity” w doku i upuść na wybrany pulpit z listy. Opcjonalnie pozycja „Przenieś na pulpit MrPrompt Deck…” w menu Eksploratora.
- **Środowisko pracy pulpitu**: lista programów, folderów, plików i stron www uruchamiana jednym kliknięciem (▶ przy pulpicie w doku lub w jego oknie).
- **Kopia zapasowa** (Ustawienia → Kopia): eksport i import ustawień, pulpitów, reguł i dziennika do pliku `.mrdeck`; dzienna kopia automatyczna i kopia przed każdym importem.
- Ikony pobierane z plików `.exe` (do 256 px), własne rysowane ikony folderów w wybranych kolorach, adresów www i ustawień.
- Powiększanie ikon po najechaniu myszą (efekt „fali”), podpis nad ikoną, animacja „podskoku” po uruchomieniu.
- Kliknięcie uruchamia program, a jeśli już działa, wyciąga jego okno na wierzch. Kropka pod ikoną pokazuje uruchomione programy.
- Zmiana kolejności przeciąganiem, usuwanie przez wyciągnięcie ikony poza dok, dodawanie przez upuszczenie pliku, programu lub folderu z Eksploratora.
- Pozycja na dole, górze, lewej lub prawej krawędzi, wybór monitora, przesunięcie wzdłuż krawędzi, przeciąganie całego docka myszą.
- Okno Ustawień (ikona koła zębatego): zakładki Dok (pozycja, „zawsze na wierzchu”, rozmiar ikon, powiększanie, autostart), Pulpity, Automatyka, Kopia i O programie (twórca, hasło, licencja MIT).
- Menu prawego przycisku: otwórz folder projektu, pokaż plik w Eksploratorze, edycja pozycji, własna ikona.
- Ikona w zasobniku systemowym (ukryj / pokaż / zamknij) i ochrona przed uruchomieniem drugiej kopii.

### Stack technologiczny
- C# na .NET 10 (`net10.0-windows`), Windows Forms
- Okno z przezroczystością per piksel (`UpdateLayeredWindow`, GDI+)
- Konfiguracja w JSON (`System.Text.Json`)

### Wymagania
- Windows 10 lub nowszy (x64)
- Instalator `MrPromptDeck-Setup-<wersja>.exe` zawiera środowisko .NET, więc nic więcej nie trzeba. Sam plik z `build.bat` wymaga [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) do budowania ze źródeł

### Instalacja
```bash
git clone https://github.com/MrPrompt24/MrPromptDeck.git
cd MrPromptDeck
```

Budowanie jednego pliku `.exe`:
```bash
build.bat
```
Skrypt wykonuje `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`. Wynik: `dist\MrPromptDeck.exe`.

Instalator (wymaga [Inno Setup 6](https://jrsoftware.org/isinfo.php)):
```powershell
powershell -ExecutionPolicy Bypass -File build-installer.ps1
```
Wynik: `dist\MrPromptDeck-Setup-<wersja>.exe` (strona z licencją MIT, aktualizacja nad poprzednią wersją, odinstalowanie). Instalator nigdy nie usuwa ani nie zmienia ustawień (`%APPDATA%\MrPromptDeck`) ani folderów pulpitów.

### Uruchomienie
Uruchom `dist\MrPromptDeck.exe` (dwuklik). Przy pierwszym starcie dok jest prawie pusty: ma tylko ikony Pulpity i Ustawienia oraz stałe ikony autora (GitHub i strona). Własne aplikacje i foldery dodajesz sam (przeciągnij je na pasek) albo wczytujesz z kopii zapasowej (Ustawienia → Kopia).

### Konfiguracja
- Plik ustawień: `%APPDATA%\MrPromptDeck\dock.json` (edytujesz go ręcznie lub przez Ustawienia i menu). Obok leży `journal.json` z dziennikiem przenosin. Ustawienia z wcześniejszej wersji (`%APPDATA%\MrPromptDock`) są przejmowane przy pierwszym starcie.
- Zmienna środowiskowa `MRPROMPT_DECK_DATA` przekierowuje folder danych (przydatne do testów).
- Każda pozycja ma pola: `Kind` (`app`, `file`, `folder`, `url`, `sep`, `settings`, `desks`), `Name`, `Path`, `Args`, `Folder` (folder projektu), `Icon` (własna ikona), `Color` (kolor folderu).
- Adres panelu Centrum wymiany jest wpisany na stałe w `Config.cs` (`PanelUrl`); zmień go tam albo edytując pozycję w doku.

### Użycie
| Akcja | Efekt |
|---|---|
| Klik w ikonę | uruchomienie lub przełączenie na okno programu |
| Przeciągnięcie ikony | zmiana kolejności |
| Wyciągnięcie ikony daleko poza dok | usunięcie z docka |
| Upuszczenie pliku/folderu na dok | dodanie pozycji |
| Przeciągnięcie tła docka | zmiana pozycji i krawędzi |
| Najechanie na ikonę „Pulpity” | lista pulpitów, klik otwiera okno |
| Przeciągnięcie plików do okna pulpitu | przeniesienie na pulpit (Ctrl: odnośnik) |
| Przeciągnięcie plików na ikonę „Pulpity” | lista pulpitów, upuszczenie na wybrany |
| ▶ przy pulpicie na liście | uruchomienie środowiska pracy pulpitu |
| Ctrl + Alt + F | wyszukiwarka po wszystkich pulpitach |
| Prawy przycisk | menu pozycji lub docka |

### Struktura projektu
```
MrPromptDeck.csproj   projekt .NET 10 (WinExe)
Program.cs            punkt wejścia, blokada drugiej kopii
DockForm.cs           okno docka: układ, rysowanie, mysz, menu
Config.cs             model ustawień, zapis/odczyt JSON, lista domyślna
Icons.cs              pobieranie i rysowanie ikon
Vault.cs / VaultUi.cs sejfy: szyfrowanie i okna
SettingsForm.cs       okno Ustawień (Dok, Pulpity, O programie)
Desks.cs              pulpity: host, dziennik przenosin, cofanie
DeskWindow.cs         okno pojedynczego pulpitu
DeskUi.cs             wysuwane menu pulpitów, sprzątanie pulpitu Windows
FileMover.cs          bezpieczne przenoszenie plików (weryfikacja, ochrona)
Features.cs           kopia zapasowa, automatyczne sprzątanie, środowiska, IPC, menu Eksploratora
FeaturesUi.cs         wyszukiwarka, wybór pulpitu, reguły, edycja środowiska
Theme.cs              marka, ciemny motyw, drobne okna
installer/            skrypt Inno Setup i grafiki instalatora
build-installer.ps1   testy + publikacja + instalator w dist\
tests/SelfTest        test bezpieczeństwa przenoszenia plików
EditForm.cs           edycja i dodawanie pozycji
Native.cs             wywołania WinAPI
make-icon.ps1         generator ikony aplikacji
build.bat             publikacja do dist\
```

### Testy
Logikę przenoszenia plików sprawdza `dotnet run --project tests/SelfTest` (ten sam dysk, kolizje nazw, ochrona folderów, plik zajęty, kopia z weryfikacją). Interfejs był sprawdzany ręcznie. Nie ma CI.

### Współtworzenie
Zgłoszenia i propozycje są mile widziane: otwórz issue lub pull request. Zmiany w kodzie buduj przez `build.bat` i sprawdź ręcznie przed zgłoszeniem.

### Licencja
Ten projekt jest objęty licencją MIT — zobacz plik [LICENSE](LICENSE).

### Kontakt
Autor: MrPrompt ([MrPrompt24](https://github.com/MrPrompt24)), strona: [mrprompt.eu](https://mrprompt.eu/). Błędy i pomysły zgłaszaj w [Issues](https://github.com/MrPrompt24/MrPromptDeck/issues). MrPrompt Deck — Centrum Otwartych Innowacji.

---

## 🇬🇧 English

### Table of Contents
- [About](#about)
- [Features](#features)
- [Tech Stack](#tech-stack)
- [Requirements](#requirements)
- [Installation](#installation)
- [Running the App](#running-the-app)
- [Configuration](#configuration)
- [Usage](#usage)
- [Project Structure](#project-structure)
- [Tests](#tests)
- [Contributing](#contributing)
- [License](#license)
- [Contact](#contact)

### About
MrPrompt Deck is a small standalone Windows app that works as a launcher: a translucent bar of icons that start installed programs and open project folders. It is meant for people who keep several projects in different places and have several apps installed from them, and want one small window for everything that needs no server and no browser.

### Features
- **Virtual desktops**: any number of named desktops (Settings → Pulpity). Hover the "Pulpity" icon in the dock to pop up the list; click to open a desktop window (resizable, maximize, full screen with F11).
- **No cloned files**: a desktop is a plain folder (`%USERPROFILE%\Pulpity\<name>`) and dropped files and folders are *moved*. On the same drive this is a rename with no data copied. Across drives: copy, verify size and SHA-256, and only then delete the original.
- **File safety**: never overwrites (adds a number on name clashes), a move journal with "Undo" and "Restore to original place", delete goes to the Recycle Bin only, system folders and drive roots are protected, removing a desktop never deletes files.
- **Links**: Ctrl + drag adds a link instead of moving; the file stays where it is. A missing file can be found again by name and size.
- **Clean up the Windows desktop**: one dialog to pick items and the target desktop.
- **Automatic cleanup** (Settings → Automatyka): "extension → desktop" rules (e.g. `pdf, docx` → Documents). Files are moved only after they have sat on the desktop for a set time, open and downloading files are skipped, everything is journaled and can be undone. Ready-made rule sets are included.
- **Icon labels**: name on hover or always visible under the icon (Settings → Dock → Appearance). Logo tab at the bar's screen-side edge, fixed GitHub and website icons, and a **Help** window with a beginner's guide.
- **Search across desktops** (Ctrl + Alt + F): finds file, folder and link names on all desktops, accent-insensitive.
- **Safes (since 2.3.0)**: desktops protected by a PIN or password. Files are encrypted (AES-256-GCM, PBKDF2-derived key, tamper detection) and stored in `%APPDATA%\MrPromptDeck\Vaults` under random names, so they are invisible in Explorer and on disk. They open only inside the app after entering the PIN/password. Safe data lives outside the install folder, so updates never touch it.
  - Create: "Pulpity" icon → "Nowy sejf…", or tray menu → "Sejfy".
  - Add files and folders by drag and drop or buttons; choose MOVE (originals are removed from disk) or COPY.
  - Double-click opens a file in its program; changes are written back when the safe locks. "Wyciągnij…" decrypts files to a folder you choose.
  - Subfolders, rename, delete, change PIN/password without re-encrypting, delete the whole safe.
  - Auto-lock: closing the window, closing the app, Windows lock, 15 minutes idle. Temporary decrypted copies are wiped (also after a crash, at next start).
  - Guess protection: growing delay after wrong attempts. **No recovery**: a forgotten PIN/password means the files are lost. A short PIN is weaker than a password.
- **Plain backup of a safe (since 2.4.0)**: the "Kopia jawna" button writes UNENCRYPTED files to a folder you choose (protection against app or disk failure). Manual, or automatic on every lock; later backups add only changes and never delete anything. The backup is readable by anyone, so keep it on a drive you unplug.
- **View and sorting (since 2.3.1)**: right-click menu in desktops and safes: icon size (small, medium, large, extra large, details list) and sorting (name, type, size, date; ascending/descending). Remembered per desktop and safe.
- **Quick drop**: drag files onto the "Pulpity" dock icon and drop them on a desktop in the pop-up list. Optional "Przenieś na pulpit MrPrompt Deck…" entry in the Explorer context menu.
- **Desktop workspace**: a list of programs, folders, files and web pages launched with one click (▶ next to a desktop in the dock or in its window).
- **Backup** (Settings → Kopia): export and import of settings, desktops, rules and the journal as a `.mrdeck` file; a daily automatic backup and one before every import.
- Icons extracted from `.exe` files (up to 256 px), custom-drawn icons for folders (in chosen colors), web addresses and settings.
- Magnification on hover, a label above the icon, a bounce animation on launch.
- Click launches a program, or brings its window to the front if it is already running. A dot under the icon marks running programs.
- Reorder by dragging, remove by dragging an icon far off the dock, add by dropping a file, program or folder from Explorer.
- Dock at the bottom, top, left or right edge, monitor selection, offset along the edge, drag the whole dock by its background.
- Settings window (gear icon): tabs Dok (position, "always on top", icon size, magnification, autostart), Pulpity, Automatyka, Kopia and About (author, slogan, MIT license).
- Context menu: open project folder, show file in Explorer, edit entry, custom icon.
- System tray icon (hide / show / exit) and single-instance protection.

### Tech Stack
- C# on .NET 10 (`net10.0-windows`), Windows Forms
- Per-pixel transparent window (`UpdateLayeredWindow`, GDI+)
- JSON configuration (`System.Text.Json`)

### Requirements
- Windows 10 or newer (x64)
- The `MrPromptDeck-Setup-<version>.exe` installer bundles .NET, nothing else is needed. The bare file from `build.bat` needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source

### Installation
```bash
git clone https://github.com/MrPrompt24/MrPromptDeck.git
cd MrPromptDeck
```

Build a single `.exe`:
```bash
build.bat
```
The script runs `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`. Output: `dist\MrPromptDeck.exe`.

Installer (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php)):
```powershell
powershell -ExecutionPolicy Bypass -File build-installer.ps1
```
Output: `dist\MrPromptDeck-Setup-<version>.exe` (MIT license page, in-place upgrade, uninstaller). The installer never deletes or changes your settings (`%APPDATA%\MrPromptDeck`) or desk folders.

### Running the App
Run `dist\MrPromptDeck.exe`. On first start the dock is almost empty: only Desks and Settings plus the fixed author icons (GitHub and website). You add your own apps and folders (drag them onto the bar) or restore them from a backup (Settings → Backup).

### Configuration
- Settings file: `%APPDATA%\MrPromptDeck\dock.json` (edit by hand or through Settings and the menus). `journal.json` next to it holds the move journal. Settings from the earlier version (`%APPDATA%\MrPromptDock`) are imported on first start.
- The `MRPROMPT_DECK_DATA` environment variable redirects the data folder (useful for testing).
- Each entry has: `Kind` (`app`, `file`, `folder`, `url`, `sep`, `settings`, `desks`), `Name`, `Path`, `Args`, `Folder` (project folder), `Icon` (custom icon), `Color` (folder color).
- The Centrum wymiany panel address is hard-coded in `Config.cs` (`PanelUrl`); change it there or by editing the entry in the dock.

### Usage
| Action | Effect |
|---|---|
| Click an icon | launch or switch to the program's window |
| Drag an icon | reorder |
| Drag an icon far off the dock | remove from the dock |
| Drop a file/folder on the dock | add an entry |
| Drag the dock background | change position and edge |
| Hover the "Pulpity" icon | desktop list, click opens its window |
| Drag files into a desktop window | move onto the desktop (Ctrl: link) |
| Drag files onto the "Pulpity" icon | desktop list, drop on the one you want |
| ▶ next to a desktop in the list | launch the desktop's workspace |
| Ctrl + Alt + F | search across all desktops |
| Right click | entry or dock menu |

### Project Structure
```
MrPromptDeck.csproj   .NET 10 project (WinExe)
Program.cs            entry point, single-instance guard
DockForm.cs           dock window: layout, drawing, mouse, menus
Config.cs             settings model, JSON load/save, default list
Icons.cs              icon extraction and drawing
SettingsForm.cs       Settings window (Dok, Pulpity, About)
Desks.cs              desktops: host, move journal, undo
DeskWindow.cs         single desktop window
DeskUi.cs             hover popup, Windows desktop cleanup
FileMover.cs          safe file moving (verification, protection)
Features.cs           backup, auto-cleanup, workspaces, IPC, Explorer menu
FeaturesUi.cs         search, desktop picker, rules, workspace editor
Theme.cs              branding, dark theme, small dialogs
installer/            Inno Setup script and installer art
build-installer.ps1   tests + publish + installer into dist\
tests/SelfTest        file-moving safety test
EditForm.cs           entry editor / add dialog
Native.cs             WinAPI interop
make-icon.ps1         application icon generator
build.bat             publish to dist\
```

### Tests
File-moving logic is covered by `dotnet run --project tests/SelfTest` (same drive, name clashes, folder protection, locked file, copy with verification). The UI was checked manually. There is no CI.

### Contributing
Issues and pull requests are welcome. Build with `build.bat` and verify manually before submitting changes.

### License
This project is licensed under the MIT License — see the [LICENSE](LICENSE) file for details.

### Contact
Author: MrPrompt ([MrPrompt24](https://github.com/MrPrompt24)), website: [mrprompt.eu](https://mrprompt.eu/). Report bugs and ideas in [Issues](https://github.com/MrPrompt24/MrPromptDeck/issues). MrPrompt Deck — Centrum Otwartych Innowacji.
