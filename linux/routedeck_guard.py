#!/usr/bin/python3 -I
"""Local-only guard for two fixed Linux services. No network listener or shell."""
import base64
import hashlib
import json
import math
import os
from pathlib import Path
import re
import secrets
import stat
import subprocess
import sys
import tempfile
import time

ROOT = Path('/var/lib/routedeck-guard')
RUN = Path('/run/routedeck-guard')
PROGRAM = Path('/usr/local/libexec/routedeck_guard.py')
TARGETS = {'mihomo': Path('/etc/mihomo/config.yaml'),
           'sing-box': Path('/etc/sing-box/config.json')}
WINDOW = 90
MAX_BYTES = 2 * 1024 * 1024
TIMER = 'routedeck-rollback.timer'

class Refuse(RuntimeError):
    pass

def require(ok, reason):
    if not ok:
        raise Refuse(reason)

def checksum(blob):
    return hashlib.sha256(blob).hexdigest()

def encode(blob):
    return base64.b64encode(blob).decode('ascii')

def decode(value):
    return base64.b64decode(value, validate=True)

def trusted(path, folder=False, private=False):
    for directory in path.parents:
        meta = directory.lstat()
        require(stat.S_ISDIR(meta.st_mode) and meta.st_uid == 0 and not meta.st_mode & 0o022,
                'unsafe parent directory')
    meta = path.lstat()
    valid = stat.S_ISDIR(meta.st_mode) if folder else stat.S_ISREG(meta.st_mode) and meta.st_nlink == 1
    require(valid and meta.st_uid == 0 and not meta.st_mode & (0o077 if private else 0o022),
            'unsafe owner, permissions or link')
    return meta

def safe_read(path, limit, private=False):
    meta = trusted(path, private=private)
    require(0 < meta.st_size <= limit, 'invalid file size')
    with os.fdopen(os.open(path, os.O_RDONLY | os.O_NOFOLLOW), 'rb') as stream:
        require(os.path.samestat(meta, os.fstat(stream.fileno())), 'file identity changed')
        blob = stream.read(limit + 1)
        require(len(blob) == meta.st_size, 'file changed while reading')
    return blob, meta

def flush_directory(directory):
    fd = os.open(directory, os.O_RDONLY | os.O_DIRECTORY)
    try:
        os.fsync(fd)
    finally:
        os.close(fd)

def replace(path, blob, mode=0o600, gid=0):
    fd, temp = tempfile.mkstemp(dir=path.parent, prefix='.routedeck-')
    try:
        with os.fdopen(fd, 'wb') as f:
            os.fchown(f.fileno(), 0, gid)
            os.fchmod(f.fileno(), mode)
            f.write(blob)
            f.flush()
            os.fsync(f.fileno())
        os.replace(temp, path)
        flush_directory(path.parent)
    finally:
        if os.path.exists(temp):
            os.unlink(temp)

