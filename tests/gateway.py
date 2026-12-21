"""Isolated gateway classifier, controller and session tests. No SSH, loopback HTTP only."""
import contextlib
from datetime import datetime, timezone
import io
import json
import os
from pathlib import Path
import sys
import types
from unittest.mock import MagicMock, patch


def module(name):
    source = (Path('console') / (name + '.py')).read_text(encoding='utf8')
    mod = types.ModuleType(name)
    exec(compile(source, name, 'exec'), mod.__dict__)
    return mod


def check_native_template():
    import base64
    import secrets
    import subprocess
    import threading
    from http.server import BaseHTTPRequestHandler, HTTPServer
    expected = secrets.token_urlsafe(24) + "'&"
    seen = []

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_GET(self):
            authorized = self.headers.get('Authorization') == 'Bearer ' + expected
            seen.append((self.path, authorized))
            self.send_response(200 if authorized else 401)
            self.end_headers()
            self.wfile.write(b'{}')

    # Build the actual C# heredoc through pipes. No credentials in argv or files.
    command = r"""
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path 'work/Console-Test/ConsoleChecks.exe').Path)
$api=[Activator]::CreateInstance($a.GetType('RouteDeckLive.GatewayApi'),$true)
$api.port=[int][Console]::ReadLine()
$api.secret=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::ReadLine()))
$m=$a.GetType('RouteDeckLive.ConsoleHost').GetMethod('GatewayScript',[Reflection.BindingFlags]'Static,NonPublic')
$s=$m.Invoke($null,[object[]]@('',0,$api))
[Console]::Write([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($s)))
"""
    with HTTPServer(('127.0.0.1', 0), Handler) as server:
        worker = threading.Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            for secret in ('', expected):
                stdin = str(server.server_port).encode() + b'\n' + base64.b64encode(secret.encode()) + b'\n'
                proc = subprocess.run(['powershell.exe','-NoProfile','-NonInteractive','-Command',command],
                                      input=stdin, capture_output=True, timeout=15, check=True)
                body = base64.b64decode(proc.stdout).decode()
                code = body.split("<<'RD_COLLECT'\n", 1)[1].split('\nRD_COLLECT', 1)[0]
                assert expected not in body and code.count("HTTPConnection('127.0.0.1', API_PORT, timeout=2)")==1
                env = {'__name__':'probe_test'}
                exec(code, env)
                try:
                    assert env['get_json']('/proxies') == {} and secret
                except PermissionError:
                    assert not secret
        finally:
            server.shutdown()
            worker.join(2)
    assert seen == [('/proxies',False),('/proxies',True)]
    print('PASS native stdin template, loopback only, unauthorized 401 and authenticated 200')


check_native_template()
c = module('ProbeGateway')
client = '192.0.2.57'
c.PAIRS = ','.join('%d:443' % i for i in range(1, 10))
proxies = {'private-name': {'type': 'Hysteria2'}, 'local': {'type': 'Direct'},
           'reject': {'type': 'Reject'}, 'group': {'type': 'Selector'}}


def row(n, name='private-name', host='', source=client, network='tcp'):
    return {'metadata': {'sourceIP': source, 'network': network, 'sourcePort': str(n),
                         'destinationPort': 443, 'host': host}, 'chains': [name, 'group'], 'rule': 'test'}


rows = [row(1, host='API.OpenAI.COM.'), row(2, 'local', 'fakeopenai.com'), row(3, 'reject'),
        row(4, 'another'), row(5), row(5), row(6, 'group'), row(7, host='chatgpt.com'),
        row(8, source='192.0.2.55'), row(8, network='udp'), row(9, host='oaistatic.com.example.org'),
        row(10, 'local')]
for connection in rows:
    connection.update(upload=0,download=c.MAX_SAFE_BYTES)
rows[1]['upload']=True
rows[2]['download']=c.MAX_SAFE_BYTES+1
rows[3]['upload']='0'
rows[6]['download']=-1
rows[7]['download']=1.0
del rows[-2]['download']
rows.extend([row(1,'local',network='UDP'),row(2,'reject',network='udp'),
             row(3,'group',network='udp'),row(4,source='192.0.2.55',network='udp')])
