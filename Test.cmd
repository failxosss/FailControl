@echo off
setlocal
pushd "%~dp0" || exit /b 1
dotnet run --project "tests\FailControl.Tests.csproj" -c Release
set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%
