param([switch] $EnableWrites)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force -Path work,dist/Live | Out-Null
New-Item -ItemType Directory -Force -Path dist/Rescue | Out-Null
$mi="/reference:$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\Microsoft.Management.Infrastructure\v4.0_1.0.0.0__31bf3856ad364e35\Microsoft.Management.Infrastructure.dll"
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs=$mi,'/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/reference:System.Core.dll'
$shared='/nologo','/platform:x64','/codepage:65001','/resource:live\Inspect.ps1,Inspect.ps1','/resource:live\Status.sh,Status.sh','/optimize+','.\live\Engine.cs','.\live\Vault.cs','.\live\WindowsLink.cs','.\live\NativeProbe.cs','.\live\Monitor.cs','.\live\HostProbe.cs','.\live\LinuxStatus.cs','.\live\Preview.cs'
$shared+='.\live\DirectSwitch.cs','.\live\SwitchPrefs.cs','.\live\SwitchHistory.cs','.\live\BootRecovery.cs','.\live\SwitchTools.cs','.\live\Health.cs','.\live\Rescue.cs'
& $compiler /target:exe /define:EXIT_TEST /main:RouteDeckLive.Checks /out:work\LiveChecks.exe @refs @shared .\live\Main.cs .\live\Worker.cs .\tests\LiveChecks.cs
if ($LASTEXITCODE -ne 0) { throw 'Live checks failed to compile' }
& $compiler /target:winexe /win32icon:assets\preview.ico /out:dist\Live\RouteDeck.Live.exe @refs @shared .\live\Main.cs .\live\Worker.cs
if ($LASTEXITCODE -ne 0) { throw 'Live build failed' }
& $compiler /nologo /platform:x64 /codepage:65001 /optimize+ /target:winexe /define:RESCUE,ALLOW_RESCUE /main:RouteDeckLive.RescueMain /win32icon:assets\preview.ico /out:dist\Rescue\RouteDeck.Rescue.exe @refs .\live\Engine.cs .\live\WindowsLink.cs .\live\NativeProbe.cs .\live\Health.cs .\live\Vault.cs .\live\Main.cs .\live\Worker.cs .\live\Rescue.cs /resource:live\Inspect.ps1,Inspect.ps1
if ($LASTEXITCODE -ne 0) {throw 'Rescue build failed'}
if($EnableWrites){
    New-Item -ItemType Directory -Force -Path dist/Guarded | Out-Null
    & $compiler /nologo /platform:x64 /codepage:65001 /optimize+ /target:winexe /define:RESCUE,ALLOW_RESCUE,BOOT_AGENT /main:RouteDeckLive.BootAgent /out:work\Sinan.Recovery.exe @refs /reference:Microsoft.CSharp.dll .\live\BootRecovery.cs .\live\Engine.cs .\live\WindowsLink.cs .\live\NativeProbe.cs /resource:live\Inspect.ps1,Inspect.ps1
    if ($LASTEXITCODE -ne 0) {throw 'Boot recovery build failed'}
    & $compiler /target:winexe /reference:Microsoft.CSharp.dll /resource:work\Sinan.Recovery.exe,Sinan.Recovery.exe /define:ALLOW_CHANGE /win32icon:assets\preview.ico /out:dist\Guarded\RouteDeck.Guarded.exe @refs @shared .\live\Main.cs .\live\Worker.cs
    if ($LASTEXITCODE -ne 0) {throw 'Guarded build failed'}
}
& $compiler /target:exe /define:EXIT_TEST /main:RouteDeckLive.UiChecks /win32icon:assets\preview.ico /out:work\LiveUiChecks.exe @refs @shared .\live\Main.cs .\live\Worker.cs .\tests\LiveChecks.cs .\tests\LiveUiChecks.cs .\tests\BootChecks.cs
if ($LASTEXITCODE -ne 0) { throw 'Live UI tests failed to compile' }
