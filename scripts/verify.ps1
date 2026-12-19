param(
    [switch] $ReadOnly,
    [switch] $FullTime
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
function Invoke-CheckedCommand {
    param([string] $Program, [string[]] $Arguments)
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) {throw "Check failed: $Program $Arguments"}
}
& .\scripts\desktop.ps1
& .\scripts\live.ps1
& .\scripts\console.ps1
Invoke-CheckedCommand 'node.exe' @('--test','tests/model.test.js','tests/workspace.test.js','tests/line_review.js','tests/coverage.test.js','tests/insight.test.js','tests/policy_trial.test.js')
Invoke-CheckedCommand '.\work\LiveChecks.exe'
Invoke-CheckedCommand 'powershell.exe' @('-NoProfile','-NonInteractive','-File','tests/boot-evidence.ps1')
Invoke-CheckedCommand 'python.exe' @('tests/host.py')
Invoke-CheckedCommand 'python.exe' @('tests/rollback.py')
Invoke-CheckedCommand 'python.exe' @('tests/console_host.py')
$consoleArgs=@('tests/console_ui.py')
if($FullTime){$consoleArgs+='--real'}
Invoke-CheckedCommand 'python.exe' $consoleArgs
Invoke-CheckedCommand 'python.exe' @('tests/assets_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/insight_report.py')
Invoke-CheckedCommand 'python.exe' @('tests/insight_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/replay_checks.py')
& .\tests\policy_interop.ps1
Invoke-CheckedCommand 'python.exe' @('tests/trial_panel_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/ops_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/profiles_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/journal_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/lab_checks.py')
Invoke-CheckedCommand 'python.exe' @('tests/settings_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/safety_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/gateway.py')
Invoke-CheckedCommand 'python.exe' @('tests/gateway_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/app_routes.py')
Invoke-CheckedCommand 'python.exe' @('tests/proxy_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/line_safety_ui.py')
$lineArgs=@('tests/line_drill_ui.py')
if($FullTime){$lineArgs+='--real'}
Invoke-CheckedCommand 'python.exe' $lineArgs
Invoke-CheckedCommand 'python.exe' @('tests/coverage_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/watch_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/ops34_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/presence_ui.py')
Invoke-CheckedCommand 'python.exe' @('tests/cloud_ui.py')
if ($ReadOnly) {Invoke-CheckedCommand 'python.exe' @('tests/console_host.py','--read-only')}
if ($ReadOnly) {Invoke-CheckedCommand '.\work\LiveChecks.exe' @('--read-only')}
$guardArgs=@('tests/guard.py')
$pageArgs=@('tests/browser.py')
$nativeArgs=@()
if($FullTime) {
    $guardArgs+='--real'
    $pageArgs+='--real'
    $nativeArgs+='--real-time'
}
Invoke-CheckedCommand '.\work\LiveUiChecks.exe' $nativeArgs
Invoke-CheckedCommand 'python.exe' $guardArgs
Invoke-CheckedCommand 'python.exe' $pageArgs
Invoke-CheckedCommand 'python.exe' @('tests/workspaces.py')
Write-Output 'All checks complete. No real adapter writes invoked.'
