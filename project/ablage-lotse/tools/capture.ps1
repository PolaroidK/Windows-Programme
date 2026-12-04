# Erzeugt die Vorschaubilder unter build/ablage-lotse/screenshots/ aus den Ansichtsprüfungen der Oberflächentests.
$ErrorActionPreference = 'Stop'
$appRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$target = Join-Path $appRoot 'build/ablage-lotse/screenshots'
$env:ABLAGELOTSE_VORSCHAU = $target
try {
    & dotnet test (Join-Path $PSScriptRoot '../tests/AblageLotse.UiTests/AblageLotse.UiTests.csproj') -c Release --filter 'FullyQualifiedName~AblageLotse.UiTests.OberflaechenTests.Ansicht'
    if ($LASTEXITCODE -ne 0) { throw 'Ansichtsprüfung fehlgeschlagen.' }
}
finally { Remove-Item Env:ABLAGELOTSE_VORSCHAU -ErrorAction SilentlyContinue }
Write-Host "Vorschaubilder erstellt: $target"
