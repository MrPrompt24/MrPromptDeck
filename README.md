<div align="center">

# MrPrompt Dock

Dok w stylu macOS dla Windows: ikony aplikacji i folderów projektów pod ręką, z powiększaniem, przeciąganiem i własnym ustawieniem pozycji.
<br>A macOS-style dock for Windows: app and project-folder shortcuts with magnification, drag & drop and configurable placement.

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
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
MrPrompt Dock to mała, samodzielna aplikacja Windows działająca jak launcher: półprzezroczysty pasek z ikonami, które uruchamiają zainstalowane programy i otwierają foldery projektów. Powstała dla osób, które mają kilka projektów w różnych miejscach na dysku i kilka zainstalowanych z nich aplikacji, a chcą mieć do wszystkiego jedno okienko niezależne od serwerów i przeglądarki.

### Funkcje
- Ikony pobierane z plików `.exe` (do 256 px), własne rysowane ikony folderów w wybranych kolorach, adresów www i ustawień.
- Powiększanie ikon po najechaniu myszą (efekt „fali”), podpis nad ikoną, animacja „podskoku” po uruchomieniu.
- Kliknięcie uruchamia program, a jeśli już działa, wyciąga jego okno na wierzch. Kropka pod ikoną pokazuje uruchomione programy.
- Zmiana kolejności przeciąganiem, usuwanie przez wyciągnięcie ikony poza dok, dodawanie przez upuszczenie pliku, programu lub folderu z Eksploratora.
- Pozycja na dole, górze, lewej lub prawej krawędzi, wybór monitora, przesunięcie wzdłuż krawędzi, przeciąganie całego docka myszą.
- Okno Ustawień (ikona koła zębatego): pozycja, „zawsze na wierzchu”, rozmiar ikon, powiększanie, autostart z Windows.
- Menu prawego przycisku: otwórz folder projektu, pokaż plik w Eksploratorze, edycja pozycji, własna ikona.
- Ikona w zasobniku systemowym (ukryj / pokaż / zamknij) i ochrona przed uruchomieniem drugiej kopii.

### Stack technologiczny
- C# na .NET 10 (`net10.0-windows`), Windows Forms
- Okno z przezroczystością per piksel (`UpdateLayeredWindow`, GDI+)
- Konfiguracja w JSON (`System.Text.Json`)

### Wymagania
- Windows 10 lub nowszy (x64)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) do uruchamiania gotowego pliku
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) do budowania ze źródeł

### Instalacja
```bash
git clone <adres-repozytorium>
cd MrPromptDock
```
<!-- TODO: uzupełnij adres repozytorium po publikacji -->

Budowanie jednego pliku `.exe`:
```bash
build.bat
```
Skrypt wykonuje `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`. Wynik: `dist\MrPromptDock.exe`.

### Uruchomienie
Uruchom `dist\MrPromptDock.exe` (dwuklik). Przy pierwszym starcie dok sam buduje listę domyślną z aplikacji MrPrompt i folderów projektów, **jeśli istnieją na dysku** (ścieżki zapisane w `Config.Seed()` w `Config.cs`). Jeśli ich nie masz, dok startuje prawie pusty i dodajesz własne pozycje.

### Konfiguracja
- Plik ustawień: `%APPDATA%\MrPromptDock\dock.json` (edytujesz go ręcznie lub przez Ustawienia i menu).
- Zmienna środowiskowa `MRPROMPT_DOCK_DATA` przekierowuje folder danych (przydatne do testów).
- Każda pozycja ma pola: `Kind` (`app`, `file`, `folder`, `url`, `sep`, `settings`), `Name`, `Path`, `Args`, `Folder` (folder projektu), `Icon` (własna ikona), `Color` (kolor folderu).
- Adres panelu Centrum wymiany jest wpisany na stałe w `Config.cs` (`PanelUrl`); zmień go tam albo edytując pozycję w doku.

### Użycie
| Akcja | Efekt |
|---|---|
| Klik w ikonę | uruchomienie lub przełączenie na okno programu |
| Przeciągnięcie ikony | zmiana kolejności |
| Wyciągnięcie ikony daleko poza dok | usunięcie z docka |
| Upuszczenie pliku/folderu na dok | dodanie pozycji |
| Przeciągnięcie tła docka | zmiana pozycji i krawędzi |
| Prawy przycisk | menu pozycji lub docka |

