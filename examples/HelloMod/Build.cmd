@echo off
setlocal
if "%~1"=="" (
  echo Usage: Build.cmd "C:\path\to\Bastard Bonds"
  exit /b 1
)
set "lib=%~f1\BB_Data\Managed"
if not exist "%lib%\BBModLoader.dll" (
  echo BBModLoader.dll not found in "%lib%". Install BastardBonds-ModLoader first.
  exit /b 2
)
set "csc=%windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%csc%" /nologo /codepage:65001 /noconfig /nostdlib /target:library /out:"%~dp0HelloMod.dll" ^
  /r:"%lib%\mscorlib.dll" /r:"%lib%\UnityEngine.dll" /r:"%lib%\BBModLoader.dll" "%~dp0HelloMod.cs"
if errorlevel 1 exit /b 1
echo Built HelloMod.dll successfully!
