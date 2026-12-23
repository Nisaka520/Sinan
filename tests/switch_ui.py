"""Offline WebView bridge. No program launch, live addresses or OS settings."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors = []

def prepare(page):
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

def app_slots(page):
    prepare(page)
    def click(key):
        page.locator('[data-act="'+key+'"]:visible').first.click()
    def shot(suffix):
        page.mouse.move(1,1)
        page.evaluate("document.getElementById('toast').hidden=true")
        page.wait_for_timeout(160)
        assert page.evaluate("""()=>[...document.querySelectorAll('main,.proxyRecord,.covApp,.covNet,.panelHead,dialog,.activeApp')]
            .every(el=>!el.clientWidth||el.scrollWidth<=el.clientWidth+1)""")
        page.screenshot(path='work/sinan-apps-'+suffix+'.png')
    page.evaluate(Path('console/proxy-fixture.js').read_text(encoding='utf-8-sig'))
    page.evaluate("""()=>{receive({...conf,canSwitch:true,hasProfiles:true,canQuickGateway:true})
      window.pickNames=['ChatGPT','Codex','codex-app-server','chrome','Code','Telegram','msedge','editor','music','reader']
      window.feedApps=(names)=>{
        const s={...sampleProxy('once'),status:'ok',size:12,skipped:1,counts:[10,0,0,1,1,9,8,11,9,0],stats:[1,0,28,4,38,41],states:['运行中']}
        for(let app=3;app<names.length;app++){
          const count=[8,5,3,2,2,1,1][app-3]
          s.size+=count;s.counts[0]+=count
          s.apps.push({app,proxy:count,direct:0,reject:0,unknown:0,missing:0,related:0,relatedProxy:0,relatedDirect:0,
            upload:Math.round(3187000/(app-2)),download:Math.round(98560000/(app-2)),measured:count,
            linked:count,groupRoutes:s.proxy.groups.map((_,i)=>({proxy:i?0:count,direct:0,reject:0,unknown:0}))})
        }
        receive({kind:'gateway',revision:2,result:s,appNames:names})
        receive({kind:'connections',revision:2,appNames:names,summary:{counts:[2,0,0,0,0],more:0,peer:'none',ipv6:[0,0,0,0,0],
          apps:names.map((_,app)=>({app,via:app+1,other:0,loop:0,unknown:0,v6:0,v6Other:0,udp4:app%3,udp6:0}))}})
      }
      window.scanSlots=()=>receive({kind:'appsScan',rows:pickNames.slice(3).concat(['browser','meeting','sync','player','updater'])
          .map((name,i)=>({name,count:[42,24,16,13,10,8,7,6,5,4,3,2][i]}))})
      act('page2');act('cover:tab:1');feedApps(pickNames.slice(0,3))}""")
    assert page.locator('[data-volume]').count()==3
    click('apps:open')
    assert page.locator('.appChip.pinned').count()==3 and not page.locator('.appChip.pinned button').count()
    for value in ('code|bad','CoDeX.exe','a,b','A'*49):
        page.fill('#appInput',value)
        click('apps:add')
        assert page.locator('#feedback').inner_text() and page.locator('.appChip').count()==3
    page.fill('#appInput',' chrome.EXE ')
    click('apps:add')
    click('apps:scan')
    assert page.evaluate("messages.at(-1)==='apps|scan'")
    page.evaluate('scanSlots()')
    click('apps:pick:1')
    click('apps:pick:2')
    assert page.locator('.activeApp').count()==12 and page.locator('.activeApp:disabled').count()==3
    shot('modal')
    click('apps:save')
    assert page.evaluate("messages.at(-1)==='apps|save|chrome,Code,Telegram'")
    page.evaluate("receive({kind:'apps',appNames:pickNames.slice(0,6),saved:true})")
    assert page.locator('[data-volume]').count()==3
    page.evaluate('feedApps(pickNames.slice(0,6))')
    assert page.locator('[data-volume]').count()==6 and 'Telegram' in page.inner_text('main')
    shot('traffic')
    click('cover:records')
    assert page.locator('#appFilter option').count()==7
    assert page.locator('.proxyRecordList [data-app]').count()==9
    shot('records')
    click('hide')
    assert '自定义应用 3' in page.inner_text('main')
    assert all(name not in page.inner_html('main') for name in ['chrome','>Code<','Telegram'])
    shot('masked')
    click('apps:open')
    assert not page.locator('dialog').is_visible()
    click('hide')
    click('apps:open')
    click('apps:remove:0')
    click('apps:scan')
    page.evaluate('scanSlots()')
    for i in [3,4,5,6,0]:
        click('apps:pick:'+str(i))
    assert page.locator('.activeApp:disabled').count()==12
    click('apps:save')
    page.evaluate("""()=>{const names=[...coverageNames,...watched.draft]
      receive({kind:'apps',appNames:names,saved:true})}""")
    assert page.locator('[data-app="3"] b').inner_text()=='chrome'
    page.evaluate('feedApps(watched.names)')
    assert page.locator('#appFilter option').count()==11
    page.select_option('#appFilter','4')
    assert page.locator('[data-app] b').all_inner_texts()==['Code','Code']
    page.evaluate("receive({...switchData,kind:'switchStatus',advanced:true});act('proxy:tab:3')")
    assert page.locator('[data-compare]').count()==3
    page.evaluate("act('proxy:tab:0')")
    assert page.locator('[data-usage]').count()==3
    page.evaluate("act('page2');act('cover:tab:2')")
    assert page.locator('[data-path]').count()==10
    click('hide')
    assert '自定义应用 7' in page.inner_text('main') and 'Telegram' not in page.inner_html('main')
    click('cover:tab:1')
    assert page.locator('[data-volume]').count()==10 and '自定义应用 7' in page.inner_text('main')
    assert page.evaluate("""()=>[buildDiagnostic().base,buildDiagnostic().detail,inspectLocal().report,
        currentTrial().sample,currentTrial().wire,watch.history,watch.events,proxyView.history,gatewaySample,observation,log]
        .every(o=>!/(Telegram|msedge|chrome|appNames|"Code")/.test(JSON.stringify(o)))""")
    click('hide')
    click('apps:open')
    page.evaluate("act('hide');scanSlots()")
    assert page.evaluate("!watched.scan&&!watched.draft.length&&!$('modal').innerHTML")
    print('PASS 3/6/10 slots, Top 12, manual entry, removal, filter after reorder, masked DOM, 11 anonymous projections')


def compact_layout(page, scale):
    prepare(page)
    def dispatch(mode):
        page.evaluate("v=>receive({kind:'windowMode',compact:v,compactDefault:v,saved:true})",mode)
    def last():
        return page.evaluate("messages.at(-1)")
    def route(name):
        return page.get_by_role('button',name=name,exact=True)
    def check_exit(index):
        status=page.locator('.quickStatus')
        before=page.evaluate("messages.filter(m=>m==='switch|locate').length")
        route('查出口').click()
        assert last()=='switch|locate'
        page.evaluate("receive({kind:'exitBusy',busy:true});act('sw:locate')")
        assert route('查询中…').is_disabled() and page.evaluate("messages.filter(m=>m==='switch|locate').length")==before+1
        page.evaluate("""()=>{window.exits=()=>({kind:'switchExits',revision:2,
          domestic:{location:'浙江 杭州',address:'192.0.2.86',ms:180},international:{location:'JP · Tokyo',address:'192.0.2.122',ms:420}})
          receive(exits());receive({kind:'exitBusy',busy:false})}""")
        assert ('日本 · 东京' if index else '浙江 杭州') in status.inner_text()
        assert ('420 ms' if index else '180 ms') in status.inner_text()
        def fits():
            assert status.evaluate("""s=>s.scrollWidth<=s.clientWidth&&s.scrollHeight<=s.clientHeight&&s.getBoundingClientRect().bottom<=216&&
              document.documentElement.scrollWidth===380&&document.documentElement.scrollHeight===216&&getComputedStyle(s).whiteSpace==='nowrap'""")
        fits()
        page.mouse.move(1,1)
        page.wait_for_timeout(150)
        page.screenshot(path='work/compact-'+['direct','split'][index]+'-exit-'+str(int(scale*100))+'.png')
        page.evaluate("hide=true;draw()")
        assert '192.0.2.' not in status.inner_html() and ('日本 · 东京' if index else '浙江 杭州') in status.inner_text()
        page.evaluate("""()=>{hide=false;const v={address:'192.0.2.86',ms:20500,location:'W'.repeat(64)}
            receive({kind:'switchExits',revision:2,domestic:v,international:v})}""")
        fits()
        page.evaluate("receive({kind:'switchExits',revision:2,domestic:{address:'192.0.2.86'},international:{address:'192.0.2.86'}})")
        assert ('已取得国际出口' if index else '已取得直连出口') in status.inner_text()
        page.evaluate("receive({kind:'switchExits',revision:2,domestic:{failure:'超时'},international:{failure:'超时'}})")
        assert ('国际出口查询失败' if index else '直连出口查询失败') in status.inner_text()
        page.evaluate("receive(exits())")
        print('PASS compact exit',index,scale,'single click, busy, location, latency, long label, fallback, failure and masking')
    def check(index):
        assert page.locator('body.compact').count()==1
        assert page.locator('#win button:visible').count()==3
        assert page.locator('button:visible').count()==6
        assert page.locator('main button:visible').count()==3 and page.locator('.quickRoute').count()==2
        assert page.locator('.quickRoute[aria-pressed=true] small').inner_text()=='当前'
        assert page.locator('.quickRoute').nth(index).is_disabled()
        assert page.locator('.quickRoute').nth(1-index).is_enabled()
        assert page.locator('.quickRoute').nth(index).evaluate("b=>getComputedStyle(b).borderColor")==['rgb(56, 157, 132)','rgb(198, 140, 67)'][index]
        assert page.evaluate('''()=>innerWidth===380 && innerHeight===216 &&
          [document.documentElement,document.body,...document.querySelectorAll('main,#titlebar,main *,#win,.brand,#win button')]
           .filter(n=>n.clientWidth).every(n=>n.scrollWidth<=n.clientWidth && n.scrollHeight<=n.clientHeight &&
            n.getBoundingClientRect().right<=innerWidth && n.getBoundingClientRect().bottom<=innerHeight)''')
        assert page.locator('#foot:visible,#rail:visible,#toast:visible,.panel:visible,dialog:visible').count()==0
        page.mouse.move(2,2)
        page.wait_for_timeout(180)
        page.screenshot(path='work/compact-'+['direct','split'][index]+'-'+str(int(scale*100))+'.png')
    page.evaluate("act('compact');receive({kind:'windowMode',compact:true})")
    assert not page.evaluate("compact || messages.includes('compact|1')")
    page.evaluate('''()=>{window.actual={...conf,canSwitch:true,hasProfiles:true}
        receive(actual);receive({kind:'switchStatus',compactDefault:false,autoKeep:true,rows:[]})
        act('compact')}''')
    assert last()=='compact|1'
    dispatch(True)
    check(0)
    check_exit(0)
    page.evaluate("modeWarning='测试状态';draw();act('sw:locate')")
    assert page.locator('.quickMeasure').count()==0 and '测试状态' in page.locator('.quickReading').inner_text()
    page.evaluate("modeWarning='';draw()")
    page.locator('.brand').dispatch_event('mousedown',{'button':0})
    assert last()=='drag'
    route('小主机分流').click()
    assert last()=='switch|split'
    page.evaluate("receive({kind:'switchBusy'});act('sw:direct')")
    assert page.locator('.quickRoute:disabled').count()==2 and '切换中' in page.locator('.quickStatus').inner_text()
    assert last()=='switch|split'
    page.evaluate("act('sw:locate')")
    assert last()=='switch|split' and page.locator('.quickMeasure').count()==0
    page.evaluate('''()=>{window.splitConfig={...actual,state:{...actual.state,dns:actual.plans[1].dns,active:[actual.plans[1]]}}
         receive(splitConfig);receive({kind:'switchResult',ok:true,text:'配置已保留'})}''')
    assert page.locator('.quickReading').inner_text()=='配置已保留'
    page.evaluate('receive(splitConfig)')
    check(1)
    check_exit(1)
    page.evaluate(Path('console/proxy-fixture.js').read_text(encoding='utf-8-sig'))
    page.evaluate("""()=>{receive({...splitConfig,canQuickGateway:true})
        window.testNode=()=>receive({kind:'gateway',revision:2,labels:serviceLabels,
          result:{...sampleProxy('service'),status:'ok',skipped:0,size:12,counts:[10,0,0,0,0,0,0,0,0,0],stats:[1,0,28,4,38,41],states:['运行中']}})
        testNode();receive(exits())}""")
    status=page.locator('.quickStatus')
    for masked in (False,True):
        page.evaluate("v=>{hide=v;draw()}",masked)
        assert ('节点 01' if masked else 'JP-Node-A') in status.inner_text() and '46 ms' in status.inner_text()
        assert not masked or 'JP-Node' not in page.locator('main').inner_html()
        assert page.locator('.quickRoute').count()==2 and page.locator('.quickStatus .dot.teal').count()==1
        assert page.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,main *')]
            .filter(n=>n.clientWidth).every(n=>n.scrollWidth<=n.clientWidth+1&&n.scrollHeight<=n.clientHeight+1&&n.getBoundingClientRect().bottom<=216)""")
        page.mouse.move(1,1)
        page.screenshot(path='work/compact-'+('masked-' if masked else 'split-node-')+str(int(scale*100))+'.png')
    route('测节点').click()
    assert last()=='gateway|quick' and '联查中' in status.inner_text()
    page.evaluate("act('gateway');testNode();hide=false;nodeLabels.set('n1','W'.repeat(48));draw()")
    assert status.evaluate("s=>s.scrollWidth<=s.clientWidth&&getComputedStyle(s.querySelector('.quickName')).textOverflow==='ellipsis'")
    page.evaluate("proxyView.current.at-=301000;draw()")
    assert '日本 · 东京' in status.inner_text() and 'JP-Node' not in status.inner_text()
    page.evaluate("receive({...splitConfig,canQuickGateway:true,snapshot:'pending'});testNode()")
    assert '快照待核对' in status.inner_text() and page.locator('.quickMeasure').count()==0
    page.evaluate("receive(splitConfig)")
    route('主路由直连').click()
    assert last()=='switch|direct'
    page.evaluate("receive({kind:'switchBusy'});receive(actual);receive({kind:'switchResult',ok:false,text:'已撤销'})")
    assert page.locator('.quickRoute.direct').is_disabled()
    for payload,hint,expected in [
        ("snapshot:'pending'",'快照待核对',"page===5 && !modalKind"),
        ("state:null",'网卡不可用',"page===0 && !modalKind"),
        ("hasProfiles:false",'尚未保存方案',"page===0 && modalKind==='edit'")]:
        page.evaluate("receive({...actual,"+payload+"})")
        assert page.locator('.quickRoute:disabled').count()==2
        assert hint in page.locator('.quickStatus').inner_text()
        page.locator('.quickAlert').click()
        assert last()=='compact|0'
        page.set_viewport_size({'width':1280,'height':800})
        dispatch(False)
        assert page.evaluate("!compact && "+expected)
        page.evaluate("if(modalKind)close();receive(actual)")
        page.set_viewport_size({'width':380,'height':216})
        dispatch(True)
    route('展开完整面板').click()
    assert last()=='compact|0'
    # Load the remembered mode before the first script runs, as the host does.
    initial=Path('work/compact-initial.html')
    initial.write_text(Path('work/console.html').read_text(encoding='utf8').replace('<body>','<body class="compact">'),encoding='utf8')
    page.goto(initial.resolve().as_uri())
    assert page.evaluate("compact && messages.join()==='ready' && loading && !document.querySelector('.panel')")
    assert page.locator('.quickRoute:disabled').count()==2
    page.close()

