"""Exercise the self-contained Insight view without a network or desktop bridge."""
import json
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright

sys.path.insert(0,str(Path(__file__).resolve().parent.parent/'scripts'))
from check_insight import validate

errors=[]
def click(key):
    root='dialog[open] ' if t.locator('dialog[open]').count() else ''
    t.locator(root+'[data-act="'+key+'"]:visible').first.click(timeout=3600)
def act(key):
    click('insight:'+key)
def mode(key):
    t.select_option('#insightScenario',key)
def state(key):
    return t.get_attribute('[data-id="'+key+'"]','data-state')
def check(name):
    assert not errors,errors
    wide=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
      'main,.wrap,.panel,.heading,.panelHead,.insightBar,.insightItem,.insightFilters,.insightFact,.insightNext,.insightDiff,.insightFoot,.nav,dialog[open],.dialogEnd')]
      .filter(e=>e.clientWidth&&e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not wide,(name,w,h,wide)
    if w==1280:t.screenshot(path='work/insight-'+name+'.png')

with sync_playwright() as pw:
    b=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=b.new_page(offline=True,viewport={'width':w,'height':h},device_scale_factor=dpr)
        t.set_default_timeout(4100)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith(('file:','blob:')) else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        t.wait_for_selector('[data-act=refresh]:enabled')
        click('page9')
        assert t.locator('.insightItem').count()==12 and state('domain')=='unknown'
        check('initial')
        act('filter:blocked')
        assert '当前没有' in t.inner_text('.insightEmpty')
        act('filter:all')
        act('pick:tcp')
        act('link:coverage')
        assert t.evaluate('page===2 && coverage.tab===2 && !gatewayBusy && !observing')
        click('page9')
        mode('ipv6')
        assert state('ipv6')=='review' and '其他网卡连接 1' in t.inner_text('.insightFact')
        mode('pressure')
        assert state('resources')=='review' and '96%' in t.inner_text('.insightFact')
        mode('direct')
        assert state('egress')==state('domain')==state('trend')=='review'
        assert t.locator('.insightItem').first.get_attribute('data-id')=='domain'
        act('pick:domain')
        assert '直连 2 条' in t.inner_text('.insightFact') and not t.locator('[data-act^="insight:link:"]').count()
        check('main')
        act('filter:review')
        assert t.locator('.insightItem').count()==3
        act('pin')
        assert t.evaluate('!observation && !gatewaySample && !coverage.rows.flat().length && !watch.gateway.active && !watch.local.active')
        act('report')
        data=json.loads(t.inner_text('#insightJSON'))
        assert len(data['checks'])==12 and data['checks'][8]=={'id':'domain','status':'review'}
        check('report')
        t.evaluate("()=>{insightUI.mode='clear'; insightChanged()}")
        assert t.evaluate('watch.dirty') and json.loads(t.inner_text('#insightJSON'))==data
        with t.expect_download() as download:
            act('export')
        raw=download.value.path().read_bytes()
        assert validate(raw,True)==data and t.evaluate('!insightUI.report && !watch.dirty')
        if w==1280:Path('work/insight-demo.json').write_bytes(raw)
        act('tab:2')
        assert '转为通过' in t.inner_text('[data-diff=domain]')
        assert t.locator('[data-diff]').count()==12
        check('compare')
        mode('expired')
        assert '缺少数据' in t.inner_text('[data-diff=domain]')
        act('pick:domain')
        assert state('domain')=='unknown' and '过期' in t.inner_text('.insightFact')
        act('tab:2')
        act('clear')
        t.keyboard.press('Escape')
        assert t.evaluate('!!insightUI.pinned')
        act('clear');act('confirm')
        assert not t.evaluate('!!insightUI.pinned')
        act('tab:0');mode('current')
        t.evaluate("""()=>{snapshot='pending';reference[0]='dns';insightChanged()}""")
        assert t.locator('.insightItem').first.get_attribute('data-id')=='recovery'
        act('link:rescue')
        assert '此窗口仅查看快照，恢复请使用独立救援工具' in t.inner_text('dialog')
        t.keyboard.press('Escape')
        t.evaluate("""()=>{snapshot='last';reference[0]='match';const input=window.insightExample('clear',{now:Date.now(),localChecks:[]})
            observation={...input.local,at:Date.now()-299500};gatewaySample=input.gateway;insightChanged()}""")
        assert state('tcp')=='ok'
        t.wait_for_selector('[data-id=tcp][data-state=unknown]')
        act('pin');act('tab:1')
        assert t.locator('.checkRow').count()==8
        click('ops:refresh')
        t.wait_for_selector('[data-act="ops:refresh"]:enabled')
        assert t.evaluate('!insightUI.pinned && !loading')
        act('tab:0')
        assert t.evaluate("!gatewaySample && !observation && insightUI.mode==='current'")
        click('risk:observe')
        assert state('ipv6')=='review' and state('tcp')=='ok' and state('egress')=='unknown'
        assert t.evaluate("!gatewaySample && !watch.local.active")
        act('pick:tcp')
        assert '目标 6 个' in t.inner_text('.insightFact')
        click('page11')
        act('open')
        assert t.evaluate('page===9 && insightUI.tab===0')
        assert not errors,errors
        t.close()
    b.close()
print('PASS Insight UI on 6 offline viewports, comparisons, expiry, frozen export, navigation, reset and isolated scenarios')
