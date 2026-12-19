"""Exercise versioning and real file downloads from a network-disabled, synthetic page."""
import csv
import io
import json
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
base=Path('dist/RouteDeck-Console.html').resolve().as_uri()

def button(key):
    return t.locator('[data-act="'+key+'"]:visible').first

def click(key):
    button(key).click(timeout=3500)

def capture(label):
    assert not errors,errors
    over=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,dialog[open],.dialogEnd,.revList,.revGrid,.exportHead,.restoreBanner,.archiveHead,.revProfile,.profileBar,.labActions,.reviewTop')].filter(n=>n.clientWidth&&n.scrollWidth>n.clientWidth+2).map(n=>[n.className,n.scrollWidth,n.clientWidth])""")
    assert not over,(w,h,label,over)
    if w==1280:t.screenshot(path='work/'+label+'.png')

def download(label,ext,preview):
    text=t.text_content('#'+preview)
    with t.expect_download(timeout=5000) as event:
        click('archive:download')
    f=event.value
    assert f.suggested_filename.endswith('.'+ext)
    content=f.path().read_bytes()
    assert content.decode('utf-8-sig')==text
    if w==1280 and label:f.save_as('work/'+label+'.'+ext)
    assert t.evaluate('journal.exported===null')
    return text

with sync_playwright() as engine:
    browser=engine.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(offline=True,viewport=dict(width=w,height=h),device_scale_factor=dpr,accept_downloads=True)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith(('file:','blob:')) else None)
        t.goto(base)
        click('page10');click('archive:list')
        assert t.locator('.revList button').count()==3 and '将移除' in t.inner_text('#revPreview')
        capture('history')
        click('archive:pick:0');assert button('archive:restore').is_disabled()
        click('archive:pick:2');assert '将修改' in t.inner_text('#revPreview')
        click('archive:restore');capture('restored')
        assert t.evaluate('profiles.list.length===1 && ruleUI.saved!==profilesWire() && journal.wire===null')
        click('rule:toggle:0');click('archive:undo')
        assert '丢弃' in t.inner_text('#modal')
        t.keyboard.press('Escape')
        assert t.evaluate('!ruleUI.model.rules[0].enabled && profiles.list.length===1')
        click('archive:undo');click('archive:confirmUndo')
        assert t.evaluate('ruleUI.saved===profilesWire() && profiles.list.length===3')
        click('rule:toggle:0');click('archive:list')
        assert t.get_attribute('[data-act="archive:pick:0"]','aria-pressed')=='true'
        click('archive:restore');click('archive:undo')
        assert t.evaluate('!ruleUI.model.rules[0].enabled && !!ruleUI.past')
        click('rule:undo')
        click('profile:view:2')
        t.fill('#batchNames','browser.exe\n\n=bad.exe\n../bad.exe\nupdater.exe\nunknown.exe\n+formula.exe')
        click('archive:batch')
        assert not t.is_checked('#batchNamesOpt')
        capture('batch-export')
        report=download('batch-demo','csv','batchPreview')
        assert '.exe' not in report
        rows=list(csv.reader(io.StringIO(report)))
        assert rows[0]==['line','from','to','rule','name']
        assert rows[1]==['1','DIRECT','PROXY','1',''] and rows[2]==['3','','','','']
        assert rows[4][2:]==['REJECT','4',''] and rows[5][2:]==['DIRECT','0','']
        click('archive:batch');t.select_option('#batchType','json')
        anon=json.loads(download('batch-demo','json','batchPreview'))
        assert anon['source']=='demo' and not anon['includesNames'] and len(anon['rows'])==6
        assert all(r['name'] is None for r in anon['rows'])
        click('archive:batch');t.check('#batchNamesOpt');t.select_option('#batchType','json')
        named=json.loads(download(None,'json','batchPreview'))
        assert named['includesNames'] and [r['name'] for r in named['rows']]==['browser.exe',None,None,'updater.exe','unknown.exe',None]
        assert named['rows'][2]==dict(line=4,name=None,rule=None,to=None,**{'from':None})
        t.fill('#batchNames','\n'.join(['x.exe']*129))
        assert button('archive:batch').is_disabled()
        click('profile:view:3');click('archive:case');capture('case')
        sample=json.loads(download('corecase-demo','json','casePreview'))
        assert sample==dict(schema='RouteDeck.CoreCase/1',fallback='DIRECT',targets=['PROXY','DIRECT','PROXY','REJECT'])
        assert sample==json.loads(Path('lab/corecase-demo.json').read_bytes())
        click('hide');assert button('archive:list').is_disabled() and not button('archive:case').count()
        click('hide');click('profile:view:0')
        click('archive:list');click('archive:restore');click('rule:save')
        assert t.evaluate('!journal.rollback && journal.versions.length===4 && profiles.list.length===2')
        if w in (1280,800):
            for _ in range(9):
                click('rule:toggle:0');click('rule:save')
            click('archive:list');assert t.locator('.revList button').count()==10
            click('archive:pick:9');capture('history-full')
            click('archive:prune');t.keyboard.press('Escape')
            assert t.evaluate('journal.versions.length===10 && !journal.wire')
            click('archive:list');click('archive:prune');click('archive:confirmPrune')
            click('archive:list');assert button('archive:prune').is_disabled() and button('archive:restore').is_disabled()
            t.keyboard.press('Escape')
            click('profile:view:3');click('archive:case')
            assert json.loads(t.inner_text('#casePreview'))['targets']==['DIRECT','PROXY','REJECT']
            t.keyboard.press('Escape')
            t.reload();click('page10')
            assert t.evaluate('journal.versions.length===3 && profiles.list.length===3')
        t.close()
    browser.close()
assert not errors,errors
print('PASS history, undo, retention, prune, CSV/JSON preview and downloads, masking, anonymous core case, six sizes, offline')
