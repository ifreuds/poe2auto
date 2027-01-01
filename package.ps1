# Makes dist\AutoCraft-<version>.zip and dist\latest.json from a finished build.
# The version comes from Hub.cs, what's new from notes.txt (one line each).
param([string]$Out = 'dist')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$version = [regex]::Match((Get-Content "$PSScriptRoot\Hub.cs" -Raw), 'Version = "([\d.]+)"').Groups[1].Value
if (-not $version) { throw 'No version found in Hub.cs' }
New-Item $Out -ItemType Directory -Force | Out-Null
$zip = Join-Path (Resolve-Path $Out) "AutoCraft-$version.zip"
Remove-Item $zip -ErrorAction Ignore
$files = 'AutoCraft.exe', 'README.md', 'mods.json', 'waystone-mods.json', 'tablet-mods.json', 'gear-data.json', 'gear-library.json', 'trade-stats.json', 'search-mods.json', 'materials.json', 'anoints.json', 'icons.json'
$files += Get-ChildItem "$PSScriptRoot\fonts" -File | ForEach-Object { "fonts/$($_.Name)" }
$z = [IO.Compression.ZipFile]::Open($zip, 'Create')
try { foreach ($f in $files) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$PSScriptRoot\$f", "AutoCraft/$f") | Out-Null } } finally { $z.Dispose() }
$notes = @(Get-Content "$PSScriptRoot\notes.txt" -Encoding UTF8 | Where-Object { $_.Trim() })
@{ Version = $version; Sha256 = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(); Notes = $notes } | ConvertTo-Json | Set-Content (Join-Path $Out 'latest.json') -Encoding UTF8
"Packed $zip"
