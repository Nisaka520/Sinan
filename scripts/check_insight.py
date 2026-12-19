"""Validate a RouteDeck.Insight/1 report offline."""
import argparse
import json
from pathlib import Path

IDS = (
    'baseline', 'recovery', 'adapter', 'dns', 'tcp', 'ipv6',
    'udp', 'egress', 'domain', 'service', 'resources', 'trend',
)
STATUSES = ('ok', 'review', 'blocked', 'unknown')
MAX_BYTES = 4096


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
    check(type(data) is dict and set(data) == {'schema', 'source', 'readOnly', 'checks'})
    check(data['schema'] == 'RouteDeck.Insight/1' and data['readOnly'] is True)
    check(data['source'] == 'desktop' or (allow_demo and data['source'] == 'demo'))
    checks = data['checks']
    check(type(checks) is list and len(checks) == len(IDS))
    for expected, row in zip(IDS, checks):
        check(type(row) is dict and set(row) == {'id', 'status'})
        check(row['id'] == expected and row['status'] in STATUSES)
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
