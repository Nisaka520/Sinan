$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force -Path work,dist/Live | Out-Null
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs='/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/reference:System.Core.dll'
$shared='/nologo','/platform:x64','/codepage:65001','/resource:live\Inspect.ps1,Inspect.ps1','/resource:live\Status.sh,Status.sh','/optimize+','.\live\Engine.cs','.\live\Vault.cs','.\live\WindowsLink.cs','.\live\Monitor.cs','.\live\HostProbe.cs','.\live\LinuxStatus.cs','.\live\Preview.cs'
& $compiler /target:exe /main:RouteDeckLive.Checks /out:work\LiveChecks.exe @refs @shared .\live\Main.cs .\live\Worker.cs .\tests\LiveChecks.cs
if ($LASTEXITCODE -ne 0) { throw 'Live checks failed to compile' }
& $compiler /target:winexe /win32icon:assets\preview.ico /out:dist\Live\RouteDeck.Live.exe @refs @shared .\live\Main.cs .\live\Worker.cs
if ($LASTEXITCODE -ne 0) { throw 'Live build failed' }
& $compiler /target:exe /main:RouteDeckLive.UiChecks /win32icon:assets\preview.ico /out:work\LiveUiChecks.exe @refs @shared .\live\Main.cs .\live\Worker.cs .\tests\LiveChecks.cs .\tests\LiveUiChecks.cs
if ($LASTEXITCODE -ne 0) { throw 'Live UI tests failed to compile' }
