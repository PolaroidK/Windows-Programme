$ErrorActionPreference = 'Stop'
$setup = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'setup.iss'))
$productVersion = ([xml]([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Directory.Build.props')))).Project.PropertyGroup.Version
if ($productVersion -notmatch '^\d+\.\d+$' -or -not $setup.Contains('#define AppVersion "' + $productVersion + '"')) { throw 'Produkt und Installer müssen dieselbe Version im Format X.X verwenden.' }
foreach ($contract in @('DefaultDirName={autopf}\AblageLotse','DisableDirPage=no','#define InstallPrivilege "admin"','PrivilegesRequired={#InstallPrivilege}','Source: "..\..\..\build\ablage-lotse\installer-payload\*"')) {
    if (-not $setup.Contains($contract)) { throw "Installationsvorgabe fehlt: $contract" }
}
$packaging = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'build.ps1'))
if ($packaging -match 'Compress-Archive') { throw 'Portable Auslieferung ist nicht vorgesehen.' }
if (($packaging + $setup) -match '\bdist\b') { throw 'Eine dist-Ablage ist nicht vorgesehen.' }
Write-Host 'AblageLotse-Version und Installationsvertrag geprüft.'
