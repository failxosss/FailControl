@echo off
cd /d "%~dp0"
dotnet run --project tests/FailDesk.Tests.csproj -c Release
if errorlevel 1 exit /b 1
dotnet publish src/FailDesk.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o portable
if errorlevel 1 exit /b 1
echo Hotovo: portable\FailDesk.exe
pause
