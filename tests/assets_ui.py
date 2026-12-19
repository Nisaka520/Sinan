"""Only the packaged, offline example is opened. Never navigate to any host in the dataset."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
base=Path('dist/RouteDeck-Console.html').resolve().as_uri()
def click(key):
    t.locator('[data-act="'+key+'"]:visible').first.click(timeout=3000)
def asset(action):
    click('asset:'+action)
def check(label):
    assert not errors,errors
    over=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,dialog[open],.wrap,.nav,.panel,.heading,.assetTools,.assetRow,.assetEnd,.assetForm,.graphHead,.assetSplit,.inspector,.dialogEnd,.keyIntro')].filter(n=>n.clientWidth&&n.scrollWidth>n.clientWidth+2).map(n=>[n.className,n.scrollWidth,n.clientWidth])""")
    assert not over,(label,over)
def shot(name):
    if w==1280:t.screenshot(path='work/assets-'+name+'.png')
def node(n):
    return str(n).zfill(32)
def graph(total,links):
    assert t.locator('.graphNode').count()==total
    assert t.locator('.assetMap line').count()==links
    assert t.evaluate("""()=>{
     const rect=document.querySelector('.graphScroll').getBoundingClientRect()
     const nodes=[...document.querySelectorAll('.graphNode')].map(el=>el.getBoundingClientRect())
     return nodes.every((a,i)=>a.left>=rect.left&&a.right<=rect.right&&a.top>=rect.top&&a.bottom<=rect.bottom
       &&nodes.slice(i+1).every(b=>a.right<=b.left||b.right<=a.left||a.top>=b.bottom||b.top>=a.bottom))
    }"""),(w,total)
