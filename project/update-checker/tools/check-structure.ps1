#requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
foreach($name in @('build/update-checker','build/update-checker/delivery')){New-Item -ItemType Directory -Path (Join-Path $root $name) -Force|Out-Null}
foreach($name in @('project/update-checker/src/UpdateChecker/UpdateChecker.csproj','project/update-checker/tests/UpdateChecker.Tests/UpdateChecker.Tests.csproj','project/update-checker/src/UpdateChecker/Assets/updatechecker-mark.svg','project/update-checker/src/UpdateChecker/Assets/updatechecker-mark.ico','project/update-checker/installer/UpdateChecker.Installer.wixproj','project/update-checker/installer/Package.wxs','project/update-checker/docs/screenshots/update-checker.png','README.md','AGENTS.md','project/update-checker/global.json','project/update-checker/NuGet.Config')){
    if(-not(Test-Path -LiteralPath (Join-Path $root $name))){throw "Fehlende Projekteingabe: $name"}
}
$forbidden=@(Get-ChildItem -LiteralPath (Join-Path $root 'project/update-checker') -Recurse -File|Where-Object Name -in @('settings.json','solvex.token'))
if($forbidden.Count){throw 'Persönliche Einstellungen oder Token-Dateien dürfen nicht neben den Quellen liegen.'}
foreach($directory in @(Get-ChildItem -LiteralPath (Join-Path $root 'project/update-checker') -Recurse -Directory|Where-Object Name -in @('bin','obj'))){
    if(@(Get-ChildItem -LiteralPath $directory.FullName -Force).Count){throw "Build-Ausgaben liegen neben den Quellen: $($directory.FullName)"}
}
Write-Host 'UpdateChecker-Eingaben und Trennung persönlicher Daten geprüft.'
