@echo off
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo ERROR: .NET Framework compiler not found.
    if not "%1"=="nopause" pause
    exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:anycpu /out:AutoCraft.exe /r:System.Web.Extensions.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs TabletForm.cs
if errorlevel 1 (
    echo.
    echo BUILD FAILED
    if not "%1"=="nopause" pause
    exit /b 1
)
echo Built AutoCraft.exe — double-click it to run.
if not "%1"=="nopause" pause
