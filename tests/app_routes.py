"""Run the embedded Windows classifier with simulated process and connection tables."""
import os
from pathlib import Path
import re
import subprocess


MOCKS = r'''
function Import-Module { }
function Get-NetRoute {
    param($AddressFamily,$PolicyStore)
    if ($AddressFamily -eq 'IPv6') {return}
    $script:routeReads++
    $routeIndex=if ($variant -eq 'changed' -and $routeReads -gt 1) {11} else {8}
    [pscustomobject]@{InterfaceIndex=$routeIndex;DestinationPrefix='0.0.0.0/0';NextHop='192.0.2.50'}
}
function Get-NetAdapter {
    [pscustomobject]@{InterfaceGuid='8a4c2b10-9f11-4e2a-9b01-000000008f3a'}
}
function Get-NetIPAddress {
    param($InterfaceIndex,$AddressFamily)
    if ($AddressFamily -eq 'IPv6') {return}
    [pscustomobject]@{IPAddress='192.0.2.57';AddressState='Preferred'}
}
function Get-DnsClientServerAddress {
    [pscustomobject]@{ServerAddresses=@('192.0.2.50','192.0.2.1')}
}
function Get-Process {
    param($Name)
    if ($variant -eq 'scan') {
        foreach ($i in (1..14)) {[pscustomobject]@{Id=$i;ProcessName=('App'+$i)}}
        foreach ($i in (15..19)) {[pscustomobject]@{Id=$i;ProcessName=@('System','idle','','bad|name','APP14')[$i-15]}}
        return
    }
    if ($variant -like 'custom*') {
        if (($Name -join ',') -cne 'ChatGPT,Codex,codex-app-server,chrome,Code,Telegram,editor,player,music,reader') {throw 'invalid names'}
        foreach ($i in (0..9)) {[pscustomobject]@{Id=($i+1);ProcessName=$Name[$i]}}
        return
    }
    if (($Name -join ',') -cne 'ChatGPT,Codex,codex-app-server') {throw 'Unexpected process filter'}
    if ($variant -eq 'none') {return}
    [pscustomobject]@{Id=101;ProcessName='ChatGPT'}
    [pscustomobject]@{Id=102;ProcessName='CoDeX'}
    [pscustomobject]@{Id=103;ProcessName='codex-app-server'}
    [pscustomobject]@{Id=104;ProcessName='other'}
}
function Mock-Connection($port,$owner,$local='192.0.2.57',$state='Established',$remote='198.51.100.4') {
    [pscustomobject]@{LocalPort=$port;RemotePort=443;OwningProcess=$owner;LocalAddress=$local;
        RemoteAddress=$remote;State=$state}
}
function Get-NetTCPConnection {
    param($State)
    if ($variant -eq 'scan') {
        if ($State -ne 'Established') {throw 'wrong state'}
        foreach ($i in (1..19)) {foreach ($j in (1..$i)) {Mock-Connection (5000+$j) $i}}
        return
    }
    if ($variant -like 'custom*') {
        foreach ($i in (10..1)) {Mock-Connection (6000+$i) $i}
        return
    }
    if ($variant -eq 'none') {throw 'Unexpected connection enumeration'}
    if ($variant -eq 'limit') {
        for ($i=0;$i -lt 70;$i++) {Mock-Connection (6000+$i) (101+$i%3)}
        return
    }
    if ($variant -eq 'coverage') {
        for ($i=1;$i -le 28;$i++) {Mock-Connection (6000+$i) 101 -remote ('198.51.100.'+$i)}
        Mock-Connection 7000 102 -remote '198.51.100.4'
        Mock-Connection 7001 102 -remote '2001:db8::1'
        Mock-Connection 7002 103 -remote '2001:db8::2'
        Mock-Connection 7003 101 -remote '127.0.0.1'
        Mock-Connection 7004 101 -remote '203.0.113.1'
        Mock-Connection 7005 101 -remote '2001:db8::3'
        Mock-Connection 7006 103 -remote '2001:db8::3'
        return
    }
    Mock-Connection 4102 102
    Mock-Connection 4100 101
    Mock-Connection 4101 103
    Mock-Connection 4103 101
    Mock-Connection 4103 104
    Mock-Connection 4104 104
    Mock-Connection 4105 103 '192.0.2.58'
    Mock-Connection 4106 103 '192.0.2.57' 'Listen'
    Mock-Connection 4107 102
    Mock-Connection 4107 103
    Mock-Connection 4108 101
    Mock-Connection 4108 104 '192.0.2.58'
}
function Find-NetRoute {
    param($RemoteIPAddress)
    if ($variant -notin 'summary','coverage','custom-summary') {throw 'Unexpected route lookup'}
    if (!$script:routeTargets) {$script:routeTargets=@{}}
    $script:routeTargets[$RemoteIPAddress]++
    if ($RemoteIPAddress -in '2001:db8::2','2001:db8::3') {throw 'No route'}
    if ($RemoteIPAddress -in '2001:db8::1','203.0.113.1') {
        [pscustomobject]@{InterfaceIndex=11;NextHop='::'}
        return
    }
    [pscustomobject]@{InterfaceIndex=8;NextHop='192.0.2.50'}
}
function Get-NetUDPEndpoint {
    if ($variant -ne 'coverage') {throw 'Table unavailable'}
    [pscustomobject]@{OwningProcess=101;LocalAddress='0.0.0.0'}
    [pscustomobject]@{OwningProcess=102;LocalAddress='::'}
    [pscustomobject]@{OwningProcess=101;LocalAddress='::ffff:127.0.0.1'}
    [pscustomobject]@{OwningProcess=102;LocalAddress='::1'}
    [pscustomobject]@{OwningProcess=103;LocalAddress='192.0.2.57'}
    [pscustomobject]@{OwningProcess=104;LocalAddress='192.0.2.57'}
}
function Get-NetNeighbor {throw 'Unexpected neighbor lookup'}
'''


