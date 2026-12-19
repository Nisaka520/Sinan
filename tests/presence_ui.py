"""Exercise only simulated neighbor state and the packaged offline demo."""
from base64 import b64encode
import os
from pathlib import Path
import subprocess

from playwright.sync_api import sync_playwright


def node(n):
    return str(n).zfill(32)


def test_mock_neighbors():
    # Shadow every Windows cmdlet the script uses. No real interface or cache is queried.
    mock = r'''
function Import-Module { }
function Get-NetAdapter {
    @{ InterfaceGuid='8a4c2b10-9f11-4e2a-9b01-000000008f3a'; Status='Up' }
}
function Get-NetRoute {
    $script:routeReads++
    @{ InterfaceIndex=8; RouteMetric=1; InterfaceMetric=1 }
    @{ InterfaceIndex=11; RouteMetric=1; InterfaceMetric=$(if ($ambiguous) {1} else {30}) }
}
function Get-NetIPAddress {
    @{ IPAddress='192.0.2.57'; PrefixLength=24; AddressState='Preferred' }
    if (!$changed -or $routeReads -eq 1) {
        @{ IPAddress='2001:db8::57'; PrefixLength=64; AddressState='Preferred' }
    }
}
function Get-NetNeighbor {
    if ($empty) {
        Write-Error 'No cache entries' -Category ObjectNotFound -ErrorId CmdletizationQuery_NotFound_InterfaceIndex
        return
    }
    foreach ($entry in @(
        '8|192.0.2.1|Reachable', '8|192.0.2.21|Stale', '8|192.0.2.50|Incomplete',
        '11|192.0.2.11|Reachable', '8|192.0.2.35|Unreachable', '8|198.51.100.1|Reachable',
        '8|192.0.2.0|Reachable', '8|192.0.2.255|Permanent', '8|192.0.2.57|Permanent',
        '8|2001:db8::2|Probe', '8|2001:db8:1::1|Reachable',
        '8|192.0.2.80|Stale', '8|192.0.2.80|Reachable'
    )) {
        $row=$entry.Split('|')
        @{ InterfaceIndex=[int]$row[0]; IPAddress=$row[1]; State=$row[2]; LinkLayerAddress='never exported' }
    }
}
'''
    script = Path('console/Presence.ps1').read_text(encoding='utf-8')
    powershell = Path(os.environ['SystemRoot']) / 'System32/WindowsPowerShell/v1.0/powershell.exe'
    addresses = ['192.0.2.1', '192.0.2.21', '192.0.2.50', '192.0.2.11', '192.0.2.35',
                 '198.51.100.1', '192.0.2.0', '192.0.2.255', '192.0.2.57', '2001:db8::2',
                 '2001:db8:1::1', '192.0.2.80']
    wire = '8|8a4c2b10-9f11-4e2a-9b01-000000008f3a|192.0.2.57|24\n'
    wire += ''.join(f'{node(n)}|{address}\n' for n, address in enumerate(addresses, 1))
    for variant, succeeds in (('', True), ('$empty=$true\n', True), ('$changed=$true\n', False), ('$ambiguous=$true\n', False)):
        encoded = b64encode((variant + mock + script).encode('utf-16le')).decode('ascii')
        result = subprocess.run([powershell, '-NoProfile', '-NonInteractive', '-EncodedCommand', encoded],
                                input=wire, capture_output=True, text=True, timeout=10)
        if succeeds:
            assert result.returncode == 0, result.stderr
            header, *items = result.stdout.splitlines()
            assert header == 'presence-v1'
            expected = set() if variant else {f'{node(1)}|recent', f'{node(2)}|cached', f'{node(10)}|cached'}
            assert set(items) == expected, items
        else:
            assert result.returncode != 0 and not result.stdout, (variant, result.stdout, result.stderr)


