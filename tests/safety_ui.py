"""Test the offline path comparisons, profile associations and simulated reports."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import json

page=Path('dist/RouteDeck-Console.html').resolve().as_uri()
errors=[]

def click(name):
    t.locator(('dialog[open] ' if t.locator('dialog[open]').count() else '')+'[data-act="'+name+'"]:visible').first.click(timeout=3500)

def close():
    t.keyboard.press('Escape')

def capture(label):
    assert not errors,errors
    overflow=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,.wrap,.heading,.panel,.profileBar,.kv,dialog[open],.riskTabs,.riskRow,.trialRisk,.memberSelect,.memberLine,.runHead,.recordMenu,.checkLine,.dialogEnd')].filter(x=>x.clientWidth&&x.scrollWidth>x.clientWidth+2).map(x=>[x.className,x.scrollWidth,x.clientWidth])""")
    assert not overflow,(label,w,h,overflow)
    if w==1280:t.screenshot(path='work/'+label+'.png')

def tick(ms):
    t.evaluate('delta=>{exerciseState.t-=delta;tickDrill()}',ms)

def run(mode):
    t.select_option('#scenario',str(mode))
    click('startDrill')
    assert t.is_disabled('dialog [data-act=drillReport]')
    tick(560)
    if mode==3:
        tick(1450)
        assert t.is_disabled('dialog [data-act=keepDrill]')
        tick(300)
    else:
        tick(1700)
        if mode==1:tick(1500)
        if mode in (1,2):click('keepDrill')
        if mode==4:tick(20400)
    assert t.evaluate("exerciseState===null && !drillTimer")

def status(key):
    return t.get_attribute('[data-risk="'+key+'"]','data-status')

