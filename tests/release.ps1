# Read the local build only. The candidate ZIP and its checksum list are always data.
param([string] $Folder)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$program=Join-Path $root 'dist\Console\RouteDeck.Console.exe'
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($program))
$version=$assembly.GetName().Version.ToString(3)
if(!$Folder){$Folder=Join-Path $root "dist\release\$version"}
$archive=(Get-Item -LiteralPath (Join-Path $Folder "Sinan-Console-$version-x64.zip")).FullName
$check=$assembly.GetType('RouteDeckLive.ConsoleArchive',$true).GetMethod('Verify',[Reflection.BindingFlags]'NonPublic,Static')
$result=$check.Invoke($null,@($archive))
if($result.ToString() -ne $version){throw 'Assembly and package versions differ'}
$project=$assembly.GetManifestResourceStream('project-license.txt')
try{
    if((Get-FileHash -InputStream $project).Hash -ne (Get-FileHash -LiteralPath (Join-Path $root 'LICENSE')).Hash){throw 'Incorrect project license'}
}finally{$project.Dispose()}
foreach($doc in @('LICENSE','NOTICE')){
    $stream=$assembly.GetManifestResourceStream('component-'+$doc.ToLowerInvariant()+'.txt')
    try{
        $expected=(Get-FileHash -LiteralPath (Join-Path $root "vendor\webview2\$doc.txt")).Hash
        if((Get-FileHash -InputStream $stream).Hash -ne $expected){throw "Incorrect $doc resource"}
    }finally{$stream.Dispose()}
}
Write-Output "PASS production checksum reader, embedded notices and assembly version $version"
foreach($kind in @('Console','Switch')){
    $file=Join-Path $root "dist\$kind\RouteDeck.Console.exe"
    if($kind -eq 'Switch' -and !(Test-Path -LiteralPath $file)){continue}
    $bytes=[IO.File]::ReadAllBytes($file)
    if($kind -eq 'Switch'){
        $candidate=(Get-Item -LiteralPath (Join-Path $Folder "Sinan-Switch-$version-x64.zip")).FullName
        $reader=[Reflection.Assembly]::Load($bytes).GetType('RouteDeckLive.ConsoleArchive',$true).GetMethod('Verify',[Reflection.BindingFlags]'NonPublic,Static')
        if($reader.Invoke($null,@($candidate)).ToString() -ne $version){throw 'Integrated archive mismatch'}
        foreach($method in @($reader,$check)){
            $wrong=if($method -eq $reader){$archive}else{$candidate}
            $refused=$false
            try{$null=$method.Invoke($null,@($wrong))}
            catch{if($_.Exception.GetBaseException().GetType().Name -ne 'InventoryIssue'){throw};$refused=$true}
            if(!$refused){throw 'Wrong edition accepted'}
        }
        Write-Output 'PASS integrated checksum reader and cross-edition refusal in both directions'
    }
    $prohibited=@('netsh','runas','--commit','--repair','--recover')
    if($kind -eq 'Console'){$prohibited+=@('Sinan.Switch.exe','--switch-direct','--switch-split','--switch-restore')}
    # ASCII and both UTF-16 alignments, including binary resource strings.
    $text=[Text.Encoding]::ASCII.GetString($bytes).Replace([string][char]0,'').ToLowerInvariant()
    foreach($word in $prohibited){if($text.Contains($word.ToLowerInvariant())){throw "Unexpected $word in $kind host"}}
    Write-Output "PASS $kind host privileged command exclusion"
}