class Local:
    def __init__(self):
        require(sys.platform == 'linux' and os.geteuid() == 0, 'Linux root required')
        require(Path(__file__).absolute() == PROGRAM, 'use installed program')
        trusted(PROGRAM)
        for directory in (ROOT, RUN):
            directory.mkdir(mode=0o700, exist_ok=True)
            trusted(directory, folder=True, private=True)
        self.journal = ROOT / 'pending.json'
        self.pulse = RUN / 'pulse'

    def clock(self):
        return time.clock_gettime(time.CLOCK_BOOTTIME)

    def boot(self):
        return Path('/proc/sys/kernel/random/boot_id').read_text(encoding='ascii').strip()

    def load(self):
        if not self.journal.exists():
            return None
        return json.loads(safe_read(self.journal, 7 * MAX_BYTES, True)[0])

    def save(self, record):
        replace(self.journal, json.dumps(record, separators=(',', ':')).encode('ascii'))

    def clear(self):
        self.journal.unlink()
        flush_directory(ROOT)

    def read(self, unit):
        path = TARGETS[unit]
        blob, meta = safe_read(path, MAX_BYTES)
        require(not meta.st_mode & 0o7111 and not os.listxattr(path), 'unsupported config metadata')
        return blob, [stat.S_IMODE(meta.st_mode), meta.st_gid]

    def candidate(self, unit):
        return safe_read(ROOT / (unit + '.next'), MAX_BYTES, True)[0]

    def write(self, unit, blob, attrs):
        replace(TARGETS[unit], blob, *attrs)

    def service(self, action, name):
        require(action in ('restart', 'is-active') and name in [u+'.service' for u in TARGETS]+[TIMER],
                'unrecognized action')
        try:
            proc = subprocess.run(['/usr/bin/systemctl', '--no-pager', action, name],
                                  stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                  env={'PATH': '/usr/sbin:/usr/bin:/sbin:/bin', 'LC_ALL': 'C'},
                                  timeout=12, check=False)
            return proc.returncode == 0 and (action == 'restart' or proc.stdout.strip() == b'active')
        except (OSError, subprocess.TimeoutExpired):
            return False

    def active(self, unit):
        return self.service('is-active', unit + '.service')

    def restart(self, unit):
        return self.service('restart', unit + '.service') and self.active(unit)

    def heartbeat(self):
        replace(self.pulse, str(self.clock()).encode('ascii'))

    def ready(self):
        try:
            age = self.clock() - float(safe_read(self.pulse, 64, True)[0])
            return 0 <= age <= 16 and self.service('is-active', TIMER)
        except (OSError, ValueError, Refuse):
            return False

