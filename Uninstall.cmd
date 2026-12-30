@echo off
setlocal
pushd "%~dp0" || exit /b 1
BBSetup.exe "%~1" remove
pause
popd