traffic='0,9007199254740991;-;-;-;-;-;-;-;-'
assert c.classify(client,c.PAIRS.split(','),rows,proxies)==((3,1,1,3,1,2,3,7,2,0),'PdruuuPmp',traffic,'1,1,1,1')
assert c.classify(client,['5:443'],[row(5,'local','openai.com')],proxies)==((0,1,0,0,0,1,0,1,0,1),'D','-','0,0,0,0')
with patch.dict(os.environ,SSH_CONNECTION=client+' 1200 192.0.2.50 22'):
    with patch.object(c,'get_json',side_effect=[{'connections':rows},{'proxies':proxies}]) as get:
        stdout=io.StringIO()
        with contextlib.redirect_stdout(stdout),patch.object(c,'read',return_value='0'),patch.object(c,'disk',return_value=12),patch.object(c.os,'cpu_count',return_value=4):
            c.main()
        assert stdout.getvalue().split('labels=')[0]==('metrics=0|0|0|4|-|12|-\naudit=ok|3|1|1|3|1|2|3|7|2|0\n'
            'proxy=1,3|selector,,0|hysteria2,-,-,-;direct,-,-,-;reject,-,-,-\napps=PdruuuPmp|1,1,1,1,0,1,1,0,1\n'
            'bytes='+traffic+'\nudp=1,1,1,1\n')
        assert stdout.getvalue().endswith('labels=Z3JvdXA,cHJpdmF0ZS1uYW1l,bG9jYWw,cmVqZWN0|6,0,0\n')
        assert [a.args[0] for a in get.call_args_list]==['/connections','/proxies']
    with patch.object(c,'get_json',side_effect=[{'connections':rows},PermissionError()]):
        assert c.audit()==('partial|0|0|0|8|1|2|0|7|0|0',None,'UuuuuuUmu',traffic,'0,0,0,4')
    for issue,result in [(PermissionError(),'auth'),(OSError(),'unavailable'),(ValueError(),'invalid')]:
        with patch.object(c,'get_json',side_effect=issue) as get:
            assert c.audit()==(result,None,'','','-') and get.call_count==1
    with patch.object(c,'PAIRS',''),patch.object(c,'get_json',return_value={'proxies':proxies}) as get:
        assert c.audit()==('empty',proxies,'','','-')
        get.assert_called_once_with('/proxies')
    for issue,result in [(PermissionError(),'auth'),(OSError(),'unavailable'),(ValueError(),'invalid')]:
        with patch.object(c,'PAIRS',''),patch.object(c,'get_json',side_effect=issue) as get:
            assert c.audit()==(result,None,'','','-')
            get.assert_called_once_with('/proxies')
    for status,content,key in [(302,b'{}','unavailable'),(403,b'{}','auth'),(200,b'b'*(4194304+1),'invalid'),(200,b'{"connections":{}}','invalid')]:
        with patch.object(c.http.client,'HTTPConnection') as adapter:
            conn=adapter.return_value
            response=conn.getresponse.return_value
            response.status=status
            response.read.return_value=content
            assert c.audit()==(key,None,'','','-')
            adapter.assert_called_once_with('127.0.0.1',9090,timeout=2)
            conn.request.assert_called_once_with('GET','/connections',headers={'Connection':'close'})
            conn.close.assert_called_once()
print('PASS origin filtering, duplicate signatures, suffixes, masked totals, errors, redirect refusal and read limit')

now=datetime(2026,12,18,9,0,30,tzinfo=timezone.utc).timestamp()
root='名称,|;secret-label'
sub='nested\nhttps://private.example/group'
node='alice@private.example'
snapshot={
    'mid-history':{'type':'HTTP','alive':False,'history':[{'time':'2026-12-18T09:00:00Z','delay':1},
        {'time':'2026-12-18T09:00:20Z','delay':0}]},
    node:{'name':'id-not-exported','type':'Hysteria2','alive':True,
        'history':[{'time':'2026-12-18T17:00:00.123456789+08:00','delay':66}],
        'extra':{'https://private.example/test':{'history':[{'delay':7}]}}},
    sub:{'type':'URLTest','all':[node,sub,node,False],'now':node},
    root:{'type':'Selector','all':['missing-device',sub,'mid-history'],'now':sub},
    'future':{'type':'novel-type-xyz','alive':1,'history':[{'time':'2026-12-18T09:01:00Z','delay':65535}]},
    'empty':{'type':'Direct','alive':True,'history':[]}}
with patch.object(c.time,'time',return_value=now):
    wire=c.proxy_snapshot(snapshot)
