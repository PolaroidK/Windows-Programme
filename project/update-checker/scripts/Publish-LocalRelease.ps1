#requires -Version 7.0
[CmdletBinding(SupportsShouldProcess)]
param([string]$DestinationDirectory,[string]$Repository)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
. "$PSScriptRoot/WorkingFiles.ps1"
$dirty=@(& git -C $root status --porcelain --untracked-files=normal)
if($LASTEXITCODE -ne 0 -or $dirty.Count){throw 'Nur einen sauberen veröffentlichten Release-Stand ablegen.'}
$tags=@(& git -C $root tag --points-at HEAD --list 'update-checker/v*')
if($LASTEXITCODE -ne 0 -or $tags.Count -ne 1 -or $tags[0] -notmatch '^update-checker/v(\d+\.\d+)$'){throw 'HEAD benötigt genau einen Versionstag im Format update-checker/vX.Y.'}
$tag=$tags[0]
$version=$Matches[1]
$properties=[xml](Get-Content (Join-Path $root 'project/update-checker/UpdateChecker/UpdateChecker.csproj') -Raw)
if($properties.Project.PropertyGroup.InformationalVersion -ne $version){throw 'Produktversion und Tag weichen ab.'}
$name="UpdateChecker-Setup-$version.exe"
$local=Join-Path $root ('build/update-checker/delivery/'+$name)
if(-not (Test-Path -LiteralPath $local -PathType Leaf)){throw 'Lokales Setup fehlt.'}
if(-not $Repository){
    $remote=(& git -C $root remote get-url origin).Trim()
    if($LASTEXITCODE -ne 0 -or $remote -notmatch '^(?:https://github\.com/|git@github\.com:)([^/]+/[^/]+?)(?:\.git)?$'){throw 'GitHub-Repository über -Repository angeben.'}
    $Repository=$Matches[1]
}
$json=& gh api "repos/$Repository/releases/tags/$tag"
if($LASTEXITCODE -ne 0){throw 'GitHub-Release nicht abrufbar; Anmeldung und Rechte prüfen.'}
$release=$json|ConvertFrom-Json
if($release.draft -or $release.prerelease -or @($release.assets).Count -ne 1 -or $release.assets[0].name -ne $name){throw 'Erwartetes fertiges Release mit genau einer Setup-EXE fehlt.'}
$json=& gh api "repos/$Repository/git/ref/tags/$tag"
if($LASTEXITCODE -ne 0){throw 'GitHub-Versionstag nicht abrufbar.'}
$object=($json|ConvertFrom-Json).object
while($object.type -eq 'tag'){
    $json=& gh api "repos/$Repository/git/tags/$($object.sha)"
    if($LASTEXITCODE -ne 0){throw 'Annotierter Tag nicht auflösbar.'}
    $object=($json|ConvertFrom-Json).object
}
$head=(& git -C $root rev-parse HEAD).Trim()
if($LASTEXITCODE -ne 0 -or $object.type -ne 'commit' -or $object.sha -ne $head){throw 'GitHub-Tag und lokaler Quellstand weichen ab.'}
$destination=if($DestinationDirectory){[IO.Path]::GetFullPath($DestinationDirectory)}else{Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Releases/Windows/UpdateChecker'}
if((Test-Path -LiteralPath $destination) -and @(Get-ChildItem -LiteralPath $destination -Force|Where-Object Name -ne $name).Count){throw 'Unerwartete Dateien in der Releaseablage; zuerst gezielt prüfen.'}
if($WhatIfPreference){[void]$PSCmdlet.ShouldProcess($destination,"GitHub-Bytes prüfen und Release $tag ablegen");return}
$temporary=Join-Path $root ('build/update-checker/release-verification-'+[guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $temporary -Force|Out-Null
    & gh release download $tag --repo $Repository --pattern $name --dir $temporary
    if($LASTEXITCODE -ne 0){throw 'Veröffentlichtes Setup nicht herunterladbar.'}
    $download=Join-Path $temporary $name
    $hash=(Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash
    if((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $hash){throw 'GitHub-Setup und lokales Setup weichen ab.'}
    if($PSCmdlet.ShouldProcess($destination,"Bytegeprüftes Release $tag ablegen")){
        New-Item -ItemType Directory -Path $destination -Force|Out-Null
        $target=Join-Path $destination $name
        if(Test-Path -LiteralPath $target){Move-WorkingItemToRecycleBin -LiteralPath $target -Root $destination}
        Copy-Item -LiteralPath $download -Destination $target
        if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $hash){throw 'Releasekopie weicht ab.'}
        Write-Host "Gegen GitHub geprüft und abgelegt: $target"
    }
} finally {Move-WorkingItemToRecycleBin -LiteralPath $temporary -Root (Join-Path $root 'build/update-checker')}
