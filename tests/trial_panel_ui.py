"""Use the standalone offline preview, then replay the actual downloaded policy sample."""
import json
from pathlib import Path
import subprocess
import sys
from playwright.sync_api import sync_playwright

errors=[]
def click(k):
    scope='dialog[open] ' if t.locator('dialog[open]').count() else ''
    t.locator(scope+'[data-act="'+k+'"]:visible').first.click(timeout=3700)
def act(k):
    click('policy:'+k)
def check(name):
    assert not errors,errors
    over=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
    'main,.wrap,.heading,.profileBar,.seg,.trialTable,.trialRow,.trialRow>span,.trialSummary,.trialStatus,.trialOptions,.reviewTop,.baselineMenu,.trialFoot,.dialogEnd,dialog[open]')]
    .filter(e=>e.clientWidth && e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not over,(name,w,over)
    if w==1280:
        t.mouse.move(2,2)
        t.screenshot(path='work/trial-'+name+'.png')
def export(code):
    act('sample')
    raw=t.inner_text('#trialJSON')
    assert all(x not in raw.lower() for x in ['.exe','192.0.2.', '日常办公','专注模式'])
    check('sample')
    with t.expect_download() as d:act('download')
    data=d.value.path().read_bytes()
    assert json.loads(data)==json.loads(raw) and t.evaluate('policyPanel.pending===null')
    if w==1280:
        target=Path('work/trial-'+str(code)+'.json')
        target.write_bytes(data)
        for flags,expected in [([],2),(['--allow-demo','--show'],code)]:
            run=subprocess.run([sys.executable,'lab/replay.py',str(target),*flags],capture_output=True)
            assert run.returncode==expected,(run.returncode,run.stderr)
            assert b'browser.exe' not in run.stdout
def goals(text):
    act('expect')
    t.fill('#trialExtra',text)
    act('accept')
with sync_playwright() as p:
    b=p.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=b.new_page(offline=True,viewport={'width':w,'height':h},device_scale_factor=dpr)
        t.set_default_timeout(4200)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith(('file:','blob:')) else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page10');click('profile:view:4')
        before=t.evaluate('profilesWire()')
        assert t.locator('.trialRow.miss').count()==3
        check('overview')
        goals('CODEX.exe,DIRECT')
        assert '重复' in t.inner_text('#feedback')
        t.fill('#trialExtra','bad/thing.exe,PROXY');act('accept')
        assert '第 1 行' in t.inner_text('#feedback')
        t.fill('#trialExtra','browser.exe,PROXY\nmeeting.exe,DIRECT\nupdater.exe,REJECT')
        check('goals');act('accept')
        assert t.locator('[data-slot]').count()==8
        act('filter:1')
        assert t.locator('[data-slot]').count()==3
        act('filter:2')
        assert t.locator('[data-slot]').count()==4
        act('filter:0')
        t.select_option('#profileBase','-1')
        assert t.evaluate('!currentTrial().rows.some(r=>r.changed)')
        if w==1280:export(3)
        act('plan');check('preview')
        t.keyboard.press('Escape')
        assert t.evaluate('!policyPanel.pending') and t.evaluate('profilesWire()')==before
        act('plan');act('apply')
        assert not t.locator('.trialRow.miss').count()
        assert t.evaluate("ruleUI.saved!==profilesWire() && ruleUI.model.rules.length===7 && currentProfile().members.length===2 && ruleUI.model.fallback==='DIRECT'")
        assert t.is_disabled('[data-act="policy:plan"]')
        assert t.evaluate('!watch.gateway.active && !watch.local.active && !observation && !gatewaySample')
        assert t.evaluate('currentTrial().rows.filter(r=>r.changed).length===3')
        t.evaluate("$('toast').hidden=true")
        check('protected')
        export(0)
        act('compare')
        assert t.evaluate('page===12 && proxyView.tab===3 && proxyView.draft===currentProfile() && !gatewayBusy && !gatewaySample')
        assert t.locator('[data-compare]').count()==3
        click('page10')
        goals('updater.exe,PROXY')
        assert t.locator('.trialRow.miss').count()==1
        if w==1280:export(1)
        click('hide')
        assert all(x not in t.inner_text('main') for x in ['.exe','日常办公','DIRECT','PROXY'])
        click('hide');click('rule:undo')
        assert t.evaluate('profilesWire()')==before
        t.select_option('#profilePick','2')
        assert t.evaluate('!currentTrial().rows.some(r=>r.core&&r.miss)')
        if w==1280:
            act('plan')
            t.evaluate("ruleUI.model.fallback='DIRECT'")
            act('apply')
            assert t.evaluate("!modalKind && ruleUI.model.rules.length===2")
            t.evaluate("""()=>{ruleUI.model.rules=Array.from({length:32},(_,i)=>({name:'app'+i+'.exe',enabled:true,target:'DIRECT'}));draw()}""")
            act('plan')
            assert t.is_disabled('[data-act="policy:apply"]') and '还缺 3' in t.inner_text('dialog')
            t.keyboard.press('Escape')
            assert t.evaluate('ruleUI.model.rules.length===32')
        assert not errors,errors
        t.close()
    b.close()
print('PASS offline paired policy, 6 layouts, privacy, undo, stale draft and capacity guards, both formats and replay codes 0/1/2/3')