with sync_playwright() as engine:
    browser=engine.chromium.launch(channel='msedge',headless=True)
    for w,h,dpi in ((1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)):
        t=browser.new_page(viewport=dict(width=w,height=h),device_scale_factor=dpi,offline=True)
        t.on('request',lambda req:errors.append(req.url) if not req.url.startswith('file:') else None)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.goto(base)
        click('page7')
        assert t.locator('button.assetRow').count()==8
        check('list');shot('list')
        assert t.locator('[data-act="asset:archive"]').is_disabled()
        for mode,title in enumerate(['star','mesh','tree'],1):
            asset('mode:'+str(mode))
            check(title);shot(title)
            if mode==1:graph(5,4)
            if mode==2:graph(8,9)
            if mode==3:assert t.locator('.assetBranch').count()==8
        asset('mode:1')
        t.select_option('#aCenter',node(50))
        graph(4,3)
        asset('select:'+node(1));graph(5,4)
        asset('mode:0');asset('new');check('form');shot('edit')
        t.keyboard.press('Escape')
        click('page8');check('identity');shot('identity')
        assert t.locator('.identityList button').count()==8
        click('hide')
        for p in [8,7]:
            click('page'+str(p))
            text=t.inner_text('body')
            assert all(part not in text for part in ['192.0.2.','分流小主机','家庭网络','旁路','弱电箱'])
            assert not t.locator('button[data-act^="asset:key:"]:enabled').count()
        click('hide')
        if w!=1280:
            t.close()
            continue
        t.select_option('#aGroupFilter','云端')
        assert t.locator('button.assetRow').count()==2
        t.select_option('#aTagFilter','冷备')
        assert t.locator('button.assetRow').count()==1
        t.select_option('#aKindFilter','linux')
        assert '没有符合条件' in t.inner_text('#assetResults')
        asset('reset')
        t.fill('#aSearch','弱电箱 出口')
        assert t.locator('button.assetRow').count()==1
        asset('reset')
        asset('select:'+node(50));asset('query')
        assert 'mihomo' in t.inner_text('dialog')
        t.keyboard.press('Escape')
        asset('edit')
        assert t.is_disabled('#aHost') and t.is_disabled('#aKind') and t.is_disabled('#aGroup')
        t.keyboard.press('Escape')
        click('page8');asset('key:'+node(50));click('page7');asset('edit')
        assert t.is_enabled('#aHost')
        t.keyboard.press('Escape')
        click('page1');click('node0');asset('from:0')
        assert t.input_value('#aHost').startswith('192.0.2.')
        t.keyboard.press('Escape')
        asset('select:'+node(1));asset('edit')
        t.select_option('#aParent',node(57));asset('save')
        assert '循环' in t.inner_text('#feedback')
        t.keyboard.press('Escape')
        asset('new')
        t.fill('#aName','<img src=x> | 新设备')
        t.fill('#aGroup','家庭网络');t.fill('#aHost','192.0.2.21');asset('save')
        assert '相同地址' in t.inner_text('#feedback')
        t.fill('#aHost','192.0.2.201');t.fill('#aNote','密码：不应保留')
        asset('save');assert '请勿' in t.inner_text('#feedback')
        t.fill('#aNote','仅在演练中 | 备注');t.fill('#aTags','备用,测试 备用')
        t.select_option('#aParent',node(11));t.locator('summary').click()
        t.locator('input[value="'+node(21)+'"]').check();asset('save')
        assert not t.locator('img').count()
        assert '<img src=x>' in t.inner_text('.inspector')
        assert t.evaluate("assetFind(book.pick).tags.length===2 && assetFind(book.pick).links.length===1 && assetFind(book.pick).kind==='linux'")
        ident=t.evaluate('book.pick')
        asset('edit');t.fill('#aName','归档前编辑');asset('save')
        assert '归档前编辑' in t.inner_text('.assetHero')
        asset('archive');asset('confirmArchive')
        assert t.evaluate("book.devices.find(d=>d.name==='家庭存储').links.length===2")
        asset('bin');assert t.locator('button.assetRow').count()==1
        asset('restore')
        assert t.evaluate("!assetFind(book.pick).parent && !assetFind(book.pick).links.length")
        asset('archive');asset('confirmArchive');asset('bin')
        asset('purge');asset('confirmPurge')
        assert not t.evaluate("id=>assetFind(id)",ident)
        asset('bin')
        t.evaluate("receive({kind:'config',state:null,plans:[],revision:77})")
        asset('new')
        assert t.is_enabled('#aName')
        t.keyboard.press('Escape')
        t.evaluate("receive({kind:'inventoryError',initial:true,text:'测试故障'})")
        assert t.is_disabled('[data-act="asset:new"]') and '测试故障' in t.inner_text('main')
        asset('reload')
        assert t.locator('button.assetRow').count()==8
        t.reload();click('page7')
        assert t.evaluate("book.version===1 && book.devices.length===8 && book.devices[1].bound")
        check('reset')
        t.evaluate("""()=>{
         const src=book.devices[0]
         book.devices=Array.from({length:256},(_,i)=>({...src,id:String(i+1).padStart(32,'0'),group:'分组'+i,
             name:'长名称'.repeat(16),note:'备注'.repeat(200),links:[],parent:i?src.id:''}))
         draw()
        }""")
        assert t.locator('button.assetRow').count()==256
        check('capacity')
        asset('mode:2')
        assert t.locator('.graphNode').count()==256 and t.locator('.assetMap line').count()==255
        assert t.evaluate("""()=>{const a=document.querySelector('.graphScroll').getBoundingClientRect(),b=document.querySelector('.graphNode[aria-pressed=true]').getBoundingClientRect();return a.left<=b.left&&a.right>=b.right&&a.top<=b.top&&a.bottom>=b.bottom}""")
        asset('mode:3')
        assert t.locator('.assetBranch').count()==256
        check('large tree')
        t.close()
    browser.close()
assert not errors,errors
print('PASS offline inventory, all graph views, CRUD, filters, masking, identity boundaries, offline failure and 6 window sizes')
