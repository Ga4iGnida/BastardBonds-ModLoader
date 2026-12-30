@echo off
setlocal
if "%~1"=="" (
  echo Usage: BuildHD.cmd "C:\path\to\Bastard Bonds" [--size 4k^|2k] [--only NAME1,NAME2]
  exit /b 1
)
python "%~dp0tools\build_hd.py" %*
exit /b %errorlevel%
