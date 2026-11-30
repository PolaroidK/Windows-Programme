#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
& "$PSScriptRoot/check-structure.ps1"
$results = Join-Path $root ('build\update-checker\verification\run-' + [guid]::NewGuid().ToString('N'))
dotnet run --project (Join-Path $root 'project\update-checker\tests\UpdateChecker.Tests.csproj') -c Release -- --test $results
if ($LASTEXITCODE -ne 0) { throw 'Funktionstests fehlgeschlagen.' }
Write-Host 'Funktionstests abgeschlossen; synthetische Daten und isolierte Profile bereinigt.'
