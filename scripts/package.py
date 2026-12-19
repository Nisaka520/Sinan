"""Create local, offline packages from a fixed allowlist. Never walk personal folders."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import re
import ipaddress
import os

root=Path(__file__).resolve().parent.parent
os.chdir(root)
dist=Path('dist')
out=dist/'release'/'0.4.0'
out.mkdir(exist_ok=True,parents=True)
demo='RouteDeck-0.3.0-Offline-x64.zip'
live='RouteDeck-Developer-0.4.0-x64.zip'
rescue='RouteDeck-Rescue-0.4.0-x64.zip'
linux='RouteDeck-Linux-Guard-0.4.0.zip'
source='RouteDeck-0.4.0-Source.zip'
page='RouteDeck-0.3.0.html'

def archive(name, files):
    with ZipFile(out/name,'w',compression=ZIP_DEFLATED,compresslevel=9) as z:
        for raw,entry in files:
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
def literal(path,pattern):
    return pattern.encode('utf-16-le') in path.read_bytes()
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
include=['README.md','项目进度.md','验收记录.md','package.json','.gitignore','.gitattributes',
 'assets/mark.svg','assets/preview.ico','desktop/RouteDeck.cs','desktop/Guard.cs','desktop/演练说明.md',
 'live/Engine.cs','live/Inspect.ps1','live/Main.cs','live/Monitor.cs','live/Vault.cs','live/WindowsLink.cs',
 'live/Worker.cs','live/Preview.cs','live/Status.sh','live/HostProbe.cs','live/LinuxStatus.cs','live/使用说明.md','scripts/bundle.ps1','scripts/desktop.ps1','scripts/icon.py',
 'scripts/live.ps1','scripts/package.py','scripts/verify.ps1','src/app.js','src/model.js','src/guard.js',
 'src/inventory.js','src/workspace.js','src/files.js','src/profile.js','src/policy.js','src/index.html',
 'src/styles.css','src/workspace.css','tests/model.test.js','tests/workspace.test.js','tests/browser.py',
 'tests/guard.py','tests/host.py','tests/workspaces.py','tests/LiveChecks.cs','tests/LiveUiChecks.cs']
include+=['vendor/webview2/'+s for s in demos[1:]]
include+=['live/Health.cs','live/Rescue.cs','断网自救.md','tests/rollback.py']+linux_files
for entry in include:
    p=Path(entry)
    if p.suffix.lower() in ['.dll','.ico']:continue
    content=p.read_text(encoding='utf-8-sig')
    if re.search(r'(?i)([A-Z]:\\Users\\|-----BEGIN [A-Z ]*PRIVATE KEY-----|192\.168\.\d+\.\d+)',content):
        raise RuntimeError('Personal data pattern in '+entry)
archive(source,[(f,f) for f in include]+[(dist/'RouteDeck.html','RouteDeck.html')])
with (out/'SHA256SUMS.txt').open('w',encoding='ascii',newline='\n') as sums:
    for f in [live,rescue,linux,demo,source,page]:
        sums.write(sha256((out/f).read_bytes()).hexdigest()+'  '+f+'\n')
print('Release set verified.')
