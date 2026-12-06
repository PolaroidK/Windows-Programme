#requires -Version 7.0
# Prüft Test-Stufen.ps1 an einem synthetischen Repository mit einem xUnit-Testprojekt.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$root = Join-Path $repository 'build/tools/dotnet-tests'
$run = Join-Path $root ([guid]::NewGuid().ToString('N'))
$repo = Join-Path $run 'repo'
$git = @('-C', $repo, '-c', 'user.name=Test', '-c', 'user.email=test@example.invalid')
function Invoke-Git([string[]]$Arguments) { $output = & git @git @Arguments; if ($LASTEXITCODE -ne 0) { throw "git $Arguments fehlgeschlagen." }; $output }
function Write-File([string]$Path, [string]$Text) {
    $file = Join-Path $repo $Path
    New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null
    [IO.File]::WriteAllText($file, $Text)
}
function Invoke-Stage([int]$Stage, [string]$Base) {
    $env:TEST_BASIS = $Base
    $output = & pwsh -NoProfile -File (Join-Path $repo 'project/tools/dotnet-tests/Test-Stufen.ps1') -Bereich probe -Stufe $Stage 2>&1 | Out-String
    return [pscustomobject]@{ Ok = $LASTEXITCODE -eq 0; Text = $output }
}
function Assert-Stage([int]$Stage, [string]$Base, [bool]$Ok, [string]$Pattern) {
    $result = Invoke-Stage $Stage $Base
    if ($result.Ok -ne $Ok -or $result.Text -notmatch $Pattern) { throw "Stufe $Stage gegen ${Base}: erwartet $Ok und Text '$Pattern'.`n$($result.Text)" }
}
try {
    New-Item -ItemType Directory -Path $repo -Force | Out-Null
    Copy-Item -Recurse (Join-Path $PSScriptRoot '.') (Join-Path $repo 'project/tools/dotnet-tests')
    Copy-Item (Join-Path $PSScriptRoot '../select_tests.py') (Join-Path $repo 'project/tools/select_tests.py')
    Write-File '.gitignore' "bin/`nobj/`nbuild/`n__pycache__/`n"
    Write-File 'project/probe/testplan.json' '{"version": 1, "einheiten": {"rechnen": ["src/**"], "leer": ["leer/**"]}, "ignoriert": ["docs/**"]}'
    Write-File 'project/probe/src/Rechner.txt' 'eins'
    Write-File 'project/probe/leer/Notiz.txt' 'eins'
    # Eine Funktion kann gleichzeitig npm- und .NET-Tests haben.
    Write-File 'project/probe/tests/funktionen/rechnen/rechnen.test.js' '/* npm-Funktionstest */'
    Write-File 'project/probe/tests/Probe.Tests/Probe.Tests.csproj' @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><IsPackable>false</IsPackable></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageReference Include="xunit" Version="2.9.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="3.1.4" />
  </ItemGroup>
</Project>
'@
    Write-File 'project/probe/tests/Probe.Tests/ProbeTests.cs' @'
using Xunit;
public class ProbeTests
{
    [Fact, Trait("Category", "Grundtest")] public void Startet() => Assert.Equal(2, 1 + 1);
    [Fact, Trait("Category", "Funktion:rechnen")] public void Rechnet() => Assert.Equal(6, 2 * 3);
    [Fact, Trait("Category", "Abnahme")] public void VerwendetGebautenInstaller() => Assert.True(System.IO.File.Exists(System.Environment.GetEnvironmentVariable("INSTALLER_MARKER")));
}
'@
    & git init -q $repo
    Invoke-Git @('add', '-A') | Out-Null
    Invoke-Git @('commit', '-qm', 'Basis') | Out-Null
    $basis = (Invoke-Git @('rev-parse', 'HEAD')).Trim()
    Write-File 'project/probe/src/Rechner.txt' 'zwei'
    Invoke-Git @('commit', '-qam', 'Rechnen ändern') | Out-Null
    $rechnen = (Invoke-Git @('rev-parse', 'HEAD')).Trim()
    Write-File 'project/probe/leer/Notiz.txt' 'zwei'
    Invoke-Git @('commit', '-qam', 'Einheit ohne Tests ändern') | Out-Null

    Assert-Stage 2 '' $true 'Kategorie Grundtest: 1 Test'
    Assert-Stage 3 'HEAD' $true 'Keine Funktionstests'
    Assert-Stage 3 $rechnen $false 'Keine Tests der Kategorie Funktion:leer'
    Write-File 'project/probe/tests/funktionen/leer/leer.test.js' '/* nur npm-Funktionstest */'
    Assert-Stage 3 $rechnen $true 'Kategorie Funktion:leer: 0 Test'
    Invoke-Git @('reset', '-q', '--hard', $rechnen) | Out-Null
    Assert-Stage 3 $basis $true 'Kategorie Funktion:rechnen: 1 Test'
    Write-File 'project/probe/installer/probe.wixproj' '<Project />'
    Write-File 'project/tools/windows-release/Test-WindowsInstaller.ps1' 'param([string]$Bereich) Set-Content -LiteralPath $env:INSTALLER_MARKER -Value $Bereich'
    $env:INSTALLER_MARKER = Join-Path $run 'installer-marker.txt'
    Assert-Stage 4 '' $true 'Kategorie Abnahme: 1 Test'
    Write-Host 'BESTANDEN: Grundtest, Funktionsauswahl und Installer vor der Abnahme.'
    # Negativfälle hinterlassen einen Exit-Code ungleich 0; GitHub beendet pwsh-Schritte mit $LASTEXITCODE.
    $global:LASTEXITCODE = 0
} finally {
    Remove-Item Env:\TEST_BASIS -ErrorAction SilentlyContinue
    Remove-Item Env:\INSTALLER_MARKER -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force }
}
