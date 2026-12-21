"""Read-only collector, run in an isolated Python on the SSH server."""
from datetime import datetime
import base64
import unicodedata
import http.client
import json
import os
import re
import shutil
import time

PAIRS = '__RD_PAIRS__'
PORT_TEXT = '__RD_API_PORT__'
TOKEN_TEXT = '__RD_API_TOKEN__'
API_PORT = 9090 if PORT_TEXT.startswith('_') else int(PORT_TEXT)
API_TOKEN = b'' if TOKEN_TEXT.startswith('_') else base64.b64decode(TOKEN_TEXT, validate=True)
if not 1 <= API_PORT <= 65535 or len(API_TOKEN) > 256 or any(
        unicodedata.category(ch) in ('Cc', 'Zl', 'Zp') for ch in API_TOKEN.decode('utf8')):
    raise ValueError()
DOMAINS = ('chatgpt.com', 'openai.com', 'oaistatic.com', 'oaiusercontent.com')
PROXY = frozenset('hysteria2 hysteria tuic shadowsocks shadowsocksr snell vless vmess trojan socks5 http wireguard ssh anytls'.split())
GROUP_TYPES = frozenset('selector urltest fallback loadbalance relay'.split())
NODE_TYPES = PROXY | frozenset(('direct reject rejectdrop compatible pass passrule rematch dns mieru sudoku '
                               'masque trusttunnel shadowquic openvpn tailscale zerotier easytier gostrelay').split())
HISTORY_TIME = re.compile(r'([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2})(?:\.([0-9]{1,9}))?(Z|[+-][0-9]{2}:[0-5][0-9])')
MAX_SAFE_BYTES = 2**53 - 1


def get_json(path):
    limit = 4 * 1024 * 1024
    client = http.client.HTTPConnection('127.0.0.1', API_PORT, timeout=2)
    try:
        headers = {'Connection': 'close'}
        if API_TOKEN:
            headers['Authorization'] = b'Bearer ' + API_TOKEN
        client.request('GET', path, headers=headers)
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


def adapter_kind(adapter):
    value = adapter.get('type') if isinstance(adapter, dict) else None
    return value.lower() if isinstance(value, str) else ''


def connection_kind(row, proxies):
    chain = row.get('chains')
    if isinstance(chain, list) and chain and isinstance(chain[0], str):
        return adapter_kind(proxies.get(chain[0]))
    return ''


def route_flag(kind):
    return 'p' if kind in PROXY else {'direct': 'd', 'reject': 'r', 'rejectdrop': 'r', 'reject-drop': 'r'}.get(kind, 'u')


def classify(ip, pairs, rows, proxies, chains=None):
    keys = set(pairs)
    matches = {}
    udp = dict.fromkeys('pdru', 0)
    for row in rows:
        meta = row.get('metadata') if isinstance(row, dict) else None
        if not isinstance(meta, dict) or meta.get('sourceIP') != ip:
            continue
        network = meta.get('network')
        network = network.lower() if isinstance(network, str) else ''
        if network == 'udp':
            udp[route_flag(connection_kind(row, proxies))] += 1
        if network != 'tcp':
            continue
        key = '%s:%s' % (meta.get('sourcePort'), meta.get('destinationPort'))
        if key in keys:
            matches[key] = None if key in matches else row
    if chains is not None:
        for pair in pairs:
            chain = (matches.get(pair) or {}).get('chains')
            chains.append(set(chain) if isinstance(chain, list) and all(isinstance(x, str) for x in chain) else set())
    flags = []
    traffic = ['-'] * len(pairs)
    hy2 = ruled = 0
    for index, pair in enumerate(pairs):
        if pair not in matches:
            flags.append('m')
            continue
        row = matches[pair]
        if row is None:
            flags.append('u')
            continue
        meta = row['metadata']
        host = meta.get('host') or meta.get('sniffHost')
        host = host.lower().rstrip('.') if isinstance(host, str) else ''
        related = any(host == d or host.endswith('.' + d) for d in DOMAINS)
        ruled += bool(row.get('rule'))
        kind = connection_kind(row, proxies)
        hy2 += kind == 'hysteria2'
        flag = route_flag(kind)
        flags.append(flag.upper() if related else flag)
        upload, download = row.get('upload'), row.get('download')
        if all(type(value) is int and 0 <= value <= MAX_SAFE_BYTES for value in (upload, download)):
            traffic[index] = '%d,%d' % (upload, download)
    flags = ''.join(flags)
    counts = tuple(flags.lower().count(letter) for letter in 'pdrum')
    return (counts + (sum(map(str.isupper, flags)), hy2, ruled, flags.count('P'), flags.count('D')),
            flags, ';'.join(traffic), ','.join(str(udp[flag]) for flag in 'pdru'))


