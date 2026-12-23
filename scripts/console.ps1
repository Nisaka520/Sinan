param([switch] $WithSwitcher)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
& .\scripts\console-page.ps1
New-Item -ItemType Directory -Force -Path dist/Console,work/Console-Test | Out-Null
$sdk='vendor/webview2'
foreach($folder in @('dist/Console','work/Console-Test')){
    Copy-Item "$sdk/*.dll","$sdk/*.txt" -Destination $folder
}
$mi="/reference:$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\Microsoft.Management.Infrastructure\v4.0_1.0.0.0__31bf3856ad364e35\Microsoft.Management.Infrastructure.dll"
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common='/nologo','/platform:x64','/codepage:65001','/optimize+','/target:winexe','/win32icon:assets\preview.ico','/main:RouteDeckLive.ConsoleHost',
    '/resource:work\console.html,console.html','/resource:live\Inspect.ps1,Inspect.ps1','/resource:live\Status.sh,Status.sh',
    '.\console\PolicyTrial.cs','.\console\InsightReport.cs','.\console\AppRoutes.cs','.\console\ProxySnapshot.cs','.\console\WatchArchive.cs','.\console\HealthWatch.cs','.\console\GatewayWatch.cs',
    '/resource:console\Presence.ps1,Presence.ps1','.\console\Presence.cs',
    '/resource:console\CloudRoute.ps1,CloudRoute.ps1','.\console\Cloud.cs',
    '.\console\PathReference.cs','.\console\ExerciseReport.cs',
    '/resource:console\ConnectionSummary.ps1,ConnectionSummary.ps1','.\console\ConnectionSummary.cs',
    '/resource:console\ProbeGateway.py,ProbeGateway.py','/resource:console\GatewaySession.py,GatewaySession.py','.\console\Gateway.cs',
    '/resource:LICENSE,project-license.txt','/resource:vendor\webview2\LICENSE.txt,component-license.txt','/resource:vendor\webview2\NOTICE.txt,component-notice.txt','.\console\Preferences.cs',
    $mi,'/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/reference:System.Core.dll','/reference:System.Runtime.Serialization.dll','/reference:System.Net.Http.dll',
    '/reference:vendor\webview2\Microsoft.Web.WebView2.Core.dll','/reference:vendor\webview2\Microsoft.Web.WebView2.WinForms.dll',
    '.\live\Engine.cs','.\live\Main.cs','.\live\Preview.cs','.\live\WindowsLink.cs','.\live\NativeProbe.cs','.\live\Vault.cs','.\live\Monitor.cs',
    '.\live\HostProbe.cs','.\live\LinuxStatus.cs','.\live\Health.cs','.\console\ConsoleHost.cs','.\console\Catalog.cs','.\console\AssetBridge.cs','.\console\Transfer.cs','.\console\ConfigBackup.cs','.\console\ReleaseCheck.cs','.\console\RuleDraft.cs','.\console\RuleJournal.cs','.\console\PolicyFiles.cs'
& $compiler /define:DECK /out:dist\Console\RouteDeck.Console.exe @common
if ($LASTEXITCODE -ne 0){throw 'Console build failed'}
if($WithSwitcher){
    & .\scripts\live.ps1 -EnableWrites
    $folder='dist/Switch'
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    Copy-Item -LiteralPath 'scripts/acceptance.exe.config' -Destination "$folder/Sinan.Switch.exe.config"
    Copy-Item -LiteralPath 'dist/Guarded/RouteDeck.Guarded.exe' -Destination "$folder/Sinan.Switch.exe"
    $hash=(Get-FileHash -LiteralPath "$folder/Sinan.Switch.exe" -Algorithm SHA256).Hash
    [IO.File]::WriteAllText((Join-Path $PWD 'work/switch.sha256'),$hash,[Text.Encoding]::ASCII)
    & $compiler /define:DECK,SWITCH /resource:work\switch.sha256,switch.sha256 /out:dist\Switch\RouteDeck.Console.exe @common .\live\SwitchPrefs.cs .\live\SwitchHistory.cs .\live\DirectSwitch.cs .\console\SwitchLauncher.cs .\live\SwitchTools.cs
    if ($LASTEXITCODE -ne 0){throw 'Switch console build failed'}
    Copy-Item "$sdk/*.dll","$sdk/*.txt" -Destination $folder
}
$consoleTests='.\tests\BackupUpdateChecks.cs','.\tests\ConsoleChecks.cs','.\tests\CatalogChecks.cs','.\tests\CloudChecks.cs','.\tests\GatewayWatchChecks.cs','.\tests\HealthWatchChecks.cs','.\tests\AppRouteChecks.cs','.\tests\ProxySnapshotChecks.cs','.\tests\ProxyChecks.cs','.\tests\TrafficChecks.cs','.\tests\CoverageLocalChecks.cs','.\tests\CoverageChecks.cs','.\tests\InsightReportChecks.cs','.\tests\InsightChecks.cs','.\tests\PolicyTrialChecks.cs','.\tests\TrialPanelChecks.cs'
& $compiler /define:DECK,DECKTEST /out:work\Console-Test\ConsoleChecks.exe @common @consoleTests
if ($LASTEXITCODE -ne 0){throw 'Console checks failed to compile'}
if($WithSwitcher){
    & $compiler /define:DECK,DECKTEST,SWITCH /out:work\Console-Test\IntegratedChecks.exe @common @consoleTests .\live\SwitchPrefs.cs .\live\SwitchHistory.cs .\live\DirectSwitch.cs .\console\SwitchLauncher.cs .\live\SwitchTools.cs .\tests\SwitchConsoleChecks.cs
    if ($LASTEXITCODE -ne 0){throw 'Integrated checks failed to compile'}
}
& $compiler /define:DECK,DECKTEST,DECKREAD /out:work\Console-Test\ReadChecks.exe @common .\tests\ConsoleChecks.cs
if ($LASTEXITCODE -ne 0){throw 'Read-only console checks failed to compile'}
