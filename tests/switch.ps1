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
