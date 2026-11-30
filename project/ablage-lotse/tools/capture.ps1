param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$appRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$fixtureRoot = Join-Path $appRoot 'build/ablage-lotse/ui-fixture-topics'
New-Item -ItemType Directory -Force -Path $fixtureRoot | Out-Null
[IO.File]::WriteAllText((Join-Path $fixtureRoot '.ablagelotse-ui-fixture'), 'AblageLotse synthetic fixture v1')
if (-not (Test-Path -LiteralPath (Join-Path $fixtureRoot '.git'))) {
    & git -C $fixtureRoot init -b main | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Testarchiv konnte nicht initialisiert werden.' }
}
foreach ($area in @('Eingang','Persönliches','Radio','Knuddels','GitHub','Android','Archiv')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $fixtureRoot $area) | Out-Null
    # Frühere automatisch erzeugte Übersichten ausschließlich aus dem synthetischen Testarchiv entfernen.
    foreach ($overviewName in @('README.md','INDEX.md')) {
        $overviewPath = Join-Path $fixtureRoot ($area + '/' + $overviewName)
        if (Test-Path -LiteralPath $overviewPath) { Remove-Item -LiteralPath $overviewPath }
    }
}
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'Radio/SPCast-AutoDJ-Hilfe.md'), '# Handbuch zum Nachschlagen. Synthetisches Beispiel.')
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'Knuddels/Checkliste.md'), '# Wiederverwendbare Checkliste')
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'Eingang/Notiz.json'), '{"beispiel":true}')
$nested = Join-Path $fixtureRoot 'Knuddels/Radio/Sendung'
New-Item -ItemType Directory -Force -Path $nested | Out-Null
1..35 | ForEach-Object { [IO.File]::WriteAllText((Join-Path $nested ('Sendungsplan-{0:D2}.md' -f $_)), '# Synthetische Sendungsvorlage') }
New-Item -ItemType Directory -Force -Path (Join-Path $fixtureRoot 'Knuddels/Radio/Gestaltung') | Out-Null
Copy-Item -LiteralPath (Join-Path $appRoot 'project/ablage-lotse/src/AblageLotse.App/Assets/logo.png') -Destination (Join-Path $fixtureRoot 'Knuddels/Radio/Logo-Beispiel.png')
New-Item -ItemType Directory -Force -Path (Join-Path $fixtureRoot 'AblageLotse') | Out-Null
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'AblageLotse/Programm.cs'), '// Gehört nicht in die Archivansicht.')
$exe = Join-Path $appRoot "build/ablage-lotse/bin/AblageLotse.UiTests/$Configuration/net10.0-windows/win-x64/AblageLotse.UiTests.exe"
if (-not (Test-Path -LiteralPath $exe)) { throw "Build fehlt: $exe" }
foreach ($view in @(@{Name='light';Theme='light';Folder=''}, @{Name='overview';Theme='dark';Folder=''}, @{Name='dark';Theme='dark';Folder='Knuddels/Radio/Sendung';Select='Sendungsplan-01.md'}, @{Name='compact';Theme='dark';Folder='Knuddels/Radio/Sendung';Select='Sendungsplan-01.md';Compact='true'}, @{Name='busy';Theme='dark';Folder='';Busy='true';Compact='true'}, @{Name='drag';Theme='dark';Folder='Knuddels/Radio';Select='Logo-Beispiel.png';DropTarget='Gestaltung'})) {
    $theme = $view.Theme
    $image = Join-Path $appRoot ("build/ablage-lotse/screenshots/ablagelotse-" + $view.Name + '.png')
    New-Item -ItemType Directory -Force -Path (Split-Path $image) | Out-Null
    $profile = Join-Path $appRoot "build/ablage-lotse/ui-profile-topics-$theme"
    New-Item -ItemType Directory -Force -Path $profile | Out-Null
    [IO.File]::WriteAllText((Join-Path $profile '.ablagelotse-ui-profile'), 'AblageLotse synthetic profile v1')
    $importedFixture = Join-Path $fixtureRoot 'Radio/Neue-Hilfe.txt'
    if (Test-Path -LiteralPath $importedFixture) { Remove-Item -LiteralPath $importedFixture }
    $unicodeFixture = Join-Path $fixtureRoot 'Radio/Grüße März Hilfe.md'
    if (Test-Path -LiteralPath $unicodeFixture) { Remove-Item -LiteralPath $unicodeFixture }
    foreach ($stale in @('.error.txt','.checks.txt')) { if (Test-Path -LiteralPath ($image + $stale)) { Remove-Item -LiteralPath ($image + $stale) } }
    $arguments = @('--capture', ('"' + $image + '"'), '--repo', ('"' + $fixtureRoot + '"'), '--profile', ('"' + $profile + '"'), '--theme', $theme, '--ui-test')
    if ($view.Folder) { $arguments += @('--folder', ('"' + $view.Folder + '"')) }
    if ($view.Select) { $arguments += @('--select', ('"' + $view.Select + '"')) }
    if ($view.Compact) { $arguments += @('--compact', $view.Compact) }
    if ($view.Busy) { $arguments += @('--busy', $view.Busy) }
    if ($view.DropTarget) { $arguments += @('--drop-target', $view.DropTarget) }
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(60000)) { $process.Kill(); throw 'Zeitlimit der WPF-Prüfung überschritten.' }
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $image) -or -not (Test-Path -LiteralPath ($image + '.checks.txt'))) {
        if (Test-Path -LiteralPath ($image + '.error.txt')) { Get-Content -LiteralPath ($image + '.error.txt') }
        throw 'Isolierte WPF-Prüfung fehlgeschlagen.'
    }
    Write-Host ("WPF-Aufnahme und Prüfung erfolgreich: " + $view.Name)
}
