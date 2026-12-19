'use strict'
const test=require('node:test'),assert=require('node:assert/strict')
const vm=require('node:vm'),fs=require('node:fs')
const api=vm.runInNewContext(['rules','profiles','policy-trial'].map(name=>fs.readFileSync('console/'+name+'.js','utf8')).join('\n')+
 '\n;({trialExpectations,trialPatch,policyTrial,trialCore})')
const rule=(name,target='DIRECT',enabled=true)=>({name,target,enabled})
const model=(rules=[],fallback='DIRECT')=>({rules,fallback})
const run=(a,b,extra='')=>api.policyTrial(a,b,extra,'desktop')
test('expectations pin protected names, reject duplicates, paths, extra fields and oversized input',()=>{
 for(const text of ['CODEX.exe,DIRECT','chatgpt.exe,PROXY','foo.exe,PROXY\nFoo.EXE,DIRECT','a/b.exe,REJECT','name.exe,other',
  'a.exe,DIRECT,PROXY','a..exe,DIRECT',' '.repeat(4097),Array.from({length:14},(_,i)=>i+'.exe,DIRECT').join('\n')])
  assert.throws(()=>api.trialExpectations(text))
 assert.equal(api.trialExpectations('A.exe,PROXY')[3].target,'PROXY')
})
test('anonymous slots are consistent across both drafts and preserve ordering without disabled items',()=>{
 const a=model([rule('User1.exe'),rule('CHATGPT.exe','REJECT'),rule('off.exe','DIRECT',false)])
 const b=model([rule('other.exe','PROXY'),rule('USER1.exe','REJECT')],'PROXY')
 const r=run(a,b,'other.exe,PROXY')
 assert.equal(r.wire,'DIRECT,5:DIRECT,1:REJECT|PROXY,4:PROXY,5:REJECT|1:PROXY,2:PROXY,3:PROXY,4:PROXY')
 assert.doesNotMatch(JSON.stringify(r.sample),/\.exe|user1|other|off/i)
 assert.equal(r.rows.length,5)
 assert.ok(r.formats.every(Boolean))
 assert.ok(!r.rows.some(x=>x.miss))
 assert.equal(r.rows.filter(x=>x.changed).length,5)
})
test('patch reuses disabled entries, preserves others, is idempotent and never edits the input',()=>{
 const d=model([rule('cOdEx.ExE','REJECT',false),rule('Other.exe','REJECT'),rule('chatgpt.exe','DIRECT')])
 const original=JSON.stringify(d),p=api.trialPatch(d)
 assert.equal(JSON.stringify(d),original)
 assert.equal(p.changes.length,3)
 assert.equal(p.next.rules.length,4)
 assert.equal(p.next.rules[1].target,'REJECT')
 assert.equal(api.trialPatch(p.next).changes.length,0)
 assert.equal(run(d,p.next).rows.filter(r=>r.miss).length,0)
 assert.equal(p.next.fallback,d.fallback)
})
test('two full disjoint drafts and 16 expectations give exactly 80 slots and block partial edits',()=>{
 const full=p=>model(Array.from({length:32},(_,i)=>rule(p+i+'.exe')))
 const r=run(full('a'),full('b'),Array.from({length:13},(_,i)=>i+'.exe,PROXY').join('\n'))
 assert.equal(r.rows.length,80)
 assert.equal(r.patch.shortage,3)
 assert.equal(r.patch.next,null)
 assert.ok(r.formats.every(Boolean)&&r.wire.length<1024)
})
test('three protected processes never accept a direct or rejected target, even via fallback',()=>{
 for(const name of api.trialCore)for(const fallback of ['DIRECT','PROXY'])for(const target of ['DIRECT','PROXY','REJECT'])for(const enabled of [true,false]){
  const r=run(model(),model([rule(name.toUpperCase(),target,enabled)],fallback))
  const row=r.rows.find(x=>x.name===name)
  assert.equal(row.miss,(enabled?target:fallback)!=='PROXY')
  assert.equal(row.to.index,enabled?0:-1)
  assert.ok(r.formats.every(Boolean))
 }
})
