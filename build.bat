@echo off
cd /d "%~dp0"
dotnet publish MrPromptDock.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
