"""Exercise the local policy editor only in an offline browser. All profiles are fixtures."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
base=Path('dist/RouteDeck-Console.html').resolve().as_uri()

def click(key):
    t.locator('[data-act="'+key+'"]:visible').first.click(timeout=2500)
def action(name):
    click('profile:'+name)
def view(i):
    action('view:'+str(i))
def status(k):
    return t.get_attribute('[data-id="'+k+'"]','data-status')
def shot(name):
    if w==1280:t.screenshot(path='work/profile-'+name+'.png')
def check(label):
    assert not errors,errors
    over=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,.wrap,.nav,.panel,.heading,.profileBar,.profileButtons,.dialogEnd,dialog[open],.diffRow,.diffSummary,.batchRow,.preflightRow,.checkGrid,.reviewTop,.batchLayout,.codeFoot')].filter(n=>n.clientWidth&&n.scrollWidth>n.clientWidth+2).map(n=>[n.className,n.scrollWidth,n.clientWidth])""")
    assert not over,(label,w,h,over)
def manage(op,name):
    action('manage');action(op)
    t.fill('#profileName',name);action('commit:'+op)

with sync_playwright() as engine:
    browser=engine.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(viewport=dict(width=w,height=h),device_scale_factor=dpr,offline=True)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(base)
        click('page10');check('editor')
        assert t.locator('#profilePick option').count()==3
        action('manage');check('management');t.keyboard.press('Escape')
        view(1);check('compare');shot('compare')
        assert t.locator('.reviewRows .diffRow').count()==4
        action('showAll');assert t.locator('.reviewRows .diffRow').count()==5
        action('showAll');t.select_option('#profileBase','-1')
        assert not t.locator('.reviewRows .diffRow').count()
        t.select_option('#profileBase','1')
        view(2);check('batch');shot('batch')
        assert t.locator('.batchRow.different').count()==4
        t.fill('#batchNames','BROWSER.EXE\nbrowser.exe\n\nbad/path.exe\n<bad>\nother.exe')
        assert t.locator('.batchRow.badRow').count()==2 and t.locator('.batchRow.different').count()==2
        assert '第 4 行' in t.inner_text('#batchReport') and not t.locator('bad').count()
        action('clear');assert not t.locator('.reviewRows .batchRow').count()
        action('fill');assert t.locator('.reviewRows .batchRow').count()==5
        view(3);check('preflight');shot('preflight')
        assert status('control')=='blocked' and status('engine')=='unknown' and status('names')=='ok'
        t.fill('#controlName','UPDATER.EXE');assert status('control')=='blocked'
        t.fill('#controlName','browser.exe');assert status('control')=='review'
        t.fill('#controlName','');assert status('control')=='unknown'
        action('format:1');t.fill('#outputNames','DIRECT')
        assert status('names')=='blocked' and 'PROXY' in t.inner_text('#preflightReport')
        t.fill('#outputNames','DIRECT PROXY');assert status('names')=='ok'
        click('hide')
        for i in (0,1,2,3,4):
            view(i);check('masked')
            assert all(s not in t.inner_text('main') for s in ['日常办公','browser.exe','PROXY','专注模式','云端协作'])
            assert t.is_disabled('#profilePick')
        click('hide');view(0)
        manage('copy','代理测试')
        assert t.input_value('#profilePick')=='3' and t.locator('.processRow').count()==4
        click('rule:toggle:0');check('dirty')
        view(1);assert t.locator('.reviewRows .diffRow').count()==1
        t.select_option('#profilePick','0');view(0)
        assert t.get_attribute('[data-act="rule:toggle:0"]','aria-checked')=='true'
        t.select_option('#profilePick','3');click('rule:undo')
        assert t.get_attribute('[data-act="rule:toggle:0"]','aria-checked')=='true'
        t.select_option('#ruleFallback','PROXY');view(1);check('changed fallback')
        assert '已修改' in t.inner_text('.diffSummary')
        if w!=1280:
            t.close()
            continue
        # Exhaust the combinations of an absent, disabled or enabled rule and the two defaults.
        assert t.evaluate("""()=>{
          const states=[null,...['DIRECT','PROXY','REJECT'].flatMap(target=>[true,false].map(enabled=>({name:'check.exe',target,enabled})))]
          const inputs=['DIRECT','PROXY'].flatMap(fallback=>states.map(r=>({fallback,rules:r?[r]:[]})))
          const expected=d=>d.rules[0]?.enabled?d.rules[0].target:d.fallback
          for(const a of inputs)for(const b of inputs){
           const delta=compareRules(a,b)
           if(delta.paths!==Number(!!(a.rules.length+b.rules.length)&&expected(a)!==expected(b)))return false
           if(delta.fallback!==(a.fallback!==b.fallback))return false
           if(delta.changes!==Number(JSON.stringify(a.rules)!==JSON.stringify(b.rules)))return false
           const s=inspectProfile(b,1,'DIRECT, PROXY','CHECK.EXE')
           if(s.find(x=>x.id==='control').status!==({DIRECT:'ok',PROXY:'review',REJECT:'blocked'})[expected(b)])return false
           if(s.find(x=>x.id==='parse').status!=='ok')return false
          }
          return true
        }""")
        manage('rename','日常办公')
        assert '同名' in t.inner_text('#feedback')
        t.fill('#profileName','<bad>');action('commit:rename')
        assert '24' in t.inner_text('#feedback')
        t.fill('#profileName','临时');action('commit:rename')
        assert t.inner_text('#profilePick option:checked')=='临时'
        action('manage');action('delete');t.keyboard.press('Escape')
        assert t.locator('#profilePick option').count()==4
        action('manage');action('delete');action('remove')
        assert t.locator('#profilePick option').count()==3
        manage('new','新建')
        assert not t.locator('.processRow').count() and t.input_value('#ruleFallback')=='DIRECT'
        t.select_option('#profilePick','2');view(3)
        assert status('fallback')=='review'
        t.evaluate("receive({kind:'config',state:null,plans:[],snapshot:'pending',revision:72})")
        assert status('snapshot')=='blocked' and status('network')=='blocked'
        view(2)
        t.fill('#batchNames','\n'.join(['x.exe']*128))
        assert t.locator('.reviewRows .batchRow').count()==128
        t.fill('#batchNames','\n'.join(['x.exe']*129))
        assert not t.locator('.reviewRows .batchRow').count()
        assert '128' in t.inner_text('#batchReport')
        t.evaluate("""()=>{
          const names=Array.from({length:12},(_,i)=>['长名称'.repeat(7)+i,{fallback:'DIRECT',rules:Array.from({length:32},(_,j)=>({name:'a'.repeat(53)+i+'-'+j+'.exe',enabled:true,target:'DIRECT'}))}])
          installProfiles(0,names);draw()
        }""")
        action('manage');assert t.is_disabled('[data-act="profile:copy"]')
        t.keyboard.press('Escape')
        view(1);check('maximum');assert t.locator('.reviewRows .diffRow').count()==64
        view(2);action('fill');check('maximum batch')
        t.evaluate("installProfiles(0,[['Default',blankRules()]]);draw()")
        action('manage');assert t.is_disabled('[data-act="profile:delete"]')
        t.close()
    browser.close()
assert not errors,errors
print('PASS profile management, isolated undo, comparison, batch limits, preflight warnings, masking, six sizes, no remote calls')