def proxy_table():
    try:
        proxies = get_json('/proxies')['proxies']
        if isinstance(proxies, dict):
            return 'ok', proxies
    except PermissionError:
        return 'auth', None
    except OSError:
        return 'unavailable', None
    except Exception:
        pass
    return 'invalid', None


def count_active(ip, rows, proxies, active):
    # A chain begins with the actual outbound. Never infer it from the selector's current choice.
    if active is None or proxies is None:
        return
    counts = {}
    for row in rows:
        if not isinstance(row, dict):
            continue
        meta, chain = row.get('metadata'), row.get('chains')
        if (not isinstance(meta, dict) or meta.get('sourceIP') != ip or
                str(meta.get('network')).lower() not in ('tcp', 'udp') or
                not isinstance(chain, list) or not chain or not all(isinstance(x, str) and x for x in chain)):
            continue
        kind = adapter_kind(proxies.get(chain[0]))
        if kind in NODE_TYPES and kind not in ('direct', 'reject', 'rejectdrop', 'pass', 'passrule', 'dns', 'other', 'compatible', 'rematch'):
            counts[chain[0]] = counts.get(chain[0], 0) + 1
    active.append(counts)


def audit(chains=None, active=None):
    if not PAIRS:
        state, proxies = proxy_table()
        if active is not None and state == 'ok':
            try:
                rows = get_json('/connections')['connections']
                if isinstance(rows, list):
                    count_active(os.environ['SSH_CONNECTION'].split()[0], rows, proxies, active)
            except (KeyError, IndexError, OSError, TypeError, ValueError):
                pass
        return ('empty' if state == 'ok' else state), proxies, '', '', '-'
    proxies = None
    try:
        ip = os.environ['SSH_CONNECTION'].split()[0]
        rows = get_json('/connections')['connections']
        if not isinstance(rows, list):
            raise ValueError()
        # Keep the match counts when adapter metadata is unavailable.
        _, proxies = proxy_table()
        state = 'partial' if proxies is None else 'ok'
        counts, flags, traffic, udp = classify(ip, PAIRS.split(','), rows, proxies or {}, chains)
        count_active(ip, rows, proxies, active)
        return state + '|' + '|'.join(map(str, counts)), proxies, flags, traffic, udp
    except PermissionError:
        return 'auth', proxies, '', '', '-'
    except OSError:
        return 'unavailable', proxies, '', '', '-'
    except Exception:
        return 'invalid', proxies, '', '', '-'


def history_fields(adapter, now):
    alive = adapter.get('alive')
    flag = ('1' if alive else '0') if type(alive) is bool else '-'
    history = adapter.get('history')
    if not isinstance(history, list) or not history or not isinstance(history[-1], dict):
        return flag, '-', '-'
    latest = history[-1]
    delay = latest.get('delay')
    delay = str(delay) if type(delay) is int and 0 < delay < 65535 else '-'
    stamp = latest.get('time')
    match = HISTORY_TIME.fullmatch(stamp) if isinstance(stamp, str) and len(stamp) <= 35 else None
    age = '-'
    if match:
        seconds, fraction, offset = match.groups()
        try:
            zone = '+0000' if offset == 'Z' else offset.replace(':', '')
            stamp = datetime.strptime(seconds + '.' + (fraction or '').ljust(6, '0')[:6] + zone,
                                      '%Y-%m-%dT%H:%M:%S.%f%z')
            elapsed = now - stamp.timestamp()
            if 0 <= elapsed <= 2147483647:
                age = str(int(elapsed))
        except (ValueError, OverflowError, OSError):
            pass
    return flag, delay, age


