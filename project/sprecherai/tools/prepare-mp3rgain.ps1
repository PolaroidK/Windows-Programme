#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$toolRoot = Join-Path $repoRoot 'build/sprecherai/tools/mp3rgain-3.16.1'
$archivePath = Join-Path $toolRoot 'mp3rgain.zip'
$executable = Join-Path $toolRoot 'mp3rgain.exe'
$archiveHash = 'e92d4ccc5406866574a0180b15f670dbb0ec929e8fdb6daeacd964a1e275c6fc'
$executableHash = 'd46af968865a7fa801d21b1d24d468dc0efda8c558a69fa9578513078c3cedc0'
New-Item -ItemType Directory -Path $toolRoot -Force | Out-Null
if ((Test-Path -LiteralPath $executable) -and (Get-FileHash -LiteralPath $executable).Hash.ToLowerInvariant() -eq $executableHash) { return }
if (-not (Test-Path -LiteralPath $archivePath) -or (Get-FileHash -LiteralPath $archivePath).Hash.ToLowerInvariant() -ne $archiveHash) {
    Invoke-WebRequest 'https://github.com/M-Igashi/mp3rgain/releases/download/v3.16.1/mp3rgain-v3.16.1-windows-x86_64.zip' -OutFile $archivePath
}
if ((Get-FileHash -LiteralPath $archivePath).Hash.ToLowerInvariant() -ne $archiveHash) { throw 'Die Prüfsumme des MP3-Pegelwerkzeugs stimmt nicht.' }
$archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
try {
    $entry = $archive.GetEntry('mp3rgain.exe')
    if (-not $entry) { throw 'Das MP3-Pegelwerkzeug fehlt im Archiv.' }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $executable, $true)
} finally { $archive.Dispose() }
if ((Get-FileHash -LiteralPath $executable).Hash.ToLowerInvariant() -ne $executableHash) { throw 'Die Prüfsumme des MP3-Pegelwerkzeugs stimmt nicht.' }
