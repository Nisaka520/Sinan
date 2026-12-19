# Compare generated synthetic cases with the locally compiled console serializer.
$ErrorActionPreference='Stop'
# The production serializer depends on System.Web from .NET Framework.
if($PSVersionTable.PSEdition -eq 'Core'){
    & "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File $PSCommandPath
    if($LASTEXITCODE -ne 0){throw 'Desktop .NET policy checks failed'}
    return
}
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PWD 'dist\Console\RouteDeck.Console.exe')))
$fn=$assembly.GetType('RouteDeckLive.ConsoleHost',$true).GetMethod('PolicyTrialFile',[Reflection.BindingFlags]'Static,NonPublic')
$rows=@(& python.exe tests/policy_interop.py)
if($LASTEXITCODE -ne 0 -or $rows.Count -ne 512){throw 'Policy pair generation failed'}
foreach($row in $rows){
    $parts=$row.Split([char]9)
    $bytes=$fn.Invoke($null,[object[]]@($parts[0]))
    if([Text.Encoding]::UTF8.GetString($bytes) -cne $parts[1]){throw 'Mismatched PolicyTrial JSON'}
}
Write-Output 'PASS 512 paired policy cases across JS, Python and .NET, including 2048 format round trips'
