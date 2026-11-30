#requires -Version 7.0
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
. "$PSScriptRoot/WorkingFiles.ps1"
$buildRoot=Join-Path $root 'build/update-checker'
$id=[guid]::NewGuid().ToString('N')
$work=Join-Path $buildRoot ("installer-test-"+$id)
$testRoot=Join-Path $work 'application'
$profile=Join-Path $work 'profile'
$key="HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\UpdateChecker-Test-$($id)_is1"
$setup=Join-Path $root 'build/update-checker/delivery/UpdateChecker-Setup-1.0.exe'
$exe=Join-Path $testRoot 'UpdateChecker.exe'
$uninstalled=$false
$sentinelCreated=$false
$completed=$false
$profileHashes=@{}
function Invoke-TestProcess([string]$File,[string[]]$Arguments,[int]$Timeout=120000) {
    $process=Start-Process -FilePath $File -ArgumentList $Arguments -WindowStyle Hidden -PassThru
    if(-not $process.WaitForExit($Timeout)) { $process.Kill(); $process.WaitForExit(); throw "Zeitlimit: $([IO.Path]::GetFileName($File))" }
    if($process.ExitCode -ne 0){throw "Prüfprozess fehlgeschlagen: $([IO.Path]::GetFileName($File)), Code $($process.ExitCode)"}
}
New-Item -ItemType Directory -Path $work,$profile -Force | Out-Null
try {
    $arguments=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCLOSEAPPLICATIONS','/SP-','/UCTEST=1',("/UCTESTID="+$id),'/NOICONS','/TASKS=',('/DIR="'+$testRoot+'"'),('/LOG="'+(Join-Path $work 'install.log')+'"'))
    Invoke-TestProcess $setup $arguments
    if(-not (Test-Path -LiteralPath $exe)){throw 'Installierte Programmdatei fehlt.'}
    $meta=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    if($meta.ProductName -ne 'UpdateChecker' -or $meta.ProductVersion -ne '1.0'){throw 'Produktmetadaten stimmen nicht.'}
    $entry=Get-ItemProperty -LiteralPath $key
    if($entry.DisplayName -ne 'UpdateChecker' -or $entry.DisplayVersion -ne '1.0'){throw 'Isolierter Windows-Eintrag stimmt nicht.'}
    foreach($name in @('dotnet-LICENSE.txt','dotnet-ThirdPartyNotices.txt','windowsdesktop-LICENSE.txt')) {
        if((Get-FileHash (Join-Path $testRoot ("Lizenzen/"+$name))).Hash -ne (Get-FileHash (Join-Path $root ("project/update-checker/licenses/"+$name))).Hash){throw "Laufzeitlizenz weicht ab: $name"}
    }
    # Wiederinstallation muss eigene Testdateien und das getrennte Profil erhalten.
    $sentinel=Join-Path $testRoot 'preserve.txt'
    Set-Content -LiteralPath $sentinel -Value 'Eigene Testdatei bleibt erhalten.' -Encoding utf8
    Set-Content -LiteralPath (Join-Path $profile 'preserve.txt') -Value 'Getrenntes Benutzerprofil.' -Encoding utf8
    $sentinelHash=(Get-FileHash $sentinel).Hash
    @{AutoCheck=$false;RememberLogin=$false;AndroidFolder=''}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $profile 'settings.json') -Encoding utf8
    Add-Type -AssemblyName System.Security.Cryptography.ProtectedData
    $token=[Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes('synthetic-install-token'),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    [IO.File]::WriteAllBytes((Join-Path $profile 'solvex.token'),$token)
    foreach($name in @('settings.json','solvex.token','preserve.txt')){$profileHashes[$name]=(Get-FileHash (Join-Path $profile $name)).Hash}
    $sentinelCreated=$true
    Invoke-TestProcess $setup $arguments
    if((Get-FileHash $sentinel).Hash -ne $sentinelHash){throw 'Wiederinstallation verändert fremde Dateien.'}
    foreach($name in $profileHashes.Keys){if((Get-FileHash (Join-Path $profile $name)).Hash -ne $profileHashes[$name]){throw "Wiederinstallation verändert Testeinstellungen: $name"}}
    # Echter Erststart derselben installierten EXE mit ausdrücklich getrenntem Profil.
    $start=[Diagnostics.ProcessStartInfo]::new($exe)
    $start.UseShellExecute=$false
    $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $start.Environment['UPDATECHECKER_DATA_ROOT']=$profile
    $gui=[Diagnostics.Process]::Start($start)
    try {
        $deadline=[Diagnostics.Stopwatch]::StartNew()
        do { Start-Sleep -Milliseconds 200; $gui.Refresh() } while(-not $gui.HasExited -and $gui.MainWindowHandle -eq 0 -and $deadline.ElapsedMilliseconds -lt 30000)
        if($gui.HasExited -or $gui.MainWindowHandle -eq 0 -or -not $gui.Responding){throw 'Installierte WPF-Oberfläche startet nicht.'}

        if(-not $gui.CloseMainWindow() -or -not $gui.WaitForExit(15000)){throw 'Installierte Oberfläche beendet sich nicht regulär.'}
        if($gui.ExitCode -ne 0){throw 'Installierte Oberfläche meldet einen Fehler.'}
    } finally { if(-not $gui.HasExited){$gui.Kill();$gui.WaitForExit()} }
    $completed=$true
} finally {
    $uninstaller=Join-Path $testRoot 'unins000.exe'
    if(Test-Path -LiteralPath $uninstaller) {
        Invoke-TestProcess $uninstaller @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+(Join-Path $work 'uninstall.log')+'"'))
        $pending=Join-Path $testRoot '_unins-done.tmp'
        for($attempt=0;$attempt -lt 50 -and ((Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath $uninstaller) -or (Test-Path -LiteralPath $pending));$attempt++){Start-Sleep -Milliseconds 200}
        if((Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath $uninstaller) -or (Test-Path -LiteralPath $pending)){throw 'Testinstallation wurde nicht vollständig entfernt.'}
        $uninstalled=$true
    }
    if($uninstalled -and $sentinelCreated) {
        if(-not (Test-Path -LiteralPath (Join-Path $profile 'preserve.txt'))){throw 'Deinstallation verändert das getrennte Benutzerprofil.'}
        if(-not (Test-Path -LiteralPath (Join-Path $testRoot 'preserve.txt'))){throw 'Deinstallation löscht eine fremde Datei.'}
        foreach($name in $profileHashes.Keys){if((Get-FileHash (Join-Path $profile $name)).Hash -ne $profileHashes[$name]){throw "Deinstallation verändert Testeinstellungen: $name"}}
    }
    if($uninstalled -and $completed){Move-WorkingItemToRecycleBin -LiteralPath $work -Root $buildRoot}
}
Write-Host 'Installation, Wiederinstallation, isolierter Erststart, Lizenzen, Datenerhalt und Deinstallation erfolgreich geprüft.'
