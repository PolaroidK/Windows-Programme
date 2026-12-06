# Erzeugt die Vorschaubilder unter build/ablage-lotse/screenshots/ aus dem Vorschauwerkzeug.
$ErrorActionPreference = 'Stop'
$appRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$target = Join-Path $appRoot 'build/ablage-lotse/screenshots'
$env:ABLAGELOTSE_VORSCHAU = $target
try {
    & dotnet run --project (Join-Path $PSScriptRoot 'AblageLotse.Preview/AblageLotse.Preview.csproj') -c Release -- --vorschau
    if ($LASTEXITCODE -ne 0) { throw 'Vorschau fehlgeschlagen.' }
}
finally { Remove-Item Env:ABLAGELOTSE_VORSCHAU -ErrorAction SilentlyContinue }
Write-Host "Vorschaubilder erstellt: $target"
