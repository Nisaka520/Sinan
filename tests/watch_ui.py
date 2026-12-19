"""Health monitoring in the local example. No network, cookies or host bridge."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
def click(name):
    t.locator(('dialog[open] ' if t.locator('dialog[open]').count() else '')+'[data-act="'+name+'"]:visible').first.click(timeout=3500)

def check(name):
    assert not errors,errors
    overflow=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
       'main,.wrap,.panel,.heading,.watchPair,.watchTitle,.watchHeadline,.watchControls,.watchRow,.watchChart,.nav,.watchCaption,.watchHistory')]
       .filter(e=>e.clientWidth&&e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not overflow,(name,w,h,overflow)
    if w==1280:t.screenshot(path='work/watch-'+name+'.png')

with sync_playwright() as pw:
    browser=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(viewport={'width':w,'height':h},device_scale_factor=dpr,offline=True)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page11')
        assert t.evaluate("!watch.notify && !watch.local.active && !watch.gateway.active && !watch.history.length")
        check('off')
        click('hide')
        assert t.is_disabled('[data-act="watch:gateway"]') and t.is_enabled('[data-act="watch:local"]')
        click('hide')
        t.select_option('#watch-local','120')
        t.select_option('#watch-gateway','300')
        click('watch:local')
        click('watch:gateway')
        assert t.evaluate("watch.local.active && watch.gateway.active && watch.local.seconds===120 && watch.gateway.seconds===300")
        assert t.evaluate("watch.history.length===23 && watch.gateway.finding.code==='proxy' && observation.counts[0]===6")
        assert t.locator('.watchChart').count()==3
        click('watch:notify')
        assert t.evaluate('watch.notify')
        check('tracking')
        t.locator('#watchCharts').focus()
        t.keyboard.press('ArrowLeft')
        assert t.evaluate('watch.pick===watch.history.length-2')
        click('watch:range:1')
        assert t.evaluate('watch.range===60')
        click('watch:incident')
        assert t.evaluate("watchStatus()==='red' && gatewaySample.counts[9]===2")
        count=t.locator('.watchRow').count()
        click('watch:incident')
        assert count==t.locator('.watchRow').count()
        t.evaluate("document.getElementById('main').scrollTop=0")
        check('incident')
        click('watch:recover')
        assert t.evaluate("watchStatus()==='teal'")
        click('watch:filter')
        assert t.locator('.watchRow').count()==1
        click('page4')
        assert t.is_disabled('[data-act=gateway]') and '本次样本' not in t.inner_text('#gatewayAudit .gwLegend')
        click('page11')
        click('watch:break')
        assert t.evaluate("watch.gateway.finding.code==='timeout' && !watch.gateway.active && watch.local.active && !gatewaySample")
        click('watch:stop')
        assert t.evaluate("!watch.local.active && !watch.gateway.finding && !watchStatus()")
        t.evaluate("watchMessage({kind:'watch',stage:'sample',source:'local',revision,interval:60})")
        assert t.evaluate('!watch.local.active')
        click('watch:clear')
        click('watch:purge')
        assert t.evaluate('!watch.events.length && !watch.history.length')
        t.evaluate("""()=>{for(let i=1;i<=150;i++)recordHealth({cpu:i%90,stats:[1,0,10,2,null,95]},Date.now()+i)}""")
        click('watch:range:2')
        assert t.evaluate('watch.history.length===120 && watch.range===120')
        assert '—' in t.locator('.watchChart').nth(1).inner_text()
        assert t.locator('.watchChart.red').count()==1
        click('watch:local');click('watch:gateway')
        t.keyboard.press('Control+r')
        t.locator('#watch-local:enabled').wait_for(timeout=3000)
        assert t.evaluate('!watch.local.active && !watch.gateway.active && !watch.history.length')
        t.evaluate("reference[0]='dns';draw()")
        assert t.is_disabled('[data-act="watch:local"]') and t.is_disabled('[data-act="watch:gateway"]')
        assert not errors,errors
        t.close()
    browser.close()
print('PASS session monitors, 6 layouts, resource trends, alert filtering, deduplication, recovery, cancellation and refresh')