class Guard:
    def __init__(self, host):
        self.host = host

    def pending(self):
        record = self.host.load()
        if record is None:
            return None
        fields = {'unit', 'id', 'phase', 'original', 'next', 'original_hash', 'next_hash',
                  'attrs', 'attempts', 'boot', 'until'}
        require(type(record) is dict and set(record) == fields, 'bad record fields')
        require(isinstance(record['unit'], str) and record['unit'] in TARGETS
                and isinstance(record['id'], str) and re.fullmatch('[a-f0-9]{24}', record['id']), 'bad record')
        require(record['phase'] in ('armed','applying','verify','undo','blocked'), 'bad phase')
        attrs = record['attrs']
        require(type(attrs) is list and len(attrs) == 2
                and all(type(value) is int for value in attrs)
                and 0 <= attrs[0] <= 0o777 and not attrs[0] & 0o133 and 0 <= attrs[1] < 2**32 - 1,
                'bad config metadata')
        attempts, until, boot = record['attempts'], record['until'], record['boot']
        require(type(attempts) is int and attempts >= 0
                and type(until) in (int, float) and 0 <= until <= 1e12 and math.isfinite(until)
                and isinstance(boot, str) and 0 < len(boot) <= 64, 'bad record state')
        for key in ('original','next'):
            data = decode(record[key])
            require(0 < len(data) <= MAX_BYTES and checksum(data) == record[key+'_hash'], 'snapshot damaged')
        return record

    def remaining(self, r):
        return r['until']-self.host.clock() if self.host.boot() == r['boot'] else -1

    def status(self):
        r = self.pending()
        if r is None:
            return 'idle timer=' + ('ready' if self.host.ready() else 'not-ready')
        return '{} {} {} remaining={}s'.format(r['id'], r['unit'], r['phase'], max(0,int(self.remaining(r))))

    def arm(self, unit, update=False):
        require(unit in TARGETS and self.pending() is None, 'unknown service or already armed')
        h = self.host
        require(h.ready() and h.active(unit), 'timer or original service not ready')
        old, attrs = h.read(unit)
        new = h.candidate(unit) if update else old
        require(not update or old != new, 'candidate unchanged')
        r = dict(id=secrets.token_hex(12), unit=unit, phase='armed', original=encode(old), next=encode(new),
                 original_hash=checksum(old), next_hash=checksum(new), attrs=attrs, attempts=0,
                 boot=h.boot(), until=h.clock()+WINDOW)
        h.save(r)
        require(self.pending() == r, 'snapshot verification failed')
        return r['id']

    def get(self, key):
        r = self.pending()
        require(r is not None and r['id']==key, 'no matching pending operation')
        return r

    def check_file(self, r, allowed):
        blob, attrs = self.host.read(r['unit'])
        require(attrs==r['attrs'] and checksum(blob) in allowed, 'config conflict; inspect manually')
        return blob

    def apply(self, key):
        r = self.get(key)
        h = self.host
        require(r['phase']=='armed' and h.ready() and h.active(r['unit']) and self.remaining(r)>40,
                'not armed, timer unavailable or insufficient time')
        old = self.check_file(r, [r['original_hash']])
        new = decode(r['next'])
        r['phase']='applying'
        h.save(r)
        try:
            if old != new:
                h.write(r['unit'], new, r['attrs'])
            self.check_file(r, [r['next_hash']])
            require(h.restart(r['unit']) and self.remaining(r)>0, 'service failed or deadline reached')
            r['phase']='verify'
            h.save(r)
        except Exception:
            self.rollback(r)
            raise
        return 'verify connectivity independently before confirming'

    def confirm(self, key):
        r = self.get(key)
        require(r['phase']=='verify', 'not awaiting confirmation')
        self.check_file(r, [r['next_hash']])
        require(self.host.ready() and self.host.active(r['unit']) and self.remaining(r)>0,
                'timer missing, service unavailable or deadline reached')
        self.host.clear()
        return 'kept'

    def rollback(self, r):
        h = self.host
        if r['phase']=='armed':
            h.clear()
            return 'expired without applying'
        r['attempts'] += 1
        r['phase']='blocked' if r['attempts']>=3 else 'undo'
        h.save(r)
        old = decode(r['original'])
        current = self.check_file(r, [r['original_hash'],r['next_hash']])
        if current != old:
            h.write(r['unit'],old,r['attrs'])
        require(h.restart(r['unit']), 'rollback restart failed; snapshot retained')
        self.check_file(r, [r['original_hash']])
        h.clear()
        return 'restored'

    def tick(self):
        self.host.heartbeat()
        r = self.pending()
        if r is None:
            return 'idle'
        if r['phase']=='blocked':
            return 'blocked'
        if r['phase'] in ('undo','applying') or self.remaining(r)<=0:
            return self.rollback(r)
        return 'waiting'

def main(args):
    import fcntl
    os.umask(0o077)
    h = Local()
    # Lock the directory, not the replaceable journal inode.
    lock = os.open(ROOT, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
    try:
        fcntl.flock(lock, fcntl.LOCK_EX)
        g = Guard(h)
        if args==['tick']:
            result=g.tick()
            if result in ('idle','waiting','blocked'):
                return
        elif args==['status']:
            result=g.status()
        elif len(args)==2 and args[0] in ('arm','arm-config'):
            result=g.arm(args[1],args[0]=='arm-config')
        elif len(args)==2 and args[0] in ('apply','confirm','revert'):
            if args[0]=='apply':
                result=g.apply(args[1])
            elif args[0]=='confirm':
                result=g.confirm(args[1])
            else:
                result=g.rollback(g.get(args[1]))
        else:
            raise Refuse('use status, arm UNIT, arm-config UNIT, apply ID, confirm ID or revert ID')
        print(result)
    finally:
        os.close(lock)

if __name__=='__main__':
    try:
        main(sys.argv[1:])
    except Refuse as error:
        print(str(error), file=sys.stderr)
        sys.exit(2)
    except Exception:
        print('Local guard error. Check installation, service and snapshot locally.', file=sys.stderr)
        sys.exit(3)
