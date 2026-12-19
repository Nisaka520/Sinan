"""Exercise local diagnostics, device transfers and routing drafts in an offline browser."""
import json
import sys
import subprocess
from pathlib import Path
from playwright.sync_api import sync_playwright

sys.path.insert(0,str(Path(__file__).resolve().parent.parent/'scripts'))
from check_report import validate

def test_report(path,data):
    raw=path.read_bytes()
    assert validate(raw,True)==data
    desktop=json.dumps(dict(data,source='desktop')).encode()
    assert validate(desktop)['counts']==data['counts']
    for bad in [raw,desktop+b' '*4097,desktop.replace(b'"source"',b'"source":"demo","source"'),
                json.dumps(dict(data,source='desktop',address='unexpected')).encode(),
                json.dumps(dict(data,source='desktop',counts=dict(data['counts'],active=True))).encode()]:
        try:validate(bad)
        except ValueError:pass
        else:raise AssertionError('Untrusted report accepted')
    sample=Path('work/harness-demo.json')
    sample.write_bytes(raw)
    for args,code in [([],2),(['--allow-demo'],0)]:
        proc=subprocess.run([sys.executable,'scripts/check_report.py',str(sample),*args],capture_output=True)
        assert proc.returncode==code

errors=[]
base=Path('dist/RouteDeck-Console.html').resolve().as_uri()
def click(key):
    t.locator('[data-act="'+key+'"]:visible').first.click(timeout=2700)
def act(op):
    click('ops:'+op)
def rule(op):
    click('rule:'+op)
def done():
    t.keyboard.press('Escape')
def shot(key):
    if w==1280:t.screenshot(path='work/ops-'+key+'.png')
def check(label):
    assert not errors,errors
    bad=t.evaluate("""()=>[document.documentElement,...document.querySelectorAll('main,.wrap,.nav,.panel,.opsSummary,.checkRow,.processRow,.ruleDefault,.heading,.panelHead,.dialogEnd,dialog[open],.assetForm,.opsSide,.routingGrid,.codeFoot,#aSuggest')].filter(n=>n.clientWidth&&n.scrollWidth>n.clientWidth+2).map(n=>[n.className,n.scrollWidth,n.clientWidth])""")
    assert not bad,(label,w,h,bad)
def row(i):
    return 'asset:select:'+str(i).zfill(32)
