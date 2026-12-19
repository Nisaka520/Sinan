"""Isolated gateway classifier, controller and session tests. No real SSH or HTTP."""
import contextlib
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
assert c.classify(client,set(c.PAIRS.split(',')),rows,proxies)==(3,1,1,3,1,2,3,7,2,0)
assert c.classify(client,{'5:443'},[row(5,'local','openai.com')],proxies)==(0,1,0,0,0,1,0,1,0,1)
with patch.dict(os.environ,SSH_CONNECTION=client+' 1200 192.0.2.50 22'):
    with patch.object(c,'get_json',side_effect=[{'connections':rows},{'proxies':proxies}]) as get:
        stdout=io.StringIO()
        with contextlib.redirect_stdout(stdout),patch.object(c,'read',return_value='0'),patch.object(c,'disk',return_value=12),patch.object(c.os,'cpu_count',return_value=4):
            c.main()
        assert stdout.getvalue()=='metrics=0|0|0|4|-|12|-\naudit=ok|3|1|1|3|1|2|3|7|2|0\n'
        assert [a.args[0] for a in get.call_args_list]==['/connections','/proxies']
    with patch.object(c,'get_json',side_effect=[{'connections':rows},PermissionError()]):
        assert c.audit()=='partial|0|0|0|8|1|2|0|7|0|0'
    for issue,result in [(PermissionError(),'auth'),(OSError(),'unavailable'),(ValueError(),'invalid')]:
        with patch.object(c,'get_json',side_effect=issue) as get:
            assert c.audit()==result and get.call_count==1
    with patch.object(c,'PAIRS',''),patch.object(c,'get_json') as get:
        assert c.audit()=='empty' and not get.called
    for status,content,key in [(302,b'{}','unavailable'),(403,b'{}','auth'),(200,b'b'*(4194304+1),'invalid'),(200,b'{"connections":{}}','invalid')]:
        with patch.object(c.http.client,'HTTPConnection') as adapter:
            conn=adapter.return_value
            response=conn.getresponse.return_value
            response.status=status
            response.read.return_value=content
            assert c.audit()==key
            adapter.assert_called_once_with('127.0.0.1',9090,timeout=2)
            conn.request.assert_called_once_with('GET','/connections',headers={'Connection':'close'})
            conn.close.assert_called_once()
print('PASS origin filtering, duplicate signatures, suffixes, masked totals, errors, redirect refusal and read limit')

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
