"""Exercise the local selector copy only. Block browser networking and trap host calls."""
from pathlib import Path
import sys
import time
from playwright.sync_api import sync_playwright

errors=[]
def click(key):
    scope='dialog[open] ' if t.locator('dialog[open]').count() else ''
    t.locator(scope+'[data-act="'+key+'"]:visible').first.click()
def review():
    click('lineReview:g1:n2')
def start():
    review()
    click('lineReview:start')
    assert t.evaluate("lineReview.plan.phase==='waiting' && lineReview.plan.selected==='n2'")
def layout(label):
    overflow=t.evaluate("""()=>[...document.querySelectorAll(
        'dialog[open],dialog .body,.lineReview,.lineCore,.lineCore th,.lineCore td,.dialogEnd,.lineSimulation')]
        .filter(e=>e.scrollWidth>e.clientWidth+2).map(e=>[e.className,e.clientWidth,e.scrollWidth])""")
    assert not overflow,(w,label,overflow)
    if w==1280:
        t.mouse.move(1,1)
        t.screenshot(path='work/line-'+label+'.png')
def dismissed():
    assert t.evaluate("!lineReview && !modalKind && !$('modal').open")
    assert not errors, errors

with sync_playwright() as pw:
    browser=pw.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=browser.new_page(offline=True,viewport={'width':w,'height':h},device_scale_factor=dpr)
        t.set_default_timeout(5000)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda r:errors.append(r.url) if not r.url.startswith('file:') else None)
        t.goto(Path('dist/RouteDeck-Console.html').resolve().as_uri())
        for k in ['page11','watch:gateway','watch:incident','page10','profile:view:4']:
            click(k)
        t.select_option('#profileBase','-1')
        for k in ['policy:plan','policy:apply','policy:compare']:
            click(k)
        assert '存在偏差' in t.inner_text('[data-compare="1"]')
        click('proxy:tab:0')
        review()
        assert '直连 2' in t.inner_text('[data-core="1"]') and '存在偏差' in t.inner_text('[data-core="1"]')
        assert t.is_disabled('[data-act="lineReview:start"]')
        t.evaluate("act('lineReview:start');act('lineReview:confirm')")
        assert t.evaluate("lineReview.plan.phase==='preview'")
        layout('divergence')
        click('lineReview:health')
        click('watch:recover')
        click('page12')
        t.evaluate("""()=>{window.testSend=send;send=()=>{throw Error('unexpected command')}
            window.original=()=>JSON.stringify([profilesWire(),gatewaySample,proxyView.current,proxyView.history,snapshot])
            window.before=original()}""")
        review()
        assert t.locator('[data-core]').count()==3 and '均为代理' in t.inner_text('[data-core="1"]')
        layout('ready')
        click('lineReview:start')
        layout('countdown')
        click('lineReview:confirm')
        assert t.evaluate("lineReview.plan.phase==='confirmed' && lineReview.plan.selected==='n2'")
        layout('confirmed')
        click('dismiss')
        dismissed()
        for action,reason in [('cancel','已取消演练'),('simulate','模拟联查失败')]:
            start()
            click('lineReview:'+action)
            assert reason in t.inner_text('dialog')
            assert t.evaluate("lineReview.plan.phase==='reverted' && lineReview.plan.selected==='n1'")
            layout(action)
            click('dismiss')
        start()
        t.keyboard.press('Escape')
        dismissed()
        assert '回退' in t.inner_text('#toast')
        assert t.evaluate('original()===before')
        if w==1280:
            # A review-only condition remains visible after confirmation.
            click('lineReview:g1:n3')
            assert '延迟历史已超过' in t.inner_text('dialog')
            click('lineReview:start')
            click('lineReview:confirm')
            assert '仍有待核对项' in t.inner_text('dialog')
            click('dismiss')
            # A fresh snapshot can still have an expiring latency observation.
            t.evaluate("""()=>{const s=structuredClone(gatewaySample);s.at=Date.now()
              s.proxy.nodes[1].age=298;proxyUpdate(s);draw()}""")
            start()
            t.locator('dialog[open]').wait_for(state='hidden')
            dismissed()
            assert '过期' in t.inner_text('#toast') and t.evaluate("!proxyStale()")
            t.evaluate('proxyUpdate(gatewaySample);draw()')
            start()
            t.evaluate("window.dispatchEvent(new Event('pagehide'))")
            dismissed()
            start()
            t.evaluate("currentProfile().model.fallback='PROXY';act('lineReview:confirm')")
            dismissed()
            assert '草稿' in t.inner_text('#toast')
            t.evaluate("currentProfile().model.fallback='DIRECT'")
            for change,undo in [("snapshot='pending'","snapshot='last'"),("reference[0]='gateway'","reference[0]='match'")]:
                start()
                t.evaluate(change+";act('lineReview:confirm')")
                dismissed()
                t.evaluate(undo)
            start()
            t.evaluate("proxyUpdate({...gatewaySample});draw()")
            dismissed()
            assert '回退' in t.inner_text('#toast')
            start()
            t.evaluate("proxyView.current.at-=301000;act('lineReview:confirm')")
            dismissed()
            assert '过期' in t.inner_text('#toast')
            t.evaluate('proxyUpdate(gatewaySample);draw()')
            start()
            t.evaluate("lineReview.plan.start-=20000;act('lineReview:confirm')")
            assert t.evaluate("lineReview.plan.reason==='timeout' && lineReview.plan.selected==='n1'")
            click('dismiss')
            if '--real' in sys.argv:
                review()
                before=time.monotonic()
                click('lineReview:start')
                t.locator('dialog [role=status]').filter(has_text='20 秒内未确认').wait_for(timeout=24000)
                elapsed=time.monotonic()-before
                assert 19.8<elapsed<24 and t.evaluate("lineReview.plan.selected==='n1'")
                print('Selector full-time timeout',round(elapsed,2),flush=True)
                click('dismiss')
            t.clock.install()
            start()
            t.clock.fast_forward(21000)
            assert t.evaluate("lineReview.plan.reason==='timeout' && lineReview.plan.selected==='n1'")
            click('dismiss')
        start()
        t.evaluate("send=window.testSend;act('watch:break')")
        dismissed()
        assert '联查失败' in t.inner_text('#toast') and not t.locator('.proxyMember').count()
        click('proxy:tab:3')
        assert '无样本' in t.inner_text('[data-compare="1"]')
        assert not errors, errors
        t.close()
    browser.close()
print('PASS offline line drill: 6 layouts, egress divergence, cancel, confirm, expiry, close, delayed confirmation, failed watch and no commands')
