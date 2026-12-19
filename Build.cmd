@echo off
setlocal
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>nul
if errorlevel 1 (
  echo Pro vyvojove sestaveni chybi .NET SDK.
  echo Uzivatel hotoveho FailControl.exe zadne .NET SDK ani PresentMon nepotrebuje.
  echo EXE lze sestavit take pres GitHub Actions.
  popd
  exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -File "scripts\Prepare-Bundle.ps1"
if errorlevel 1 (
  echo Priprava oficialniho merice selhala. Overte sit a chybovou hlasku.
  echo Neobchazejte pravidla spousteni skriptu. Alternativou je GitHub Actions.
  popd
  exit /b 1
)
if not exist "portable" mkdir "portable"
dotnet publish "src\FailControl.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "portable"
if errorlevel 1 (
  echo Sestaveni se nezdarilo.
  popd
  exit /b 1
)
echo OK: portable\FailControl.exe (bez nutnosti instalovat runtime nebo PresentMon)
popd
exit /b 0
