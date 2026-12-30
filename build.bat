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
for %%F in ("%CSC%") do set WPF=%%~dpFWPF
"%CSC%" /nologo /target:winexe /platform:anycpu /out:AutoCraft.exe /resource:currency-tab.jpg,currency-tab.jpg /lib:"%WPF%" %DEFINE% /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs Jewel.cs Odds.cs Setup.cs Market.cs Ui.cs Hub.cs HubRun.cs HubPick.cs HubJewel.cs HubMods.cs Craft.cs Fit.cs HubCraft.cs HubGuide.cs HubStart.cs Update.cs HubUpdate.cs
if errorlevel 1 (
    echo.
    echo BUILD FAILED
    if not "%1"=="nopause" pause
    exit /b 1
)
echo Built AutoCraft.exe — double-click it to run.
if not "%1"=="nopause" pause
