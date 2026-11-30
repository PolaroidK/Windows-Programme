#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$SkipDesktopExport,
    [switch]$ExportRelease,
    [string]$DesktopReleaseDirectory,
    [string]$InnoCompiler
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$projectRoot = Join-Path $repoRoot 'project/sprecherai'
$buildRoot = Join-Path $repoRoot 'build/sprecherai'
$distRoot = Join-Path $repoRoot 'build/sprecherai/delivery'
$runName = [Guid]::NewGuid().ToString('N')
$appOutput = Join-Path $buildRoot ('publish/' + $runName)
$compilerOutput = Join-Path $buildRoot ('installer/' + $runName)
$artifactsRoot = Join-Path $buildRoot ('artifacts/' + $runName)
if ($InnoCompiler) { $InnoCompiler = [IO.Path]::GetFullPath($InnoCompiler) }
if (-not $DesktopReleaseDirectory) {
    $DesktopReleaseDirectory = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Releases/Windows/SprecherAI'
}
function Assert-Native([string]$message) { if ($LASTEXITCODE -ne 0) { throw "$message (Exitcode $LASTEXITCODE)." } }
Push-Location $projectRoot
try {
    New-Item -ItemType Directory -Path $buildRoot, $distRoot, $compilerOutput -Force | Out-Null
    dotnet restore SprecherAI.sln --runtime win-x64 -p:SelfContained=true "-p:ArtifactsPath=$artifactsRoot"
    Assert-Native 'Restore fehlgeschlagen'
    dotnet build SprecherAI.sln -c Release --no-restore "-p:ArtifactsPath=$artifactsRoot"
    Assert-Native 'Build fehlgeschlagen'
    dotnet publish src/SprecherAI.App/SprecherAI.App.csproj -c Release --no-restore -r win-x64 --self-contained true "-p:ArtifactsPath=$artifactsRoot" -p:DebugType=None -p:DebugSymbols=false --output $appOutput
    Assert-Native 'Self-contained-Publish fehlgeschlagen'
    foreach ($required in @('SprecherAI.App.exe', 'SprecherAI.Engine.ElevenLabs.dll', 'coreclr.dll', 'hostfxr.dll', 'PresentationFramework.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $appOutput $required) -PathType Leaf)) { throw "Benötigte Laufzeitdatei fehlt: $required" }
    }
    $forbidden = Get-ChildItem -LiteralPath $appOutput -Recurse -File | Where-Object { $_.Name -match '(?i)(parler|piper|qwen|torch|cuda|onnx|python|app-settings\.json|voice-favorites\.json|voices-de-v1\.json)' }
    if ($forbidden) { throw "Unerwartete lokale Engine-Datei im App-Paket: $($forbidden[0].FullName)" }
    $runtimeConfig = Get-Content (Join-Path $appOutput 'SprecherAI.App.runtimeconfig.json') -Raw | ConvertFrom-Json
    if ($runtimeConfig.runtimeOptions.framework -or $runtimeConfig.runtimeOptions.frameworks -or -not $runtimeConfig.runtimeOptions.includedFrameworks) { throw 'Die App benötigt entgegen der Auslieferungsvorgabe eine externe .NET-Laufzeit.' }
    if (-not $InnoCompiler) {
        $candidates = @(
            (Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6/ISCC.exe')
        )
        $InnoCompiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if (-not $InnoCompiler) { throw 'Inno Setup ab 6.7.1 fehlt. Einen vorhandenen Compiler über -InnoCompiler angeben.' }
    $history = Join-Path (Split-Path -Parent $InnoCompiler) 'whatsnew.htm'
    $versions = if (Test-Path -LiteralPath $history) { [regex]::Matches([IO.File]::ReadAllText($history), '<a name="(?<version>\d+\.\d+\.\d+)">') | ForEach-Object { [version]$_.Groups['version'].Value } }
    $compilerVersion = $versions | Sort-Object -Descending | Select-Object -First 1
    if (-not $compilerVersion -or $compilerVersion -lt [version]'6.7.1') { throw 'Der Compiler muss Inno Setup ab 6.7.1 sein.' }
    [xml]$props = Get-Content Directory.Build.props -Raw
    $appVersion = [string]$props.Project.PropertyGroup.Version
    $assemblyVersion = [string]$props.Project.PropertyGroup.AssemblyVersion
    if ($appVersion -notmatch '^\d+\.\d+$' -or $assemblyVersion -ne "$appVersion.0.0") { throw 'Produkt- und Assemblyversion sind inkonsistent.' }
    & $InnoCompiler /Qp "/DAppVersion=$appVersion" "/DAssemblyVersion=$assemblyVersion" "/DProjectRoot=$projectRoot" "/DAppSource=$appOutput" "/DBuildOutputDir=$compilerOutput" (Join-Path $projectRoot 'installer/SprecherAI.iss')
    Assert-Native 'Installerbau fehlgeschlagen'
    $name = "SprecherAI-$appVersion-Setup.exe"
    $setup = Join-Path $distRoot $name
    Copy-Item -LiteralPath (Join-Path $compilerOutput $name) -Destination $setup -Force
    $metadata = [Diagnostics.FileVersionInfo]::GetVersionInfo($setup)
    if ($metadata.ProductVersion.Trim() -ne $appVersion) { throw 'Setup-Version stimmt nicht.' }
    if ($ExportRelease -and -not $SkipDesktopExport) {
        New-Item -ItemType Directory -Path $DesktopReleaseDirectory -Force | Out-Null
        $destination = Join-Path $DesktopReleaseDirectory $name
        Copy-Item -LiteralPath $setup -Destination $destination -Force
        if ((Get-FileHash -LiteralPath $setup).Hash -ne (Get-FileHash -LiteralPath $destination).Hash) { throw 'Die Windows-Ablage ist nicht bytegleich.' }
    }
    Write-Host "Fertig: $setup"
} finally { Pop-Location }
