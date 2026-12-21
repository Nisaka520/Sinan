"""Offline proxy dashboard, no host, controller, or browser networking."""
from pathlib import Path
from playwright.sync_api import sync_playwright

errors=[]
def click(action):
    root='dialog[open] ' if t.locator('dialog[open]').count() else ''
    t.locator(root+'[data-act="'+action+'"]:visible').first.click(timeout=3500)

def check(label):
    assert not errors,errors
    oversize=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
      'main,.wrap,.panel,.heading,.proxyGroup,.groupUsage,.groupUsageRows,[data-usage],.proxyMember,.proxyIdentity,.proxyRecord,.proxyDiff,.proxyNode,.proxyToolbar,.proxySummary,.proxyDelay,.proxyKey,.nav,dialog[open],.lineReviewCard')]
      .filter(e=>e.clientWidth&&e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not oversize,(label,w,h,oversize)
    assert t.evaluate("$('rail').scrollHeight<=$('rail').clientHeight+2"),(label,w,h,t.evaluate("[$('rail').scrollHeight,$('rail').clientHeight]"))
    if w==1280:t.screenshot(path='work/proxy-'+label+'.png')

with sync_playwright() as pw:
    b=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=b.new_page(offline=True,viewport={'width':w,'height':h},device_scale_factor=dpr)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page12')
        check('empty')
        assert '首份' in t.inner_text('.proxyBlank')
        click('hide')
        assert t.is_disabled('[data-act=gateway]')
        click('hide')
        click('gateway')
        assert t.locator('.proxyGroup').count()==4
        assert t.locator('[data-member=n2]').get_attribute('data-level')=='blocked'
        click('lineReview:g1:n2')
        assert t.is_disabled('[data-act="lineReview:start"]')
        click('lineReview:policy')
        click('policy:plan')
        click('policy:apply')
        click('page12')
        assert t.locator('[data-member=n2]').get_attribute('data-level')=='review'
        assert t.locator('[data-member=n3]').get_attribute('data-level')=='review'
        assert t.locator('[data-member=n4]').get_attribute('data-level')=='blocked'
        assert t.locator('[data-member=n5]').get_attribute('data-level')=='blocked'
        assert t.locator('[data-member=n1] button').count()==0
        assert '本组关联 · 5 条 TCP' in t.inner_text('.groupUsage')
        assert '代理 4' in t.inner_text('[data-usage="0"]') and '未见本组记录' in t.inner_text('[data-usage="1"]')
        check('groups')
        click('lineReview:g1:n5')
        assert '直连或放行' in t.inner_text('dialog')
        check('review')
        t.keyboard.press('Escape')
        click('proxy:group:g3')
        assert '节点 06' in t.inner_text('.proxyFlow')
        assert '本组关联 · 4 条 TCP' in t.inner_text('.groupUsage')
        click('lineReview:g3:n8')
        assert '拒绝出口' in t.inner_text('dialog') and '手动选择型' in t.inner_text('dialog')
        t.keyboard.press('Escape')
        click('proxy:tab:1')
        assert t.locator('[data-node]').count()==9
        assert '72 ms' in t.inner_text('.proxyStats') and '4 项' in t.inner_text('.proxyStats')
        check('nodes')
        click('proxy:filter:2')
        assert t.locator('[data-node]').count()==1
        click('proxy:filter:1')
        click('proxy:sort')
        assert t.locator('[data-node]').first.get_attribute('data-node')=='n6'
        click('proxy:filter:3')
        assert t.locator('.proxyNodeList .proxyDelay').count()==0
        click('page10')
        click('rule:undo')
        click('page11')
        click('watch:gateway')
        click('watch:incident')
        click('page12')
        assert t.is_disabled('[data-act=gateway]')
        click('proxy:tab:2')
        assert t.locator('[data-app]').count()==9
        assert '直连 2' in t.inner_text('.proxyRecordList')
        check('apps')
        click('proxy:app:2')
        assert t.locator('[data-app]').count()==3 and t.locator('[data-app="0"]').count()==0
        click('proxy:tab:3')
        assert '已关联当前网关' in t.inner_text('.proxyCompare') and '存在偏差' in t.inner_text('[data-compare="0"]')
        saved=t.evaluate('profilesWire()')
        t.select_option('#proxyDraft','2')
        assert '样本相符' in t.inner_text('[data-compare="0"]') and '存在偏差' in t.inner_text('[data-compare="1"]')
        assert saved==t.evaluate('profilesWire()')
        assert '策略组 02 × 1' in t.inner_text('[data-compare="0"]')
        check('compare')
        click('hide')
        assert '云端协作' not in t.inner_html('.proxyCompare')
        click('hide')
        assert t.evaluate("""()=>{
            const s=proxyView.current,a=s.apps[0]
            return proxyDraftMatch(a,'PROXY',{...s,skipped:1})[0]==='覆盖不完整'&&
              proxyDraftMatch(a,'PROXY',{...s,at:Date.now()-301000})[0]==='快照已过期'&&
              proxyDraftMatch({...a,proxy:0,unknown:5},'PROXY',s)[0]==='出口待核实'&&
              proxyDraftMatch({...a,proxy:0,reject:5},'REJECT',s)[0]==='样本相符'
        }""")
        click('proxy:show:g4')
        assert '直连 2' in t.inner_text('[data-usage="1"]')
        assert t.locator('.groupSignal').count()==1 and '直连 2' in t.inner_text('.proxyGroup[aria-pressed=true]')
        check('incident')
        click('lineReview:g4:n5')
        assert '直连 2' in t.inner_text('dialog [data-usage="1"]')
        t.keyboard.press('Escape')
        click('proxy:group:g1')
        assert '直连' not in t.inner_text('.groupUsage')
        click('lineReview:g1:n2')
        assert '直连' not in t.inner_text('dialog .groupUsage') and '直连 2' in t.inner_text('dialog [data-core="1"]')
        assert '相关域名样本直连' in t.inner_text('dialog')
        t.evaluate("act('watch:recover')")
        assert t.evaluate("!modalKind && proxyView.history.length===4 && !gatewaySample.counts[9]")
        assert not t.locator('.groupSignal').count()
        click('proxy:group:g4')
        assert '代理 1' in t.inner_text('[data-usage="1"]') and '直连' not in t.inner_text('.groupUsage')
        click('proxy:group:g1')
        assert t.locator('[data-member=n2]').get_attribute('data-level')=='review'
        click('lineReview:g1:n2')
        assert '未核实网关关联' in t.inner_text('dialog')
        t.keyboard.press('Escape')
        click('proxy:tab:3')
        t.select_option('#proxyDraft','0')
        click('proxy:tab:0')
        click('lineReview:g1:n2')
        click('lineReview:policy')
        click('policy:plan')
        click('policy:apply')
        click('page12')
        assert t.locator('[data-member=n2]').get_attribute('data-level')=='ok'
        if w==1280:
            t.evaluate("""()=>{
              const s={...gatewaySample,at:Date.now()-299700}
              proxyUpdate(s);draw();act('lineReview:g1:n2')
            }""")
            t.get_by_text('快照已过期',exact=True).wait_for(timeout=2500)
            assert t.evaluate("!modalKind && proxyStale()")
        else:t.evaluate("proxyView.current.at-=301000;draw()")
        assert '过期' in t.inner_text('.groupUsage') and not t.locator('[data-usage]').count()
        click('lineReview:g1:n2')
        assert '已过期' in t.inner_text('dialog')
        click('lineReview:health')
        click('watch:break')
        click('page12')
        assert t.evaluate('!proxyView.current && proxyView.history.length===%d'%(5 if w==1280 else 4))
        assert not t.locator('.proxyMember').count()
        click('proxy:tab:3')
        assert '无样本' in t.inner_text('[data-compare="0"]')
        click('proxy:tab:0')
        click('gateway')
        click('lineReview:g1:n2')
        t.evaluate("""()=>watchMessage({kind:'watch',source:'local',revision,stage:'started',when:Date.now(),interval:60,
          sample:null,finding:{level:'bad',code:'drift',title:'接口变化'}})""")
        assert t.evaluate('!modalKind && !proxyView.current && !gatewaySample')
        t.evaluate("""()=>{for(let i=0;i<65;i++)proxyUpdate({at:Date.now(),...window.sampleProxy('once')})}""")
        assert t.evaluate("proxyView.history.length===60 && proxyView.history.every(x=>!x.proxy&&!x.nodes&&x.apps.every(a=>!('groupRoutes' in a)))")
        click('proxy:tab:2')
        check('many')
        t.evaluate("act('refresh')")
        assert t.evaluate('!proxyView.current && !proxyView.history.length')
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        t.wait_for_function('!loading')
        t.evaluate("""()=>{
          const s={...sampleProxy('service'),at:Date.now(),status:'ok',skipped:0,counts:[10,0,0,0,0,0,0,0,0,0],stats:[1,0,28,4,38,41],states:['运行中']}
          gatewaySample=s;proxyUpdate(s,false,serviceLabels.map((x,i)=>i<4?"Group-Sample-A&B"+i:i===5?"JP-Node-O'Brien & B":x))
        }""")
        assert t.evaluate("serviceRoute(gatewaySample.proxy).ids.join('/')==='g1/g2/n1' && proxyAlias('n1')==='JP-Node-A'")
        assert t.evaluate("""()=>{act('page12')
          const b=document.querySelector('[data-act="lineReview:g1:n2"]')
          return b.title==="预检 JP-Node-O'Brien & B" && document.querySelector('.proxyGroup').innerText.includes('Group-Sample-A&B0')
            && document.querySelector('.proxyMemberList').innerText.includes("JP-Node-O'Brien & B")}""")
        click('lineReview:g1:n2')
        assert "JP-Node-O'Brien & B" in t.inner_text('dialog') and 'Group-Sample-A&B0' in t.inner_text('dialog')
        click('dismiss')
        t.evaluate("act('hide')")
        assert 'JP-Node' not in t.inner_html('#main') and 'Group-Sample' not in t.inner_html('#main')
        t.evaluate("act('hide')")
        for payload in ['buildDiagnostic().base','buildDiagnostic().detail','inspectLocal().report','currentTrial().sample','currentTrial().wire','proxyView.history','gatewaySample','log','watch.events||[]']:
            wire=t.evaluate('JSON.stringify('+payload+')')
            assert wire and all(key not in wire for key in ['JP-Node','Group-Sample-','"label"','"lineSeries"','"lineSamples"','"lineHealth"','"times":[46','"score":100,"label"']),payload
        assert t.evaluate("""()=>{const d=gatewaySample.proxy;d.groups[1].now='n2'
            if(serviceRoute(d).node.id!=='n2'||d.nodes[0].active!==8||d.nodes[1].active!==3)return false
            d.groups[1].now='g1';d.groups[1].members.push('g1')
            return serviceRoute(d,d.groups[0]).reason==='循环'}""")
        assert t.evaluate("""()=>{proxyUpdate(gatewaySample,false,serviceLabels.map(()=>'<b>'))
            return !nodeLabels.size && proxyAlias('n1')==='节点 01'}""")
        assert not errors,errors
        t.close()
    b.close()
print('PASS proxy panel, 6 viewports, filters, per-app evidence, preflight, stale reads, failed polls and history bounds')
