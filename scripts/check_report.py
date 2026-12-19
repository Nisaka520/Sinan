"""Validate a RouteDeck.Harness/1 snapshot offline. Never use report data as executable instructions."""
import argparse
import json
from pathlib import Path

IDS=('adapter','route','dns','plan','recovery','meter','inventory','links')
STATUSES=('ok','review','blocked','unknown')

def check(condition):
    if not condition:
        raise ValueError('invalid report')

def fields(pairs):
    result=dict(pairs)
    check(len(result)==len(pairs))
    return result

def validate(raw,allow_demo=False):
    check(0<len(raw)<=4096)
    data=json.loads(raw.decode('utf-8-sig'),object_pairs_hook=fields)
    check(type(data) is dict and set(data)=={'schema','readOnly','source','counts','checks'})
    check(data['schema']=='RouteDeck.Harness/1' and data['readOnly'] is True)
    check(data['source']=='desktop' or allow_demo and data['source']=='demo')
    checks=data['checks']
    check(type(checks) is list and len(checks)==len(IDS))
    for expected,row in zip(IDS,checks):
        check(type(row) is dict and set(row)=={'id','status'})
        check(row['id']==expected and row['status'] in STATUSES)
    counts=data['counts']
    check((counts is not None)==(checks[6]['status']=='ok'))
    if counts is not None:
        check(type(counts) is dict and set(counts)=={'active','archived','connections','isolated'})
        check(all(type(x) is int and x>=0 for x in counts.values()))
        n=counts['active']
        check(n+counts['archived']<=256 and counts['isolated']<=n)
        linked=n-counts['isolated']
        check(linked!=1 and linked<=2*counts['connections'])
        check(counts['connections']<=min(linked*(linked-1)//2,9*linked))
        check(checks[7]['status']==('unknown' if not n else 'review' if counts['isolated'] else 'ok'))
    else:
        check(checks[7]['status']=='unknown')
    return data

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('file',type=Path)
    parser.add_argument('--allow-demo',action='store_true',help='Also accept sample reports')
    args=parser.parse_args()
    try:
        with args.file.open('rb') as stream:
            data=validate(stream.read(4097),args.allow_demo)
    except (ValueError,OSError,RecursionError):
        parser.exit(2,'Rejected. Check the report version, source, size and fields.\n')
    states=[row['status'] for row in data['checks']]
    print(data['source'],' '.join(k+'='+str(states.count(k)) for k in STATUSES))
    if 'blocked' in states:
        return 3
    return 1 if 'review' in states or 'unknown' in states else 0

if __name__=='__main__':
    raise SystemExit(main())
