# Check the portable pair without running the helper or requesting elevation.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$dir=(Resolve-Path -LiteralPath 'dist/Switch').Path
$hostFile=Join-Path $dir 'RouteDeck.Console.exe'
$helper=Join-Path $dir 'Sinan.Switch.exe'
$library=[Reflection.Assembly]::LoadFrom($hostFile)
$version=$library.GetName().Version.ToString(3)
if([Reflection.AssemblyName]::GetAssemblyName($helper).Version.ToString(3) -ne $version){throw 'Mismatched versions'}
$open=$library.GetType('RouteDeckLive.ConsoleHost',$true).GetMethod('LockedCompanion',[Reflection.BindingFlags]'NonPublic,Static')
$lock=$open.Invoke($null,@([string]$helper))
try{
    if(!$lock.CanRead -or $lock.CanWrite){throw 'Unexpected helper sharing mode'}
}finally{$lock.Dispose()}
$copy=Join-Path (Resolve-Path -LiteralPath 'work').Path ([Guid]::NewGuid().ToString('N')+'.tmp')
try{
    [IO.File]::Copy($helper,$copy)
    [IO.File]::AppendAllText($copy,'X')
    $denied=$false
    try{$untrusted=$open.Invoke($null,@([string]$copy));$untrusted.Dispose()}
    catch{if($_.Exception.GetBaseException() -is [IO.InvalidDataException]){$denied=$true}else{throw}}
    if(!$denied){throw 'Changed companion accepted'}
}finally{if(Test-Path -LiteralPath $copy){Remove-Item -LiteralPath $copy}}
Write-Output "PASS portable host version $version, companion digest and tampered copy refusal"
# Only the isolated test build is executed. It has no native launcher or registry store.
$native=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($helper))
if($native.GetType('RouteDeckLive.Dashboard') -or !$native.GetType('RouteDeckLive.NativeSwitchSession')){throw 'Unexpected helper surface'}
$fixture=(Resolve-Path 'work/Console-Test/IntegratedChecks.exe').Path
$testAssembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($fixture))
if($testAssembly.GetType('RouteDeckLive.RunKeyStore') -or !$testAssembly.GetType('RouteDeckLive.ConsoleHost+TestStartup')){throw 'Startup tests are not isolated'}
if(!$testAssembly.GetType('RouteDeckLive.ConsoleHost+TestTray') -or $library.GetType('RouteDeckLive.ConsoleHost+TestTray')){throw 'Tray test boundary'}
$si=New-Object Diagnostics.ProcessStartInfo
$si.FileName=$fixture
$si.Arguments='--tray'
$si.WorkingDirectory=$PWD.Path
$si.UseShellExecute=$false
$si.CreateNoWindow=$true
$proc=[Diagnostics.Process]::Start($si)
try{
    if(!$proc.WaitForExit(45000)){
        if(!$proc.HasExited){$proc.Kill()}
        throw 'Silent mock host timed out'
    }
    if($proc.ExitCode -ne 0){throw "Silent mock host failed $($proc.ExitCode)"}
    $checks=Get-Content -LiteralPath 'work/integrated.log'
    if(!($checks -match '^PASS locate no prompt')){throw 'Missing manual exit checks'}
    if(!($checks -match '^PASS tray defaults before ready')){throw 'Missing tray lifecycle checks'}
    $checks
    'PASS silent host disposed and message loop stopped'
}finally{$proc.Dispose()}
