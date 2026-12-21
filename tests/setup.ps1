# Exercise only the locally generated setup script. Both known folders point into a unique test directory.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$lab=Join-Path (Resolve-Path -LiteralPath 'work').Path ('setup-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($lab)
$program=Join-Path $lab 'Programs\RouteDeck.Console'
$target=Join-Path $program 'Current\RouteDeck.Console.exe'
$local=Join-Path $lab 'RouteDeck\Console'
[void][IO.Directory]::CreateDirectory($local)
[IO.File]::WriteAllText((Join-Path $local 'preferences.v1'),'1|1|30')
$source=[IO.File]::ReadAllText((Resolve-Path -LiteralPath 'work/Setup.ps1').Path)
$source=$source.Replace("[Environment]::GetFolderPath('LocalApplicationData')",'$PSScriptRoot').Replace("[Environment]::GetFolderPath('Programs')",'$PSScriptRoot')
if($source.Contains('GetFolderPath') -or !$source.Contains('$base=$PSScriptRoot') -or !$source.Contains('$menu=$PSScriptRoot')){throw 'Test environment not isolated'}
# Scope the process guard to the isolated fixture. Keep the packaged installer unchanged.
$guard="Get-Process -Name 'RouteDeck.Console' -ErrorAction SilentlyContinue"
if(!$source.Contains($guard)){throw 'Installer process guard missing'}
$source=$source.Replace($guard,"(Test-Path -LiteralPath (Join-Path `$PSScriptRoot 'running.fixture'))")
if($source.Contains('Get-Process')){throw 'Unexpected live process check in setup test'}
$busy=Join-Path $lab 'running.fixture'
$setup=Join-Path $lab 'Setup.ps1'
$old=Join-Path $lab 'Previous.ps1'
[IO.File]::WriteAllText($setup,$source)
[IO.File]::WriteAllText($old,$source.Replace("release='0.39.0'","release='0.34.0'").Replace("Sinan Console.lnk","RouteDeck Console.lnk"))
$names='RouteDeck.Console.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','LICENSE.txt','NOTICE.txt'
foreach($name in $names){Copy-Item -LiteralPath (Join-Path 'dist/Console' $name) -Destination $lab}
function Expect-SetupFailure([scriptblock]$Test){
    try{& $Test}catch{return}
    throw 'Expected rejection'
}
function Assert-SetupVersion([string]$expected){
    if((& $setup Status) -notlike "Current: $expected *"){throw "Expected $expected"}
}
[IO.File]::WriteAllText($busy,'busy')
Expect-SetupFailure {& $old Install}
if(Test-Path -LiteralPath $target){throw 'Busy installation changed payload'}
[IO.File]::Delete($busy)
Write-Output 'PASS isolated running-console refusal'
& $old Install
Assert-SetupVersion '0.34.0'
if(!(Test-Path -LiteralPath (Join-Path $lab 'RouteDeck Console.lnk'))){throw 'Missing old shortcut'}
$license=Join-Path $lab 'LICENSE.txt'
[IO.File]::AppendAllText($license,'modified')
Expect-SetupFailure {& $setup Install}
Assert-SetupVersion '0.34.0'
Copy-Item -LiteralPath 'dist/Console/LICENSE.txt' -Destination $license -Force
& $setup Install
if((Test-Path -LiteralPath (Join-Path $lab 'RouteDeck Console.lnk')) -or !(Test-Path -LiteralPath (Join-Path $lab 'Sinan Console.lnk'))){throw 'Shortcut migration failed'}
& $setup Install
Assert-SetupVersion '0.39.0'
Expect-SetupFailure {& $old Install}
& $setup Rollback
Assert-SetupVersion '0.34.0'
& $setup Rollback
Assert-SetupVersion '0.39.0'
$extra=Join-Path $program 'Current\other.txt'
[IO.File]::WriteAllText($extra,'preserve')
Expect-SetupFailure {& $setup Uninstall}
if(!(Test-Path -LiteralPath $extra) -or !(Test-Path -LiteralPath $target)){throw 'Unexpected removal'}
[IO.File]::Delete($extra)
& $setup Uninstall
if((Test-Path -LiteralPath $program) -or (Test-Path -LiteralPath (Join-Path $lab 'RouteDeck Console.lnk')) -or (Test-Path -LiteralPath (Join-Path $lab 'Sinan Console.lnk'))){throw 'Uninstall incomplete'}
if([IO.File]::ReadAllText((Join-Path $local 'preferences.v1')) -ne '1|1|30'){throw 'Settings changed'}
Write-Output 'PASS isolated user install, simulated upgrade, validation, rollback, uninstall and preserved preferences'
