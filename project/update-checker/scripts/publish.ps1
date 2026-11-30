#requires -Version 7.0
[CmdletBinding()]
param([switch]$NoDesktopCopy)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
. "$PSScriptRoot/WorkingFiles.ps1"
& "$PSScriptRoot/check-structure.ps1"
$compiler = @((Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'), 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe', 'C:\Program Files\Inno Setup 6\ISCC.exe') | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Inno Setup 6 fehlt.' }
$output = Join-Path $root 'build\update-checker\installer-input'
Move-WorkingItemToRecycleBin -LiteralPath $output -Root (Join-Path $root 'build/update-checker')
dotnet publish (Join-Path $root 'project\update-checker\UpdateChecker\UpdateChecker.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $output
if ($LASTEXITCODE -ne 0) { throw 'Erstellen der Anwendung fehlgeschlagen.' }
$meta=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $output 'UpdateChecker.exe'))
if($meta.ProductName -ne 'UpdateChecker' -or $meta.ProductVersion -ne '1.0'){throw 'Produktmetadaten der gepackten Anwendung stimmen nicht.'}
$stage = Join-Path $root 'build\update-checker\installer-output'
Move-WorkingItemToRecycleBin -LiteralPath $stage -Root (Join-Path $root 'build/update-checker')
& $compiler ('/DPublishDir=' + $output) ('/O' + $stage) (Join-Path $root 'project\update-checker\installer\UpdateChecker.iss')
if ($LASTEXITCODE -ne 0) { throw 'Erstellen des Installationsprogramms fehlgeschlagen.' }
$name = 'UpdateChecker-Setup-1.0.exe'
$dist = Join-Path $root 'build/update-checker/delivery'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
if(@(Get-ChildItem -LiteralPath $dist -Force|Where-Object Name -ne $name).Count){throw 'Unerwartete Dateien in dist; zuerst prüfen.'}
Move-WorkingItemToRecycleBin -LiteralPath (Join-Path $dist $name) -Root $dist
Copy-Item -LiteralPath (Join-Path $stage $name) -Destination (Join-Path $dist $name) -Force
if((Get-FileHash -LiteralPath (Join-Path $stage $name)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $dist $name)).Hash){throw 'Setup-Kopie stimmt nicht überein.'}
# NoDesktopCopy bleibt für bestehende Aufrufe kompatibel; Builds verändern keine fertige Releaseablage.
Write-Host ('Setup erstellt: ' + (Join-Path $dist $name))
Write-Host 'Fertige veröffentlichte Auslieferungen separat mit project/update-checker/scripts/Publish-LocalRelease.ps1 ablegen.'
