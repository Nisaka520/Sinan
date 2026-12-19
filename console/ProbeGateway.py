"""Read-only collector, run in an isolated Python on the SSH server."""
import http.client
import json
import os
import shutil
import time

PAIRS = '__RD_PAIRS__'
DOMAINS = ('chatgpt.com', 'openai.com', 'oaistatic.com', 'oaiusercontent.com')
PROXY = frozenset('hysteria2 hysteria tuic shadowsocks shadowsocksr snell vless vmess trojan socks5 http wireguard ssh anytls'.split())


def get_json(path):
    limit = 4 * 1024 * 1024
    client = http.client.HTTPConnection('127.0.0.1', 9090, timeout=2)
    try:
        client.request('GET', path, headers={'Connection': 'close'})
        response = client.getresponse()
        if response.status in (401, 403):
            raise PermissionError()
        if response.status != 200:
            raise OSError()
        data = response.read(limit + 1)
        if len(data) > limit:
            raise ValueError()
        return json.loads(data)
    finally:
        client.close()


def classify(ip, pairs, rows, proxies):
    matches = {}
    for row in rows:
        meta = row.get('metadata') or {}
        if meta.get('sourceIP') != ip or str(meta.get('network')).lower() != 'tcp':
            continue
        key = '%s:%s' % (meta.get('sourcePort'), meta.get('destinationPort'))
        if key in pairs:
            matches[key] = None if key in matches else row
    proxy = direct = reject = domains = hy2 = ruled = domain_proxy = domain_direct = 0
    for row in matches.values():
        if not row:
            continue
        meta = row['metadata']
        host = (meta.get('host') or meta.get('sniffHost') or '').lower().rstrip('.')
        related = any(host == d or host.endswith('.' + d) for d in DOMAINS)
        domains += related
        ruled += bool(row.get('rule'))
        chain = row.get('chains')
        if not isinstance(chain, list) or not chain:
            continue
        kind = proxies.get(chain[0], {}).get('type', '').lower()
        proxy += kind in PROXY
        direct += kind == 'direct'
        domain_proxy += related and kind in PROXY
        domain_direct += related and kind == 'direct'
        reject += kind in ('reject', 'rejectdrop', 'reject-drop')
        hy2 += kind == 'hysteria2'
    unknown = len(matches) - proxy - direct - reject
    return proxy, direct, reject, unknown, len(pairs) - len(matches), domains, hy2, ruled, domain_proxy, domain_direct


def audit():
    if not PAIRS:
        return 'empty'
    try:
        ip = os.environ['SSH_CONNECTION'].split()[0]
        rows = get_json('/connections')['connections']
        if not isinstance(rows, list):
            raise ValueError()
        # Keep the match counts when adapter metadata is unavailable.
        try:
            proxies = get_json('/proxies')['proxies']
            if not isinstance(proxies, dict):
                raise ValueError()
            state = 'ok'
        except Exception:
            proxies, state = {}, 'partial'
        counts = classify(ip, set(PAIRS.split(',')), rows, proxies)
        return state + '|' + '|'.join(map(str, counts))
    except PermissionError:
        return 'auth'
    except OSError:
        return 'unavailable'
    except Exception:
        return 'invalid'


def metric(fn):
    try:
        value = int(fn())
        return str(value) if value >= 0 else '-'
    except Exception:
        return '-'


def read(path):
    with open('/proc/' + path, encoding='ascii') as file:
        return file.read(65536)


def memory():
    fields = dict(line.split(':', 1) for line in read('meminfo').splitlines() if ':' in line)
    return 100 - 100 * int(fields['MemAvailable'].split()[0]) // int(fields['MemTotal'].split()[0])


def disk():
    usage = shutil.disk_usage('/')
    return 100 * usage.used // usage.total


def cpu_ticks():
    aggregate = read('stat').splitlines()[0].split()
    if aggregate[0] != 'cpu':
        raise ValueError()
    ticks = tuple(map(int, aggregate[1:9]))
    if len(ticks) != 8 or min(ticks) < 0:
        raise ValueError()
    return ticks


def cpu():
    before = cpu_ticks()
    time.sleep(0.2)
    after = cpu_ticks()
    elapsed = tuple(end - start for start, end in zip(before, after))
    total = sum(elapsed)
    if min(elapsed) < 0 or total <= 0:
        raise ValueError()
    idle = elapsed[3] + elapsed[4]
    return round(100 * (total - idle) / total)


def main():
    result = audit()
    stats = [lambda: read('sys/net/ipv4/ip_forward'),
             lambda: read('sys/net/ipv6/conf/all/forwarding'),
             lambda: round(float(read('loadavg').split()[0]) * 100),
             os.cpu_count, memory, disk, cpu]
    print('metrics=' + '|'.join(map(metric, stats)))
    print('audit=' + result)


if __name__ == '__main__':
    main()