def run():
    script = Path('console/ConnectionSummary.ps1').read_text(encoding='utf-8')
    assert '"' not in script  # The existing native launcher embeds the script in a quoted command argument.
    powershell = Path(os.environ['SystemRoot']) / 'System32/WindowsPowerShell/v1.0/powershell.exe'
    source = '8|8a4c2b10-9f11-4e2a-9b01-000000008f3a|192.0.2.50|192.0.2.50,192.0.2.1|192.0.2.57|'
    extra='chrome,Code,Telegram,editor,player,music,reader'
    invalid=['a,b,c,d,e,f,g,h','foo|bar','ChatGPT','Code,CODE','bad name','bad;name','A'*49,'a/b','a.exe','a,','*']
    for variant in ('pairs', 'none', 'limit', 'changed', 'summary', 'coverage','scan','custom-summary','custom-pairs',*invalid):
        mode = 'summary' if variant in ('summary', 'coverage') else 'pairs'
        data=source+mode
        if variant=='scan':data='scan'
        if variant.startswith('custom-'):data=source+variant.split('-')[1]+'|'+extra
        if variant in invalid:
            data+='|'+variant
            variant='reject'
        payload = f"$variant='{variant}'\n" + MOCKS + script
        if variant == 'coverage':
            payload += """
if ($routeTargets.Count -ne 31 -or ($routeTargets.Values | Where-Object {$_ -ne 1})) {
    throw 'Expected one lookup per in-window nonloopback destination'
}
"""
        result = subprocess.run([powershell, '-NoProfile', '-NonInteractive', '-Command', '& {\n'+payload+'\n}'],
                                input=data + '\n', text=True, capture_output=True, timeout=10)
        if variant in ('changed','reject'):
            assert result.returncode != 0 and not result.stdout, result
            continue
        assert result.returncode == 0, result.stderr
        output = result.stdout.strip()
        if variant=='scan':
            rows=output.splitlines()
            assert len(rows)==12 and rows[0].lower()=='app14|33' and rows[-1]=='App3|3',rows
            assert all(re.fullmatch(r'App\d+\|\d+',r,re.I) for r in rows)
            continue
        if variant=='custom-pairs':
            assert output.split('|')[-1]=='2109876543',output
            continue
        if variant=='custom-summary':
            assert output.split('|')[-1].split(';')==[f'{i},1,0,0,0,0,-,-,0' for i in range(10)],output
            continue
        if variant == 'summary':
            assert output == '1|0|0|0|0|0|none|0|0|0|0|0|0,3,0,0,0,0,-,-,0;1,2,0,0,0,0,-,-,0;2,3,0,0,0,0,-,-,0', output
            continue
        if variant == 'coverage':
            assert output == '28|1|2|1|0|1|none|0|0|0|0|4|0,28,1,0,1,1,1,0,-;1,1,0,1,0,0,0,1,1;2,0,0,1,0,1,1,0,-', output
            continue
        assert re.fullmatch(r'[0-9]+\|[0-9,:]*\|[012]*', output), output
        if variant == 'none':
            assert output == '0||', output
        elif variant == 'limit':
            skipped, pairs, owners = output.split('|')
            assert skipped == '6'
            assert pairs.split(',') == [f'{6000 + i}:443' for i in range(64)]
            assert owners == ''.join(str(i % 3) for i in range(64))
        else:
            assert output == '4|4102:443,4100:443,4101:443,4108:443|1020', output


if __name__ == '__main__':
    run()
    print('PASS 3/10 slots, 11 invalid lists, top 12 scan, core priority, TCP filters, ambiguity, window limit, binding recheck and per-app TCP/UDP coverage')
