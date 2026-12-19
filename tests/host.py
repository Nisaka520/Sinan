"""Exercise config expansion only (-G) and run the status script with local built-in stubs."""
import os
from pathlib import Path
from subprocess import run, DEVNULL

base=Path(__file__).resolve().parents[1]
git=Path(os.environ['ProgramFiles']) / 'Git' / 'usr' / 'bin'
system=Path(os.environ['SystemRoot']) / 'System32'
args=run([base/'work/LiveChecks.exe','--fixture-options'],stdin=DEVNULL,
         capture_output=True,encoding='utf-8-sig',check=True,timeout=5).stdout.split()
assert args[:2]==['-F','none'] and args[-3:]==['192.0.2.50','sh','-s']
clients=0
for exe in [system/'OpenSSH/ssh.exe',git/'ssh.exe']:
    if not exe.is_file():continue
    # -G prints evaluated configuration and exits, no connection or key enrollment.
    data=run([exe,'-G',*args],stdin=DEVNULL,capture_output=True,timeout=5,check=True).stdout
    options=dict(line.split(' ',1) for line in data.decode('utf-8','replace').splitlines() if ' ' in line)
    for k in ('batchmode','stricthostkeychecking','clearallforwardings'):
        assert options[k] in ('yes','true'),k
    for k in ('passwordauthentication','kbdinteractiveauthentication','updatehostkeys','forwardagent'):
        assert options[k] in ('no','false'),k
    assert options['preferredauthentications']=='publickey'
    assert options['user']=='operator' and options['port']=='2222'
    assert options['hostname']=='192.0.2.50' and options['bindaddress']=='192.0.2.57'
    clients+=1
print('PASS SSH config-only expansion' if clients else 'SKIP SSH client missing',clients)
shell=git/'sh.exe'
if not shell.is_file():
    print('SKIP Git sh missing')
    raise SystemExit(0)
script=(base/'live/Status.sh').read_text(encoding='ascii')
assert script.count('< /proc/uptime')==1
script=script.replace('< /proc/uptime',"<<'UP'\n1128800.35 981.25\nUP\ntrue")
stubs="""
PATH=/nonexistent
uname() { case "$1" in -s) echo Linux ;; -r) echo 6.1.0-28-amd64 ;; esac; }
systemctl() {
    case "$*" in
        *show*mihomo.service|*show*AdGuardHome.service) echo loaded ;;
        *show*sing-box.service) echo not-found; return 4 ;;
        *show*hostapd.service) echo masked ;;
        *is-active*mihomo.service) echo active ;;
        *is-active*AdGuardHome.service) echo failed; return 3 ;;
        *) exit 22 ;;
    esac
}
"""
for case in ('normal','unknown','not-linux'):
    script1=stubs+script
    if case=='unknown':script1=script1.replace('systemctl()','stub()')
    if case=='not-linux':script1=script1.replace('echo Linux','echo Example')
    result=run([shell,'-s'],input=script1.encode('ascii'),capture_output=True,timeout=5,
               env={k:os.environ[k] for k in ('SystemRoot','WINDIR','TEMP','TMP')})
    if case=='not-linux':
        assert result.returncode==42
    else:
        assert result.returncode==0, result.stderr
        expected=['kernel=6.1.0-28-amd64','uptime=1128800']
        states=['active','missing','failed','masked'] if case=='normal' else ['unknown']*4
        expected.extend(unit+'='+state for unit,state in zip(['mihomo','sing-box','AdGuardHome','hostapd'],states))
        assert result.stdout.decode('ascii').splitlines()==expected
    print('PASS offline POSIX probe',case)
