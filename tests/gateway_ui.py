"""All browser fixtures run offline. No SSH or controller client in this document."""
from pathlib import Path
from playwright.sync_api import sync_playwright


def click(name):
    t.locator('[data-act="'+name+'"]:visible').first.click(timeout=3500)


def check(label):
    assert not errors,errors
    wide=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll(
      'main,.panel,.panelHead,.kv,.gwSource,.gwOutcome,.gwLegend,.gwMetrics,.obsSummary,.obsCards,.gwGrid,.gwEmpty')]
      .filter(e=>e.clientWidth && e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not wide,(label,w,h,wide)
    if w==1280:t.screenshot(path='work/gateway-'+label+'.png')


errors=[]
with sync_playwright() as pw:
    browser=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(viewport=dict(width=w,height=h),device_scale_factor=dpr,offline=True)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        click('page4')
        check('empty')
        click('gateway')
        assert '仍有连接待核实' in t.inner_text('#gatewayAudit')
        assert t.locator('.gwLegend span').count()==5
        assert '38%' in t.inner_text('.gwHealth') and '运行中' in t.inner_text('.gwServices')
        check('panel')
        click('hide')
        assert t.is_disabled('[data-act=gateway]') and t.is_disabled('[data-act=ssh]')
        assert '192.0.2.' not in t.inner_text('main')
        click('hide')
        t.evaluate("gatewaySample.counts=[10,1,1,0,0,8,2,12,7,1];draw()")
        assert '相关域名有直连' in t.inner_text('#gatewayAudit')
        check('direct')
        t.evaluate("gatewaySample.counts=[12,0,0,0,0,9,10,12,9,0];gatewaySample.skipped=0;draw()")
        assert '样本均匹配代理' in t.inner_text('#gatewayAudit')
        for status,text in [('auth','要求授权'),('missing','Python 3'),('invalid','格式'),('unavailable','接口不可达'),('empty','没有适合')]:
            t.evaluate("key=>{gatewaySample.status=key;gatewaySample.counts=null;draw()}",status)
            assert text in t.inner_text('#gatewayAudit')
            assert t.locator('.gwBar i').count()<=2
            check(status)
        t.evaluate("receive({kind:'gateway',revision:revision-1,result:gatewaySample})")
        assert t.evaluate("!gatewaySample&&!proxyView.current&&!lineSeries.size")
        t.evaluate("gatewayBusy=true;receive({kind:'gateway',revision:revision-1,fallback:true})")
        assert t.evaluate("gatewayBusy")
        t.evaluate("gatewayBusy=false")
        t.evaluate("reference[0]='dns';draw()")
        assert t.is_disabled('[data-act=gateway]')
        t.evaluate("reference[0]='match';draw()")
        click('gateway')
        click('ssh')
        assert t.locator('.gwServices').count()==2
        click('page5')
        click('risk:observe')
        t.locator('#connectionSummary').evaluate("el=>el.scrollIntoView()")
        assert '应用存在 IPv6 连接' in t.inner_text('#ipv6Evidence')
        check('ipv6')
        for values,status in [([1,0,0,0,0],'未见优选'),([1,1,0,1,0],'其他出口'),
                              ([0,0,2,0,0],'分段路由'),([0,0,0,0,0],'未见应用'),(None,'信息不足')]:
            t.evaluate("v=>{observation.ipv6=v;draw()}",values)
            assert status in t.inner_text('#connectionSummary')
        t.keyboard.press('Control+r')
        t.locator('[data-act="risk:observe"]:enabled').wait_for(timeout=2500)
        assert t.evaluate('!gatewaySample && !observation')
        assert not errors,errors
        t.close()
    browser.close()
print('PASS gateway and IPv6 evidence, 6 viewports, masking, incomplete results, stale replies and refresh')
