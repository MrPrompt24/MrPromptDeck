# Buduje instalator MrPrompt Deck: testy -> publikacja (samodzielna, bez wymogu instalowania .NET) -> grafiki -> Inno Setup.
# Wynik: dist\MrPromptDeck-Setup-<wersja>.exe  (wersję bierze z MrPromptDeck.csproj; ZAWSZE ją podbij przed budową)
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
[xml]$proj = Get-Content (Join-Path $PSScriptRoot 'MrPromptDeck.csproj')
$ver = ($proj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
if (-not $ver) { throw 'Brak <Version> w csproj' }
Write-Host "== MrPrompt Deck $ver ==" -ForegroundColor Cyan

if (-not $SkipTests) {
    Write-Host '-- testy przenoszenia plików' -ForegroundColor Cyan
    dotnet run --project tests/SelfTest -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Testy nie przeszły - instalator nie zostanie zbudowany.' }
}

Write-Host '-- publikacja programu' -ForegroundColor Cyan
if (Test-Path dist\payload) { Remove-Item dist\payload -Recurse -Force }
dotnet publish MrPromptDeck.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\payload
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish nie powiodło się' }

Write-Host '-- grafiki instalatora' -ForegroundColor Cyan
& (Join-Path $PSScriptRoot 'installer\make-art.ps1')

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Nie znaleziono Inno Setup 6 (ISCC.exe).' }
Write-Host '-- Inno Setup' -ForegroundColor Cyan
& $iscc "/DAppVersion=$ver" installer\MrPromptDeck.iss
if ($LASTEXITCODE -ne 0) { throw 'ISCC zakończył się błędem' }
$out = "dist\MrPromptDeck-Setup-$ver.exe"
Write-Host ("Gotowe: {0} ({1:N1} MB)" -f $out, ((Get-Item $out).Length / 1MB)) -ForegroundColor Green
