"""Check the embedded console, browser fixture and layout with no remote requests."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import sys,time
root=Path('work')
base=Path('dist/RouteDeck-Console.html').resolve().as_uri()
failures=[]
with sync_playwright() as p:
 b=p.chromium.launch(channel='msedge',headless=True)
 def page(w,h,dpi):
  tab=b.new_page(viewport={'width':w,'height':h},device_scale_factor=dpi)
  tab.on('request',lambda r:failures.append(r.url) if not r.url.startswith('file:') else None)
  tab.on('pageerror',lambda e:failures.append(str(e)))
  tab.goto(base)
  tab.wait_for_selector('.signal')
  return tab
 def click(x):
  t.locator('[data-act="'+x+'"]:visible').first.click(timeout=2300)
 def check(label):
  assert not failures,failures
  over=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,dialog[open], .row,.signal,.route,.wrap,.rates,.nav,.panel,.heading,.routeList,.routeTop,.dialogEnd,.panelHead,.node,.rates>div,.diagram')].filter(n=>n.scrollWidth>n.clientWidth+2&&n.clientWidth).map(n=>[n.className,n.scrollWidth,n.clientWidth])""")
  assert not over,(label,over)
 def shot(name):t.screenshot(path=str(root/('deck-'+name+'.png')))
 for w,h,d in ((1280,800,1),(1000,700,1),(800,560,1.25),(1024,640,1.25),(1440,900,1),(1100,768,1)):
  t=page(w,h,d)
  check('home')
  print('Window',w,h,t.evaluate('[$("main").scrollHeight,$("main").clientHeight]'),flush=True)
  shot(str(w))
  assert t.locator('.signal').count()==4 and t.locator('.route.active.amber').count()==1
  assert t.locator('#rate0').inner_text()!='—'
  for i in range(1,7):
   click('page'+str(i));check((w,i))
   if w==1280:shot('page'+str(i))
   if i==1:
    click('node0')
    assert '地址用途' in t.inner_text('#dtitle')
    t.keyboard.press('Escape')
    click('topo1');check('tree')
    if w==1280:shot('tree')
    click('topo0')
   if i==2:
    click('period0');click('pause')
    t.locator('#plot').focus();t.keyboard.press('ArrowLeft')
    assert t.locator('#tip').is_visible()
    click('pause')
  click('page0')
  t.keyboard.press('Alt+1')
  t.wait_for_selector('.stepGrid')
  t.locator('#separate').check()
  t.select_option('#fault',value='3')
  assert '已模拟中断' in t.inner_text('#steps')
  if w==1280:shot('trial')
  check('trial');t.keyboard.press('Escape')
  click('edit')
  check('edit');t.keyboard.press('Escape')
  if w!=1280:
   t.close()
   continue
  click('hide')
  assert '192.0.2.' not in t.inner_text('body')
  click('page1')
  assert '192.0.2.' not in t.inner_text('body')
  click('page0');click('edit');assert not t.locator('input').count()
  click('revealEdit')
  t.fill('#gw0','192.0.2.57')
  click('save');assert t.locator('dialog').is_visible() and t.inner_text('#feedback')
  click('import');click('save');assert not t.locator('dialog').is_visible()
  assert t.locator('.route.active').count()==0
  click('rescue');click('evidence');assert '192.0.2.1' in t.inner_text('#evidence')
  t.keyboard.press('Escape')
  click('page4');click('ssh');assert '运行中' in t.inner_text('main')
  click('page5');click('api1');click('probe')
  t.locator('.kv').filter(has_text='模拟可达').wait_for(timeout=2500)
  click('drill')
  for mode in range(5):
   t.select_option('#scenario',value=str(mode));click('startDrill')
   assert t.locator('[data-act=keepDrill]').is_disabled()
   t.evaluate("()=>{exerciseState.t-=600;tickDrill()}")
   if mode==0:shot('drill')
   t.evaluate("()=>{exerciseState.t-=1800;tickDrill()}")
   if mode==1:
    assert t.locator('[data-act=keepDrill]').is_disabled()
    t.evaluate("()=>{exerciseState.t-=1600;tickDrill()}")
   if mode in (1,2):click('keepDrill')
   if mode==4:t.evaluate("()=>{exerciseState.t-=20500;tickDrill()}")
   assert t.inner_text('#drillState')==('模拟保留完成' if mode==1 else '已模拟恢复原配置')
  click('startDrill');click('undoDrill')
  assert t.evaluate('exerciseState===null')
  click('startDrill');t.keyboard.press('Escape')
  assert t.evaluate('exerciseState===null && !drillTimer && !document.querySelector("dialog").open')
  if '--real' in sys.argv:
   click('drill');t.select_option('#scenario',value='4')
   start=time.monotonic()
   click('startDrill')
   t.locator('#drillState').filter(has_text='已模拟恢复原配置').wait_for(timeout=23500)
   elapsed=time.monotonic()-start
   assert 19.8<elapsed<23.5
   print('Console full-time timeout',round(elapsed,2),flush=True)
   t.keyboard.press('Escape')
  click('page3');click('filter2');assert t.locator('.row').count()
  click('clearLog');click('clear');assert not t.locator('.row').count()
  t.close()
 t=page(1000,700,1)
 t.evaluate("""()=>{state.name='<img src=oops>';state.dns=['192.0.2.121','192.0.2.122','192.0.2.123','192.0.2.124'];plans=[null,null];snapshot='pending';draw()}""")
 assert not t.locator("img").count()
 check('missing')
 click('page1');check('many');click('topo1');check('many tree')
 click('page0');t.evaluate("""()=>receive({kind:'config',revision:5,state:null,plans:[null,null],snapshot:'pending'})""")
 assert t.locator('button[data-act=probe]').is_disabled()
 click('rescue');t.keyboard.press('Escape')
 t.evaluate("""()=>{state=null;draw()}""")
 check('offline')
 t.close()
 assert not failures,failures
 b.close()
 print('Console controls, masking, simulated drafts, fault steps, widths and local-only page checks passed.')
