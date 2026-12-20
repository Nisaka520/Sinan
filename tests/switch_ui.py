"""Offline WebView bridge. No program launch, live addresses or OS settings."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors = []
with sync_playwright() as pw:
    browser = pw.chromium.launch(channel='msedge', headless=True)
    for width, height in [(800,560),(1024,640),(1280,800),(1440,900)]:
        page = browser.new_page(viewport={'width':width,'height':height}, offline=True)
        page.set_default_timeout(4000)
        page.on('pageerror', lambda exc: errors.append(str(exc)))
        page.on('request', lambda req: errors.append(req.url) if not req.url.startswith('file:') else None)
        page.add_init_script("""window.messages=[];window.chrome.webview={
           postMessage:cmd=>messages.push(cmd),addEventListener:()=>{}}""")
        page.goto(Path('work/console.html').resolve().as_uri())
        page.evaluate("""()=>{window.conf={
            kind:'config',revision:2,snapshot:'last',reference:['match','match','gateway'],
            state:{name:'以太网',ip:'192.0.2.57',prefix:24,active:[{gateway:'192.0.2.1',metric:1}],
              index:1,connected:true,hardware:true,manual:true,dns:['192.0.2.1'],v6Gateway:[],v6Dns:[]},
            plans:[{gateway:'192.0.2.1',dns:['192.0.2.1']},{gateway:'192.0.2.50',dns:['192.0.2.50']}]};
            receive(conf);act('sw:split');act('sw:keep');act('sw:restore')}""")
        def action(k):
            return page.locator('[data-act="'+k+'"]')
        def shot(name):
            page.mouse.move(2,2)
            page.evaluate("document.getElementById('toast').hidden=true")
            page.wait_for_timeout(180)
            if width==1440:
                page.screenshot(path='work/sinan-'+name+'.png')
            assert not page.evaluate("""()=>[...document.querySelectorAll('.railEnd,.safeCard,.strip,.routes,.route,.routeOps,.switchRow,.heading,.prefGrid,.p0,.p3,.p5,.p6,.pathAlert,.onlinePanel,.exitItem,.serviceTrail,.serviceLoads,.serviceBox')]
                .some(n=>n.clientWidth && n.scrollWidth>n.clientWidth+2)"""),(name,width)
        assert action('sw:split').count()==0 and not page.evaluate("messages.some(m=>m.startsWith('switch|'))")
        assert action('preview1').count()==1 and action('risk:open').count()>=1
        page.evaluate("act('page5')")
        assert action('drill').count()==1 and action('drillReport').count()==1
        page.evaluate("""()=>{act('page0');receive({...conf,canSwitch:true,hasProfiles:true,reference:['unset','unset','unset']})
          window.daily={kind:'switchStatus',quietPath:true,autoKeep:true,autoExit:false,startup:false,rows:[
          {when:Date.now()-120000,action:'直连',result:'自动保留',ms:5212,summary:'最终复核通过'},
          {when:Date.now()-960000,action:'分流',result:'已保留',ms:8690,summary:'配置回读通过'},
          {when:Date.now()-3600000,action:'直连',result:'已撤销',ms:3480,summary:'用户撤销并恢复'}]}
          receive(daily)
          receive({kind:'meter',revision:2,samples:Array.from({length:60},(_,i)=>({time:Date.now()-(59-i)*1000,
              down:Math.round(800000+420000*Math.sin(i*.4)+270000*Math.sin(i*1.8)),up:Math.round(170000+69000*Math.sin(i*.7))}))})}""")
        assert action('openSwitcher').count()==0 and action('sw:direct').is_disabled()
        assert action('sw:direct').inner_text()=='当前配置' and action('sw:split').inner_text()=='立即切换'
        card=page.locator('.signal').nth(3)
        banner=page.locator('#main .wrap > .warning')
        def quiet():
            assert banner.count()==0 and '状态正常' in card.inner_text()
            assert '无待处理快照 · 可随时切换' in card.inner_text() and 'teal' in card.get_attribute('class')
        quiet()
        assert '系统自检' in card.inner_text()
        assert action('preview1').count()==0 and action('risk:open').count()==0
        assert page.locator('.route button').count()==2 and '演练' not in page.locator('#main').inner_text()
        assert not page.evaluate("messages.includes('switch|locate')")
        page.evaluate(Path('console/fixture.js').read_text(encoding='utf-8-sig').split('window.sampleDeck=')[0])
        page.evaluate(Path('console/proxy-fixture.js').read_text(encoding='utf-8-sig'))
        page.evaluate("""()=>{const keep=samples;receive({...conf,canSwitch:true,hasProfiles:true,state:{...conf.state,active:[{gateway:conf.plans[1].gateway,metric:1}],dns:conf.plans[1].dns}})
          receive({kind:'meter',revision:2,samples:keep})
          receive({kind:'gateway',revision:2,labels:serviceLabels,result:{...sampleProxy('service'),status:'ok',
             skipped:0,size:12,counts:[10,0,0,0,0,0,0,0,0,0],stats:[1,0,28,4,38,41],states:['运行中']}})}""")
        action('sw:locate').click()
        assert page.evaluate("messages.at(-1)==='switch|locate'")
        page.evaluate("receive({kind:'exitBusy',busy:true});receive({kind:'switchExits',revision:1,...sampleExits()})")
        assert action('sw:locate').is_disabled() and page.evaluate("!exitPair")
        page.evaluate("receive({kind:'switchExits',revision:2,...sampleExits()});receive({kind:'exitBusy',busy:false})")
        panel=page.locator('.onlinePanel')
        assert all(x in panel.inner_text() for x in ['192.0.2.86','192.0.2.122','双出口不同','PROXY','AUTO','JP-Node-A','46 ms','JP-Node-B','8 条','3 条']),panel.inner_text()
        shot('overview')
        action('hide').click()
        assert all(x in panel.inner_text() for x in ['日本 · 东京','示例宽带','中国 · 上海','Example Transit','策略组 01','节点 02'])
        assert all(x not in page.locator('#main').inner_html() for x in ['192.0.2.86','192.0.2.122','JP-Node-','PROXY','AUTO'])
        shot('masked')
        page.evaluate("act('page12')")
        assert 'JP-Node' not in page.locator('#main').inner_html() and '节点 01' in page.locator('#main').inner_text()
        action('hide').click()
        assert 'JP-Node-B' in page.locator('.serviceLoads').inner_text()
        shot('proxy')
        page.evaluate("""()=>{act('page0');const a=sampleExits().domestic
          receive({kind:'switchExits',revision:2,domestic:a,international:a})}""")
        assert '双出口一致' in panel.inner_text()
        page.evaluate("""()=>{const a={...sampleExits().domestic,location:"Xi'an",isp:"AT&T"}
          receive({kind:'switchExits',revision:2,domestic:a,international:a});act('hide')}""")
        assert "Xi'an" in panel.inner_text() and 'AT&T' in panel.inner_text() and '192.0.2.86' not in panel.inner_text()
        page.evaluate("act('hide')")
        page.evaluate("receive({...conf,canSwitch:true,hasProfiles:true,reference:['unset','unset','unset']})")
        assert page.evaluate("!exitPair && !nodeLabels.size && messages.filter(m=>m==='switch|locate').length===1")

        page.keyboard.press('Alt+2')
        page.evaluate("act('preview1');act('drill');act('drillReport')")
        assert page.evaluate("!modalKind && !exerciseState")
        card.click()
        assert page.evaluate('page===5')
        assert action('drill').count()==0 and action('drillReport').count()==0
        assert action('risk:observe').count()==1 and action('risk:open').count()==1
        assert '演练' not in page.locator('#main').inner_text() and '恢复快照' in page.locator('#main').inner_text()
        shot('protection')
        action('risk:open').click()
        page.evaluate("act('risk:tab:2')")
        assert not page.locator('#modal [data-act^=preview]').count() and '演练' not in page.locator('#modal').inner_text()
        page.evaluate("act('dismiss');act('page0')")
        page.evaluate('''()=>{window.full={...conf,hasProfiles:true,canSwitch:true}
            window.split={...full,reference:['gateway','match','gateway'],state:{...conf.state,
                 active:[{gateway:conf.plans[1].gateway,metric:1}],dns:conf.plans[1].dns}}
            receive(split)}''')
        quiet()
        page.evaluate("receive({...daily,quietPath:false})")
        assert '偏离保护网关' in banner.inner_text() and 'amber' in card.get_attribute('class')
        page.evaluate("receive({...full,reference:['unset','unset','unset']})")
        quiet()
        page.evaluate("receive({...daily,quietPath:true});receive({...full,hasProfiles:false})")
        assert '尚未保存方案' in card.inner_text() and banner.count()==0
        page.evaluate("receive({...full,state:{...conf.state,dns:['192.0.2.2']}})")
        assert '其他路径' in card.inner_text() and banner.count()==0
        for state in ['{...conf.state,dns:[]}', '{...conf.state,active:[]}', '{...conf.state,manual:false}']:
            page.evaluate('receive({...full,state:'+state+'})')
            assert '暂不可切换' in card.inner_text() and banner.count()==0 and action('sw:split').is_disabled()
        page.evaluate("receive({...full,problem:'活动与持久默认路由不一致'})")
        assert '暂不可切换' in card.inner_text() and action('sw:split').is_disabled()
        card.click()
        assert '活动与持久默认路由不一致' in page.locator('#modal').inner_text()
        page.evaluate("act('dismiss');receive({...full,state:null})")
        assert '未能读取' in banner.inner_text() and 'red' in card.get_attribute('class')
        page.evaluate("receive({...full,state:{...conf.state,connected:false}})")
        assert '断开' in banner.inner_text() and action('sw:split').is_disabled()
        page.evaluate("receive(full);receive({kind:'watch',source:'local',stage:'started',revision:2,interval:60,when:Date.now(),finding:{level:'bad',code:'read',title:'检查失败'}})")
        assert '监测异常' in card.inner_text() and card.get_attribute('data-act')=='page11'
        page.evaluate("receive({kind:'watch',source:'local',stage:'stopped',revision:2,when:Date.now()})")
        quiet()
        page.evaluate("act('page9')")
        assert page.locator('#insightScenario').count()==0
        page.evaluate("act('page2');act('cover:tab:3');act('cover:demo')")
        assert action('cover:demo').count()==0 and page.evaluate('!coverage.example')
        page.evaluate(Path('console/proxy-fixture.js').read_text(encoding='utf-8-sig'))
        page.evaluate('''()=>{act('page12');proxyUpdate({...sampleProxy('once'),at:Date.now(),status:'ok',skipped:0,
             counts:[10,0,0,0,0,0,0,0,0,0],stats:[1,100,10,10,2,1],states:['运行']});draw()}''')
        assert '演练' not in page.locator('#main').inner_text()
        action('lineReview:g1:n2').click()
        assert action('lineReview:start').count()==0 and '演练' not in page.locator('#modal').text_content()
        page.evaluate("act('lineReview:start');act('lineReview:confirm')")
        assert page.evaluate("lineReview.plan.phase==='preview'")
        page.evaluate("act('dismiss');act('page0')")
        quiet()
        action('sw:split').click()
        assert page.evaluate('messages.at(-1)')=='switch|split'
        page.evaluate("receive({kind:'switchBusy'});act('sw:split')")
        assert action('sw:split').is_disabled() and page.evaluate("messages.filter(m=>m==='switch|split').length")==1
        page.evaluate("receive({kind:'switchResult',text:'已自动保留',ok:true})")
        assert page.locator('#toast').inner_text()=='已自动保留'
        action('sw:restore').click()
        assert page.evaluate('messages.at(-1)')=='switch|restore'
        page.evaluate("receive({...conf,canSwitch:true,snapshot:'pending'})")
        assert action('sw:split').is_disabled() and action('sw:restore').is_enabled()
        assert '待核对' in banner.inner_text() and 'red' in card.get_attribute('class')
        shot('pending')
        card.click()
        assert page.evaluate("modalKind==='rescue'")
        page.evaluate("act('dismiss')")
        page.evaluate("receive({...conf,canSwitch:true,state:{...conf.state,active:[{gateway:conf.plans[1].gateway,metric:1}],dns:conf.plans[1].dns}})")
        action('sw:direct').click()
        assert page.evaluate('messages.at(-1)')=='switch|direct'
        action('sw:history').click()
        assert page.locator('.switchRow').count()==4
        shot('history')
        action('sw:clear').click()
        assert page.evaluate("messages.at(-1)")== 'switch|clear'
        page.evaluate("receive({...daily,rows:[]});act('page6')")
        shot('settings')
        assert '一体化压缩包' in page.locator('body').inner_text() and 'Setup.ps1' not in page.locator('body').inner_text()
        for key, expected in [('keep','keep0'),('exit','exit1'),('startup','startup1'),('quiet','quiet0')]:
            action('sw:'+key).click()
            assert page.evaluate('messages.at(-1)')=='switch|'+expected
        action('pref:check').click()
        assert 'Sinan-Switch-' in page.locator('body').inner_text()
        page.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        page.evaluate("act('sw:split');act('sw:restore');act('page6')")
        assert page.locator('[data-act^="sw:"]').count()==0
        page.evaluate("act('page5')")
        assert action('drill').count()==1 and action('drillReport').count()==1
        assert not page.evaluate("messages.some(m=>m.startsWith('switch|'))")
        page.close()
    browser.close()
assert not errors, errors
print('PASS 4 offline layouts, quiet and strict checks, adapter, DNS, monitor, no full drills, proxy review, direct/split, pending, restore, history, preferences, busy feedback and demo isolation')
