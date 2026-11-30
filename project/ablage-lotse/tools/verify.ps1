$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$rulesPath = Join-Path $repoRoot 'agent-rules.json'
function Test-UniqueJsonKeys([System.Text.Json.JsonElement]$element) {
    if ($element.ValueKind -eq [System.Text.Json.JsonValueKind]::Object) {
        $keys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($property in $element.EnumerateObject()) {
            if (-not $keys.Add($property.Name)) { throw 'Doppelter Objektschlüssel in der Regeldatei.' }
            Test-UniqueJsonKeys $property.Value
        }
    }
    elseif ($element.ValueKind -eq [System.Text.Json.JsonValueKind]::Array) {
        foreach ($item in $element.EnumerateArray()) { Test-UniqueJsonKeys $item }
    }
}
$json = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($rulesPath))
try { Test-UniqueJsonKeys $json.RootElement } finally { $json.Dispose() }
$rules = Get-Content -LiteralPath $rulesPath -Raw | ConvertFrom-Json
if ($rules.schema_version -ne 1 -or $rules.area_rules.scope -notcontains 'project/ablage-lotse') { throw 'Projektregeln sind unvollständig.' }
if ($rules.standard_source.version -ne $rules.common_standard.version -or $rules.standard_source.sha256 -notmatch '^[a-f0-9]{64}$') { throw 'Standardherkunft ist unvollständig oder widersprüchlich.' }
if (-not ([IO.File]::ReadAllText((Join-Path $repoRoot 'AGENTS.md'))).Contains('[agent-rules.json](agent-rules.json)') -or (Test-Path -LiteralPath (Join-Path $repoRoot 'agents-rules.json'))) { throw 'Der Agenteneinstieg verwendet nicht eindeutig agent-rules.json.' }
$setup = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'setup.iss'))
$productVersion = ([xml]([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Directory.Build.props')))).Project.PropertyGroup.Version
if ($productVersion -notmatch '^\d+\.\d+$' -or -not $setup.Contains('#define AppVersion "' + $productVersion + '"')) { throw 'Produkt und Installer müssen dieselbe Version im Format X.X verwenden.' }
foreach ($contract in @('DefaultDirName={autopf}\AblageLotse','DisableDirPage=no','#define InstallPrivilege "admin"','PrivilegesRequired={#InstallPrivilege}','Source: "..\..\..\build\ablage-lotse\installer-payload\*"')) {
    if (-not $setup.Contains($contract)) { throw "Installationsvorgabe fehlt: $contract" }
}
$packaging = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'build.ps1'))
if ($packaging -match 'Compress-Archive') { throw 'Portable Auslieferung ist nicht vorgesehen.' }
if (($packaging + $setup) -match '\bdist\b') { throw 'Eine dist-Ablage ist nicht vorgesehen.' }
$agentFiles = @(Get-ChildItem -LiteralPath $repoRoot -Filter 'AGENTS.md' -Recurse -File | Where-Object { $_.FullName -notlike ($repoRoot + '\build\*') })
if ($agentFiles.Count -ne 1 -or $agentFiles[0].Directory.FullName -ne $repoRoot) { throw 'Es darf nur eine AGENTS.md im Repository-Stamm geben.' }
$readmes = @(Get-ChildItem -LiteralPath $repoRoot -Recurse -File | Where-Object { $_.Name -match '^readme(?:\..*)?$' -and $_.FullName -notlike ($repoRoot + '\build\*') -and $_.FullName -notlike ($repoRoot + '\.git\*') })
if ($readmes.Count -ne 1 -or $readmes[0].FullName -ne (Join-Path $repoRoot 'README.md')) { throw 'Genau eine eigene README.md im Stamm ist erforderlich.' }
$documents = @((Join-Path $repoRoot 'README.md')) + @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'project/docs') -Filter '*.md' | Select-Object -ExpandProperty FullName)
$links = 0
foreach ($document in $documents) {
    $text = [IO.File]::ReadAllText($document)
    foreach ($match in [regex]::Matches($text, '\]\(([^)]+)\)|src="([^"]+)"')) {
        $target = if ($match.Groups[1].Success) { $match.Groups[1].Value } else { $match.Groups[2].Value }
        if ($target -match '^[a-zA-Z]+:' -or $target.StartsWith('#')) { continue }
        $target = [Uri]::UnescapeDataString($target.Split('#')[0])
        if (-not (Test-Path -LiteralPath (Join-Path (Split-Path $document) $target))) { throw "Fehlender Dokumentationslink in $document : $target" }
        $links++
    }
}
Write-Host "Regeln, Agenteneinstieg und $links lokale Dokumentationslinks geprüft."
