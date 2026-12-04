# Baut AblageLotse. Die MSI baut installer/AblageLotse.Installer.wixproj (Baustein windows-release, Stufe 4);
# Tests laufen über den Baustein project/tools/dotnet-tests/Test-Stufen.ps1.
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $projectRoot
try {
    & dotnet restore src/AblageLotse.App/AblageLotse.App.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore der Anwendung fehlgeschlagen.' }
    & dotnet build src/AblageLotse.App/AblageLotse.App.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }
}
finally { Pop-Location }
