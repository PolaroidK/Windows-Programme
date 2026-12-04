#requires -Version 7.0
# Teststufen 1 bis 3 von UpdateChecker über den Baustein dotnet-tests.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$stages = Join-Path $root 'project/tools/dotnet-tests/Test-Stufen.ps1'
& $stages -Bereich update-checker -Stufe 1
& $stages -Bereich update-checker -Stufe 2
& $stages -Bereich update-checker -Stufe 3 -Alle
Write-Host 'Teststufen 1 bis 3 bestanden; Arbeitsordner unter build/update-checker/ bereinigt.'
