# Default is read-only. -Mode Run explicitly authorizes one temporary network change.
[CmdletBinding()]
param([ValidateSet('Check','Simulate','Online','Interactive','Run')][string]$Mode='Check')
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'Sinan.Acceptance.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){
    $exe=Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\Acceptance-0.36.0\Sinan.Acceptance.exe'
}
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Build with scripts/build-acceptance.ps1 or use the full acceptance package.'}
$previous=[Console]::OutputEncoding
try{
    [Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false)
    & $exe ('--'+$Mode.ToLowerInvariant())
    $code=$LASTEXITCODE
}finally{
    [Console]::OutputEncoding=$previous
}
exit $code