assert wire=='2,4|selector,g2,3,g2,n2;urltest,n1,1,n1|hysteria2,1,66,29;http,0,-,10;other,-,-,-;direct,1,-,-'
assert wire.isascii() and all(raw not in wire for raw in [root,sub,node,'private','id-not-exported','novel-type-xyz'])
# Group numbering follows snapshot priority, not the original adapter order.
# Repeated hops count once. Never attribute malformed chains or ambiguous pairs.
paths=[[node,sub,root,sub],['empty',root],[node,sub],[node],[node,{},root],[node,root],[node,sub]]
connections=[dict(row(i),chains=path) for i,path in zip([1,2,3,4,5,6,6],paths)]
stdout=io.StringIO()
with patch.dict(os.environ,SSH_CONNECTION=client+' 1200 192.0.2.50 22'), \
     patch.object(c,'PAIRS',','.join('%d:443' % i for i in range(1,8))), \
     patch.object(c,'get_json',side_effect=[{'connections':connections},{'proxies':snapshot}]), \
     patch.object(c,'metric',return_value='-'),contextlib.redirect_stdout(stdout):
    c.main()
assert 'apps=pdpppum|3,1,2,0,0,0,0' in stdout.getvalue().splitlines()
assert all(raw not in stdout.getvalue() for raw in [root,sub,node,client])
assert c.proxy_snapshot(None)=='-' and c.proxy_snapshot({})=='0,0||'
for delay in (-1,0,True,1.5,'1',65535,65536):
    assert c.history_fields({'history':[{'time':'bad','delay':delay}]},now)==('-','-','-')

service={'PROXY':{'type':'Selector','now':'AUTO','all':['AUTO']},
         'AUTO':{'type':'Fallback','now':'JP-Node-B','all':['JP-Node-A','JP-Node-B']},
         'JP-Node-A':{'type':'Trojan'},'JP-Node-B':{'type':'VLESS'}}
busy=[row(1,'JP-Node-A'),row(2,'JP-Node-B'),row(3,'JP-Node-B',network='udp'),
      row(4,'JP-Node-A',source='192.0.2.51'),row(5,'AUTO'),dict(row(6),chains=['JP-Node-A',None])]
active=[]
with patch.dict(os.environ,SSH_CONNECTION=client+' 1200 192.0.2.50 22'),patch.object(c,'PAIRS',''), \
     patch.object(c,'get_json',side_effect=[{'proxies':service},{'connections':busy}]):
    assert c.audit([],active)[0]=='empty'
assert active==[{'JP-Node-A':1,'JP-Node-B':2}]
groups,names=[],[]
table=c.proxy_snapshot(service,groups,names,active)
assert groups==['PROXY','AUTO'] and names==['JP-Node-B','JP-Node-A'],(groups,names)
assert 'selector,g2' in table and 'fallback,n1' in table
assert c.label_line(groups,names,active,200)=='labels=UFJPWFk,QVVUTw,SlAtTm9kZS1C,SlAtTm9kZS1B|2,1\n'
assert len(c.label_line(groups,names,active,21))<=21 and not c.label_line(groups,names,active,2)
assert len(c.encoded_label('节'*16))==64
assert c.encoded_label("JP-Node-O'Brien & B")=="SlAtTm9kZS1PJ0JyaWVuICYgQg"
assert c.encoded_label("Group-Sample-A&B")=="R3JvdXAtU2FtcGxlLUEmQg"
for bad in ['节'*17,'<b>','A\nB','\u202e','\x00',' '*3,'"','>']:
    assert not c.encoded_label(bad)
wide={'remote %d.example' % i:{'type':'TrustTunnel'} for i in range(60)}
members=list(wide)
for i in range(17):
    wide['fallback content %d' % i]={'type':'Fallback','now':members[-1],'all':members}
wide['root secret']={'type':'Selector','now':'fallback content 16','all':['fallback content 16']+members}
totals,groups,nodes=c.proxy_snapshot(wide).split('|')
groups,nodes=groups.split(';'),nodes.split(';')
assert totals=='18,60' and len(groups)==12 and len(nodes)==48
assert groups[0].startswith('selector,g2,61,g2,') and groups[1].startswith('fallback,n1,60,')
assert all(len(g.split(','))<=19 for g in groups) and 'n1' in groups[1].split(',')[3:]
assert len('|'.join((totals,';'.join(groups),';'.join(nodes))))<5000
wide_pairs=','.join('%d:443' % i for i in range(1,65))
wide_rows=[dict(row(i),chains=[members[0]]+list(wide)[60:],upload=c.MAX_SAFE_BYTES,download=c.MAX_SAFE_BYTES) for i in range(1,65)]
stdout=io.StringIO()
with patch.dict(os.environ,SSH_CONNECTION=client+' 1200 192.0.2.50 22'),patch.object(c,'PAIRS',wide_pairs), \
     patch.object(c,'get_json',side_effect=[{'connections':wide_rows},{'proxies':wide}]) as get, \
     patch.object(c,'metric',return_value='-'),contextlib.redirect_stdout(stdout):
    c.main()