def proxy_snapshot(adapters, aliases=None, node_names=None, active=None):
    if adapters is None:
        return '-'
    groups, nodes = {}, {}
    for name, adapter in adapters.items():
        if not name or not isinstance(adapter, dict):
            continue
        kind = adapter_kind(adapter)
        if kind in GROUP_TYPES:
            names = adapter.get('all')
            members = list(dict.fromkeys(item for item in names if isinstance(item, str) and item and item != name)) if isinstance(names, list) else []
            current = adapter.get('now')
            current = current if isinstance(current, str) and current in members else ''
            groups[name] = kind, current, members
        else:
            nodes[name] = 'rejectdrop' if kind == 'reject-drop' else kind if kind in NODE_TYPES else 'other'

    chosen_groups = {}
    ranks = {'selector': 0, 'fallback': 1, 'urltest': 2}
    priority = sorted(groups, key=lambda name: (not groups[name][1], ranks.get(groups[name][0], 3)))
    for name in priority:
        # Keep named group roots and follow their selected descendants while space remains.
        while name in groups and name not in chosen_groups and len(chosen_groups) < 12:
            chosen_groups[name] = 'g%d' % (len(chosen_groups) + 1)
            name = groups[name][1]
        if len(chosen_groups) == 12:
            break
    chosen_nodes = {}
    candidates = []
    for name in chosen_groups:
        _, current, members = groups[name]
        if current in nodes and current not in chosen_nodes:
            chosen_nodes[current] = 'n%d' % (len(chosen_nodes) + 1)
        candidates.append([item for item in members if item in nodes][:16])
    if active:
        for name in sorted(active[0], key=active[0].get, reverse=True):
            if name in nodes and name not in chosen_nodes and len(chosen_nodes) < 48:
                chosen_nodes[name] = 'n%d' % (len(chosen_nodes) + 1)
    # Share the remaining node slots across shown groups before adding other nodes.
    for index in range(16):
        for items in candidates:
            if index < len(items) and items[index] not in chosen_nodes and len(chosen_nodes) < 48:
                chosen_nodes[items[index]] = 'n%d' % (len(chosen_nodes) + 1)
    for name in nodes:
        if len(chosen_nodes) == 48:
            break
        if name not in chosen_nodes:
            chosen_nodes[name] = 'n%d' % (len(chosen_nodes) + 1)
    if aliases is not None:
        aliases.extend(chosen_groups)
    if node_names is not None:
        node_names.extend(chosen_nodes)
    ids = {**chosen_groups, **chosen_nodes}
    group_rows = []
    for name in chosen_groups:
        kind, current, members = groups[name]
        selected = ids.get(current, '')
        shown = [ids[item] for item in members if item in ids][:16]
        if selected and selected not in shown:
            shown = shown[:15] + [selected]
        group_rows.append(','.join([kind, selected, str(len(members))] + shown))
    now = time.time()
    node_rows = [','.join((nodes[name],) + history_fields(adapters[name], now)) for name in chosen_nodes]
    return '%d,%d|%s|%s' % (len(groups), len(nodes), ';'.join(group_rows), ';'.join(node_rows))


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


def encoded_label(name):
    if not name.strip() or len(name) > 48 or any(
            unicodedata.category(ch)[0] == 'C' or ch in '<>"\u2028\u2029' for ch in name):
        return ''
    raw = name.encode('utf-8')
    return base64.urlsafe_b64encode(raw).decode('ascii').rstrip('=') if len(raw) <= 48 else ''


def label_line(groups, nodes, active, budget):
    if not groups and not nodes:
        return ''
    counts = ','.join(str(active[0].get(name, 0)) for name in nodes) if active else '-'
    names = groups + nodes
    fields = [''] * len(names)
    remaining = budget - len('labels=|\n') - len(counts) - len(names) + 1
    if remaining < 0:
        return ''
    # Omit whole names, never truncate a UTF-8 character or shift an ID.
    for i, name in enumerate(names):
        value = encoded_label(name)
        if len(value) <= remaining:
            fields[i] = value
            remaining -= len(value)
    return 'labels=' + ','.join(fields) + '|' + counts + '\n'


def main():
    chains, aliases, nodes, active = [], [], [], []
    result, proxies, flags, traffic, udp = audit(chains, active)
    stats = [lambda: read('sys/net/ipv4/ip_forward'),
             lambda: read('sys/net/ipv6/conf/all/forwarding'),
             lambda: round(float(read('loadavg').split()[0]) * 100),
             os.cpu_count, memory, disk, cpu]
    lines = ['metrics=' + '|'.join(map(metric, stats)), 'audit=' + result,
             'proxy=' + proxy_snapshot(proxies, aliases, nodes, active)]
    if flags and proxies is not None:
        masks = [sum(1 << i for i, name in enumerate(aliases) if name in chain) for chain in chains]
        flags += '|' + ','.join(map(str, masks))
    lines.extend(['apps=' + flags, 'bytes=' + traffic, 'udp=' + udp])
    body = '\n'.join(lines) + '\n'
    print(body + label_line(aliases, nodes, active, 8192 - 513 - len(body)), end='')


if __name__ == '__main__':
    main()
