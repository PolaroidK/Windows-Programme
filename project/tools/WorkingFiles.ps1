function Move-WorkingItemToRecycleBin {
    param([Parameter(Mandatory)][string]$LiteralPath,[Parameter(Mandatory)][string]$Root)
    $absolute=[IO.Path]::GetFullPath($LiteralPath)
    $boundary=[IO.Path]::GetFullPath($Root)
    if((Test-Path -LiteralPath $boundary) -and (Get-Item -LiteralPath $boundary -Force).LinkType){throw 'Ein verknüpfter Arbeitsbereich wird nicht bereinigt.'}
    if(-not $absolute.StartsWith([IO.Path]::TrimEndingDirectorySeparator($boundary)+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Arbeitsdatei liegt außerhalb des freigegebenen Bereichs.'}
    $current=$absolute
    while($current -and -not $current.Equals($boundary,[StringComparison]::OrdinalIgnoreCase)){
        if((Test-Path -LiteralPath $current) -and (Get-Item -LiteralPath $current -Force).LinkType){throw 'Verknüpfte Arbeitsdatei wird nicht verändert.'}
        $current=Split-Path -Parent $current
    }
    if(-not(Test-Path -LiteralPath $absolute)){return}
    if($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted'){
        Remove-Item -LiteralPath $absolute -Recurse -Force
        return
    }
    if(-not $IsWindows){throw 'Für lokale Arbeitsdateien ist der Windows-Papierkorb erforderlich.'}
    Add-Type -AssemblyName Microsoft.VisualBasic
    if((Get-Item -LiteralPath $absolute -Force).PSIsContainer){[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($absolute,'OnlyErrorDialogs','SendToRecycleBin')}
    else{[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($absolute,'OnlyErrorDialogs','SendToRecycleBin')}
    if(Test-Path -LiteralPath $absolute){throw 'Die Arbeitsdatei wurde nicht in den Papierkorb verschoben.'}
}