with sync_playwright() as pw:
    browser = pw.chromium.launch(channel='msedge', headless=True)
    slots=browser.new_page(viewport={'width':1440,'height':900}, offline=True)
    app_slots(slots)
    slots.close()
    for width, height in [(800,560),(1024,640),(1280,800),(1440,900)]:
        page = browser.new_page(viewport={'width':width,'height':height}, offline=True)
        prepare(page)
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
        def all_pages():
            assert page.locator('#rail .nav').count()==13
            page.evaluate("act('page12')")
            assert page.locator('.proxyToolbar .seg button').count()==5 and action('page10').count()==2
            page.evaluate("act('page0')")
        all_pages()
        assert action('sw:split').count()==0 and not page.evaluate("messages.some(m=>m.startsWith('switch|'))")
        assert action('preview1').count()==1 and action('risk:open').count()>=1
        page.evaluate("act('page5')")
        assert action('drill').count()==1 and action('drillReport').count()==1
        page.evaluate("""()=>{act('page0');receive({...conf,canSwitch:true,hasProfiles:true,reference:['unset','unset','unset']})
          window.daily={kind:'switchStatus',advanced:false,quietPath:true,autoKeep:true,autoExit:false,startup:false,rows:[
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
        page.evaluate("""()=>{const keep=samples;receive({...conf,canSwitch:true,canQuickGateway:true,hasProfiles:true,state:{...conf.state,active:[{gateway:conf.plans[1].gateway,metric:1}],dns:conf.plans[1].dns}})
          receive({kind:'meter',revision:2,samples:keep})
          receive({kind:'gateway',revision:2,labels:serviceLabels,result:{...sampleProxy('service'),status:'ok',
             skipped:0,size:12,counts:[10,0,0,0,0,0,0,0,0,0],stats:[1,0,28,4,38,41],states:['运行中']}})}""")
        action('sw:locate').click()
        assert page.evaluate("messages.at(-1)==='switch|locate'")
        page.evaluate("receive({kind:'exitBusy',busy:true});receive({kind:'switchExits',revision:1,...sampleExits()})")
        assert action('sw:locate').is_disabled() and page.evaluate("!exitPair")
        page.evaluate("receive({kind:'switchExits',revision:2,...sampleExits()});receive({kind:'exitBusy',busy:false})")
        panel=page.locator('.onlinePanel')
        assert all(x in panel.inner_text() for x in ['192.0.2.86','192.0.2.122','已分流 · 国内外双出口','PROXY','AUTO','JP-Node-A','46 ms','JP-Node-B','8 条','3 条']),panel.inner_text()
        assert action('compact').is_visible()
        assert page.evaluate("document.querySelector('#environment').getBoundingClientRect().right<=document.querySelector('#win').getBoundingClientRect().left")
        assert '100 优' in panel.inner_text() and action('gatewayQuick').inner_text().strip()=='一键联查'
        assert page.locator('#rail nav .nav span').all_text_contents()[:6]==['总览与切换','代理线路','实时流量','健康中心','运维日志','设备拓扑']
        assert action('page9').count()==action('page10').count()==0 and page.locator('#rail .nav').count()==11
        assert '1.0.1' in page.locator('.version').first.inner_text()
        shot('101-overview-split')
        assert page.evaluate("document.querySelector('.exitBox .tag.teal')!==null")
        assert all(t in panel.inner_text() for t in ['日本 · 东京','ipwho.is · 420 ms','myip4.ipip.net · 180 ms','第三方 IP 库'])
        assert page.evaluate("exitPair[1].location==='Japan · Tokyo' && localizeLocation('Test Region')==='Test Region'")
        expected={'CN':'中国','China':'中国','Hong Kong':'中国香港','HK':'中国香港','Taiwan':'中国台湾','TW':'中国台湾',
          'Macau':'中国澳门','Macao':'中国澳门','MO':'中国澳门','JP':'日本','Japan':'日本','Singapore':'新加坡','SG':'新加坡',
          'US':'美国','United States':'美国','South Korea':'韩国','KR':'韩国','GB':'英国','UK':'英国','United Kingdom':'英国',
          'DE':'德国','Germany':'德国','NL':'荷兰','Netherlands':'荷兰','FR':'法国','France':'法国','CA':'加拿大','Canada':'加拿大',
          'AU':'澳大利亚','Australia':'澳大利亚','Tokyo':'东京','Osaka':'大阪','Seoul':'首尔','Taipei':'台北','Los Angeles':'洛杉矶',
          'San Jose':'圣何塞','Seattle':'西雅图','New York':'纽约','Frankfurt':'法兰克福','London':'伦敦','Amsterdam':'阿姆斯特丹'}
        assert page.evaluate("m=>Object.entries(m).every(([k,v])=>localizeLocation(k)===v)",expected)
        page.evaluate("""()=>{const a=sampleExits().domestic
          receive({kind:'switchExits',revision:2,domestic:a,international:{...a,location:'CN · Shanghai',host:'ipwho.is',ms:420}})}""")
        assert '未分流 · 国际源走直连' in panel.locator('.exitBox .tag.amber').inner_text()
        shot('101-overview-same')
        page.evaluate("""()=>{const b=sampleExits().international
          receive({kind:'switchExits',revision:2,domestic:b,international:b})}""")
        assert '全局代理 · 国内源亦经代理' in panel.locator('.exitBox .tag.amber').inner_text()
        assert page.evaluate("""()=>{const a=sampleExits().domestic,b=sampleExits().international
          return exitVerdict(a,a,0).includes('直连一致')&&exitVerdict(a,a,-1).includes('双出口一致')&&
            exitVerdict(a,{...b,address:a.address},1).includes('双出口一致')&&
            ['香港','中国澳门','台湾','HK','MO','TW'].every(s=>exitRegion(s)==='away')}""")
        page.evaluate("""()=>{const x={address:'192.0.2.86',host:'api4.ipify.org',ms:808}
          receive({kind:'switchExits',revision:2,domestic:x,international:x})}""")
        assert '双出口一致' in panel.inner_text() and '已取得公网 IP（定位源暂不可用）' in panel.inner_text()
        assert '地区未知' not in panel.inner_text() and '运营商未知' not in panel.inner_text()
        page.evaluate("receive({kind:'switchExits',revision:2,domestic:sampleExits().domestic,international:{failure:'HTTP 403'}})")
        assert '单侧失败' in panel.inner_text() and 'HTTP 403' in panel.inner_text()
        page.evaluate("receive({kind:'switchExits',revision:2,domestic:{failure:'超时'},international:{failure:'TLS 失败'}})")
        assert '查询失败' in panel.locator('.exitBox .tag.red').inner_text() and '运营商未知' not in panel.inner_text()
        assert 'TLS 失败' in panel.inner_text() and '超时' in panel.inner_text()
        page.evaluate("receive({kind:'switchExits',revision:2,...sampleExits()})")
        if width==1440:print('PASS',len(expected),'localized names, all route verdicts, conflict, IP-only, single and dual failure')
        shot('100-overview')
        shot('overview')
        action('hide').click()
        assert all(x in panel.inner_text() for x in ['日本 · 东京','示例宽带','中国 · 上海','Example Transit','策略组 01','节点 02'])
        assert all(x not in page.locator('#main').inner_html() for x in ['192.0.2.86','192.0.2.122','JP-Node-','PROXY','AUTO'])
        assert action('gateway').is_disabled() and action('gatewayQuick').is_enabled()
        shot('masked')
        page.evaluate("act('page12')")
        assert 'JP-Node' not in page.locator('#main').inner_html() and '节点 01' in page.locator('#main').inner_text()
        action('hide').click()
        assert 'JP-Node-B' in page.locator('.serviceLoads').inner_text()
        assert page.locator('.proxyToolbar .seg button').all_text_contents()==['策略组','节点延迟','分流记录']
        assert action('page10').count()==0
        shot('100-proxy')
        shot('proxy')
        page.evaluate("""()=>{for(const ms of [48,45,51]){
          const result=structuredClone(gatewaySample)
          result.proxy.nodes[0].delay=ms
          receive({kind:'gateway',revision:2,labels:serviceLabels,result})
        }}""")
        assert page.locator('.proxyMember .lineTrend').count()>0
        action('proxy:tab:1').click()
        action('proxy:healthSort').click()
        assert '46 → 48 → 45 → 51 ms' in page.locator('.proxyNodeList').inner_text()
        assert page.locator('.proxyNodeList .lineBadge').first.inner_text()=='100 优'
        shot('proxy-health')
        action('proxy:sort').click()
        assert page.locator('[data-node]').first.get_attribute('data-node')=='n6'
        page.evaluate("""()=>{act('page4');act('gatewayQuick')}""")
        assert page.evaluate("messages.at(-1)==='gateway|quick'")
        page.evaluate("receive({kind:'gateway',revision:2,fallback:true,error:'请手动联查'})")
        assert page.evaluate("messages.at(-1)==='gateway' && !canQuickGateway")
        page.evaluate("""()=>{act('page0');const result={...sampleProxy('service'),status:'ok',
            skipped:0,size:12,counts:[10,0,0,0,0,0,0,0,0,0],stats:[1,0,28,4,38,41],states:['运行中']}
          result.proxy.nodes[0].alive=false
          receive({kind:'gateway',revision:2,labels:serviceLabels,result})}""")
        assert '0 异常' in panel.inner_text() and page.evaluate("messages.at(-1)==='gateway'")
        panel.get_by_text('切回主路由直连').click()
        assert page.evaluate("messages.at(-1)==='switch|direct'")
        page.evaluate("""()=>{act('page0');const a=sampleExits().domestic
          receive({kind:'switchExits',revision:2,domestic:a,international:a})}""")
        assert '未分流 · 国际源走直连' in panel.inner_text()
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
        assert page.evaluate("page===0")
        page.evaluate("act('page11')")
        assert action('insight:open').count()==0
        page.evaluate("act('page6')")
        action('sw:advanced').click()
        assert page.evaluate("messages.at(-1)==='switch|advanced1'")
        page.evaluate("receive({...daily,advanced:true})")
        assert action('sw:advanced').get_attribute('aria-checked')=='true'
        action('sw:advanced').click()
        assert page.evaluate("messages.at(-1)==='switch|advanced0'")
        page.evaluate("receive(daily)")
        for dest in [9,10]:
            page.evaluate("dest=>{receive({...daily,advanced:true});act('page'+dest)}",dest)
            assert page.evaluate('page')==dest
            page.evaluate('receive(daily)')
            assert page.evaluate('page===0') and page.locator('.routes').is_visible()
        for tab in [3,4]:
            page.evaluate("tab=>{receive({...daily,advanced:true});act('page12');act('proxy:tab:'+tab)}",tab)
            assert page.locator('.proxyToolbar .seg button').count()==5 and action('page10').count()==2
            assert page.evaluate('proxyView.tab')==tab
            page.evaluate("receive(daily);act('proxy:tab:4')")
            assert page.evaluate('page===12 && proxyView.tab===0') and action('proxy:tab:0').is_visible()
        page.evaluate("receive({...daily,advanced:null});act('page6')")
        assert action('sw:advanced').is_disabled() and '已保留原文件' in page.locator('#main').inner_text()
        page.evaluate("receive({...daily,advanced:true});act('page9')")
        assert page.evaluate('page===9')
        page.evaluate("receive(daily)")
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
        page.evaluate("receive({...daily,compactDefault:false});receive({kind:'preferences',initial:true,locked:false,value:'0|1|60'})")
        assert action('tray').get_attribute('aria-checked')=='true'
        assert action('pref:undo').is_disabled() and action('pref:save').is_disabled()
        action('tray').click()
        assert page.evaluate("messages.at(-1)==='tray0'")
        page.evaluate("receive({kind:'tray',enabled:false})")
        action('pref:save').click()
        assert page.evaluate("messages.at(-1)==='prefs|0|0|60'")
        page.evaluate("receive({kind:'preferences',initial:true,locked:false,value:'0|0|60'})")
        assert action('pref:undo').is_enabled() and action('pref:save').is_disabled()
        action('pref:undo').click()
        assert page.evaluate("messages.at(-1)==='tray1'")
        page.evaluate("receive({kind:'tray',enabled:true})")
        action('pref:save').click()
        assert page.evaluate("messages.at(-1)==='prefs|0|1|60'")
        page.evaluate("receive({kind:'preferences',initial:false,locked:false,value:'0|1|60'})")
        assert action('tray').get_attribute('aria-checked')=='true'
        assert action('pref:undo').is_disabled() and action('pref:save').is_disabled()
        action('sw:compact').click()
        assert page.evaluate("messages.at(-1)==='switch|compact1' && !compact")
        assert action('sw:advanced').get_attribute('aria-checked')=='false'
        assert not page.evaluate("messages.some(m=>['checkLatest','openLatest','configBackup','configRestore'].includes(m))")
        for key,cmd in [('backup','configBackup'),('restore','configRestore')]:
            action('pref:'+key).click()
            assert page.evaluate('messages.at(-1)')==cmd
        action('pref:latest').click()
        assert action('pref:latest').is_disabled() and page.evaluate("messages.at(-1)==='checkLatest'")
        page.evaluate("act('pref:latest');receive({kind:'latest',newer:false,tag:'v1.0.1'})")
        assert page.evaluate("messages.filter(m=>m==='checkLatest').length===1")
        assert '当前已是最新版本 1.0.1' in page.locator('.latestNotice').inner_text()
        assert action('pref:openLatest').count()==0
        page.evaluate("$('main').scrollTop=0")
        shot('100-settings-full')
        action('pref:latest').click()
        page.evaluate("receive({kind:'latest',newer:true,tag:'v1.0.2',date:'2026-12-20'})")
        assert '发现新版本 v1.0.2（发布于 2026-12-20）' in page.locator('.latestNotice').inner_text()
        assert '校验本地包' in page.locator('.prefGrid').inner_text()
        page.evaluate("$('main').scrollTop=0")
        shot('100-update-new')
        action('pref:openLatest').click()
        assert page.evaluate("messages.at(-1)==='openLatest'")
        action('pref:latest').click()
        page.evaluate("receive({kind:'latest',error:'暂时无法核对 GitHub 版本，本机功能不受影响。'})")
        assert action('pref:openLatest').count()==0 and '无法核对' in page.locator('.latestNotice').inner_text()
        page.evaluate("pref.latest=null;draw(true)")
        shot('100-settings')
        shot('settings')
        assert '一体化压缩包' in page.locator('body').inner_text() and 'Setup.ps1' not in page.locator('body').inner_text()
        for key, expected in [('keep','keep0'),('exit','exit1'),('startup','startup1'),('quiet','quiet0')]:
            action('sw:'+key).click()
            assert page.evaluate('messages.at(-1)')=='switch|'+expected
        action('pref:check').click()
        assert 'Sinan-Switch-' in page.locator('body').inner_text()
        page.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        page.evaluate("act('sw:split');act('sw:restore');act('page6')")
        page.evaluate("act('compact');receive({kind:'windowMode',canSwitch:true,compact:true})")
        assert not page.evaluate("compact || messages.includes('compact|1')")
        assert page.evaluate("!tray && prefsWire()==='0|0|60' && restoreWire()==='0|0|60'")
        assert page.locator('[data-act^="sw:"]').count()==0
        for actionName in ['backup','restore','latest','openLatest']:
            action('pref:'+actionName).click()
        assert '模拟' in page.locator('.latestNotice').inner_text()
        assert not page.evaluate("messages.some(m=>['checkLatest','openLatest','configBackup','configRestore'].includes(m))")
        all_pages()
        page.evaluate("act('page5')")
        assert action('drill').count()==1 and action('drillReport').count()==1
        assert not page.evaluate("messages.some(m=>m.startsWith('switch|'))")
        page.close()
    print('PASS config backup and restore buttons, explicit update only, single request, latest/new/error, demo isolation')
    print('PASS daily nav, 6 network destinations, 3/5 tabs, both redirects, corrupt flag, full readonly/demo on 4 layouts')
    print('PASS tray toggle, save, restore default and demo isolation on 4 layouts')
    for scale in [1,1.25]:
        page=browser.new_page(viewport={'width':380,'height':216},device_scale_factor=scale,offline=True)
        compact_layout(page,scale)
        print('PASS compact',scale,'DPI layout, no overflow, two routes, busy, feedback, 3 issue destinations, drag and expand')
    browser.close()
assert not errors, errors
print('PASS 4 offline layouts, quiet and strict checks, adapter, DNS, monitor, no full drills, proxy review, direct/split, pending, restore, history, preferences, busy feedback and demo isolation')
