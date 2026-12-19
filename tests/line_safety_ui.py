"""Offline safety checks and comparison. The view itself must never request a reading."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
def click(k):
    t.locator('[data-act="'+k+'"]:visible').first.click()
def state(k):
    return t.locator('[data-safety="'+k+'"]').get_attribute('data-state')
def layout(name):
    overflow=t.evaluate("""()=>[...document.querySelectorAll(
      'main,.wrap,.proxyToolbar,.lineSafetyBar,.lineSafetyList,.lineSafetyPanel,.lineSafetyDetails,.lineSafetyRow,dialog[open]')]
      .filter(x=>x.clientWidth&&x.scrollWidth>x.clientWidth+2).map(x=>[x.className,x.clientWidth,x.scrollWidth])""")
    assert not overflow,(name,w,overflow)
    assert not errors,errors
    if w==1280:
        t.mouse.move(1,1)
        t.screenshot(path='work/safety-line-'+name+'.png')

with sync_playwright() as pw:
    b=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,scale in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=b.new_page(offline=True,viewport={'width':w,'height':h},device_scale_factor=scale)
        t.set_default_timeout(4500)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page12')
        click('proxy:tab:4')
        assert state('snapshot')=='unknown' and state('app1')=='blocked'
        assert t.evaluate("!gatewaySample&&!observation&&!watch.gateway.active")
        layout('empty')
        t.evaluate("""()=>{for(const k of ['page10','profile:view:4','policy:plan','policy:apply','page11',
          'watch:local','watch:gateway','watch:incident','page12'])act(k)
          window.host=send;send=()=>{throw Error('unexpected host request')}}""")
        assert state('app0')=='ok' and state('app1')=='blocked' and state('app2')=='ok'
        click('proxy:pin')
        assert t.evaluate("Object.keys(lineSafetyUI.pin).length===13 && !lineSafetyUI.pin.candidate")
        baseline=t.evaluate("JSON.stringify(lineSafetyUI.pin)")
        layout('blocked')
        click('proxy:safety:1')
        assert not t.locator('[data-state=ok]').count()
        t.evaluate("host('watch|demo|recover')")
        click('proxy:safety:2')
        assert state('app1')=='ok' and '固定时为「阻断」' in t.inner_text('.lineSafetyList')
        assert baseline==t.evaluate("JSON.stringify(lineSafetyUI.pin)")
        layout('changes')
        click('proxy:safety:0')
        assert state('mapping')==state('protocols')==state('rollback')=='unknown'
        click('hide')
        assert '日常办公' not in t.inner_text('main')
        click('hide')
        click('proxy:tab:0')
        click('lineReview:g1:n2')
        t.locator('dialog summary').click()
        assert state('original')=='ok' and state('candidate')=='ok'
        assert t.locator('dialog [data-safety]').count()==15
        layout('candidate')
        click('lineReview:start')
        click('lineReview:confirm')
        t.locator('dialog summary').click()
        assert state('rollback')=='unknown' and '实际变更已锁定' in t.inner_text('dialog')
        t.keyboard.press('Escape')
        click('proxy:tab:4')
        click('proxy:pin')
        if w==1280:
            t.evaluate('observation.at=Date.now()-299600;draw()')
            t.locator('[data-safety=local][data-state=unknown]').wait_for()
            assert state('app1')=='unknown' and state('snapshot')=='ok'
        t.evaluate("host('watch|demo|break')")
        assert state('snapshot')==state('app1')=='unknown'
        assert t.evaluate("lineSafetyUI.pin.snapshot==='ok' && !proxyView.current")
        click('proxy:unpin')
        assert t.evaluate("!lineSafetyUI.pin")
        click('proxy:pin')
        t.evaluate("send=host;act('refresh')")
        assert t.evaluate("!lineSafetyUI.pin&&!lineSafetyUI.filter")
        assert not errors,errors
        t.close()
    b.close()
print('PASS 6 offline readiness layouts, candidate and fallback evidence, local expiry, frozen comparison, no host requests')
