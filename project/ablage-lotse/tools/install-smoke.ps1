$ErrorActionPreference = 'Stop'
$appRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$version = ([xml]([IO.File]::ReadAllText((Join-Path $appRoot 'project/ablage-lotse/Directory.Build.props')))).Project.PropertyGroup.Version
$testRoot = Join-Path $appRoot ('build/ablage-lotse/install-smoke-' + [Guid]::NewGuid().ToString('N'))
$installed = Join-Path $testRoot 'app'
foreach ($path in @($testRoot,$installed)) {
    if (-not ([IO.Path]::GetFullPath($path).StartsWith($appRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase))) { throw 'Ungültiger Testpfad.' }
}
New-Item -ItemType Directory -Force -Path $testRoot | Out-Null
$compiler = @((Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'), (Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Inno Setup 6 fehlt.' }
$testId = 'AblageLotse.Test.' + [Guid]::NewGuid().ToString('N')
# Die isolierte Testvariante installiert ohne UAC in den begrenzten Testordner.
# Der ausgelieferte Installer verwendet unverändert die Vorgabe "admin".
& $compiler /Q ("/DAppIdentifier=" + $testId) /DInstallPrivilege=lowest ("/O" + $testRoot) (Join-Path $PSScriptRoot 'setup.iss')
if ($LASTEXITCODE -ne 0) { throw 'Testinstaller konnte nicht erstellt werden.' }
$setup = Join-Path $testRoot "AblageLotse-Setup-$version-win-x64.exe"
foreach ($iteration in @(1,2)) {
    $arguments = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS',('/DIR="' + $installed + '"'),('/LOG="' + (Join-Path $testRoot "install-$iteration.log") + '"'))
    $process = Start-Process -FilePath $setup -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw 'Testinstallation fehlgeschlagen.' }
    $uninstallKey = Get-ItemProperty -LiteralPath ("HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\" + $testId + '_is1')
    if ($uninstallKey.DisplayVersion -ne $version) { throw 'Die installierte Versionsanzeige weicht ab.' }
}
foreach ($name in @('AblageLotse.App.exe','AblageLotse.App.dll','AblageLotse.Core.dll','AblageLotse.Reader.exe','AblageLotse.Reader.dll','THIRD-PARTY-NOTICES.txt')) {
    if ((Get-FileHash -LiteralPath (Join-Path $installed $name)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $appRoot "build/ablage-lotse/installer-payload/$name" )).Hash) { throw "Installierte Datei weicht ab: $name" }
}
$check = Join-Path $testRoot 'self-check.txt'
$profile = Join-Path $testRoot 'profile'
New-Item -ItemType Directory -Force -Path $profile | Out-Null
[IO.File]::WriteAllText((Join-Path $profile '.ablagelotse-ui-profile'), 'AblageLotse synthetic profile v1')
$fixture = Join-Path $appRoot 'build/ablage-lotse/ui-fixture-topics'
$process = Start-Process -FilePath (Join-Path $installed 'AblageLotse.App.exe') -ArgumentList @('--self-check',('"' + $check + '"'),'--repo',('"' + $fixture + '"'),'--profile',('"' + $profile + '"')) -WindowStyle Hidden -PassThru
if (-not $process.WaitForExit(60000)) { $process.Kill(); throw 'Installierte Anwendung reagiert nicht.' }
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $check) -or -not ([IO.File]::ReadAllText($check)).StartsWith('OK:')) { throw 'Installierte Anwendung hat den Selbsttest nicht bestanden.' }
if (Test-Path -LiteralPath (Join-Path $installed 'AblageLotse.UiTests.exe')) { throw 'Prüfcode gehört nicht in die Auslieferung.' }
$uninstall = Start-Process -FilePath (Join-Path $installed 'unins000.exe') -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -WindowStyle Hidden -Wait -PassThru
if ($uninstall.ExitCode -ne 0) { throw 'Testdeinstallation fehlgeschlagen.' }
$deadline = [DateTime]::UtcNow.AddSeconds(20)
while ((Test-Path -LiteralPath (Join-Path $installed 'AblageLotse.App.exe')) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 200 }
if (Test-Path -LiteralPath (Join-Path $installed 'AblageLotse.App.exe')) { throw 'Programmdateien wurden nicht entfernt.' }
if (-not (Test-Path -LiteralPath (Join-Path $profile 'settings.json')) -or -not (Test-Path -LiteralPath (Join-Path $fixture 'Radio/SPCast-AutoDJ-Hilfe.md'))) { throw 'Archiv oder Profil wurde unerwartet entfernt.' }
if (Test-Path -LiteralPath ("HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\" + $testId + '_is1')) { throw 'Test-Registrierung wurde nicht entfernt.' }
'OK: Installation, erneute Installation, Selbsttest der installierten Ausgabe, Payload-Abgleich und Deinstallation; Archiv und Profil erhalten.' | Set-Content -LiteralPath (Join-Path $testRoot 'result.txt') -Encoding utf8
Write-Host "Installationstest erfolgreich: $testRoot"