### Struktura projektu
```
MrPromptDock.csproj   projekt .NET 10 (WinExe)
Program.cs            punkt wejścia, blokada drugiej kopii
DockForm.cs           okno docka: układ, rysowanie, mysz, menu
Config.cs             model ustawień, zapis/odczyt JSON, lista domyślna
Icons.cs              pobieranie i rysowanie ikon
SettingsForm.cs       okno Ustawień
EditForm.cs           edycja i dodawanie pozycji
Native.cs             wywołania WinAPI
make-icon.ps1         generator ikony aplikacji
build.bat             publikacja do dist\
```

### Testy
Projekt nie ma automatycznych testów ani CI. Sprawdzany był ręcznie (uruchomienie, rysowanie, powiększanie, okno Ustawień).

### Współtworzenie
Zgłoszenia i propozycje są mile widziane: otwórz issue lub pull request. Zmiany w kodzie buduj przez `build.bat` i sprawdź ręcznie przed zgłoszeniem.

### Licencja
Ten projekt jest objęty licencją MIT — zobacz plik [LICENSE](LICENSE).

### Kontakt
Autor: MrPrompt24.
<!-- TODO: dodaj link do profilu GitHub lub adres kontaktowy -->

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
MrPrompt Dock is a small standalone Windows app that works as a launcher: a translucent bar of icons that start installed programs and open project folders. It is meant for people who keep several projects in different places and have several apps installed from them, and want one small window for everything that needs no server and no browser.

### Features
- Icons extracted from `.exe` files (up to 256 px), custom-drawn icons for folders (in chosen colors), web addresses and settings.
- Magnification on hover, a label above the icon, a bounce animation on launch.
- Click launches a program, or brings its window to the front if it is already running. A dot under the icon marks running programs.
- Reorder by dragging, remove by dragging an icon far off the dock, add by dropping a file, program or folder from Explorer.
- Dock at the bottom, top, left or right edge, monitor selection, offset along the edge, drag the whole dock by its background.
- Settings window (gear icon): position, "always on top", icon size, magnification, start with Windows.
- Context menu: open project folder, show file in Explorer, edit entry, custom icon.
- System tray icon (hide / show / exit) and single-instance protection.

### Tech Stack
- C# on .NET 10 (`net10.0-windows`), Windows Forms
- Per-pixel transparent window (`UpdateLayeredWindow`, GDI+)
- JSON configuration (`System.Text.Json`)

### Requirements
- Windows 10 or newer (x64)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) to run the built executable
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source

### Installation
```bash
git clone <repository-url>
cd MrPromptDock
```
<!-- TODO: fill in the repository URL after publishing -->

Build a single `.exe`:
```bash
build.bat
```
The script runs `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`. Output: `dist\MrPromptDock.exe`.

### Running the App
Run `dist\MrPromptDock.exe`. On first start the dock builds a default list from MrPrompt apps and project folders, **only if they exist on disk** (paths hard-coded in `Config.Seed()` in `Config.cs`). If you do not have them, the dock starts almost empty and you add your own entries.

### Configuration
- Settings file: `%APPDATA%\MrPromptDock\dock.json` (edit by hand or through Settings and the menus).
- The `MRPROMPT_DOCK_DATA` environment variable redirects the data folder (useful for testing).
- Each entry has: `Kind` (`app`, `file`, `folder`, `url`, `sep`, `settings`), `Name`, `Path`, `Args`, `Folder` (project folder), `Icon` (custom icon), `Color` (folder color).
- The Centrum wymiany panel address is hard-coded in `Config.cs` (`PanelUrl`); change it there or by editing the entry in the dock.

### Usage
| Action | Effect |
|---|---|
| Click an icon | launch or switch to the program's window |
| Drag an icon | reorder |
| Drag an icon far off the dock | remove from the dock |
| Drop a file/folder on the dock | add an entry |
| Drag the dock background | change position and edge |
| Right click | entry or dock menu |

### Project Structure
```
MrPromptDock.csproj   .NET 10 project (WinExe)
Program.cs            entry point, single-instance guard
DockForm.cs           dock window: layout, drawing, mouse, menus
Config.cs             settings model, JSON load/save, default list
Icons.cs              icon extraction and drawing
SettingsForm.cs       Settings window
EditForm.cs           entry editor / add dialog
Native.cs             WinAPI interop
make-icon.ps1         application icon generator
build.bat             publish to dist\
```

### Tests
There are no automated tests or CI. The app has been checked manually (startup, rendering, magnification, Settings window).

### Contributing
Issues and pull requests are welcome. Build with `build.bat` and verify manually before submitting changes.

### License
This project is licensed under the MIT License — see the [LICENSE](LICENSE) file for details.

### Contact
Author: MrPrompt24.
<!-- TODO: add a GitHub profile link or contact address -->
