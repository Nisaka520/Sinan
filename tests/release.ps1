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
