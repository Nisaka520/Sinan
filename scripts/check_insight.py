"""Validate a RouteDeck.Insight/1 or Insight/2 report offline."""
import argparse
import json
from pathlib import Path

IDS = (
    'baseline', 'recovery', 'adapter', 'dns', 'tcp', 'ipv6',
    'udp', 'egress', 'domain', 'service', 'resources', 'trend',
)
STATUSES = ('ok', 'review', 'blocked', 'unknown')
MAX_BYTES = 4096
TIPS = ["核对网卡和保护基准","核对待处理快照与离线救援说明","检查默认接口连接状态","对照已保存的 DNS 顺序","复查应用 IPv4 下一跳","核对 IPv6 网卡与路由","分开核对本机绑定和网关 UDP 出口","复查 TCP 代理与直连计数","核对相关域名的直连样本","复查服务状态和 IPv4 转发","检查 CPU、内存和根分区","在相同路径下重新采样并对照趋势"]


def check(condition):
    if not condition:
        raise ValueError('invalid insight report')


def unique_fields(pairs):
    result = dict(pairs)
    check(len(result) == len(pairs))
    return result


def reject_constant(value):
    raise ValueError('invalid JSON constant')


def validate(raw, allow_demo=False):
    check(0 < len(raw) <= MAX_BYTES)
    data = json.loads(raw.decode('utf-8-sig'), object_pairs_hook=unique_fields,
                      parse_constant=reject_constant)
    check(type(data) is dict and data.get('schema') in ('RouteDeck.Insight/1','RouteDeck.Insight/2'))
    detailed = data['schema'] == 'RouteDeck.Insight/2'
    fields = {'schema', 'source', 'readOnly', 'checks'}
    if detailed:
        fields.update(('capturedAt','localAt','gatewayAt','summary','actions'))
    check(set(data) == fields and data['readOnly'] is True)
    check(data['source'] == 'desktop' or (allow_demo and data['source'] == 'demo'))
    checks = data['checks']
    check(type(checks) is list and len(checks) == len(IDS))
    for expected, row in zip(IDS, checks):
        check(type(row) is dict and set(row) == {'id', 'status'})
        check(row['id'] == expected and row['status'] in STATUSES)
    if detailed:
        for key in ('capturedAt','localAt','gatewayAt'):
            check(type(data[key]) is int and 0 <= data[key] <= 253402300799999)
        check(data['capturedAt'] >= max(1,data['localAt'],data['gatewayAt']))
        check(data['summary'] == {s:sum(c['status']==s for c in checks) for s in STATUSES})
        check(all(type(n) is int for n in data['summary'].values()))
        check(data['actions'] == [{'id':c['id'],'step':tip} for c,tip in zip(checks,TIPS) if c['status']!='ok'])
    return data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('file', type=Path)
    parser.add_argument('--allow-demo', action='store_true', help='Also accept sample reports')
    args = parser.parse_args()
    try:
        with args.file.open('rb') as stream:
            data = validate(stream.read(MAX_BYTES + 1), args.allow_demo)
    except (ValueError, OSError, RecursionError):
        parser.exit(2, 'Rejected. Check the report version, source, size and fields.\n')
    states = [row['status'] for row in data['checks']]
    print(data['source'], ' '.join(key + '=' + str(states.count(key)) for key in STATUSES))
    if 'blocked' in states:
        return 3
    return 1 if 'review' in states or 'unknown' in states else 0


if __name__ == '__main__':
    raise SystemExit(main())
