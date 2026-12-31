# Clicks Update in a real AutoCraft window and checks what happens. For the Windows check on GitHub:
# it changes Hub.cs, so don't run it in a folder you work in.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Only for the build machine' }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]
$run = Join-Path $env:RUNNER_TEMP 'installed'; $feed = Join-Path $env:RUNNER_TEMP 'feed'

function Build($version) {
  (Get-Content Hub.cs -Raw) -replace 'Version = "[\d.]+"', "Version = `"$version`"" | Set-Content Hub.cs -NoNewline
  $env:DEFINE = '/define:TESTFEED'; cmd /c build.bat nopause; if ($LASTEXITCODE) { throw 'build failed' }
}
function Wait-For($what, $test) { foreach ($i in 1..100) { $x = & $test; if ($x) { return $x }; Start-Sleep -Milliseconds 200 }; throw "Waited too long for: $what" }
function Running { Get-Process AutoCraft -ErrorAction Ignore | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1 }
function Find($name, $button) {
  $p = Running; if (-not $p) { return }
  # a window that is just closing or changing can't be read: Wait-For looks again, and still fails in the end
  try { $A::FromHandle($p.MainWindowHandle).FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -like $name -and (-not $button -or $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button') } | Select-Object -First 1 } catch { }
}
function Click($name) { (Wait-For "button $name" { Find $name $true }).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Hash($f) { (Get-FileHash $f).Hash }
function Stop-App { Get-Process AutoCraft -ErrorAction Ignore | ForEach-Object { $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(8000)) { $_.Kill(); throw 'did not close' } } }

Build '1.0.1'
New-Item $run, $feed -ItemType Directory | Out-Null
Copy-Item AutoCraft.exe, *.json $run; Copy-Item fonts $run -Recurse
Set-Content "$run\jewel-log.json" '[{"Kind":"Ring","Base":"my ring","Spent":21}]'
Set-Content "$run\craft-log.json" '[{"Start":"2026-12-31T01:00:00","Name":"my craft","Cost":3}]'
Set-Content "$run\settings.json" '{"League":"My League (PL1)","TabWaitMs":720}'
Set-Content "$run\tablet.log" 'my log'
$oldExe = Hash "$run\AutoCraft.exe"
Build '99.0'
./package.ps1 $feed
$good = Get-Content "$feed\latest.json" -Raw; $goodZip = [IO.File]::ReadAllBytes("$feed\AutoCraft-99.0.zip")
$newExe = Hash AutoCraft.exe
$server = Start-Process python '-m', 'http.server', '8123', '--bind', '127.0.0.1', '--directory', $feed -PassThru -WindowStyle Hidden
try {
  Wait-For 'the feed' { try { Invoke-WebRequest http://127.0.0.1:8123/latest.json } catch { } } | Out-Null

  # a damaged download: nothing changes, and the app says so
  [IO.File]::WriteAllBytes("$feed\AutoCraft-99.0.zip", $goodZip[0..5000])
  Start-Process "$run\AutoCraft.exe" -WorkingDirectory $run
  Click 'Update to 99.0'
  Wait-For 'the message about the download' { Find '*did not work*damaged*' } | Out-Null
  if ((Hash "$run\AutoCraft.exe") -ne $oldExe) { throw 'a damaged download was installed' }
  'PASS  a damaged download is refused'

  # a new version that Windows can't start, as when an antivirus blocks it: the old one comes back
  $m = [IO.MemoryStream]::new(); $m.Write($goodZip, 0, $goodZip.Length)
  $z = [IO.Compression.ZipArchive]::new($m, 'Update', $true)
  $z.GetEntry('AutoCraft/AutoCraft.exe').Delete()
  $w = [IO.StreamWriter]::new($z.CreateEntry('AutoCraft/AutoCraft.exe').Open()); $w.Write('not a program'); $w.Dispose(); $z.Dispose()
  [IO.File]::WriteAllBytes("$feed\AutoCraft-99.0.zip", $m.ToArray())
  $bad = $good | ConvertFrom-Json; $bad.Sha256 = (Hash "$feed\AutoCraft-99.0.zip"); $bad | ConvertTo-Json | Set-Content "$feed\latest.json"
  Stop-App; Start-Process "$run\AutoCraft.exe" -WorkingDirectory $run
  Click 'Update to 99.0'
  Wait-For 'the message about the start' { $x = Find '*did not work*'; if ($x) { $x.Current.Name } }
  if ((Hash "$run\AutoCraft.exe") -ne $oldExe) { throw 'the old version did not come back' }
  'PASS  the old version comes back when the new one can not start'

  # the real thing
  Set-Content "$feed\latest.json" $good; [IO.File]::WriteAllBytes("$feed\AutoCraft-99.0.zip", $goodZip)
  Stop-App; Start-Process "$run\AutoCraft.exe" -WorkingDirectory $run
  $old = (Wait-For 'the window' { Running }).Id
  Click 'Update to 99.0'
  Wait-For 'the new version' { $p = Running; $p -and $p.Id -ne $old } | Out-Null
  if ((Hash "$run\AutoCraft.exe") -ne $newExe) { throw 'the new version is not installed' }
  Click 'Settings'
  Wait-For 'the page' { Find 'Currency tab' } | Out-Null
  Stop-App
  $s = Get-Content "$run\settings.json" -Raw | ConvertFrom-Json
  if ($s.League -ne 'My League (PL1)' -or $s.TabWaitMs -ne 720) { throw 'settings were lost' }
  if ((Get-Content "$run\jewel-log.json" -Raw) -notmatch 'my ring') { throw 'the profit log was lost' }
  if ((Get-Content "$run\craft-log.json" -Raw) -notmatch 'my craft') { throw 'the crafting log was lost' }
  if ((Get-Content "$run\tablet.log" -Raw) -notmatch 'my log') { throw 'a log was lost' }
  if ((Hash "$run\previous\AutoCraft.exe") -ne $oldExe) { throw 'the version before was not kept' }
  if (Get-ChildItem $run -Recurse -Include *.replaced, *.incoming) { throw 'files were left behind' }
  if (Test-Path "$run\error.log") { Get-Content "$run\error.log"; throw 'error.log was written' }
  'PASS  updates, restarts, and keeps settings and logs'
}
finally { Get-Process | Where-Object MainWindowTitle | Format-Table Name, Id, MainWindowTitle; $server.Kill(); Get-Process AutoCraft -ErrorAction Ignore | Stop-Process -Force; Get-ChildItem $run | Format-Table Name, Length }
