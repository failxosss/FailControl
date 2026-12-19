@echo off
setlocal
pushd "%~dp0" || exit /b 1
if not exist "portable\FailControl.exe" (
  call "%~dp0Build.cmd"
  if errorlevel 1 (
    pause
    popd
    exit /b 1
  )
)
start "" "%~dp0portable\FailControl.exe"
popd
exit /b 0
