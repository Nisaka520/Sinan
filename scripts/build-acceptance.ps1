# Build a local test runner without launching it or altering the regular release.
param([switch]$ReuseSwitchBuild)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$out='dist/Acceptance-1.0.0'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$mi="/reference:$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\Microsoft.Management.Infrastructure\v4.0_1.0.0.0__31bf3856ad364e35\Microsoft.Management.Infrastructure.dll"
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if($ReuseSwitchBuild){
    # The real check and the released switcher must use the very same agent.
    $helper=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path 'dist/Switch/Sinan.Switch.exe').Path))
    $agent=$helper.GetManifestResourceStream('Sinan.Recovery.exe')
    try{
        if(!$agent -or (Get-FileHash -InputStream $agent).Hash -ne (Get-FileHash -LiteralPath 'work/Sinan.Recovery.exe').Hash){
            throw 'Rebuild the switcher before reusing the recovery agent.'
        }
    }finally{if($agent){$agent.Dispose()}}
}else{& .\scripts\live.ps1 -EnableWrites}
$sources=@('DirectSwitch','BootRecovery','SwitchPrefs','SwitchHistory','Engine','Vault','WindowsLink','NativeProbe','Monitor','HostProbe','LinuxStatus','Preview','SwitchTools','Health','Rescue','Main','Worker') | ForEach-Object {"live\$_.cs"}
& $compiler /nologo /platform:x64 /codepage:65001 /optimize+ /target:exe /define:ALLOW_CHANGE /reference:Microsoft.CSharp.dll /resource:work\Sinan.Recovery.exe,Sinan.Recovery.exe /main:RouteDeckLive.LocalAcceptance /win32icon:assets\preview.ico /resource:live\Inspect.ps1,Inspect.ps1 /resource:live\Status.sh,Status.sh $mi /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:System.Core.dll "/out:$out\Sinan.Acceptance.exe" @sources tests\LiveChecks.cs tests\LocalAcceptance.cs
if($LASTEXITCODE -ne 0){throw 'Acceptance runner build failed'}
Copy-Item -LiteralPath 'dist/Rescue/RouteDeck.Rescue.exe','断网自救.md','LICENSE','NOTICE.md','scripts/实机验收说明.md','scripts/accept-local.ps1' -Destination $out
Copy-Item -LiteralPath 'scripts/acceptance.exe.config' -Destination "$out/Sinan.Acceptance.exe.config"
Copy-Item -LiteralPath 'scripts/boot-evidence.ps1' -Destination $out
