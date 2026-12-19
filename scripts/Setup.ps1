# This template is populated by scripts/package.py. Use the copy in a verified console ZIP.
[CmdletBinding()]
param([ValidateSet('Status','Install','Rollback','Uninstall')][string]$Action='Status')
$ErrorActionPreference='Stop'
$base=[Environment]::GetFolderPath('LocalApplicationData')
$menu=[Environment]::GetFolderPath('Programs')
$root=Join-Path $base 'Programs\RouteDeck.Console'
$current=Join-Path $root 'Current'
$previous=Join-Path $root 'Previous'
$shortcut=Join-Path $menu 'Sinan Console.lnk'
$legacyShortcut=Join-Path $menu 'RouteDeck Console.lnk'
$entry=Join-Path $current 'RouteDeck.Console.exe'
$release='0.36.0'
$files=@('RouteDeck.Console.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','LICENSE.txt','NOTICE.txt')
$hashes=@() # PACKAGE_HASHES
if($hashes.Count -ne $files.Count){throw 'Use Setup.ps1 from the console ZIP.'}
function Assert-DeckPath([string]$Path){
    $item=[IO.Path]::GetFullPath($Path)
    while($item){
        if(Test-Path -LiteralPath $item){
            if(([IO.File]::GetAttributes($item) -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw "Linked path refused: $item"}
        }
        $item=[IO.Path]::GetDirectoryName($item)
    }
}
function Test-DeckPayload([string]$Folder,[string[]]$Expected){
    for($i=0;$i -lt $files.Count;$i++){
        $file=Join-Path $Folder $files[$i]
        Assert-DeckPath $file
        if(!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Expected[$i]){
            throw "Missing or modified file: $file"
        }
    }
}
function Read-DeckInstall([string]$Folder){
    Assert-DeckPath $Folder
    if(!(Test-Path -LiteralPath $Folder)){return}
    $receipt=Join-Path $Folder 'RouteDeck.receipt'
    Assert-DeckPath $receipt
    $items=@(Get-ChildItem -LiteralPath $Folder -Force)
    if($items.Count -ne 7 -or !(Test-Path -LiteralPath $receipt -PathType Leaf) -or (Get-Item -LiteralPath $receipt).Length -gt 1024){
        throw "Unexpected contents. Preserved: $Folder"
    }
    $rows=[IO.File]::ReadAllLines($receipt)
    if($rows.Count -ne 7 -or $rows[0] -notmatch '^RouteDeck Console \d+\.\d+\.\d+$'){throw 'Not a managed installation.'}
    Test-DeckPayload $Folder $rows[1..6]
    return [version]($rows[0].Split(' ')[2])
}
function Remove-DeckInstall([string]$Folder){
    if($Folder -notin @($current,$previous)){throw 'Unexpected installation path.'}
    if(!(Read-DeckInstall $Folder)){return}
    foreach($name in ($files+'RouteDeck.receipt')){[IO.File]::Delete((Join-Path $Folder $name))}
    [IO.Directory]::Delete($Folder,$false)
}
function Move-DeckSlot([string]$From,[string]$To){
    foreach($path in @($From,$To)){
        if([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $root){throw 'Unexpected slot path.'}
        Assert-DeckPath $path
    }
    [IO.Directory]::Move($From,$To)
}
Assert-DeckPath $root
$mutex=New-Object Threading.Mutex($false,'Local\RouteDeck.Console.Setup.1')
try{
    try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
    if(!$held){throw 'Another installation is running.'}
    $installed=Read-DeckInstall $current
    $backup=Read-DeckInstall $previous
    if($Action -eq 'Status'){
        Write-Output "Current: $installed   Previous: $backup   Program: $entry"
        return
    }
    if(Get-Process -Name 'RouteDeck.Console' -ErrorAction SilentlyContinue){throw 'Exit Sinan Console from the tray first.'}
    Assert-DeckPath $shortcut
    $shell=New-Object -ComObject WScript.Shell
    $link=$shell.CreateShortcut($shortcut)
    $exists=Test-Path -LiteralPath $shortcut
    if($exists -and ($link.TargetPath -ne $entry -or $link.Arguments)){throw 'Start menu shortcut already belongs to another program.'}
    $legacyOwned=$false
    if($installed -and $legacyShortcut -ne $shortcut -and (Test-Path -LiteralPath $legacyShortcut)){
        Assert-DeckPath $legacyShortcut
        $oldLink=$shell.CreateShortcut($legacyShortcut)
        $legacyOwned=($oldLink.TargetPath -eq $entry -and !$oldLink.Arguments)
    }
    if($Action -eq 'Uninstall'){
        Remove-DeckInstall $previous
        Remove-DeckInstall $current
        if($exists){[IO.File]::Delete($shortcut)}
        if($legacyOwned){[IO.File]::Delete($legacyShortcut)}
        if((Test-Path -LiteralPath $root) -and !(Get-ChildItem -LiteralPath $root -Force)){[IO.Directory]::Delete($root,$false)}
        Write-Output 'Program files removed. Existing settings and data retained.'
        return
    }
    $stage=Join-Path $root ('Stage-'+[Guid]::NewGuid().ToString('N'))
    if($Action -eq 'Rollback'){
        if(!$installed -or !$backup){throw 'Two verified installations required.'}
        Move-DeckSlot $current $stage
        try{
            Move-DeckSlot $previous $current
            try{Move-DeckSlot $stage $previous}
            catch{Move-DeckSlot $current $previous;throw}
        }catch{Move-DeckSlot $stage $current;throw}
        Write-Output "Restored $backup"
        return
    }
    if($installed -and $installed -gt [version]$release){throw 'Use Rollback for a previous version.'}
    if(!$installed -and $backup){throw 'Current installation missing. Previous retained.'}
    Test-DeckPayload $PSScriptRoot $hashes
    if($installed -and $installed -eq [version]$release){
        Test-DeckPayload $current $hashes
    }else{
        [void][IO.Directory]::CreateDirectory($stage)
        try{
            foreach($name in $files){[IO.File]::Copy((Join-Path $PSScriptRoot $name),(Join-Path $stage $name))}
            [IO.File]::WriteAllLines((Join-Path $stage 'RouteDeck.receipt'),[string[]](@("RouteDeck Console $release")+$hashes))
            [void](Read-DeckInstall $stage)
            if($installed){
                if($backup){Remove-DeckInstall $previous}
                Move-DeckSlot $current $previous
            }
            try{Move-DeckSlot $stage $current}
            catch{if($installed){Move-DeckSlot $previous $current};throw}
        }finally{
            if(Test-Path -LiteralPath $stage){
                Assert-DeckPath $stage
                foreach($name in ($files+'RouteDeck.receipt')){[IO.File]::Delete((Join-Path $stage $name))}
                [IO.Directory]::Delete($stage,$false)
            }
        }
    }
    if(!$exists -and $legacyOwned){
        [IO.File]::Move($legacyShortcut,$shortcut)
    }elseif(!$exists){
        $link.TargetPath=$entry
        $link.WorkingDirectory=$current
        $link.Save()
    }
    Write-Output "Installed $release. Start menu: Sinan Console"
}finally{
    if($held){$mutex.ReleaseMutex()}
    $mutex.Dispose()
}
