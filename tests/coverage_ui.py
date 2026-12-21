"""Test the self-contained preview offline, including traffic and route evidence."""
from pathlib import Path
from playwright.sync_api import sync_playwright
errors=[]
def click(action):
    root='dialog[open] ' if t.locator('dialog[open]').count() else ''
    t.locator(root+'[data-act="'+action+'"]:visible').first.click(timeout=4000)
def check(name):
    assert not errors,errors
    overflow=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
      'main,.wrap,.panel,.heading,.panelHead,.covNet,.covApp,.covMeter,.covToolbar,.covTop,.covTop>div,.covFacts>div,.covFoot,.covInspect>div,.covLegend,.nav')]
      .filter(e=>e.clientWidth&&e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not overflow,(name,w,h,overflow)
    if w==1280:t.screenshot(path='work/coverage-'+name+'.png')
with sync_playwright() as pw:
    b=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=b.new_page(offline=True,viewport={'width':w,'height':h},device_scale_factor=dpr)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page2')
        check('speed')
        click('pause')
        click('cover:tab:1')
        assert t.evaluate('!paused && !coverage.rows.flat().length')
        assert '等待网关' in t.inner_text('main')
        click('hide')
        assert t.is_disabled('[data-act=gateway]') and t.is_enabled('[data-act="risk:observe"]')
        click('hide')
        click('gateway')
        assert '10 / 12' in t.inner_text('.covTop')
        assert t.locator('[data-volume]').count()==3
        assert '120.75 MiB' in t.inner_text('[data-volume="0"]')
        check('apps')
        click('cover:tab:2')
        click('risk:observe')
        assert t.locator('[data-path]').count()==3
        assert '跨网卡' in t.inner_text('.covPair') and '同一来源' not in t.inner_text('.covNet')
        assert t.evaluate("coverage.rows[0].length===1 && coverage.rows[1][0].extra===1")
        check('protocols')
        click('page12')
        click('lineReview:g1:n2')
        assert '其他网卡' in t.inner_text('dialog') and 'UDP 直连' in t.inner_text('dialog')
        t.keyboard.press('Escape')
        click('page2')
        click('cover:tab:3')
        click('cover:demo')
        assert t.locator('[data-idx]').count()==24 and t.locator('.covColumn.gap').count()==1
        t.locator('#covTrend').focus()
        t.keyboard.press('ArrowLeft')
        assert t.evaluate('coverage.pick===22')
        t.locator('[data-idx="14"]').click()
        assert '数据缺失' in t.inner_text('#covInspect')
        click('cover:source:1')
        t.locator('[data-idx="8"]').click()
        assert t.locator('[data-idx="8"] em').count()==1
        check('trend')
        click('cover:demo')
        assert t.locator('[data-idx]').count()==1
        click('cover:clear')
        click('cover:purge')
        assert t.evaluate('!coverage.rows.flat().length && gatewaySample && observation')
        click('page11')
        click('watch:local')
        click('watch:gateway')
        click('watch:incident')
        click('page2')
        click('cover:tab:3')
        click('cover:source:1')
        assert t.evaluate("coverage.rows[0].length===1 && coverage.rows[1].length===2 && coverage.rows[1][1].values[0]===2")
        assert t.is_disabled('[data-act=gateway]') and t.is_disabled('[data-act="risk:observe"]')
        t.evaluate("act('watch:break')")
        assert '数据缺失' in t.inner_text('#covInspect')
        t.evaluate("for(let i=0;i<130;i++)coverageRecord(1,{status:'ok',skipped:0,counts:[1,i%4,0,0,1]},Date.now())")
        click('cover:range:2')
        assert t.locator('[data-idx]').count()==120
        check('history')
        t.evaluate("act('watch:stop');act('refresh')")
        t.locator('[data-act=gateway]:enabled').wait_for(timeout=3000)
        assert t.evaluate('!coverage.rows.flat().length && !observation && !gatewaySample')
        click('page5')
        click('cover:open')
        assert t.evaluate('page===2 && coverage.tab===2')
        click('risk:observe')
        click('gateway')
        t.evaluate("observation.apps[1].udp6=null;observation.at-=310000;gatewaySample.udp=null;draw()")
        assert '快照已过期' in t.inner_text('main') and '—' in t.inner_text('[data-path="1"]')
        click('cover:tab:1')
        t.evaluate("gatewaySample.apps.forEach(x=>x.measured=0);draw()")
        assert '—' in t.inner_text('.covTop') and '没有可用' in t.inner_text('.covFoot')
        click('cover:records')
        assert t.evaluate('page===12 && proxyView.tab===2')
        check('records')
        click('apps:open')
        click('apps:scan')
        assert t.locator('.activeApp').count()==12
        for i in range(3):click('apps:pick:'+str(i))
        click('apps:save')
        click('gateway')
        assert t.locator('#appFilter option').count()==7
        click('page2')
        click('cover:tab:1')
        assert t.locator('[data-volume]').count()==6
        check('custom')
        click('cover:tab:2')
        click('risk:observe')
        assert t.locator('[data-path]').count()==6
        click('hide')
        assert '自定义应用 1' in t.inner_text('main') and 'Telegram' not in t.inner_html('main')
        assert not errors,errors
        t.close()
    b.close()
print('PASS 3 to 6 watched applications, simulated scan and masked names, application counters, dual-source coverage, IPv6, UDP, gaps, trend keyboard controls, history limits, six offline layouts')
