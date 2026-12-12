# MrPrompt Deck – zasady projektu

## Zasada nadrzędna: po każdej zmianie aplikacji budujesz instalator

Po KAŻDEJ zmianie w aplikacji (kod, zasoby, ustawienia) wykonaj w tej kolejności:

1. **Podbij wersję** w `MrPromptDeck.csproj` (Version) – zawsze, nawet przy drobnej poprawce
   (poprawka = patch, nowa funkcja = minor, zmiana łamiąca = major). Zaktualizuj też wersję
   w README i w instalatorze.
2. **Zbuduj aplikację** (`build.bat` → `dist\MrPromptDeck.exe`).
3. **Zbuduj instalator `.exe`**: `powershell -ExecutionPolicy Bypass -File build-installer.ps1`
   (uruchamia testy, publikuje wersję samodzielną z .NET, generuje grafiki i woła Inno Setup;
   skrypt: `installer\MrPromptDeck.iss`, wynik: `dist\MrPromptDeck-Setup-<wersja>.exe`).
   Pliki `.ps1` zapisuj z BOM (UTF-8 z BOM), inaczej Windows PowerShell 5 psuje polskie znaki.
4. Przetestuj instalację nad poprzednią wersją (aktualizacja) i czystą instalację. Test rób na KOPII skryptu
   z innym `AppId`, nazwą mutexu i katalogiem docelowym oraz bez wpisów `[UninstallRun]`
   (`--quit` i `--cleanup` działają na prawdziwie uruchomionym programie i jego wpisach w rejestrze).
   Sprawdź, że skróty hash plików w `%APPDATA%\MrPromptDeck` są takie same przed i po.
5. Nie zamykaj uruchomionej aplikacji użytkownika na potrzeby testów.

## Wymagania wobec instalatora

- Ładny, nowoczesny wygląd (własna grafika/ikona, branding MrPrompt Deck, slogan
  „Centrum Otwartych Innowacji”), język polski (opcjonalnie angielski).
- **Strona z licencją MIT** (treść z pliku `LICENSE`) do zaakceptowania przed instalacją.
- Stały `AppId` (GUID), żeby nowy instalator rozpoznawał i aktualizował istniejącą instalację
  zamiast instalować drugą kopię.
- Zamyka działającą aplikację przed podmianą plików (mutex `MrPromptDeck.Single`) i uruchamia ją ponownie po.
- Wpis w „Aplikacje i funkcje” z poprawnym odinstalowaniem.

## Ochrona danych użytkownika (bezwzględna)

Instalator i aktualizacja **nigdy nie usuwają, nie nadpisują ani nie uszkadzają danych użytkownika**:

- `%APPDATA%\MrPromptDeck\` (`dock.json`, `journal.json`) – instalator w ogóle tego nie dotyka
  (nie instaluje tam plików, nie czyści przy aktualizacji).
- Foldery pulpitów (`%USERPROFILE%\Pulpity\...` lub własna ścieżka z `DesksRoot`) i wszystkie pliki
  w nich – nigdy nie są usuwane, także przy odinstalowaniu.
- Przy odinstalowaniu domyślnie dane **zostają**; ewentualne usunięcie ustawień tylko po wyraźnej
  zgodzie użytkownika (nigdy folderów pulpitów).
- Aplikacja i instalator nie zmieniają `AppId` (`6F1D2B8E-3C47-4A59-9E0B-7D5A1C84F2E3`), nazwy mutexu `MrPromptDeck.Single` ani nazwy wpisu autostartu `MrPromptDeck`.
- Instalacja tylko do katalogu programu (np. `%LOCALAPPDATA%\Programs\MrPromptDeck` lub Program Files),
  oddzielnie od danych.
- Zmiany formatu `dock.json` / `journal.json` muszą być wstecznie zgodne (migracja, nie reset);
  nieznane pola zachowuj.
- Przed każdym wydaniem sprawdź, że po aktualizacji ustawienia, lista pulpitów, odnośniki
  i dziennik cofania są nietknięte.

## Inne

- Testy logiki przenoszenia plików: `dotnet run --project tests/SelfTest` – uruchom przed wydaniem.
- **Po każdej serii zmian commituj automatycznie** (bez pytania), po zbudowaniu instalatora i przejściu testów.
  Komunikat: `MrPrompt Deck <wersja>: krótki opis zmian` (po polsku, jak dotychczasowe commity),
  zakończony linią `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
  Nie commituj `dist\`, `bin\`, `obj\`, `installer\art\` (są w `.gitignore`) ani plików z danymi użytkownika.
  Nie rób `push` bez prośby.
- Nie zamykaj procesów użytkownika (np. działającego Docka/Decka) bez jego zgody.
