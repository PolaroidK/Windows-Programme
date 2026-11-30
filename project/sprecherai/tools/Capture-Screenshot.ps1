#requires -Version 7.0
param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\docs\screenshots\sprecherai-beispielprofil.png'),
    [int]$Width = 1320,
    [int]$Height = 1000,
    [ValidateSet('Voice','Text','Klang','Output','Contribution','ContributionText','Library')][string]$Workspace = 'Voice'
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'ScreenshotCapture\ScreenshotCapture.csproj'
$resolvedOutput = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$temporaryOutput = Join-Path ([System.IO.Path]::GetDirectoryName($resolvedOutput)) ([Guid]::NewGuid().ToString('N') + '.png')
function Remove-CaptureFile([string]$Path) {
    if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
        Remove-Item -LiteralPath $Path -Force
    } else {
        Add-Type -AssemblyName Microsoft.VisualBasic
        [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($Path,
            [Microsoft.VisualBasic.FileIO.UIOption]::OnlyErrorDialogs,
            [Microsoft.VisualBasic.FileIO.RecycleOption]::SendToRecycleBin)
    }
}
# SDK-Auswahl aus project/global.json; Ausgabe bleibt relativ zum Aufrufort.
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet run --project $project -- $temporaryOutput $Width $Height $Workspace
    if ($LASTEXITCODE -ne 0) { throw "Screenshot-Aufnahme fehlgeschlagen (dotnet ExitCode $LASTEXITCODE)." }
    if (-not (Test-Path -LiteralPath $temporaryOutput -PathType Leaf)) { throw 'Die neue Aufnahme fehlt.' }
    if (Test-Path -LiteralPath $resolvedOutput -PathType Leaf) { Remove-CaptureFile $resolvedOutput }
    Move-Item -LiteralPath $temporaryOutput -Destination $resolvedOutput
} finally {
    try {
        if (Test-Path -LiteralPath $temporaryOutput -PathType Leaf) { Remove-CaptureFile $temporaryOutput }
    } finally { Pop-Location }
}
