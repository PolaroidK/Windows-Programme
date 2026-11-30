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
 $local=Join-Path $repo $item.Local; New-Item -ItemType Directory -Path $local -Force|Out-Null
 $global:fixtureAssetName=$item.Name; $global:fixtureAsset=Join-Path $local $item.Name;[IO.File]::WriteAllText($global:fixtureAsset,'synthetisches Setup')
 $global:fixtureRemoteBytes='synthetisches Setup'
 function global:gh {
  param([Parameter(ValueFromRemainingArguments=$true)][string[]]$Arguments)
  $global:LASTEXITCODE=0
  if($Arguments[0] -eq 'api' -and $Arguments[1] -like '*/releases/tags/*'){return (@{draft=$false;prerelease=$false;assets=@(@{name=$global:fixtureAssetName})}|ConvertTo-Json -Depth 8)}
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
 $global:fixtureRemoteBytes='abweichendes Setup';$blocked=$false
 try{& $tool -Area $item.Area -Repository example/test -DestinationDirectory $dest}catch{$blocked=$true}
 if(-not $blocked -or [IO.File]::ReadAllText((Join-Path $dest $item.Name)) -cne 'synthetisches Setup'){throw 'Byteabweichung nicht sicher abgewiesen.'}
 $global:fixtureRemoteBytes='synthetisches Setup'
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
