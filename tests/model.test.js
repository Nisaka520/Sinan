const {test}=require('node:test')
const assert=require('node:assert/strict')
const {Deck,PLANS,SCENES,matches}=require('../src/model.js')
test('all nine scenes can be injected',()=>{
 for(const name of Object.keys(SCENES)){
  const d=new Deck()
  assert.ok(d.reset(name))
  if(['lost','multi','ambiguous'].includes(name))assert.ok(d.reason)
 }
})
test('manual restore is one-shot and preserves DNS order',()=>{
 const d=new Deck()
 assert.ok(d.begin('direct'))
 const snap=d.pending
 assert.ok(Object.isFrozen(snap)&&Object.isFrozen(snap.dns))
 assert.equal(d.begin('direct'),false)
 d.apply(0)
 assert.equal(d.deadline,20000)
 assert.ok(d.keep(19999))
 assert.equal(d.backup,snap)
 assert.ok(d.restore()&&d.verifyRestore())
 assert.ok(matches(d.config,snap))
 assert.equal(d.restore(),false)
})
test('read-only adapters and multi-gateway selection',()=>{
 const d=new Deck()
 for(const nic of [1,2,3]){d.nic=nic;assert.equal(d.begin('direct'),false)}
 d.reset('ambiguous');assert.equal(d.begin('direct'),false)
 d.reset('split');d.readonly=true
 assert.equal(d.begin('direct'),false)
 assert.equal(d.reset('lost'),false)
})
test('timeout does not prevent preservation, deadline does',()=>{
 const d=new Deck()
 d.reset('timeout');d.begin('direct');d.apply(1000)
 assert.equal(d.exit,'timeout')
 assert.equal(d.keep(21000),false)
 assert.ok(d.restore()&&d.verifyRestore())
 d.begin('direct');d.apply(22000)
 assert.ok(d.keep(24000))
})
test('rollback failure blocks writes until retry',()=>{
 const d=new Deck()
 d.reset('lost')
 const s=d.pending
 assert.notEqual(s.gw,d.config.gw)
 assert.equal(d.reset('direct'),false)
 assert.equal(d.begin('direct'),false)
 assert.ok(d.restore()&&d.verifyRestore())
 assert.ok(matches(d.config,s))
 assert.equal(d.reason,'')
})
test('prior backup survives rollback of second change',()=>{
 const d=new Deck()
 d.begin('direct');d.apply(0);d.keep(4)
 const first=d.backup
 d.begin('split');d.apply(5);d.restore();d.fail()
 assert.equal(d.backup,first)
 d.restore();d.verifyRestore()
 assert.equal(d.config.mode,'direct')
 d.restore();d.verifyRestore()
 assert.deepEqual(d.config.dns,PLANS.split.dns)
})
test('partial DNS write does not alter intended gateway',()=>{
 const d=new Deck()
 d.reset('partial')
 assert.ok(d.dnsFailed)
 d.begin('direct');d.apply(0)
 assert.equal(d.config.gw,PLANS.direct.gw)
 assert.ok(d.dnsFailed)
})
test('a different adapter cannot receive the rollback snapshot',()=>{
 const d=new Deck()
 d.begin('direct');d.apply(100);d.restore()
 const original=d.pending
 d.nic=2
 assert.equal(d.verifyRestore(),false)
 assert.equal(d.phase,'failed')
 assert.equal(d.pending,original)
 assert.equal(d.config.mode,'direct')
 d.nic=0
 assert.ok(d.restore()&&d.verifyRestore())
 assert.ok(matches(d.config,original))
})
test('read-only mode cannot consume a backup',()=>{
 const d=new Deck()
 d.begin('direct');d.apply(20);d.keep(100)
 const backup=d.backup
 d.readonly=true
 assert.equal(d.restore(),false)
 assert.equal(d.begin('split'),false)
 assert.equal(d.backup,backup)
 d.readonly=false
 assert.ok(d.restore()&&d.verifyRestore())
})
