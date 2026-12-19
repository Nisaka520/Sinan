"""Offline only. Exercise expiration, incident closure, detailed export and asset navigation."""
import json
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'scripts'))
from check_insight import validate

def click(key):
    page.locator(('dialog[open] ' if page.locator('dialog[open]').count() else '')+'[data-act="'+key+'"]:visible').first.click(timeout=4000)

def layout():
    assert not errors, errors
    bad=page.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
      'main,.panel,.panelHead,.assetLevels,.caseTools,.relationRow,dialog[open],.dialogEnd,.watchRow')]
      .filter(x=>x.clientWidth && x.scrollWidth>x.clientWidth+2).map(x=>[x.className,x.scrollWidth,x.clientWidth])""")
    assert not bad,bad

with sync_playwright() as pw:
    browser=pw.chromium.launch(channel='msedge',headless=True)
    for w,h in [(800,560),(1280,800),(1440,900)]:
        errors=[]
        page=browser.new_page(viewport={'width':w,'height':h},offline=True)
        page.on('pageerror',lambda e:errors.append(str(e)))
        page.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        page.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page11')
        page.select_option('#watch-gateway','600')
        click('watch:gateway')
        assert page.evaluate("watchStatus()==='teal'")
        page.evaluate("()=>{const when=gatewaySample.at;Date.now=()=>when+300001;updateWatchAge()}")
        assert page.evaluate("watchStatus()==='muted' && insightData().cards.find(c=>c.id==='egress').status==='unknown'")
        assert '过期' in page.inner_text('[data-watch=gateway]')
        assert page.evaluate("""()=>{const now=Date.now()
         const a={run:1,source:'gateway',level:'bad',code:'domain',when:now-2000}
         const b={run:2,source:'gateway',level:'ok',code:'proxy',when:now}
         return !watchIncidents([b,a])[0].ok && watchIncidents([{...b,run:1},a])[0].ok
        }""")
        page.evaluate("""()=>watchMessage({kind:'watch',source:'gateway',stage:'sample',revision,interval:600,
            when:Date.now(),finding:{code:'empty',level:'idle',title:'无连接'},sample:{...gatewaySample,status:'empty',counts:null}})""")
        assert page.evaluate("watchStatus()==='muted'")
        click('watch:incident');click('watch:recover');click('watch:filter')
        assert '已恢复' in page.inner_text('.watchRow')
        click('watch:incident');click('watch:break');click('watch:cases')
        assert '1 次已恢复' in page.inner_text('#watchCounts')
        assert '未确认恢复' in page.inner_text('#watchCaseList')
        page.select_option('#caseSource','local')
        assert not page.locator('.caseItem').count()
        page.select_option('#caseSource','gateway');layout()
        click('watch:report');click('insight:format');layout()
        preview=json.loads(page.inner_text('#insightJSON'))
        assert preview['schema']=='RouteDeck.Insight/2' and preview['actions']
        with page.expect_download() as dl:
            click('insight:export')
        assert validate(dl.value.path().read_bytes(),True)==preview
        for changed in [dict(preview,actions=[]),dict(preview,summary={}),dict(preview,localAt=-1)]:
            try: validate(json.dumps(changed,ensure_ascii=False).encode(),True)
            except ValueError: pass
            else: raise AssertionError('modified report accepted')
        click('page7');click('asset:presence')
        page.wait_for_function("presence.items && !presence.busy")
        click('asset:level:recent')
        assert page.locator('button.assetRow').count()==2
        click('asset:mode:3')
        assert page.locator('.assetBranch').count()==2
        click('asset:reset')
        click('asset:select:'+str(1).zfill(32));click('asset:relations')
        assert '第 2 层' in page.inner_text('dialog[open]')
        layout()
        click('asset:locate:'+str(57).zfill(32))
        assert page.evaluate("book.mode===0 && book.pick.endsWith('57')")
        click('hide');click('asset:relations');layout()
        assert '主路由' not in page.inner_text('dialog[open]') and not page.locator('.assetLevels').count()
        click('dismiss');click('hide');click('page1')
        page.evaluate("()=>showNode(known().findIndex(a=>book.devices.some(d=>d.host===a.address)))")
        assert page.locator('dialog[open] [data-act^="asset:locate:"]').count()==1
        page.locator('dialog[open] [data-act^="asset:locate:"]').click()
        assert page.evaluate("page===7 && book.mode===0")
        page.close()
    browser.close()
print('PASS 0.34 offline monitor aging, incident history, report validation and topology filters')
