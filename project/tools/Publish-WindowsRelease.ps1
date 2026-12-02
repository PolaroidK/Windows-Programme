#requires -Version 7.0
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][ValidateSet('ablage-lotse','md-readedit','sprecherai','update-checker')][string]$Area,
    [string]$DestinationDirectory,
    [string]$Repository
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'WorkingFiles.ps1')
$catalog=@{
    'ablage-lotse'=@{Product='AblageLotse';VersionFile='project/ablage-lotse/Directory.Build.props';VersionProperty='Version';Artifact='AblageLotse-Setup-{0}-win-x64.exe';Local='build/ablage-lotse/setup'}
    'md-readedit'=@{Product='MD ReadEdit';VersionFile='project/md-readedit/Directory.Build.props';VersionProperty='Version';Artifact='MDReadEdit-{0}-Setup.exe';Local='build/md-readedit/delivery'}
    'sprecherai'=@{Product='SprecherAI';VersionFile='project/sprecherai/Directory.Build.props';VersionProperty='Version';Artifact='SprecherAI-{0}-Setup.exe';Local='build/sprecherai/delivery'}
    'update-checker'=@{Product='UpdateChecker';VersionFile='project/update-checker/UpdateChecker/UpdateChecker.csproj';VersionProperty='InformationalVersion';Artifact='UpdateChecker-Setup-{0}.exe';Local='build/update-checker/delivery'}
}
$product=$catalog[$Area]
[xml]$props=Get-Content -LiteralPath (Join-Path $root $product.VersionFile) -Raw
$versionNodes=@($props.SelectNodes("/Project/PropertyGroup/$($product.VersionProperty)"))
if($versionNodes.Count -ne 1 -or $versionNodes[0].InnerText -notmatch '^\d+\.\d+$'){throw 'Eine eindeutige Produktversion im Format X.Y fehlt.'}
$version=$versionNodes[0].InnerText
$tag="$Area/v$version"
$dirty=@(& git -C $root status --porcelain --untracked-files=normal)
if($LASTEXITCODE -ne 0 -or $dirty.Count){throw 'Ein sauberer Git-Arbeitsstand ist erforderlich.'}
$tagCommit=(& git -C $root rev-parse --verify "${tag}^{commit}" 2>$null).Trim()
if($LASTEXITCODE -ne 0 -or $tagCommit -notmatch '^[a-f0-9]{40}$'){throw 'Der zur Produktversion passende Bereichstag fehlt.'}
& git -C $root merge-base --is-ancestor $tagCommit HEAD
if($LASTEXITCODE -ne 0){throw 'Der Bereichstag gehört nicht zur aktuellen Historie.'}
$documentationOnly=@{
    'ablage-lotse'=@('UEBERBLICK.md','docs/ARCHITEKTUR.md')
    'md-readedit'=@('UEBERBLICK.md')
    'sprecherai'=@('UEBERBLICK.md','docs/ENTWICKLUNG.md','docs/RELEASE_NOTES.md')
    'update-checker'=@('UEBERBLICK.md')
}
$excludedDocs=@($documentationOnly[$Area] | ForEach-Object { ":(exclude,literal)project/$Area/$_" })
& git -C $root diff --quiet --no-renames $tagCommit HEAD -- "project/$Area" @excludedDocs
if($LASTEXITCODE -ne 0){throw 'Der Produktbereich hat seit dem Bereichstag Änderungen; dieser Release kann nicht abgelegt werden.'}
$name=$product.Artifact -f $version
if(-not $Repository){
    $remote=(& git -C $root remote get-url origin).Trim()
    if($LASTEXITCODE -ne 0 -or $remote -notmatch '^(?:https://github\.com/|git@github\.com:)([^/]+/[^/]+?)(?:\.git)?$'){throw 'GitHub-Repository mit -Repository angeben.'}
    $Repository=$Matches[1]
}
if($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$'){throw 'Ungültiger GitHub-Repositoryname.'}
$encodedTag=[uri]::EscapeDataString($tag)
$releaseJson=& gh api "repos/$Repository/releases/tags/$encodedTag"
if($LASTEXITCODE -ne 0){throw 'Der GitHub-Release konnte nicht gelesen werden.'}
$release=$releaseJson|ConvertFrom-Json
$assets=@($release.assets|Where-Object name -ceq $name)
if($release.draft -or $release.prerelease -or $release.tag_name -cne $tag -or $assets.Count -ne 1){throw 'Das erwartete fertige Release-Asset fehlt oder ist nicht eindeutig.'}
$asset=$assets[0]
if($asset.state -cne 'uploaded' -or $asset.digest -notmatch '^sha256:([a-fA-F0-9]{64})$'){throw 'Der veröffentlichte Installer besitzt keinen bestätigten SHA-256-Digest.'}
$expectedHash=$Matches[1].ToUpperInvariant()
$refJson=& gh api "repos/$Repository/git/ref/tags/$tag"
if($LASTEXITCODE -ne 0){throw 'Der GitHub-Tag konnte nicht gelesen werden.'}
$object=($refJson|ConvertFrom-Json).object
for($i=0;$i -lt 5 -and $object.type -eq 'tag';$i++){
    $tagJson=& gh api "repos/$Repository/git/tags/$($object.sha)"
    if($LASTEXITCODE -ne 0){throw 'Ein annotierter Tag konnte nicht aufgelöst werden.'}
    $object=($tagJson|ConvertFrom-Json).object
}
if($object.type -ne 'commit' -or $object.sha -cne $tagCommit){throw 'GitHub-Tag und lokaler Bereichstag weichen ab.'}
$destination=if($DestinationDirectory){[IO.Path]::GetFullPath($DestinationDirectory)}else{Join-Path ([Environment]::GetFolderPath('MyDocuments')) ('Releases/Windows/'+$product.Product)}
if((Test-Path -LiteralPath $destination) -and (Get-Item -LiteralPath $destination -Force).LinkType){throw 'Ein verknüpftes Auslieferungsziel ist nicht zulässig.'}
if($WhatIfPreference){[void]$PSCmdlet.ShouldProcess($destination,"Release $tag bytegeprüft ablegen");return}
$buildRoot=Join-Path $root "build/$Area"
$temporary=Join-Path $buildRoot ('release-verification-'+[guid]::NewGuid().ToString('N'))
try{
    New-Item -ItemType Directory -Path $temporary -Force|Out-Null
    & gh release download $tag --repo $Repository --pattern $name --dir $temporary
    if($LASTEXITCODE -ne 0){throw 'Das veröffentlichte Setup konnte nicht heruntergeladen werden.'}
    $download=Join-Path $temporary $name
    $hash=(Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash
    if($hash -cne $expectedHash){throw 'Der heruntergeladene Installer stimmt nicht mit dem GitHub-Digest überein.'}
    if($PSCmdlet.ShouldProcess($destination,"Bytegeprüften Release $tag ablegen")){
        New-Item -ItemType Directory -Path $destination -Force|Out-Null
        $final=Join-Path $destination $name
        $staged=Join-Path $destination ('.release-'+[guid]::NewGuid().ToString('N'))
        try{
            Copy-Item -LiteralPath $download -Destination $staged
            if((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -cne $hash){throw 'Releasekopie weicht ab.'}
            if(Test-Path -LiteralPath $final){Move-WorkingItemToRecycleBin -LiteralPath $final -Root $destination}
            Move-Item -LiteralPath $staged -Destination $final
        }finally{if(Test-Path -LiteralPath $staged){Move-WorkingItemToRecycleBin -LiteralPath $staged -Root $destination}}
        Write-Host "Release bytegleich abgelegt: $final"
    }
}finally{if(Test-Path -LiteralPath $temporary){Move-WorkingItemToRecycleBin -LiteralPath $temporary -Root $buildRoot}}
