const {test}=require('node:test')
const assert=require('node:assert/strict')
const {Inventory,fromJSON,validateInventory,classify,deviceAddr}=require('../src/inventory')
const {Policy,parseRules}=require('../src/policy')
const {workspaceCodec}=require('../src/profile')
function workspace(){
 const inv=new Inventory(),policy=new Policy()
 const codec=workspaceCodec(inv,policy,validateInventory,require('../src/policy').requireRule)
 return {inv,policy,codec}
}
test('workspace file masking, validated replacement, then undo',()=>{
 const {inv,policy,codec}=workspace()
 inv.save(fixture())
 const clean=JSON.stringify(codec.build())
 assert.ok(!clean.includes('测试设备'))
 assert.ok(!clean.includes('gateway'))
 const patch=codec.parse(clean)
 patch.client.enabled=false
 patch.policy.services[50]=false
 codec.replace(patch)
 assert.equal(policy.enabled,false)
 assert.equal(policy.services[50],false)
 assert.ok(codec.canUndo())
 codec.undo()
 assert.equal(policy.enabled,true)
 assert.equal(policy.services[50],true)
 assert.equal(inv.get(60).name,'测试设备')
 assert.equal(codec.canUndo(),false)
})
test('invalid files cannot change state or overwrite later edits',()=>{
 const {inv,codec}=workspace()
 const before=codec.build(true)
 for(const fn of [
  a=>a.client.enabled='false',a=>a.policy.services.unknown=true,a=>a.devices[0].name='custom',
  a=>a.client.rules.push(a.client.rules[0]),a=>a.client.rules[0].url='x',a=>a.schema='outdated',
  a=>a.policy.group='UNKNOWN',a=>a.policy.services[21]='1',a=>a.client.rules[0].target='invalid'
 ]){
  const temp=structuredClone(before)
  fn(temp)
  assert.throws(()=>codec.replace(temp))
  assert.deepEqual(codec.build(true),before)
 }
 codec.replace(before)
 inv.save(fixture())
 assert.throws(()=>codec.undo())
 assert.equal(inv.get(60).name,'测试设备')
})
function fixture(id=60){
 return {id,name:'测试设备',role:'pc',parent:50,status:'up',archived:false}
}
test('distinct device IDs and document-only address mapping',()=>{
 const inv=new Inventory()
 assert.equal(new Set(inv.active.map(deviceAddr)).size,10)
 assert.ok(inv.active.every(n=>/^(192\.0\.2|203\.0\.113)\.\d+$/.test(deviceAddr(n))))
 assert.equal(inv.impact('split').length,inv.impact('direct').length+1)
 inv.save(fixture())
 assert.equal(inv.get(60).parent,50)
 assert.equal(inv.impact('direct').length,4)
 inv.save({...inv.get(60),archived:true})
 assert.equal(inv.active.length,10)
 assert.ok(inv.undo())
 assert.equal(inv.active.length,11)
 assert.equal(inv.undo(),false)
})
test('reject cycles, archived parents, detached children and duplicate assets atomically',()=>{
 const inv=new Inventory(),initial=inv.export()
 for(const bad of [{...inv.get(6),parent:9},{...inv.get(6),archived:true},fixture(1),{...fixture(),parent:999},{...fixture(),name:'家庭存储'}]){
  assert.throws(()=>inv.save(bad))
  assert.equal(inv.export(),initial)
 }
})
test('inventory roundtrip and privacy-preserving field allowlist',()=>{
 const inv=new Inventory()
 inv.save(fixture())
 assert.deepEqual(fromJSON(inv.export()),inv.devices)
 assert.ok(!inv.export(true).includes('测试设备'))
 assert.equal(fromJSON(inv.export(true)).length,11)
 const cases=[{name:'<b>test</b>'},{id:0},{name:'192.0.2.1'},{status:'__proto__'},{role:['pc']},{url:'not allowed'}]
 for(const bad of cases)assert.throws(()=>validateInventory([...new Inventory().devices,{...fixture(),...bad}]))
 assert.throws(()=>fromJSON('[]'))
 assert.throws(()=>fromJSON(' '.repeat(32001)))
})
test('classification suggests, abstains and does not overwrite',()=>{
 assert.equal(classify('书房电脑').role,'pc')
 assert.equal(classify('NAS01').role,'storage')
 assert.equal(classify('自定义设备'),null)
 const n=fixture()
 classify(n.name)
 assert.equal(n.role,'pc')
})
test('offline candidates cannot be activated and AUTO respects service health',()=>{
 const inv=new Inventory(),p=new Policy()
 assert.equal(p.endpoint(inv),21)
 assert.throws(()=>p.change('B',inv))
 assert.equal(p.previous,null)
 inv.save({...inv.get(22),status:'up'})
 p.change(21,inv)
 assert.equal(p.endpoint(inv),22)
 p.change('restore',inv)
 assert.equal(p.endpoint(inv),21)
 assert.equal(p.previous,null)
 p.change(50,inv)
 assert.equal(p.endpoint(inv),null)
 assert.throws(()=>p.change('A',inv))
})
test('policy fragments support an exact safe subset only',()=>{
 const p=new Policy()
 assert.deepEqual(parseRules(p.export()),p.ruleSet())
 for(const input of ['rules:','subscriptions:','MATCH,DIRECT\nMATCH,PROXY','PROCESS-NAME,demo.exe,OTHER','PROCESS-NAME,x.exe,PROXY\nPROCESS-NAME,X.exe,DIRECT','PROCESS-NAME,/abs/file.exe,PROXY','- PROCESS-NAME,script.exe,PROXY,more']){
  assert.throws(()=>parseRules(input))
 }
 p.applyRules(parseRules('rules:\n - PROCESS-NAME,Audio.EXE,REJECT\n - MATCH,PROXY'))
 assert.equal(p.plan('audio.exe').target,'REJECT')
 assert.equal(p.plan('other.exe').target,'PROXY')
 p.enabled=false
 assert.equal(p.plan('audio.exe').target,'BYPASS')
})
test('only routed traffic contributes to the proxy subset, samples stay bounded',()=>{
 const p=new Policy(),inv=new Inventory()
 for(let i=0;i<170;i++)p.tick(inv,false)
 assert.equal(p.samples.length,120)
 for(const row of p.samples){
  assert.equal(row.proxyDown,row.apps.filter(x=>x.target==='PROXY').reduce((v,x)=>v+x.down,0))
  assert.ok(row.proxyDown<=row.down&&row.proxyUp<=row.up)
 }
 p.tick(inv,true)
 assert.equal(p.samples.at(-1).down,0)
 const t=p.seconds
 p.paused=true;p.tick(inv,false)
 assert.equal(p.seconds,t)
 p.paused=false
 p.change(50,inv);p.tick(inv,false)
 assert.equal(p.samples.at(-1).proxyDown,0)
 assert.ok(p.samples.at(-1).down>0)
})
