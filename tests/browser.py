from pathlib import Path
from playwright.sync_api import sync_playwright
import sys
import time

out=Path('work/checks')
out.mkdir(exist_ok=True,parents=True)
with sync_playwright() as pw:
 b=pw.chromium.launch(channel='msedge',headless=True)
 p=b.new_page(viewport={'width':1280,'height':800},reduced_motion='reduce')
 p.set_default_timeout(4500)
 p.add_init_script("Object.defineProperty(navigator,'clipboard',{value:{writeText:async t=>{window.copied=t}}})")
 failures=[]
 p.on('pageerror',lambda e:failures.append(str(e)))
 p.on('request',lambda r:failures.append(r.url) if not r.url.startswith('file:') else None)
 if '--real' not in sys.argv:p.clock.install()
 def get(key):
  return p.locator('[data-do="'+key+'"]').first
 def click(key):get(key).click()
 def shot(name):p.screenshot(path=str(out/(name+'.png')))
 def wait(key):get(key).wait_for(state='visible')
 def idle():
  p.locator('dialog').wait_for(state='hidden')
  assert p.evaluate("d.phase==='idle'")
 def focus(key):assert p.evaluate('document.activeElement.dataset.do')==key
 def run(mode='direct'):
  click('plan-'+mode);click('commit-'+mode);wait('keep')
 def check():
  assert p.evaluate("""[document.body,...document.querySelectorAll('main,header,.toolbar,.signals,.stage,section,.plan,dialog')].every(x=>x.scrollWidth<=x.clientWidth+1)""")
 p.goto(Path('src/index.html').resolve().as_uri())
 assert p.locator('.signal').count()==4
 p.goto(Path('dist/RouteDeck.html').resolve().as_uri())
 shot('home')
 for width,height in [(1280,800),(1121,700),(1120,700),(1000,700),(1024,640),(800,560)]:
  p.set_viewport_size({'width':width,'height':height})
  check()
  if width==1000:
   assert p.locator('aside').bounding_box()['width']==60
   assert p.locator('.signal').nth(2).bounding_box()['y']>p.locator('.signal').first.bounding_box()['y']
   assert p.locator('.local').bounding_box()['y']<p.locator('.shared').bounding_box()['y']
   shot('compact')
  if height<=680:p.locator('#events .log').first.wait_for(state='detached')
  if width==800:
   shot('scaled')
   click('plan-direct');check();p.keyboard.press('Escape')
 p.set_viewport_size({'width':1280,'height':800})
 p.reload()
 p.keyboard.press('Alt+1')
 focus('commit-direct');shot('diff')
 assert p.locator('dialog').bounding_box()['width']==640
 for i in range(5):
  p.keyboard.press('Tab')
  assert p.evaluate("document.activeElement.closest('dialog')!==null")
 p.keyboard.press('Escape')
 p.keyboard.press('Alt+1');p.keyboard.press('Enter');wait('keep')
 focus('keep');shot('guard')
 assert '秒后自动恢复' in p.inner_text('#countLive')
 click('keep');idle();assert get('manual').is_enabled()
 click('env');click('readonly')
 assert get('manual').is_disabled()
 p.keyboard.press('Alt+2')
 assert not p.locator('dialog').is_visible()
 click('env');click('demo')
 run('split');click('undo');idle()
 assert get('manual').is_enabled()
 click('manual');click('restore');idle()
 assert get('manual').is_disabled()
 assert p.evaluate("d.config.dns.length===2")
 run();click('undo');idle()
 run();start=time.monotonic()
 if '--real' not in sys.argv:p.clock.fast_forward(21000)
 p.locator('dialog').wait_for(state='hidden',timeout=24500)
 print('auto-rollback duration',round(time.monotonic()-start,2),flush=True)
 assert p.evaluate("d.config.mode==='split'")
 for key in ['offline','partial','unknown','timeout']:
  click('case-'+key);run()
  focus('keep' if key=='timeout' else 'undo')
  if key=='timeout':
   assert '未知' in p.locator('.checks').inner_text()
   click('keep');idle();click('manual');click('restore');idle()
  else:p.keyboard.press('Escape');idle()
 click('case-split')
 run();p.check('#lose');click('undo');wait('retry')
 assert get('plan-split').is_disabled()
 shot('rescue')
 click('evidence');check();shot('drawer')
 assert 'netsh' in p.inner_text('#cmd')
 click('copy-json');p.locator('#copyResult').wait_for(state='visible')
 assert p.evaluate("JSON.parse(window.copied).guid===NIC[0].guid")
 click('copy-cmd')
 assert p.evaluate("window.copied.includes('netsh interface ipv4')")
 p.keyboard.press('Escape')
 click('ncpa');assert 'ncpa.cpl' in p.inner_text('dialog');p.keyboard.press('Escape')
 click('retry');idle()
 click('case-lost');click('retry');idle()
 click('case-multi')
 click('evidence')
 assert not get('copy-cmd').count()
 p.keyboard.press('Escape')
 for n in ['1','2','3']:
  p.select_option('#nic',n)
  assert get('plan-direct').is_disabled() and get('plan-split').is_disabled()
 click('case-ambiguous');assert get('plan-direct').is_disabled()
 click('case-direct');p.keyboard.press('Alt+2');focus('commit-split');p.keyboard.press('Escape')
 p.keyboard.press('Control+r')
 assert '已刷新' in p.inner_text('#events')
 p.keyboard.press('Control+Shift+t')
 assert p.evaluate('probing')
 click('env');click('readonly')
 assert get('plan-split').is_disabled() and not p.locator('.scenes').count()
 click('env');click('demo')
 click('tray');assert p.locator('.trays svg').count()==6;p.keyboard.press('Escape')
 for i in range(1,7):
  click('nav'+str(i));check()
  if i==1:
   for n in range(3):click('topo'+str(n))
 p.close()
 p=b.new_page(viewport={'width':1024,'height':640},device_scale_factor=1.25)
 p.on('pageerror',lambda e:failures.append(str(e)))
 p.on('request',lambda r:failures.append(r.url) if not r.url.startswith('file:') else None)
 p.goto(Path('dist/RouteDeck.html').resolve().as_uri())
 for width,height in [(1024,640),(800,560)]:
  p.set_viewport_size({'width':width,'height':height})
  check()
  assert p.evaluate("window.devicePixelRatio===1.25")
  shot('dpi125-'+str(width))
  click('plan-direct');check()
  assert get('commit-direct').bounding_box()['y']+36<=height
  p.keyboard.press('Escape')
  click('case-lost');check();focus('retry')
  p.keyboard.press('Tab');focus('evidence')
  p.keyboard.press('Enter');check()
  assert p.locator('dialog').is_visible()
  p.keyboard.press('Escape');focus('evidence')
  p.keyboard.press('Shift+Tab');focus('retry')
  p.keyboard.press('Enter');idle()
 assert not failures,failures
 print('UI and keyboard checks passed. Zero remote requests.')
 b.close()
