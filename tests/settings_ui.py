"""Exercise the settings screen offline without opening native dialogs or files."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
page=Path('dist/RouteDeck-Console.html').resolve().as_uri()

def control(key):
    return t.locator('main [data-act="'+key+'"]:visible, dialog[open] [data-act="'+key+'"]:visible').first

def click(key):
    control(key).click(timeout=3000)

def capture(label):
    assert not errors,errors
    over=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,.wrap,.prefGrid,.kv,.prefFoot,.panel,.panelHead,.heading,.seg,.prefBrand,dialog[open],.dialogEnd')].filter(n=>n.clientWidth&&n.scrollWidth>n.clientWidth+2).map(n=>[n.className,n.scrollWidth,n.clientWidth])""")
    assert not over,(w,h,label,over)
    if w==1280:t.screenshot(path='work/'+label+'.png')

with sync_playwright() as engine:
    browser=engine.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(offline=True,viewport=dict(width=w,height=h),device_scale_factor=dpr)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(page)
        t.locator('[data-act="page6"]').click()
        capture('settings-default')
        assert control('pref:save').is_disabled()
        click('tray');click('period0');click('hide');capture('settings-changed')
        assert t.evaluate("hide && tray && period===15 && pref.saved==='0|0|60'")
        click('pref:undo');assert t.evaluate('!hide && !tray && period===60')
        click('period1');click('hide');click('tray');click('pref:save')
        assert t.evaluate("pref.saved==='1|1|30'")
        assert control('pref:save').is_disabled()
        t.locator('[data-act="page2"]').click()
        assert control('period1').get_attribute('aria-pressed')=='true'
        click('period2');t.locator('[data-act="page6"]').click()
        click('pref:undo');assert t.evaluate('period===30')
        click('pref:about');capture('settings-about')
        assert all(label in t.inner_text('#modal') for label in ('WebView2','GPL-3.0-only','Nisaka520/Sinan'))
        t.keyboard.press('Escape')
        click('pref:check');click('pref:bad')
        assert '不匹配' in t.inner_text('#releaseSummary')
        click('pref:good');capture('settings-check')
        assert '模拟一致' in t.inner_text('#releaseSummary')
        t.keyboard.press('Escape')
        click('keys');assert 'Ctrl + R' in t.inner_text('#modal')
        t.keyboard.press('Escape')
        t.evaluate("receive({kind:'preferences',value:'1|0|60',locked:true,initial:true})")
        assert t.evaluate('hide && !tray && period===60')
        click('period0')
        assert control('pref:save').is_disabled()
        t.reload()
        assert t.evaluate("!hide && !tray && period===60 && pref.release===null")
        t.close()
    browser.close()
assert not errors,errors
print('PASS settings controls, restore and remember, masking fallback, about, package simulation, six offline layouts')
