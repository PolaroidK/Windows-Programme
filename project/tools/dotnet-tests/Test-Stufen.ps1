#requires -Version 7.0
<#
.SYNOPSIS
    Führt eine Teststufe einer .NET-Produkteinheit aus (Baustein dotnet-tests).
.DESCRIPTION
    Testprojekte sind alle tests/*/*.csproj der Produktwurzel (project/<bereich>/ oder deren innere
    project/-Ebene). Tests tragen genau eine Kategorie als xUnit-Trait [Trait("Category", "<Kategorie>")]:
    Grundlagen (Stufe 1), Grundtest (Stufe 2), Funktion:<einheit> (Stufe 3) oder Abnahme (Stufe 4).
    Stufe 2 und jede ausgewählte Einheit der Stufe 3 brauchen mindestens einen Test; Stufe 1 und 4
    dürfen leer sein; Stufe 4 führt bei einem WiX-Installer (installer/*.wixproj) zusätzlich die
    Installer-Abnahme windows-release/Test-WindowsInstaller.ps1 aus. Stufe 3 wählt die Einheiten über testplan.json und select_tests.py (Baustein
    testauswahl) gegen TEST_BASIS, sonst origin/main; ein nicht auflösbarer oder leerer Stand
    (lauter Nullen) wählt alle Einheiten, ebenso -Alle.
.EXAMPLE
    pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich ablage-lotse -Stufe 3
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9]+(?:-[a-z0-9]+)*$')][string]$Bereich,
    [Parameter(Mandatory)][ValidateRange(1, 4)][int]$Stufe,
    [switch]$Alle
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$area = Join-Path $repository "project/$Bereich"
$product = if (Test-Path -LiteralPath (Join-Path $area 'project/tests')) { Join-Path $area 'project' } else { $area }
$projects = @(Get-ChildItem -Path (Join-Path $product 'tests/*/*.csproj') -File -ErrorAction SilentlyContinue | Sort-Object FullName)
if (-not $projects.Count) { throw "Keine Testprojekte unter tests/ in project/$Bereich." }

function Get-SelectedUnits {
    $arguments = @('-B', (Join-Path $PSScriptRoot '../select_tests.py'))
    $base = if ($env:TEST_BASIS) { $env:TEST_BASIS } else { 'origin/main' }
    & git -C $repository rev-parse --verify --quiet "$base^{commit}" *> $null
    if ($Alle -or $base -match '^0+$' -or $LASTEXITCODE -ne 0) { $arguments += '--all' } else { $arguments += @('--base', $base) }
    Push-Location $repository
    try { $json = & python @arguments } finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw 'Die Testauswahl ist fehlgeschlagen.' }
    $selection = $json | ConvertFrom-Json -AsHashtable
    return @(if ($selection.ContainsKey($Bereich)) { $selection[$Bereich] })
}

function Invoke-Category([string]$Category, [bool]$Required) {
    $total = 0
    foreach ($project in $projects) {
        $results = Join-Path $repository "build/$Bereich/test-results/$([guid]::NewGuid().ToString('N'))"
        & dotnet test $project.FullName -c Release --no-build --filter "Category=$Category" --results-directory $results --logger 'trx;LogFileName=ergebnis.trx'
        if ($LASTEXITCODE -ne 0) { throw "Tests der Kategorie $Category in $($project.Name) sind fehlgeschlagen." }
        $report = Join-Path $results 'ergebnis.trx'
        if (Test-Path -LiteralPath $report) {
            $counters = ([xml](Get-Content -LiteralPath $report -Raw)).SelectSingleNode("//*[local-name()='Counters']")
            if ($counters) { $total += [int]$counters.total }
            Remove-Item -LiteralPath $results -Recurse -Force
        }
    }
    if ($Required -and $total -lt 1) { throw "Keine Tests der Kategorie $Category in project/$Bereich." }
    Write-Host "Kategorie ${Category}: $total Test(s)."
}

function New-Category([string]$Name, [bool]$Required) { [pscustomobject]@{ Name = $Name; Required = $Required } }
$categories = @(switch ($Stufe) {
    1 { New-Category 'Grundlagen' $false }
    2 { New-Category 'Grundtest' $true }
    # Gemischte Produkte: Eine Einheit mit npm-Funktionstests (tests/funktionen/<einheit>/) braucht keinen .NET-Test.
    3 { foreach ($unit in Get-SelectedUnits) { New-Category "Funktion:$unit" (-not (Test-Path -LiteralPath (Join-Path $product "tests/funktionen/$unit"))) } }
    4 { New-Category 'Abnahme' $false }
})
if (-not $categories.Count) { Write-Host "Keine Funktionstests für project/$Bereich ausgewählt."; return }
foreach ($project in $projects) {
    & dotnet build $project.FullName -c Release
    if ($LASTEXITCODE -ne 0) { throw "Build von $($project.Name) ist fehlgeschlagen." }
}
foreach ($category in $categories) { Invoke-Category $category.Name $category.Required }
if ($Stufe -eq 4 -and (Test-Path -Path (Join-Path $product 'installer/*.wixproj'))) {
    & (Join-Path $PSScriptRoot '../windows-release/Test-WindowsInstaller.ps1') -Bereich $Bereich
}
