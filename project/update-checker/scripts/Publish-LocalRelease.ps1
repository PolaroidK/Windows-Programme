#requires -Version 7.0
[CmdletBinding(SupportsShouldProcess)]
param([string]$DestinationDirectory,[string]$Repository)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
& (Join-Path $root 'project/tools/Publish-WindowsRelease.ps1') -Area update-checker @PSBoundParameters