with sync_playwright() as pw:
    browser=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(viewport=dict(width=w,height=h),device_scale_factor=dpr,offline=True,accept_downloads=True)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith(('file:','blob:')) else None)
        t.goto(page)
        click('risk:open')
        assert status('reference')=='ok' and status('device')=='ok' and status('v6')=='review'
        click('risk:tab:1')
        assert status('reference')=='blocked' and status('dns')=='review'
        capture('route-risk')
        click('preview0');capture('review-trial')
        click('risk:tab:1');assert status('gateway')=='review'
        close();click('hide');click('risk:open')
        assert all(x not in t.inner_text('#modal') for x in ('192.0.2.', '日常办公','Codex.exe','分流小主机'))
        close();click('hide')
        click('page10');click('profile:view:3');t.fill('#controlName','updater.exe')
        click('page0');click('risk:open');assert status('control')=='blocked';close()
        click('page10');click('profile:view:0');click('link:list');capture('members')
        assert t.locator('.memberLine').count()==2
        gateway=t.evaluate("book.devices.find(d=>d.kind==='linux').id")
        router=t.evaluate("book.devices.find(d=>d.kind==='router').id")
        click('link:visit:'+gateway)
        assert t.evaluate('book.pick')==gateway
        click('link:edit:'+gateway);t.select_option('#memberChoice','1')
        assert '移到' in t.inner_text('#memberAdvice')
        capture('device-link');click('link:confirm')
        assert t.evaluate('id=>memberOwner(id)===1 && profiles.index===1 && profilesWire()!==ruleUI.saved',gateway)
        click('archive:list')
        assert '关联变化' in t.inner_text('#revPreview')
        click('archive:restore');assert t.evaluate('id=>memberOwner(id)===0',gateway)
        click('archive:undo');assert t.evaluate('id=>memberOwner(id)===1',gateway)
        click('rule:save')
        click('link:list');click('link:edit:'+gateway);t.select_option('#memberChoice','-1');click('link:confirm')
        assert t.evaluate('id=>memberOwner(id)===-1',gateway)
        click('link:list');t.select_option('#memberPick',gateway);click('link:choose');click('link:confirm')
        assert t.evaluate("id=>memberOwner(id)===1",gateway)
        click('hide');assert t.is_disabled('[data-act="link:list"]');click('hide')
        if w==1280:
            click('profile:manage');click('profile:copy');click('profile:commit:copy')
            assert t.evaluate('currentProfile().members.length===0')
            t.select_option('#profilePick','1')
            click('profile:manage');click('profile:rename');t.fill('#profileName','新名称');click('profile:commit:rename')
            assert t.evaluate("id=>profiles.list[memberOwner(id)].name==='新名称'",gateway)
            t.evaluate("id=>{assetFind(id).modified+=1234}",gateway)
            click('page0');click('risk:open')
            assert status('device')=='review' and not t.locator('[data-risk=control]').count()
            close();click('page10');click('link:list');click('link:edit:'+gateway)
            assert '资料已变化' in t.inner_text('#modal')
            click('link:confirm')
            t.evaluate("id=>{assetFind(id).archived=true}",gateway)
            click('link:list');click('link:edit:'+gateway)
            assert t.locator('#memberChoice option').count()==1
            click('link:confirm')
            t.evaluate("id=>{book.devices=book.devices.filter(d=>d.id!==id)}",router)
            click('link:list');click('link:edit:'+router);click('link:confirm')
            assert t.evaluate('!currentProfile().members.length')
            assert t.evaluate("""()=>{
             const orig=plans[0],initial=reference
             plans[0]={...plans[1],dns:[...plans[1].dns].reverse()};reference=['match','dns','match']
             const r=riskRows(1)
             reference=initial;plans[0]=orig
             return r.some(x=>x.id==='reference'&&x.status==='blocked')&&r.some(x=>x.id==='dns'&&x.detail.includes('仅顺序变化'))
            }""")
            t.evaluate("receive({kind:'config',revision:55,state:null,snapshot:'pending',plans:[null,null],reference:['unknown','unknown','unknown']})")
            click('page0');click('risk:open')
            assert status('snapshot')=='blocked' and status('adapter')=='blocked'
            close();t.reload()
        click('page5')
        if w==1280:t.reload();click('page5')
        click('risk:observe')
        assert t.evaluate("observation.peer==='different' && observation.counts[0]===6")
        assert '192.0.2.' not in t.inner_text('#connectionSummary')
        capture('connection-path')
        t.evaluate("receive({kind:'connections',revision:revision-1,summary:{counts:[0,0,0,0,0]}})")
        assert t.evaluate("!observation")
        t.evaluate("receive({kind:'connections',revision,summary:null})")
        assert '无法完成核对' in t.inner_text('#connectionSummary')
        click('drill')
        for mode in range(5):run(mode)
        assert t.evaluate('drillHistory.map(r=>r.reason)')==['timeout','parent_exit','final_failure','confirmed','loss']
        click('drillReport');capture('drill-report')
        t.select_option('#runSelect','2')
        preview=t.text_content('#drillJSON')
        with t.expect_download(timeout=5000) as event:
            click('drillExport')
        downloaded=event.value.path().read_text('utf-8')
        report=json.loads(downloaded)
        assert downloaded==preview and report['simulated'] and report['outcome']=='restored' and report['finalCheck'] is False
        assert report['reason']=='final_failure' and all(x['passed'] for x in report['checks'])
        assert all(x not in downloaded for x in ('.exe','192.0.2.',gateway,'日常办公','host','identity'))
        if w==1280:event.value.save_as('work/drill-demo.json')
        click('drill');click('startDrill');click('undoDrill');click('startDrill');close()
        assert t.evaluate('drillHistory.slice(0,2).map(r=>r.reason)')==['closed','cancelled']
        if w==1280:
            click('drill')
            for _ in range(6):
                click('startDrill');click('undoDrill')
            assert t.evaluate('drillHistory.length===10')
            close()
        click('drillReport');click('drillClear');close()
        assert t.evaluate('drillHistory.length>0')
        click('drillReport');click('drillClear');click('drillPurge')
        assert t.evaluate('drillHistory.length===0')
        t.close()
    browser.close()
assert not errors,errors
print('PASS risk checks, address masking, association lifecycle, restore, stale links, simulated report history, download and six offline layouts')