with sync_playwright() as p:
    b=p.chromium.launch(channel='msedge',headless=True)
    for w,h,dpr in [(1280,800,1),(800,560,1.25),(1000,700,1),(1024,640,1.25),(1100,768,1),(1440,900,1)]:
        t=b.new_page(viewport=dict(width=w,height=h),device_scale_factor=dpr,offline=True,accept_downloads=True)
        t.on('pageerror',lambda e:errors.append(str(e)))
        t.on('request',lambda req:errors.append(req.url) if not req.url.startswith(('file:','blob:')) else None)
        t.goto(base)
        click('page7');click('asset:new')
        t.fill('#aName','三楼交换机')
        assert t.input_value('#aKind')=='linux' and '交换机' in t.inner_text('#aSuggest')
        shot('classify');check('classification');act('accept')
        assert t.input_value('#aKind')=='switch'
        t.fill('#aName','NAS Linux')
        assert not t.locator('[data-act="ops:accept"]').count()
        done()
        act('files');check('files');done()
        click('page9');click('insight:tab:1');shot('diagnostics');check('diagnosis')
        assert t.locator('.checkRow[data-state=ok]').count()==8
        act('report');check('report')
        data=json.loads(t.inner_text('#reportJSON'))
        assert data['source']=='demo' and data['readOnly'] and data['schema']=='RouteDeck.Harness/1'
        assert data['counts']==dict(active=8,archived=0,connections=9,isolated=0)
        assert len(data['checks'])==8 and all(set(x)=={'id','status'} for x in data['checks'])
        assert all(x not in t.inner_text('#reportJSON') for x in ['192.0.2.','主路由','家庭网络','name','guid','note','bound','host','login'])
        if w==1280:
            with t.expect_download(timeout=3000) as task:act('export')
            assert json.loads(task.value.path().read_text(encoding='utf8'))==data
            test_report(task.value.path(),data)
        else:done()
        click('page10');shot('policy');check('routing')
        assert '命中第 1 条' in t.inner_text('#ruleHit')
        rule('format:1');check('sing-box');shot('singbox')
        js=t.inner_text('#rulePreview')
        assert json.loads(js)['route']['rules'][3]['action']=='reject'
        rule('import');t.fill('#ruleRaw',js);check('import')
        rule('apply');rule('format:0');check('roundtrip')
        assert 'PROCESS-NAME,updater.exe,REJECT' in t.inner_text('#rulePreview')
        click('hide')
        assert 'browser.exe' not in t.inner_text('main') and t.input_value('#trialProcess')==''
        click('hide')
        rule('new');check('new');done()
        if w!=1280:
            t.close()
            continue
        rule('toggle:0')
        assert '默认路径' in t.inner_text('#ruleHit') and 'browser.exe' not in t.inner_text('#rulePreview')
        rule('undo');rule('try:3')
        assert '拒绝' in t.inner_text('#ruleHit')
        t.fill('#trialProcess','BROWSER.EXE')
        assert '命中第 1 条' in t.inner_text('#ruleHit')
        t.fill('#trialProcess','another.exe')
        t.select_option('#ruleFallback','PROXY')
        assert '代理' in t.inner_text('#ruleHit') and 'MATCH,PROXY' in t.inner_text('#rulePreview')
        rule('new');t.fill('#procInput','Browser.exe');rule('store:-1')
        assert '一条' in t.inner_text('#feedback')
        t.fill('#procInput','../blocked.exe');rule('store:-1')
        assert '文件名' in t.inner_text('#feedback')
        t.fill('#procInput','editor.exe');t.select_option('#procRoute','DIRECT');rule('store:-1')
        assert 'editor.exe,DIRECT' in t.inner_text('#rulePreview')
        rule('edit:4');t.select_option('#procRoute','REJECT');rule('store:4')
        assert 'editor.exe,REJECT' in t.inner_text('#rulePreview')
        rule('delete:4');assert 'editor.exe' not in t.inner_text('#rulePreview')
        rule('undo')
        old=t.inner_text('#rulePreview')
        rule('import')
        for value in ['','MATCH,REJECT','PROCESS-NAME,test.exe,DIRECT','MATCH,DIRECT\nMATCH,PROXY',
                      'DOMAIN,example.test,DIRECT\nMATCH,DIRECT','PROCESS-NAME,<img>,DIRECT\nMATCH,DIRECT',
                      'PROCESS-NAME,alpha.exe,DIRECT\nPROCESS-NAME,ALPHA.exe,REJECT\nMATCH,DIRECT',
                      '\n'.join('PROCESS-NAME,test%d.exe,PROXY'%i for i in range(33))+'\nMATCH,DIRECT']:
            t.fill('#ruleRaw',value)
            assert t.is_disabled('[data-act="rule:apply"]'),value
        t.select_option('#ruleType','1')
        for value in ['{bad}', '{"route":{"rules":[],"final":"DIRECT"},"outbounds":[]}',
                      '{"route":{"rules":[{"process_name":"alpha.exe","action":"route","outbound":"OTHER"}],"final":"DIRECT"}}',
                      '{"route":{"rules":[{"process_name":["alpha.exe"],"action":"reject","method":"drop"}],"final":"DIRECT"}}']:
            t.fill('#ruleRaw',value)
            assert t.is_disabled('[data-act="rule:apply"]'),value
        done();assert t.inner_text('#rulePreview')==old
        rule('import');t.fill('#ruleRaw','rules:\n  - PROCESS-NAME,test.exe,REJECT\n  - MATCH,DIRECT')
        rule('apply');rule('format:1')
        assert json.loads(t.inner_text('#rulePreview'))['route']=={'rules':[{'process_name':['test.exe'],'action':'reject'}],'final':'DIRECT'}
        click('page7');act('files');act('merge')
        assert '暂存' in t.inner_text('#feedback')
        act('backup');click(row(35));click('asset:archive');click('asset:confirmArchive')
        click('asset:bin');click('asset:purge');click('asset:confirmPurge');click('asset:bin')
        assert t.evaluate('book.devices.length')==7
        act('files');act('merge')
        assert '7 台' in t.inner_text('dialog') and t.evaluate('book.devices.length')==7
        act('confirmMerge');assert t.evaluate('book.devices.length===8 && !assetFind(book.pick).parent && !assetFind(book.pick).bound')
        act('files');act('merge')
        assert t.is_disabled('[data-act="ops:confirmMerge"]');done()
        click('page9');click('insight:tab:1')
        assert t.get_attribute('[data-check=links]','data-state')=='review'
        t.evaluate("receive({kind:'config',state:null,plans:[],snapshot:'pending',revision:72})")
        assert t.get_attribute('[data-check=recovery]','data-state')=='blocked'
        assert t.get_attribute('[data-check=route]','data-state')=='unknown'
        assert '恢复快照' in t.locator('.advice').first.inner_text()
        shot('warnings')
        act('report')
        assert 'blocked' in t.inner_text('#reportJSON');done()
        t.reload()
        assert t.evaluate('ruleUI.model.rules.length===4 && !window.sampleMerge()')
        t.close()
    b.close()
assert not errors,errors
print('PASS offline checks, Harness JSON download, classification, backup preview, two policy formats, invalid inputs and six layouts')
