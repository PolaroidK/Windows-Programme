#requires -Version 7.0
# Prüft Test-WindowsInstaller.ps1 an einem synthetischen MSI-Produkt. Lokal nur bis zum Bau beider Installer,
# auf einem isolierten GitHub-Runner mit Installation, Update und Deinstallation.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$run = Join-Path $repository "build/tools/windows-installer/$([guid]::NewGuid().ToString('N'))"
$product = Join-Path $run 'project/probe'
function Write-File([string]$Path, [string]$Text) {
    New-Item -ItemType Directory -Path (Split-Path (Join-Path $run $Path)) -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $run $Path), $Text)
}
try {
    New-Item -ItemType Directory -Path (Join-Path $run 'project/tools/windows-release') -Force | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'Test-WindowsInstaller.ps1') (Join-Path $run 'project/tools/windows-release')
    Write-File 'project/probe/Directory.Build.props' '<Project><PropertyGroup><Version>1.2</Version><Product>Solvex Installerprobe</Product></PropertyGroup></Project>'
    Write-File 'project/probe/src/Probe.txt' 'Installierter Inhalt'
    Write-File 'project/probe/installer/Probe.Installer.wixproj' @'
<Project Sdk="WixToolset.Sdk/6.0.2">
  <PropertyGroup>
    <OutputName>Probe-$(Version)</OutputName>
    <DefineConstants>ProductVersion=$(Version);ProductName=$(Product);Source=$(MSBuildThisFileDirectory)..\src</DefineConstants>
  </PropertyGroup>
</Project>
'@
    Write-File 'project/probe/installer/Package.wxs' @'
<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">
  <Package Name="$(var.ProductName)" Manufacturer="Solvex" Version="$(var.ProductVersion)" UpgradeCode="5D2F0A8E-6E1B-4C55-9A3E-1F7B2C0D4A11">
    <MajorUpgrade DowngradeErrorMessage="Eine neuere Version ist bereits installiert." />
    <MediaTemplate EmbedCab="yes" />
    <StandardDirectory Id="ProgramFiles6432Folder">
      <Directory Id="INSTALLFOLDER" Name="Solvex Installerprobe">
        <Component><File Source="$(var.Source)\Probe.txt" /></Component>
      </Directory>
    </StandardDirectory>
  </Package>
</Wix>
'@
    $isolated = $env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted'
    $refused = $null
    try { & (Join-Path $run 'project/tools/windows-release/Test-WindowsInstaller.ps1') -Bereich probe } catch { $refused = $_.Exception.Message }
    if ($isolated -and $refused) { throw $refused }
    if (-not $isolated) {
        if ($refused -notmatch 'nur auf einem isolierten GitHub-Runner') { throw "Unerwartet: $refused" }
        $msi = @(Get-ChildItem -Path (Join-Path $run 'build/probe/installer-abnahme/*/*.msi') -File | ForEach-Object Name | Sort-Object)
        if (($msi -join ',') -ne 'Probe-0.0.1.msi,Probe-1.2.msi') { throw "Installer nicht wie erwartet gebaut: $msi" }
    }
    Write-Host "BESTANDEN: Installer-Abnahme ($(if ($isolated) { 'Installation, Update, Deinstallation' } else { 'lokal nur Bau beider Installer' }))."
    # Negativfälle hinterlassen einen Exit-Code ungleich 0; GitHub beendet pwsh-Schritte mit $LASTEXITCODE.
    $global:LASTEXITCODE = 0
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force }
}
