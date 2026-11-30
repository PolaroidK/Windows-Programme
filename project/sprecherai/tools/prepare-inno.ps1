#requires -Version 7.0
$ErrorActionPreference='Stop'
$repoRoot=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$tools=Join-Path $repoRoot 'build/sprecherai/tools'
$archivePath=Join-Path $tools 'tools.innosetup.7.1.0.nupkg'
$compilerRoot=Join-Path $tools 'InnoCompiler-7.1.0'
$expected='aad15c662593c6f5656457a5c001f4591babd72820cacf63f9706d4af5d93b75'
New-Item -ItemType Directory -Path $tools -Force | Out-Null
if (-not (Test-Path -LiteralPath $archivePath) -or (Get-FileHash -LiteralPath $archivePath).Hash.ToLowerInvariant() -ne $expected) {
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/7.1.0/tools.innosetup.7.1.0.nupkg' -OutFile $archivePath
}
if ((Get-FileHash -LiteralPath $archivePath).Hash.ToLowerInvariant() -ne $expected) { throw 'Die Compiler-Prüfsumme stimmt nicht.' }
$archive=[IO.Compression.ZipFile]::OpenRead($archivePath)
try {
    foreach($entry in $archive.Entries) {
        if(-not $entry.FullName.StartsWith('tools/') -or $entry.FullName.EndsWith('/')) {continue}
        $destination=[IO.Path]::GetFullPath((Join-Path $compilerRoot $entry.FullName.Substring(6)))
        if(-not $destination.StartsWith([IO.Path]::GetFullPath($compilerRoot)+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {throw 'Ungültiger Pfad im Compilerpaket.'}
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$destination,$true)
    }
} finally { $archive.Dispose() }
$compiler=Join-Path $compilerRoot 'ISCC.exe'
$signature=Get-AuthenticodeSignature -LiteralPath $compiler
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike '*Pyrsys*') {throw 'Die Signatur des Installer-Compilers ist ungültig.'}
Write-Host 'Inno Setup 7.1.0 nur als Buildwerkzeug entpackt und geprüft; keine Windows-Installation.'
