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
"%CSC%" /nologo /target:winexe /platform:anycpu /out:AutoCraft.exe /win32icon:AutoCraft.ico /resource:currency-tab.jpg,currency-tab.jpg /resource:guide\tab-start.jpg,guide-tab-start.jpg /resource:guide\way-tab.jpg,guide-way-tab.jpg /resource:guide\way-setup.jpg,guide-way-setup.jpg /resource:guide\way-sort.jpg,guide-way-sort.jpg /resource:guide\way-run.jpg,guide-way-run.jpg /resource:guide\tab-goals.jpg,guide-tab-goals.jpg /resource:guide\tab-sort.jpg,guide-tab-sort.jpg /resource:guide\tab-run.jpg,guide-tab-run.jpg /resource:guide\roll-start.jpg,guide-roll-start.jpg /resource:guide\roll-mods.jpg,guide-roll-mods.jpg /resource:guide\roll-hit.jpg,guide-roll-hit.jpg /resource:guide\mods.jpg,guide-mods.jpg /resource:guide\mods-find.jpg,guide-mods-find.jpg /resource:guide\mods-levels.jpg,guide-mods-levels.jpg /resource:guide\mods-ways.jpg,guide-mods-ways.jpg /resource:guide\log.jpg,guide-log.jpg /resource:guide\craft-list.jpg,guide-craft-list.jpg /resource:guide\craft-key.jpg,guide-craft-key.jpg /resource:guide\craft-guess.jpg,guide-craft-guess.jpg /resource:guide\craft-many.jpg,guide-craft-many.jpg /resource:guide\craft-money.jpg,guide-craft-money.jpg /resource:guide\craft-story.jpg,guide-craft-story.jpg /resource:guide\set-currency.jpg,guide-set-currency.jpg /resource:guide\set-keys.jpg,guide-set-keys.jpg /resource:scenes\way.jpg,scene-way.jpg /resource:scenes\tab.jpg,scene-tab.jpg /resource:scenes\roll.jpg,scene-roll.jpg /resource:scenes\mods.jpg,scene-mods.jpg /resource:scenes\log.jpg,scene-log.jpg /resource:scenes\odds.jpg,scene-odds.jpg /resource:scenes\price.jpg,scene-price.jpg /resource:scenes\market.jpg,scene-market.jpg /resource:scenes\search.jpg,scene-search.jpg /resource:scenes\wheel.jpg,scene-wheel.jpg /lib:"%WPF%" %DEFINE% /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs TabletPlan.cs Jewel.cs Odds.cs Book.cs Keys.cs Setup.cs Market.cs Ui.cs Hub.cs HubHome.cs HubPlaces.cs HubRun.cs HubPick.cs HubTablet.cs TabletBook.cs HubBook.cs HubShared.cs HubPast.cs HubSaved.cs HubSlot.cs HubOdds.cs Rolls.cs LogFile.cs HubJewel.cs HubMods.cs HubBuy.cs Craft.cs Fit.cs HubCraft.cs HubFolders.cs HubFinish.cs Story.cs Gif.cs HubStory.cs HubGuide.cs HubKeys.cs HubStart.cs HubTimes.cs Update.cs HubUpdate.cs Price.cs HubPrice.cs MarketList.cs HubMarket.cs Search.cs HubSearch.cs Wheel.cs HubWheel.cs
if errorlevel 1 (
    echo.
    echo BUILD FAILED
    if not "%1"=="nopause" pause
    exit /b 1
)
echo Built AutoCraft.exe — double-click it to run.
if not "%1"=="nopause" pause
