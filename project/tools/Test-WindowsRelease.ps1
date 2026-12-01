$ErrorActionPreference='Stop'
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$workspace=Join-Path $repoRoot 'build/windows-release-tests'
New-Item -ItemType Directory -Path $workspace -Force|Out-Null
$fixtures=Join-Path $workspace ('windows-export-tests-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtures|Out-Null
$source=$PSScriptRoot
$products=@(
 @{Area='ablage-lotse';VersionFile='project/ablage-lotse/Directory.Build.props';Property='Version';Local='build/ablage-lotse/setup';Name='AblageLotse-Setup-1.1-win-x64.exe';Version='1.1'},
 @{Area='md-readedit';VersionFile='project/md-readedit/Directory.Build.props';Property='Version';Local='build/md-readedit/delivery';Name='MDReadEdit-1.0-Setup.exe';Version='1.0'},
 @{Area='sprecherai';VersionFile='project/sprecherai/Directory.Build.props';Property='Version';Local='build/sprecherai/delivery';Name='SprecherAI-1.0-Setup.exe';Version='1.0'},
 @{Area='update-checker';VersionFile='project/update-checker/UpdateChecker/UpdateChecker.csproj';Property='InformationalVersion';Local='build/update-checker/delivery';Name='UpdateChecker-Setup-1.0.exe';Version='1.0'}
)
foreach($item in $products){
 $repo=Join-Path $fixtures $item.Area
 New-Item -ItemType Directory -Path (Join-Path $repo 'project/tools'),(Split-Path (Join-Path $repo $item.VersionFile)) -Force|Out-Null
 Copy-Item -LiteralPath (Join-Path $source 'Publish-WindowsRelease.ps1'),(Join-Path $source 'WorkingFiles.ps1') -Destination (Join-Path $repo 'project/tools')
 "<Project><PropertyGroup><$($item.Property)>$($item.Version)</$($item.Property)></PropertyGroup></Project>"|Set-Content -LiteralPath (Join-Path $repo $item.VersionFile) -Encoding utf8
 '/build/'|Set-Content -LiteralPath (Join-Path $repo '.gitignore') -Encoding utf8
 & git init -q $repo
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test add .
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit -qm 'Synthetischer Prüfstand'
 if($LASTEXITCODE -ne 0){throw 'Prüfcommit fehlgeschlagen.'}
 $tag=$item.Area+'/v'+$item.Version
 & git -C $repo tag $tag
 $global:fixtureCommit=(& git -C $repo rev-parse HEAD).Trim()
 $global:fixtureAssetName=$item.Name
 $global:fixtureRemoteBytes='synthetisches Setup'
 $global:fixtureDigest='sha256:'+([BitConverter]::ToString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes('synthetisches Setup'))).Replace('-','').ToLowerInvariant())
 function global:gh {
  param([Parameter(ValueFromRemainingArguments=$true)][string[]]$Arguments)
  $global:LASTEXITCODE=0
  if($Arguments[0] -eq 'api' -and $Arguments[1] -like '*/releases/tags/*'){if($Arguments[1] -notlike '*%2F*'){throw 'Bereichstag im Releasepfad nicht kodiert.'};return (@{tag_name=$tag;draft=$false;prerelease=$false;assets=@(@{name=$global:fixtureAssetName;state='uploaded';digest=$global:fixtureDigest})}|ConvertTo-Json -Depth 8)}
  if($Arguments[0] -eq 'api' -and $Arguments[1] -like '*/git/ref/tags/*'){return (@{object=@{type='commit';sha=$global:fixtureCommit}}|ConvertTo-Json)}
  if($Arguments[0] -eq 'release' -and $Arguments[1] -eq 'download'){$directory=$Arguments[[Array]::IndexOf($Arguments,'--dir')+1];[IO.File]::WriteAllText((Join-Path $directory $global:fixtureAssetName),$global:fixtureRemoteBytes);return}
  throw 'Unerwarteter GitHub-Aufruf im Test.'
 }
 $dest=Join-Path $fixtures ($item.Area+'-output');$tool=Join-Path $repo 'project/tools/Publish-WindowsRelease.ps1'
 & $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest
 if([IO.File]::ReadAllText((Join-Path $dest $item.Name)) -cne 'synthetisches Setup'){throw 'Korrekte Kopie fehlt.'}
 'andere Produktänderung'|Set-Content -LiteralPath (Join-Path $repo 'anderer-bereich.txt')
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test add anderer-bereich.txt
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit -qm 'Anderen Bereich ändern'
 if($LASTEXITCODE -ne 0){throw 'Prüfcommit im anderen Bereich fehlgeschlagen.'}
 $otherDest=Join-Path $fixtures ($item.Area+'-other-output')
 & $tool -Area $item.Area -Repository example/test -DestinationDirectory $otherDest
 if([IO.File]::ReadAllText((Join-Path $otherDest $item.Name)) -cne 'synthetisches Setup'){throw 'Änderungen außerhalb des Bereichs dürfen den älteren Tag nicht blockieren.'}
 if($item.Area -eq 'update-checker'){
  $wrapperDir=Join-Path $repo 'project/update-checker/scripts'
  New-Item -ItemType Directory -Path $wrapperDir -Force|Out-Null
  Copy-Item -LiteralPath (Join-Path $repoRoot 'project/update-checker/scripts/Publish-LocalRelease.ps1') -Destination $wrapperDir
  & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test add project/update-checker/scripts/Publish-LocalRelease.ps1
  & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit -qm 'Prüfadapter vorbereiten'
  if($LASTEXITCODE -ne 0){throw 'Prüfadapter konnte nicht gespeichert werden.'}
  # Der Adapter gehört zum Produkt; für diesen isolierten Test zeigt der Tag auf seinen vollständigen Quellstand.
  & git -C $repo tag -f $tag HEAD | Out-Null
  $global:fixtureCommit=(& git -C $repo rev-parse HEAD).Trim()
  $wrapperDest=Join-Path $fixtures 'update-checker-wrapper-output'
  & (Join-Path $wrapperDir 'Publish-LocalRelease.ps1') -Repository example/test -DestinationDirectory $wrapperDest
  if([IO.File]::ReadAllText((Join-Path $wrapperDest $item.Name)) -cne 'synthetisches Setup'){throw 'Der UpdateChecker-Adapter leitet nicht korrekt weiter.'}
 }
 $overview=Join-Path $repo ('project/'+$item.Area+'/UEBERBLICK.md')
 'Überblick aktualisiert'|Set-Content -LiteralPath $overview -Encoding utf8
 & git -C $repo add -- ('project/'+$item.Area+'/UEBERBLICK.md')
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit -qm 'Überblick aktualisieren'
 if($LASTEXITCODE -ne 0){throw 'Dokumentationscommit fehlgeschlagen.'}
 $docDest=Join-Path $fixtures ($item.Area+'-documentation-output')
 & $tool -Area $item.Area -Repository example/test -DestinationDirectory $docDest
 if([IO.File]::ReadAllText((Join-Path $docDest $item.Name)) -cne 'synthetisches Setup'){throw 'Der reine Überblick darf den Releaseexport nicht blockieren.'}
 $packagedDoc=Join-Path $repo ('project/'+$item.Area+'/docs/ANLEITUNG.txt')
 New-Item -ItemType Directory -Force -Path (Split-Path $packagedDoc)|Out-Null
 'Installationsinhalt'|Set-Content -LiteralPath $packagedDoc -Encoding utf8
 & git -C $repo add -- ('project/'+$item.Area+'/docs/ANLEITUNG.txt')
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit -qm 'Installationsanleitung ändern'
 $blocked=$false;try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked){throw 'Eine nicht ausdrücklich ausgenommene Anleitung muss den alten Release blockieren.'}
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test revert --no-edit HEAD | Out-Null
 if($LASTEXITCODE -ne 0){throw 'Prüfänderung konnte nicht zurückgenommen werden.'}
 $global:fixtureRemoteBytes='abweichendes Setup';$blocked=$false
 try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked -or [IO.File]::ReadAllText((Join-Path $dest $item.Name)) -cne 'synthetisches Setup'){throw 'Byteabweichung nicht sicher abgewiesen.'}
 $unrelated=(& git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit-tree 'HEAD^{tree}' -m 'Fremder Prüfstand').Trim()
 if($LASTEXITCODE -ne 0){throw 'Fremder Prüfcommit konnte nicht erstellt werden.'}
 & git -C $repo tag -f $tag $unrelated | Out-Null
 $blocked=$false; try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked){throw 'Ein Bereichstag außerhalb der Historie muss abgewiesen werden.'}
 & git -C $repo tag -f $tag $global:fixtureCommit | Out-Null
 $global:fixtureRemoteBytes='synthetisches Setup'
 $global:fixtureDigest=$null; $blocked=$false
 try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked){throw 'Ein fehlender Release-Digest muss den Export blockieren.'}
 $global:fixtureDigest='sha256:'+([BitConverter]::ToString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes('synthetisches Setup'))).Replace('-','').ToLowerInvariant())
 'Änderung im Produkt'|Set-Content -LiteralPath (Join-Path $repo ('project/'+$item.Area+'/changed.txt'))
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test add ('project/'+$item.Area+'/changed.txt')
 & git -C $repo -c user.name=Fixture -c user.email=fixture@example.test commit -qm 'Produkt ändern'
 if($LASTEXITCODE -ne 0){throw 'Prüfcommit im Produktbereich fehlgeschlagen.'}
 $blocked=$false;try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked){throw 'Ein veränderter Produktbereich muss den alten Bereichstag blockieren.'}
 'unbeabsichtigte Änderung'|Set-Content -LiteralPath (Join-Path $repo 'dirty.txt')
 $blocked=$false;try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked){throw 'Schmutziger Arbeitsstand wurde nicht abgewiesen.'}
 Write-Host "OK: $($item.Area) – Tag, Bytevergleich, Erhalt und Git-Schutz"
 Remove-Item Function:\gh -ErrorAction SilentlyContinue
}
. (Join-Path $source 'WorkingFiles.ps1')
Move-WorkingItemToRecycleBin -LiteralPath $fixtures -Root $workspace
