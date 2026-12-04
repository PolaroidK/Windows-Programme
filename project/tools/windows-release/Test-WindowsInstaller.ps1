#requires -Version 7.0
<#
.SYNOPSIS
    Installer-Abnahme (Stufe 4) eines Windows-Bereichs mit MSI-Installer (Baustein windows-release).
.DESCRIPTION
    Der Installer ist genau ein WiX-Projekt installer/*.wixproj der Produktwurzel (project/<bereich>/
    oder deren innere project/-Ebene); dotnet build mit
    -p:Version=<Version> erzeugt allein die vollständige, unsignierte MSI (Version, MajorUpgrade,
    Produktname aus <Product>). Geprüft werden Installation einer älteren Version, Update auf die
    aktuelle Version aus Directory.Build.props mit genau einem Uninstall-Eintrag und vollständige
    Deinstallation. Gebaut wird überall; installiert wird nur auf einem isolierten GitHub-Runner.
.EXAMPLE
    pwsh project/tools/windows-release/Test-WindowsInstaller.ps1 -Bereich ablage-lotse
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[a-z0-9]+(?:-[a-z0-9]+)*$')][string]$Bereich)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$area = Join-Path $repository "project/$Bereich"
$product = if (Test-Path -LiteralPath (Join-Path $area 'project/Directory.Build.props')) { Join-Path $area 'project' } else { $area }
[xml]$props = Get-Content -LiteralPath (Join-Path $product 'Directory.Build.props') -Raw
function Get-Property([string]$Name) {
    $nodes = @($props.SelectNodes("/Project/PropertyGroup/$Name"))
    if ($nodes.Count -ne 1 -or -not $nodes[0].InnerText.Trim()) { throw "Directory.Build.props braucht genau eine Eigenschaft <$Name>." }
    return $nodes[0].InnerText.Trim()
}
$version = Get-Property 'Version'
$name = Get-Property 'Product'
$installers = @(Get-ChildItem -Path (Join-Path $product 'installer/*.wixproj') -File)
if ($installers.Count -ne 1) { throw "project/$Bereich/installer/ braucht genau ein WiX-Projekt (*.wixproj)." }
$work = Join-Path $repository "build/$Bereich/installer-abnahme"

function New-Msi([string]$Version) {
    $output = Join-Path $work $Version
    # Out-Host: Die Build-Ausgabe gehört in die Konsole, nicht in den Rückgabewert der Funktion.
    # Im Produktordner bauen, damit dessen global.json das SDK festlegt (der Runner bringt neuere SDKs mit).
    Push-Location $product
    try { & dotnet build $installers[0].FullName -c Release --no-incremental "-p:Version=$Version" -o $output | Out-Host }
    finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw "Der Installer $Version ließ sich nicht bauen." }
    $msi = @(Get-ChildItem -Path (Join-Path $output '*.msi') -File)
    if ($msi.Count -ne 1) { throw "Der Build $Version liefert nicht genau eine MSI." }
    return $msi[0].FullName
}
function Get-Entry {
    @(Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
                    'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
      Get-ItemProperty | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -ceq $name })
}
function Invoke-Msiexec([string[]]$Arguments, [string]$Step) {
    $log = Join-Path $work "$Step.log"
    $process = Start-Process msiexec.exe -ArgumentList ($Arguments + @('/qn', '/norestart', '/l*v', "`"$log`"")) -Wait -PassThru
    if ($process.ExitCode -notin 0, 3010) {
        # Auf dem Runner verschwindet das Protokoll mit dem Lauf; die Stelle des Abbruchs gehört in die Ausgabe.
        # msiexec schreibt UTF-16 und je nach Systemsprache englische oder deutsche Meldungen.
        if (Test-Path -LiteralPath $log) {
            $lines = @(Get-Content -LiteralPath $log -Encoding unicode)
            $hits = @($lines | Select-String -Pattern 'Return value 3', 'Rückgabewert 3', '(Error|Fehler) \d{4}\.' -Context 6, 1 | Select-Object -First 3)
            if ($hits.Count) { $hits | Out-String | Write-Host } else { $lines | Select-Object -Last 40 | Out-String | Write-Host }
        } else {
            Write-Host "Kein msiexec-Protokoll unter $log."
        }
        throw "$Step ist fehlgeschlagen (msiexec $($process.ExitCode), Protokoll build/$Bereich/installer-abnahme/$Step.log)."
    }
}
function Assert-Installed([string]$Expected) {
    $entries = @(Get-Entry)
    if ($entries.Count -ne 1 -or $entries[0].DisplayVersion -notmatch ('^' + [regex]::Escape($Expected) + '(\.0)*$')) {
        throw "Erwartet genau einen Eintrag '$name' mit Version $Expected, gefunden: $(@($entries | ForEach-Object DisplayVersion) -join ', ')."
    }
}

if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
New-Item -ItemType Directory -Path $work -Force | Out-Null
$older = New-Msi '0.0.1'
$current = New-Msi $version
foreach ($path in $older, $current) {
    if (-not ($path -is [string] -and (Test-Path -LiteralPath $path -PathType Leaf))) { throw "New-Msi lieferte keinen einzelnen MSI-Pfad: $path" }
}
if (-not $IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installiert wird nur auf einem isolierten GitHub-Runner; die Installer wurden gebaut.'
}
if (@(Get-Entry).Count) { throw "'$name' ist auf dem Runner bereits installiert." }
try {
    Invoke-Msiexec @('/i', "`"$older`"") 'installation'
    Assert-Installed '0.0.1'
    Invoke-Msiexec @('/i', "`"$current`"") 'update'
    Assert-Installed $version
    Invoke-Msiexec @('/x', "`"$current`"") 'deinstallation'
    if (@(Get-Entry).Count) { throw 'Nach der Deinstallation ist der Uninstall-Eintrag noch vorhanden.' }
    Write-Host "Installer-Abnahme $name ${version}: Installation, Update und Deinstallation bestanden."
} finally {
    foreach ($entry in Get-Entry) { Start-Process msiexec.exe -ArgumentList @('/x', $entry.PSChildName, '/qn', '/norestart') -Wait | Out-Null }
}
