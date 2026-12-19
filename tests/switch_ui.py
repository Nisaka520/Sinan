"""Exercise the switch launcher UI with a fake host only. Never start a process."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors = []
with sync_playwright() as pw:
    browser = pw.chromium.launch(channel='msedge', headless=True)
    for width, height in [(800, 560), (1024, 640), (1280, 800), (1440, 900)]:
        page = browser.new_page(viewport={'width': width, 'height': height}, offline=True)
        page.on('pageerror', lambda exc: errors.append(str(exc)))
        page.on('request', lambda req: errors.append(req.url) if not req.url.startswith('file:') else None)
        page.add_init_script("""window.messages=[]; window.chrome.webview={
            postMessage:cmd=>messages.push(cmd),addEventListener:()=>{}
        }""")
        page.goto(Path('work/console.html').resolve().as_uri())
        page.evaluate("""()=>{window.conf={
            kind:'config', revision:2, reference:['match','match','gateway'],
            state:{name:'Sample',ip:'192.0.2.57',prefix:24,active:[{gateway:'192.0.2.1',metric:1}],
              index:1,connected:true,hardware:true,manual:true,dns:['192.0.2.1'],v6Gateway:[],v6Dns:[]},
            plans:[{gateway:'192.0.2.1',dns:['192.0.2.1']},{gateway:'192.0.2.50',dns:['192.0.2.50']}]
        };receive(conf);act('openSwitcher')}""")
        launch = page.locator('[data-act="openSwitcher"]')
        assert launch.count() == 0 and 'openSwitcher' not in page.evaluate('messages')
        page.evaluate("receive({...conf,canSwitch:true})")
        assert launch.count() == 2
        visible = page.locator('[data-act="openSwitcher"]:visible')
        assert visible.count() >= 1 and launch.last.is_visible()
        for button in visible.all():
            button.click(timeout=2500)
        assert page.evaluate("messages.filter(k=>k==='openSwitcher').length") == visible.count()
        assert not page.evaluate("""()=>[...document.querySelectorAll('.railEnd,.safeCard,.strip,.routes,.route,.heading,.p0')]
            .some(n=>n.clientWidth && n.scrollWidth>n.clientWidth+2)""")
        if width == 1280:
            page.screenshot(path='work/switch-console.png')
        page.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        assert launch.count() == 0
        page.close()
    browser.close()
assert not errors, errors
print('PASS launch controls, read-only and demo isolation, four offline layouts')