def test_offline_ui():
    base = Path('dist/RouteDeck-Console.html').resolve().as_uri()
    sizes = ((1280, 800, 1), (800, 560, 1.25), (1000, 700, 1),
             (1024, 640, 1.25), (1100, 768, 1), (1440, 900, 1))
    with sync_playwright() as engine:
        browser = engine.chromium.launch(channel='msedge', headless=True)
        for width, height, dpi in sizes:
            tab = browser.new_page(viewport={'width': width, 'height': height}, device_scale_factor=dpi, offline=True)
            errors = []
            tab.on('request', lambda req: errors.append(req.url) if not req.url.startswith('file:') else None)
            tab.on('pageerror', lambda e: errors.append(str(e)))

            def click(action):
                tab.locator(f'[data-act="{action}"]:visible').first.click(timeout=3000)

            def assert_no_overflow():
                assert not tab.evaluate('''() => [document.documentElement,
                  ...document.querySelectorAll('.presenceControls, .assetRow, .assetSplit, .inspector, .heading')]
                  .filter(n => n.clientWidth && n.scrollWidth > n.clientWidth + 2).map(n => n.className)''')

            tab.goto(base)
            click('page7')
            assert tab.locator('.assetRow .presenceBadge.unknown').count() == 8
            assert '自动同步 · 关' in tab.inner_text('.presenceControls')
            click('asset:presence')
            assert tab.locator('.assetRow .presenceBadge.recent').count() == 2
            assert tab.locator('.assetRow .presenceBadge.cached').count() == 2
            assert tab.locator('.assetRow .presenceBadge.unknown').count() == 4
            assert '近期可达' in tab.inner_text('.inspector')
            assert_no_overflow()
            if width == 1280:
                tab.screenshot(path='work/presence-list.png')
            for mode in (1, 2, 3):
                click(f'asset:mode:{mode}')
                assert tab.locator('.graphNode .presenceBadge, .assetBranch .presenceBadge').count() > 0
                assert_no_overflow()
                if mode == 2 and width == 1280:
                    tab.screenshot(path='work/presence-map.png')

            click('hide')
            assert not tab.locator('.presenceControls, .presenceBadge').count()
            assert '192.0.2.' not in tab.inner_text('main')
            click('hide')
            click('asset:mode:0')
            tab.evaluate('presence.at -= presenceLifetime')
            tab.locator('.presenceControls').get_by_text('缓存快照已过期', exact=False).wait_for()
            assert tab.locator('.assetRow .presenceBadge.expired').count() == 4

            click('asset:select:' + node(50))
            click('asset:query')
            click('asset:presenceAfterQuery')
            assert tab.locator('.assetRow .presenceBadge.recent').count() == 2
            if width == 1280:
                click('asset:presenceAuto')
                tab.evaluate('presence.next = 0; presence.at -= presenceLifetime; refreshPresenceView()')
                tab.locator('.assetRow .presenceBadge.recent').first.wait_for()
                click('asset:presenceAuto')
                tab.evaluate("presence.busy=true;receive({kind:'presence',version:book.version,revision,items:null})")
                assert '读取失败' in tab.inner_text('.presenceControls')
                assert tab.locator('.assetRow .presenceBadge.unknown').count() == 8
                click('asset:presence')
                tab.evaluate("presence.busy=true;receive({kind:'presence',version:book.version-1,revision,items:[]})")
                assert tab.locator('.assetRow .presenceBadge.recent').count() == 2
                click('page1')
                assert tab.locator('.address .presenceBadge.recent').count() >= 1
                click('asset:presenceOpen')
                assert tab.locator('.assetRow .presenceBadge.recent').count() == 2
                tab.evaluate("receive({kind:'config',state,plans,revision:revision+1,reference})")
                assert tab.locator('.assetRow .presenceBadge.unknown').count() == 8
            assert not errors, errors
            tab.close()
        browser.close()


if __name__ == '__main__':
    test_mock_neighbors()
    test_offline_ui()
    print('PASS simulated neighbor snapshots, adapter changes, ambiguity, expiry, masking, manual/automatic refresh and six offline window sizes')
