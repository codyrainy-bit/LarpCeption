@echo off
setlocal
cd /d "%~dp0"
dotnet publish LarpCeptionLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "%~dp0out"
if errorlevel 1 exit /b 1
endlocal
