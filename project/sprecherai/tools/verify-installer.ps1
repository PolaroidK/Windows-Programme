#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$InstallerPath
)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Die Installer-Lebenszyklusprüfung ist ausschließlich auf einem frischen gehosteten GitHub-Runner erlaubt.'
}
$installer = [IO.Path]::GetFullPath($InstallerPath)
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw "Installer fehlt: $installer" }

if ([string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) { throw 'Die isolierte Runner-Umgebung fehlt.' }
$runnerRoot = [IO.Path]::GetFullPath($env:RUNNER_TEMP).TrimEnd([IO.Path]::DirectorySeparatorChar)
$testRoot = Join-Path $runnerRoot ('SprecherAI-install-' + [Guid]::NewGuid().ToString('N'))
$installDir = Join-Path $testRoot 'app'
$installLog = Join-Path $testRoot 'install.log'
$updateLog = Join-Path $testRoot 'update.log'
$uninstallLog = Join-Path $testRoot 'uninstall.log'
$dataRoot = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'SprecherAI'
$mediaId = [Guid]::NewGuid()
$projectId = [Guid]::NewGuid()
$jingle = Join-Path $dataRoot ('media-library\' + $mediaId.ToString('N') + '.wav')
$libraryIndex = Join-Path $dataRoot 'media-library\index.json'
$contribution = Join-Path $dataRoot ('projects\contributions\' + $projectId.ToString('N') + '.json')
$sentinels = @(
    (Join-Path $dataRoot ('projects\ci-' + [Guid]::NewGuid().ToString('N') + '.txt')),
    (Join-Path $dataRoot ('output\ci-' + [Guid]::NewGuid().ToString('N') + '.txt')),
    $jingle, $libraryIndex, $contribution
)
$legacyModel = Join-Path $dataRoot ('models\ci-' + [Guid]::NewGuid().ToString('N') + '.bin')
$activeProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()

function Assert-TestTarget([string]$path) {
    $resolved = [IO.Path]::GetFullPath($path)
    $expectedData = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'SprecherAI'))
    if ($resolved -eq $expectedData) { return }
    if (-not $resolved.StartsWith($runnerRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -notmatch '^SprecherAI-install-[a-f0-9]{32}$') { throw "Unsicheres CI-Testziel: $resolved" }
}
Assert-TestTarget $testRoot
Assert-TestTarget $dataRoot
if (Test-Path -LiteralPath $dataRoot) { throw "Der isolierte CI-Lauf erwartet ein frisches Windows-Profil: $dataRoot" }
New-Item -ItemType Directory -Path (Split-Path -Parent $sentinels[0]), (Split-Path -Parent $sentinels[1]), (Split-Path -Parent $legacyModel), (Split-Path -Parent $jingle), (Split-Path -Parent $contribution), $testRoot -Force | Out-Null
foreach ($sentinel in $sentinels) { [IO.File]::WriteAllText($sentinel, 'synthetische CI-Testdatei') }
[IO.File]::WriteAllBytes($jingle, [Convert]::FromBase64String('UklGRigAAABXQVZFZm10IBAAAAABAAEAQB8AAIA+AAACABAAZGF0YQQAAAAAAAAA'))
$jingleHash = (Get-FileHash -LiteralPath $jingle).Hash
@{ Version = 1; Media = @(@{ Id = $mediaId; Name = 'Synthetischer CI-Jingle'; FileName = $mediaId.ToString('N') + '.wav'; Sha256 = $jingleHash; DurationSeconds = 0.00025; Speech = $null }) } |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $libraryIndex -Encoding utf8
@{ Version = 1; Project = @{ Id = $projectId; Name = 'Synthetischer CI-Beitrag'; Format = 'WAV'; Parts = @(@{ Id = [Guid]::NewGuid(); Name = 'Intro'; MediaId = $mediaId; Speech = $null; StartSeconds = 0; EndSeconds = $null; GainDb = 0; Transition = 0; TransitionSeconds = 0 }) } } |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $contribution -Encoding utf8
$sentinelHashes = @{}
foreach ($sentinel in $sentinels) { $sentinelHashes[$sentinel] = (Get-FileHash -LiteralPath $sentinel).Hash }
[IO.File]::WriteAllText($legacyModel, 'synthetisches Altmodell')

function Assert-PreservedFiles([string]$stage) {
    foreach ($sentinel in $sentinels) {
        if (-not (Test-Path -LiteralPath $sentinel -PathType Leaf) -or (Get-FileHash -LiteralPath $sentinel).Hash -ne $sentinelHashes[$sentinel]) {
            throw "Nutzerdaten wurden bei $stage verändert oder gelöscht: $sentinel"
        }
    }
    Write-Host "Datenbewahrung geprüft ($stage): Projekt, Export, Jingle, Bibliotheksindex und Beitrag sind bytegleich."
}

function Invoke-Setup([string]$logPath) {
    Write-Host "Starte stille Setup-Prüfung: $logPath"
    $process = Start-Process -FilePath $installer -WindowStyle Hidden -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/DIR=$installDir", "/LOG=$logPath") -PassThru
    $activeProcesses.Add($process)
    if (-not $process.WaitForExit(180000)) {
        Stop-ProcessTree $process
        throw "Setup reagiert nicht innerhalb von drei Minuten; Protokoll: $logPath"
    }
    if ($process.ExitCode -ne 0) { throw "Setup fehlgeschlagen (Exitcode $($process.ExitCode)); Protokoll: $logPath" }
    Write-Host "Setup-Prüfung beendet: $logPath"
}

function Stop-ProcessTree([Diagnostics.Process]$process) {
    if (-not $process.HasExited) {
        & "$env:SystemRoot\System32\taskkill.exe" /PID $process.Id /T /F | Out-Null
        $process.WaitForExit(10000) | Out-Null
    }
}

try {
    Invoke-Setup $installLog
    $app = Join-Path $installDir 'SprecherAI.App.exe'
    if (-not (Test-Path -LiteralPath $app -PathType Leaf)) { throw 'Installierte App-Datei fehlt.' }
    if (Test-Path -LiteralPath $legacyModel) { throw 'Alte Modellgewichte wurden beim Produktwechsel nicht entfernt.' }
    Assert-PreservedFiles 'Installation'

    Write-Host 'Starte installierte App für den CI-Startnachweis.'
    # Der Startnachweis bleibt offline; der Kindprozess darf keine Live-API kontaktieren.
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $app
    $startInfo.UseShellExecute = $false
    $startInfo.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($proxyName in @('HTTP_PROXY','HTTPS_PROXY','ALL_PROXY')) { $startInfo.Environment[$proxyName] = 'http://127.0.0.1:1' }
    $startInfo.Environment['NO_PROXY'] = ''
    $appProcess = [Diagnostics.Process]::Start($startInfo)
    $activeProcesses.Add($appProcess)
    Start-Sleep -Seconds 3
    if ($appProcess.HasExited) { throw "Die installierte App wurde beim Start beendet (Exitcode $($appProcess.ExitCode))." }
    if (-not $appProcess.CloseMainWindow()) { Stop-ProcessTree $appProcess }
    else { Wait-Process -Id $appProcess.Id -Timeout 5 -ErrorAction SilentlyContinue; if (-not $appProcess.HasExited) { Stop-ProcessTree $appProcess } }

    Invoke-Setup $updateLog
    Assert-PreservedFiles 'Aktualisierung'

    $uninstaller = Join-Path $installDir 'unins000.exe'
    if (-not (Test-Path -LiteralPath $uninstaller -PathType Leaf)) { throw 'Uninstaller fehlt.' }
    Write-Host 'Starte stille Deinstallationsprüfung.'
    $remove = Start-Process -FilePath $uninstaller -WindowStyle Hidden -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$uninstallLog") -PassThru
    $activeProcesses.Add($remove)
    if (-not $remove.WaitForExit(180000)) {
        Stop-ProcessTree $remove
        throw "Deinstallation reagiert nicht innerhalb von drei Minuten; Protokoll: $uninstallLog"
    }
    if ($remove.ExitCode -ne 0) { throw "Deinstallation fehlgeschlagen (Exitcode $($remove.ExitCode)); Protokoll: $uninstallLog" }
    if (Test-Path -LiteralPath $app) { throw 'Die App-Datei blieb nach der Deinstallation zurück.' }
    Assert-PreservedFiles 'Deinstallation'

    Write-Host 'Isolierte Installation, App-Start, Aktualisierung, Deinstallation und Erhalt synthetischer Nutzerdaten bestanden.'
}
finally {
    foreach ($process in $activeProcesses) { Stop-ProcessTree $process }
    foreach ($path in @($testRoot, $dataRoot)) {
        Assert-TestTarget $path
        if (Test-Path -LiteralPath $path) {
            try { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction Stop }
            catch { Write-Warning "Temporäre CI-Testdaten konnten nicht bereinigt werden: $path ($($_.Exception.Message))" }
        }
    }
}