wire=stdout.getvalue()
assert len(wire.encode('ascii'))<8192-512  # Leave room for the host status section.
# TrustTunnel is displayed but has no verified route classification.
assert ('apps='+'u'*64+'|'+','.join(['4095']*64)) in wire.splitlines()
assert wire.count('9007199254740991')==128 and wire.split('labels=')[0].endswith('udp=0,0,0,0\n')
assert client not in wire and all(name not in wire for name in wide)
assert [a.args[0] for a in get.call_args_list]==['/connections','/proxies']
print('PASS anonymous proxy snapshot, nested selection priority, latest history, truncation and empty TCP path')

start='cpu 100 10 20 200 30 5 4 1 30 10\ncpu0 1 2 3'
end='cpu 110 10 25 220 35 5 4 1 37 11\ncpu0 1 2 3'
with patch.object(c,'read',side_effect=[start,end]) as read,patch.object(c.time,'sleep') as sleep:
    assert c.cpu()==38
    assert [arg.args for arg in read.call_args_list]==[('stat',),('stat',)]
    sleep.assert_called_once_with(0.2)
for after in (start,'cpu 101 10 20 199 30 5 4 1','cpu0 1 2 3','cpu 100 5 1 2'):
    with patch.object(c,'read',side_effect=[start,after]),patch.object(c.time,'sleep'):
        assert c.metric(c.cpu)=='-'
print('PASS sampled CPU utilization, guest time exclusion and unavailable counters')

# Run the exact optional session adapter with mocked local streams and transport.
fake=MagicMock()
fake.BadHostKeyException=type('Mismatch',(Exception,),{})
fake.AuthenticationException=type('BadLogin',(Exception,),{})
with patch.dict(sys.modules,paramiko=fake):
    adapter=module('GatewaySession')
assert '"' not in Path('console/GatewaySession.py').read_text('utf8')
for mode,expected in [('unknown',52),('changed',52),('denied',53),('oversize',54),('ok',0)]:
    ssh=MagicMock()
    fake.SSHClient.return_value.__enter__.return_value=ssh
    ssh.get_host_keys.return_value.lookup.return_value={'key':1} if mode!='unknown' else None
    if mode=='changed':ssh.connect.side_effect=fake.BadHostKeyException()
    if mode=='denied':ssh.connect.side_effect=fake.AuthenticationException()
    send,recv=MagicMock(),MagicMock()
    recv.channel.recv_exit_status.return_value=0
    recv.read.return_value=b'x'*8193 if mode=='oversize' else b'aggregate'
    ssh.exec_command.return_value=send,recv,None
    header={'source':client,'address':'192.0.2.50','port':2222,'user':'operator','password':'mock-credential'}
    inp=io.BytesIO(json.dumps(header).encode('ascii')+b'\nfixed-probe')
    out=io.BytesIO()
    with patch.object(sys,'stdin',types.SimpleNamespace(buffer=inp)),patch.object(sys,'stdout',types.SimpleNamespace(buffer=out)),patch.object(adapter.socket,'socket') as socket:
        assert adapter.run()==expected
        ssh.get_host_keys.return_value.lookup.assert_called_once_with('[192.0.2.50]:2222')
        ssh.set_missing_host_key_policy.assert_called_once_with(fake.RejectPolicy.return_value)
        if mode=='unknown':
            assert not socket.called and not ssh.connect.called
        else:
            sock=socket.return_value.__enter__.return_value
            sock.bind.assert_called_once_with((client,0))
            sock.connect.assert_called_once_with(('192.0.2.50',2222))
            assert ssh.connect.call_count==1
            kwargs=ssh.connect.call_args.kwargs
            assert not kwargs['allow_agent'] and not kwargs['look_for_keys']
        if mode in ('ok','oversize'):
            ssh.exec_command.assert_called_once_with('sh -s',timeout=10)
            send.write.assert_called_once_with(b'fixed-probe')
        else:
            assert not ssh.exec_command.called
        assert out.getvalue()==(b'aggregate' if mode=='ok' else b'')
print('PASS optional SSH adapter, host identity, single attempt, pinned socket, bounded output and separate local header')
