"""Run the embedded Windows classifier with simulated process and connection tables."""
from base64 import b64encode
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
    if (($Name -join ',') -cne 'ChatGPT,Codex,codex-app-server') {throw 'Unexpected process filter'}
    if ($variant -eq 'none') {return}
    [pscustomobject]@{Id=101;ProcessName='ChatGPT'}
    [pscustomobject]@{Id=102;ProcessName='CoDeX'}
    [pscustomobject]@{Id=103;ProcessName='codex-app-server'}
    [pscustomobject]@{Id=104;ProcessName='other'}
}
function Mock-Connection($port,$owner,$local='192.0.2.57',$state='Established') {
    [pscustomobject]@{LocalPort=$port;RemotePort=443;OwningProcess=$owner;LocalAddress=$local;
        RemoteAddress='198.51.100.4';State=$state}
}
function Get-NetTCPConnection {
    if ($variant -eq 'none') {throw 'Unexpected connection enumeration'}
    if ($variant -eq 'limit') {
        for ($i=0;$i -lt 70;$i++) {Mock-Connection (6000+$i) (101+$i%3)}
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
    if ($variant -ne 'summary') {throw 'Unexpected route lookup'}
    [pscustomobject]@{InterfaceIndex=8;NextHop='192.0.2.50'}
}
function Get-NetNeighbor {throw 'Unexpected neighbor lookup'}
'''


def run():
    script = Path('console/ConnectionSummary.ps1').read_text(encoding='utf-8')
    assert '"' not in script  # The existing native launcher embeds the script in a quoted command argument.
    powershell = Path(os.environ['SystemRoot']) / 'System32/WindowsPowerShell/v1.0/powershell.exe'
    source = '8|8a4c2b10-9f11-4e2a-9b01-000000008f3a|192.0.2.50|192.0.2.50,192.0.2.1|192.0.2.57|'
    for variant in ('pairs', 'none', 'limit', 'changed', 'summary'):
        mode = 'summary' if variant == 'summary' else 'pairs'
        payload = f"$variant='{variant}'\n" + MOCKS + script
        encoded = b64encode(payload.encode('utf-16le')).decode('ascii')
        result = subprocess.run([powershell, '-NoProfile', '-NonInteractive', '-EncodedCommand', encoded],
                                input=source + mode + '\n', text=True, capture_output=True, timeout=10)
        if variant == 'changed':
            assert result.returncode != 0 and not result.stdout, result
            continue
        assert result.returncode == 0, result.stderr
        output = result.stdout.strip()
        if variant == 'summary':
            assert output == '1|0|0|0|0|0|none|0|0|0|0|0', output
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
    print('PASS fixed app owner scope, original TCP filters, ambiguity, window limit, binding recheck and aggregate compatibility')
