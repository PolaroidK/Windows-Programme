param([switch]$Package)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$appRoot = Split-Path (Split-Path $projectRoot)
$version = ([xml]([IO.File]::ReadAllText((Join-Path $projectRoot 'Directory.Build.props')))).Project.PropertyGroup.Version
$installerName = "AblageLotse-Setup-$version-win-x64.exe"
Push-Location $projectRoot
try {
    & dotnet restore src/AblageLotse.App/AblageLotse.App.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore der Anwendung fehlgeschlagen.' }
    & dotnet restore tests/AblageLotse.Tests/AblageLotse.Tests.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore der Fachtests fehlgeschlagen.' }
    & dotnet restore tests/AblageLotse.UiTests/AblageLotse.UiTests.csproj --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore der Oberflächentests fehlgeschlagen.' }
    & dotnet build src/AblageLotse.App/AblageLotse.App.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }
    & dotnet build tests/AblageLotse.UiTests/AblageLotse.UiTests.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build der Oberflächentests fehlgeschlagen.' }
    & dotnet run --project tests/AblageLotse.Tests/AblageLotse.Tests.csproj -c Release --no-restore -- (Join-Path $appRoot 'build/ablage-lotse/test-data') (Join-Path $appRoot 'build/ablage-lotse/bin/AblageLotse.Reader/Release/net10.0-windows/win-x64/AblageLotse.Reader.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Fachtests fehlgeschlagen.' }
    & (Join-Path $PSScriptRoot 'capture.ps1') -Configuration Release
    & (Join-Path $PSScriptRoot 'verify.ps1')
    if ($Package) {
        $publish = Join-Path $appRoot 'build/ablage-lotse/installer-payload'
        $stage = Join-Path $appRoot ('build/ablage-lotse/package-' + [Guid]::NewGuid().ToString('N'))
        & dotnet publish src/AblageLotse.App/AblageLotse.App.csproj -c Release --no-restore -o $stage -p:DebugType=None -p:DebugSymbols=false
        if ($LASTEXITCODE -ne 0) { throw 'Paketierung fehlgeschlagen.' }
        Copy-Item -LiteralPath (Join-Path $projectRoot 'docs/THIRD-PARTY-NOTICES.txt') -Destination $stage
        $previous = Join-Path $appRoot ('build/ablage-lotse/previous-package-' + [Guid]::NewGuid().ToString('N'))
        foreach ($path in @($publish, $stage, $previous)) {
            if (-not ([IO.Path]::GetFullPath($path).StartsWith($appRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase))) { throw 'Paketpfad liegt außerhalb des Programmordners.' }
            if (Test-Path -LiteralPath $path) { if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Verknüpfter Paketpfad ist nicht zulässig.' } }
        }
        if (Test-Path -LiteralPath $publish) { Move-Item -LiteralPath $publish -Destination $previous }
        Move-Item -LiteralPath $stage -Destination $publish
        $compiler = @((Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'), (Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $compiler) { throw 'Inno Setup 6 fehlt. Der Installer konnte nicht erstellt werden.' }
        $setupStage = Join-Path $appRoot 'build/ablage-lotse/setup'
        & $compiler /Q ("/O" + $setupStage) (Join-Path $PSScriptRoot 'setup.iss')
        if ($LASTEXITCODE -ne 0) { throw 'Installer-Build fehlgeschlagen.' }
        $installer = Join-Path $setupStage $installerName
        if (-not (Test-Path -LiteralPath $installer)) { throw 'Der erwartete Installer fehlt.' }
        Write-Host "Installer erstellt: $installer"
    }
}
finally { Pop-Location }
