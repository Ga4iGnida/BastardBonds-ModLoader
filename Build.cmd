@echo off
setlocal
pushd "%~dp0" || exit /b 1
if "%~1"=="" (
  powershell -NoProfile -ExecutionPolicy Bypass -File ci\build.ps1
) else (
  powershell -NoProfile -ExecutionPolicy Bypass -File ci\build.ps1 -UnityRefDir "%~f1\BB_Data\Managed"
)
set "rc=%errorlevel%"
popd
exit /b %rc%
