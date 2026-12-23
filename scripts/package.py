"""Create local, offline packages from a fixed allowlist. Never walk personal folders."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import re
import ipaddress
import os
import sys

root=Path(__file__).resolve().parent.parent
os.chdir(root)
dist=Path('dist')
out=dist/'release'/'1.0.1'
out.mkdir(exist_ok=True,parents=True)
demo='Sinan-1.0.1-Offline-x64.zip'
live='Sinan-Developer-1.0.1-x64.zip'
rescue='Sinan-Rescue-1.0.1-x64.zip'
linux='Sinan-Linux-Guard-1.0.1.zip'
source='Sinan-1.0.1-Source.zip'
console='Sinan-Console-1.0.1-x64.zip'
preview='Sinan-1.0.1.html'
page='Sinan-1.0.1-Offline.html'
switch='Sinan-Switch-1.0.1-x64.zip'
with_switcher='--with-switcher' in sys.argv
if not with_switcher and (out/switch).exists():
    raise RuntimeError('Existing switch bundle in this directory, rebuild with --with-switcher or move that bundle first')

def archive(name, files):
    with ZipFile(out/name,'w',compression=ZIP_DEFLATED,compresslevel=9) as z:
        for raw,entry in files+[('LICENSE','LICENSE'),('NOTICE.md','NOTICE.md')]:
            path=Path(raw)
            if not path.is_file() or path.is_symlink() or root not in path.resolve().parents:
                raise RuntimeError(str(path))
            z.write(path,entry)
    with ZipFile(out/name) as z:
        if z.testzip() is not None: raise RuntimeError('Corrupt '+name)
        assert len(z.namelist())==len(set(z.namelist()))
        print(name,len(z.namelist()),'files')

def inspect_page():
    text=(dist/'RouteDeck.html').read_text(encoding='utf-8-sig')
    for needle in ('http://','https://','<script src=','<link','readlocal(','powershell.exe'):
        if needle in text.lower():raise RuntimeError('Unexpected dependency or bridge in demo')
    ranges=[ipaddress.ip_network(prefix) for prefix in ('192.0.2.0/24','198.51.100.0/24','203.0.113.0/24')]
    for raw in set(re.findall(r'\b(?:\d{1,3}\.){3}\d{1,3}\b',text)):
        if raw!='255.255.255.0' and not any(ipaddress.ip_address(raw) in r for r in ranges):
            raise RuntimeError('Undocumented address in demo')
    (out/page).write_bytes((dist/'RouteDeck.html').read_bytes())

inspect_page()
demos=['RouteDeck.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll',
       'WebView2Loader.dll','LICENSE.txt','NOTICE.txt']
archive(demo,[(dist/'Windows'/f,f) for f in demos]+[('desktop/演练说明.md','演练说明.md')])
developer=dist/'Live'/'RouteDeck.Live.exe'
emergency=dist/'Rescue'/'RouteDeck.Rescue.exe'
def check_console(path,integrated):
    raw=path.read_bytes().lower()
    prohibited=['netsh','runas','--commit','--repair','--recover']
    commands=['--switch-direct','--switch-split','--switch-restore']
    if not integrated:prohibited+=commands+['Sinan.Switch.exe']
    if any(s.lower().encode(enc) in raw for s in prohibited for enc in ('ascii','utf-16-le')):
        raise RuntimeError('Unexpected privileged command in '+str(path))
    if integrated and not all(s.encode('utf-16-le') in raw for s in commands):
        raise RuntimeError('Incomplete fixed action set')
def literal(path,pattern):
    return pattern.encode('utf-16-le') in path.read_bytes()
exe=dist/'Console'/'RouteDeck.Console.exe'
check_console(exe,False)
embedded=Path('work/console.html').read_bytes()
fixture=(dist/'RouteDeck-Console.html').read_bytes()
if embedded not in exe.read_bytes() or b'192.0.2.' in embedded or b'window.sampleDeck=(()' in embedded or b'window.assetSample=' in embedded or b'window.sampleProxy=' in embedded or b'window.coverageExample=' in embedded or b'window.insightExample=' in embedded:
    raise RuntimeError('Stale or sample-filled control console')
if any(literal(exe,k) for k in ('netsh.exe','--commit','--repair','--recover','runas','192.0.2.57')):
    raise RuntimeError('Unexpected administrative or test entry in console')
for page_bytes in (embedded,fixture):
    if any(txt in page_bytes.lower() for txt in [b'http://',b'https://',b'<script src=',b'fetch(',b'xmlhttprequest',b'<iframe']):
        raise RuntimeError('Unexpected network dependency in control page')
if not all(x.startswith(b'192.0.2.') for x in re.findall(rb'\b(?:\d{1,3}\.){3}\d{1,3}\b',fixture)):
    raise RuntimeError('Unexpected address in console fixture')
(out/preview).write_bytes(fixture)
lab=['lab/replay.py','lab/matrix.py','lab/traffic_lab.py','lab/udp_fixture.py','lab/policy-trial-demo.json','lab/kernel_lab.py','lab/使用说明.md','lab/corecase-demo.json']
runtime=[(exe,exe.name)]+[(dist/'Console'/f,f) for f in demos[1:]]
template=Path('scripts/Setup.ps1').read_text(encoding='utf-8-sig')
hashes=','.join("'"+sha256(p.read_bytes()).hexdigest()+"'" for p,_ in runtime)
setup=Path('work/Setup.ps1')
assert "$release='1.0.1'" in template and template.count('@() # PACKAGE_HASHES')==1
setup.write_text(template.replace('@() # PACKAGE_HASHES','@('+hashes+')'),encoding='utf-8-sig')
archive(console,runtime+[(setup,'Setup.ps1')]+
        [(f,f) for f in lab]+
        [('console/使用说明.md','先读我-控制台.md'),('断网自救.md','断网自救.md'),('验收记录.md','验收记录.md'),('console/Harness.md','Harness.md'),
         ('scripts/check_report.py','check_report.py'),('scripts/check_insight.py','check_insight.py')])
if literal(developer,'netsh.exe') or not literal(developer,'开发构建不包含网络写入实现'):
    raise RuntimeError('Developer write lock missing')
if not literal(emergency,'netsh.exe') or not literal(emergency,'--recover') or any(
        literal(emergency,k) for k in ('--commit','--repair','ssh.exe','/v1/models','/robots.txt')):
    raise RuntimeError('Incorrect rescue entry points')
archive(live,[(developer,developer.name),('live/使用说明.md','先读我-开发保护版.md'),('断网自救.md','断网自救.md')])
archive(rescue,[(emergency,emergency.name),('断网自救.md','先读我-离线救援.md')])
linux_files=['linux/routedeck_guard.py','linux/routedeck-rollback.service','linux/routedeck-rollback.timer','linux/离线保护.md']
if any(b'\r' in Path(p).read_bytes() for p in linux_files if not p.endswith('.md')):
    raise RuntimeError('Linux guard files require LF line endings')
archive(linux,[(p,Path(p).name) for p in linux_files])
if with_switcher:
    folder=dist/'Switch'
    launcher=folder/'RouteDeck.Console.exe'
    helper=folder/'Sinan.Switch.exe'
    check_console(launcher,True)
    digest=sha256(helper.read_bytes()).hexdigest().upper().encode()
    if digest not in launcher.read_bytes() or embedded not in launcher.read_bytes():
        raise RuntimeError('Switch companion or page does not match the host')
    if not literal(launcher,'Sinan.Switch.exe') or any(literal(launcher,k) for k in ['runas','netsh.exe','--commit','--repair','--recover']):
        raise RuntimeError('Unexpected switch host privileges')
    if not all(literal(helper,k) for k in ('netsh.exe','--commit','--repair','/flushdns','--switch-direct','--switch-split','--switch-restore')):
        raise RuntimeError('Wrong switch companion')
    if (Path('work')/'Sinan.Recovery.exe').read_bytes() not in helper.read_bytes():raise RuntimeError('Recovery resource mismatch')
    if (folder/'Sinan.Switch.exe.config').read_bytes()!=Path('scripts/acceptance.exe.config').read_bytes():
        raise RuntimeError('Switch runtime config mismatch')
    archive(switch,[(launcher,launcher.name),(helper,helper.name),(folder/'Sinan.Switch.exe.config','Sinan.Switch.exe.config'),(emergency,emergency.name)]+
            [(folder/f,f) for f in demos[1:]]+
            [('live/切换版.md','先读我-司南网络管理中心.md'),('断网自救.md','断网自救.md')])
include=['tests/SwitchConsoleChecks.cs','live/DirectSwitch.cs','scripts/boot-evidence.ps1','tests/boot-evidence.ps1','live/BootRecovery.cs','live/SwitchPrefs.cs','live/SwitchHistory.cs','tests/BootChecks.cs','tests/LocalAcceptance.cs','scripts/acceptance.exe.config','scripts/accept-local.ps1','scripts/build-acceptance.ps1','scripts/实机验收说明.md','live/SwitchTools.cs','live/切换版.md','console/SwitchLauncher.cs','tests/switch.ps1','tests/switch_ui.py','README.md','docs/console.png','项目进度.md','验收记录.md','package.json','.gitignore','.gitattributes',
 'assets/mark.svg','assets/preview.ico','desktop/RouteDeck.cs','desktop/Guard.cs','desktop/演练说明.md',
 'live/Engine.cs','live/Inspect.ps1','live/Main.cs','live/Monitor.cs','live/Vault.cs','live/WindowsLink.cs','live/NativeProbe.cs',
 'live/Worker.cs','live/Preview.cs','live/Status.sh','live/HostProbe.cs','live/LinuxStatus.cs','live/使用说明.md','scripts/bundle.ps1','scripts/desktop.ps1','scripts/icon.py',
 'scripts/live.ps1','scripts/package.py','scripts/verify.ps1','src/app.js','src/model.js','src/guard.js',
 'src/inventory.js','src/workspace.js','src/files.js','src/profile.js','src/policy.js','src/index.html',
 'src/styles.css','src/workspace.css','tests/model.test.js','tests/workspace.test.js','tests/browser.py',
 'tests/guard.py','tests/host.py','tests/workspaces.py','tests/LiveChecks.cs','tests/LiveUiChecks.cs']
include+=['vendor/webview2/'+s for s in demos[1:]]
include+=['live/Health.cs','live/Rescue.cs','断网自救.md','tests/rollback.py','lab/guard_lab.py','lab/systemd_lab.sh','lab/systemd_case.py']+linux_files
include+=['console/'+f for f in ['ConsoleHost.cs','app.js','icons.js','styles.css','index.html',
         'fixture.js','drill.js','使用说明.md','Catalog.cs','AssetBridge.cs','assets.css','assets.js','asset-fixture.js',
         'Transfer.cs','RuleDraft.cs','ops.css','ops.js','rules.js','Harness.md']]
include+=['tests/ops_ui.py','scripts/check_report.py','tests/profiles_ui.py','console/profiles.js','console/profiles.css']
include+=['tests/CatalogChecks.cs','tests/assets_ui.py']
include+=['console/ConfigBackup.cs','console/ReleaseCheck.cs','tests/BackupUpdateChecks.cs']
include+=['console/Preferences.cs','console/preferences.js','console/preferences.css','tests/settings_ui.py','tests/release.ps1','scripts/Setup.ps1','tests/setup.ps1']
include+=['console/PathReference.cs','console/ExerciseReport.cs','console/links.js','console/risk.js',
          'console/review.css','tests/safety_ui.py']
include+=['console/Gateway.cs','console/GatewaySession.py','console/ProbeGateway.py','console/gateway.css',
          'console/gateway.js','tests/gateway.py','tests/gateway_ui.py']
include+=['console/WatchArchive.cs','console/HealthWatch.cs','console/GatewayWatch.cs','console/watch.js','console/watch.css','console/watch-fixture.js',
          'console/Cloud.cs','console/CloudRoute.ps1','console/cloud.js','console/cloud.css','console/Presence.cs','console/Presence.ps1',
          'tests/HealthWatchChecks.cs','tests/GatewayWatchChecks.cs','tests/CloudChecks.cs','tests/watch_ui.py','tests/ops34_ui.py','tests/cloud_ui.py','tests/presence_ui.py']
include+=['console/AppRoutes.cs','console/ProxySnapshot.cs','console/proxy.js','console/proxy.css','console/proxy-fixture.js',
          'console/line-review.css','console/line-safety.js','console/line-drill.js','console/line-review.js','tests/line_review.js','tests/app_routes.py','tests/proxy_ui.py','tests/line_drill_ui.py','tests/line_safety_ui.py',
          'tests/ProxyChecks.cs','tests/AppRouteChecks.cs','tests/ProxySnapshotChecks.cs']
include+=['console/coverage.js','console/coverage.css','console/coverage-fixture.js','tests/coverage_ui.py',
          'tests/coverage.test.js','tests/CoverageLocalChecks.cs','tests/TrafficChecks.cs','tests/CoverageChecks.cs']
include+=['console/policy-trial.js','console/trial-panel.js','console/trial-panel.css','console/PolicyTrial.cs',
          'tests/policy_trial.test.js','tests/trial_panel_ui.py','tests/TrialPanelChecks.cs','tests/PolicyTrialChecks.cs','tests/replay_checks.py','tests/policy_interop.ps1','tests/policy_interop.py']
include+=['console/insight-engine.js','console/insights.js','console/insights.css','console/insight-fixture.js',
          'console/InsightReport.cs','tests/insight_ui.py','tests/insight.test.js','tests/insight_report.py',
          'tests/InsightChecks.cs','tests/InsightReportChecks.cs','scripts/check_insight.py']
include+=['console/ConnectionSummary.ps1','console/ConnectionSummary.cs']
include+=['console/RuleJournal.cs','console/PolicyFiles.cs','console/journal.js','console/journal.css',
          'tests/journal_ui.py','tests/lab_checks.py']+lab
include+=['scripts/console.ps1','scripts/console-page.ps1','tests/ConsoleChecks.cs','tests/console_host.py','tests/console_ui.py']
for entry in include:
    p=Path(entry)
    if p.suffix.lower() in ['.dll','.ico','.png']:continue
    content=p.read_text(encoding='utf-8-sig')
    if re.search(r'(?i)([A-Z]:\\Users\\|-----BEGIN [A-Z ]*PRIVATE KEY-----|192\.168\.\d+\.\d+)',content):
        raise RuntimeError('Personal data pattern in '+entry)
archive(source,[(f,f) for f in include]+[(dist/'RouteDeck.html','RouteDeck.html'),(dist/'RouteDeck-Console.html','RouteDeck-Console.html')])
with (out/'SHA256SUMS.txt').open('w',encoding='ascii',newline='\n') as sums:
    for f in [console,preview,live,rescue,linux,demo,source,page]+([switch] if with_switcher else []):
        sums.write(sha256((out/f).read_bytes()).hexdigest()+'  '+f+'\n')
print('Release set verified.')
