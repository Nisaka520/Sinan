'use strict'
const assert=require('node:assert/strict')
const fs=require('node:fs')
const test=require('node:test')
const vm=require('node:vm')
const {inspectLine}=require('../console/line-review.js')
const {lineGroupUsage,lineCoreAssessment,lineDrillPlan,lineDrillStep}=require('../console/line-drill.js')

const context={match:true,pending:false,stale:false,age:15,ready:true,counts:[4,0,0,0,0,3,1,2,3,0]}
const group=(id,now,members,type='selector',total=members.length)=>({id,type,now,members,total})
const node=(id,type='hysteria2',extra={})=>({id,type,alive:true,delay:21,age:5,...extra})
const fixture=()=>({
 totalGroups:1,totalNodes:2,
 groups:[group('g1','n1',['n1','n2'])],nodes:[node('n1'),node('n2','wireguard')]
})
function expect(result,level,code){
 assert.equal(result.level,level)
 assert.ok(result.reasons.some(reason=>reason.code===code),JSON.stringify(result.reasons))
}
const review=(proxy=fixture(),extra={},candidate='n2')=>inspectLine(proxy,'g1',candidate,{...context,...extra})

test('healthy anonymized candidate and strict freshness thresholds',()=>{
 const proxy=fixture()
 Object.freeze(proxy.groups[0].members)
 Object.freeze(proxy.groups)
 Object.freeze(proxy.nodes)
 const output=review(Object.freeze(proxy))
 assert.equal(output.level,'ok')
 assert.equal(output.reasons.length,0)
 assert.equal(output.current.exitId,'n1')
 assert.equal(output.candidate.exitId,'n2')
 assert.equal(output.candidate.age,20)
 assert.equal(output.candidate.delay,21)
 assert.equal(review(fixture(),{age:300}).level,'review')
 expect(review(fixture(),{age:300.001}),'blocked','stale')
 expect(review(fixture(),{age:null}),'blocked','stale')
 expect(review(fixture(),{age:-1}),'blocked','stale')
})
test('protected route, interface, freshness and recovery gate are independent',()=>{
 for(const [extra,code] of [
  [{match:false},'path'],[{ready:false},'interface'],[{stale:true},'stale'],[{pending:true},'pending']
 ])expect(review(fixture(),extra),'blocked',code)
})
test('valid member, full membership and manual group are mandatory',()=>{
 expect(review(fixture(),{},'n1'),'blocked','current')
 expect(review(fixture(),{},'n3'),'blocked','membership')
 const proxy=fixture()
 proxy.groups[0].total=3
 expect(review(proxy),'blocked','members')
 proxy.groups[0].total=2
 proxy.groups[0].type='Fallback'
 expect(review(proxy),'blocked','selector')
 proxy.groups[0].type='Selector'
 assert.equal(review(proxy).level,'ok')
})
test('missing snapshots and unresolved candidates fail closed',()=>{
 expect(review(null),'blocked','group')
 const proxy=fixture()
 proxy.nodes.pop()
 expect(review(proxy),'blocked','candidate')
})
test('nested groups are flagged and cycles are blocked',()=>{
 const proxy=fixture()
 proxy.groups[0].members[1]='g2'
 proxy.groups.push(group('g2','n2',['n2'],'urltest'))
 proxy.totalGroups++
 const nested=review(proxy,{},'g2')
 expect(nested,'review','nested')
 assert.equal(nested.candidate.exitId,'n2')
 assert.equal(nested.candidate.exitType,'wireguard')
 proxy.groups[1]=group('g2','n2',['n2','g1'],'urltest')
 expect(review(proxy,{},'g2'),'blocked','cycle')
 proxy.groups[1]=group('g2','g2',['g2'],'selector')
 expect(review(proxy,{},'g2'),'blocked','cycle')
})
test('a cycle in the current choice does not invalidate an independent node candidate',()=>{
 const proxy=fixture()
 proxy.groups[0]=group('g1','g2',['g2','n2'])
 proxy.groups.push(group('g2','g1',['g1']))
 proxy.totalGroups++
 expect(review(proxy),'review','currentCycle')
})
test('direct, reject and their aliases are not acceptable candidates',()=>{
 for(const type of ['DIRECT','direct','pass','compatible','Reject','rejectdrop']){
  const proxy=fixture()
  proxy.nodes[1]=node('n2',type)
  expect(review(proxy),'blocked',type.toLowerCase().startsWith('reject')?'reject':'direct')
 }
})
test('unknown protocols and unknown health are clearly marked',()=>{
 const proxy=fixture()
 proxy.nodes[1]=node('n2','other',{alive:null})
 const result=review(proxy)
 expect(result,'review','protocol')
 expect(result,'review','alive')
})
test('inactive, absent and old historical observations produce independent findings',()=>{
 const proxy=fixture()
 proxy.nodes[1]=node('n2','hysteria2',{alive:false,delay:null})
 const result=review(proxy)
 expect(result,'blocked','inactive')
 expect(result,'blocked','delayMissing')
 proxy.nodes[1]=node('n2','wireguard',{age:286})
 expect(review(proxy),'review','delayOld')
 proxy.nodes[1].age=285
 assert.equal(review(proxy).level,'ok')
})
test('related groups are found through direct and transitive membership',()=>{
 const proxy=fixture()
 proxy.groups.push(group('g2','g1',['g1']),group('g3','g2',['g2']),group('g4','n2',['n1','n2']))
 proxy.totalGroups=4
 const result=review(proxy)
 expect(result,'review','dependents')
 assert.deepEqual(result.dependents,['g2','g3'])
 proxy.totalGroups=5
 expect(review(proxy),'review','truncatedGroups')
})
test('reported selections can reveal references beyond the member sample',()=>{
 const proxy=fixture()
 proxy.groups.push(group('g2','g1',['n1'],'selector',2))
 proxy.totalGroups=2
 const result=review(proxy)
 assert.deepEqual(result.dependents,['g2'])
 expect(result,'review','truncatedGroups')
})
test('unprotected sampled domains are separate from unknown evidence',()=>{
 expect(review(fixture(),{counts:[3,1,0,0,0,3,1,2,2,1]}),'blocked','domainDirect')
 expect(review(fixture(),{counts:[3,0,0,1,0,3,1,2,2,0]}),'review','domainUnknown')
 expect(review(fixture(),{counts:null}),'review','domainMissing')
})
test('forwarding, service, direct, reject and incomplete application evidence',()=>{
 for(const [extra,code] of [
  [{forward:0},'forward'],[{mihomo:'未运行'},'service'],
  [{counts:[3,1,0,0,0,3,1,2,3,0]},'sampleDirect'],[{counts:[3,0,1,0,0,3,1,2,3,0]},'sampleReject']
 ])expect(review(fixture(),extra),'blocked',code)
 expect(review(fixture(),{skipped:1}),'review','incomplete')
 expect(review(fixture(),{local:'other'}),'blocked','other')
 expect(review(fixture(),{local:'v6'}),'review','coverage')
 expect(review(fixture(),{local:'v6other'}),'blocked','v6other')
 expect(review(fixture(),{local:'read'}),'blocked','localRead')
 expect(review(fixture(),{local:'stale'}),'review','localAge')
 expect(review(fixture(),{udpDirect:1}),'review','udpDirect')
 expect(review(fixture(),{counts:[3,0,0,0,1,3,1,2,3,0]}),'review','incomplete')
})
const targets=['PROXY','PROXY','PROXY']
const sample=()=>({status:'ok',skipped:0,apps:targets.map((_,app)=>({app,proxy:1,direct:0,reject:0,unknown:0,missing:0}))})
const core=(s=sample(),t=targets)=>lineCoreAssessment(t,s,true,false)
const begin=plan=>lineDrillStep(plan,'start',100000,400)
test('draft and observed egress can each block a simulation independently',()=>{
 for(let i=0;i<3;i++){
  for(const route of ['DIRECT','REJECT',null]){
   const expected=targets.slice();expected[i]=route
   const plan=lineDrillPlan(review(),core(sample(),expected))
   assert.equal(begin(plan).phase,'preview')
  }
  for(const key of ['direct','reject']){
   const s=sample();s.apps[i][key]=1
   const audit=core(s)
   assert.equal(audit.rows[i].divergence,true)
   assert.equal(begin(lineDrillPlan(review(),audit)).phase,'preview')
  }
 }
})
test('unknown, missed, absent, expired and unlinked evidence retain uncertainty',()=>{
 const s=sample()
 assert.equal(core(s).uncertain,false)
 assert.equal(lineCoreAssessment(targets,s,false,false).uncertain,true)
 const stale=lineCoreAssessment(targets,s,true,true)
 assert.ok(stale.rows.every(x=>x.gap&&!x.counts))
 for(const changed of [{skipped:1},{status:'partial'},{apps:[]},{apps:null}]){
  assert.ok(core({...s,...changed}).rows.every(x=>x.gap))
 }
 s.apps[0].missing=2;s.apps[1].unknown=1;s.apps[2].proxy=0
 assert.deepEqual(core(s).rows.map(x=>x.gap),['未定 2','未定 1','无样本'])
 assert.equal(lineDrillPlan(review(),core(s)).review,true)
})
test('blocked candidates cannot be promoted by start or confirm',()=>{
 const bad=fixture();bad.nodes[1].type='direct'
 const cycle=fixture();cycle.groups[0].members.push('g1');cycle.groups[0].total++
 for(const preflight of [review(bad),review(cycle,{},'g1'),review(null),
  ...[{pending:true},{age:301},{match:false},{ready:false}].map(extra=>review(fixture(),extra))]){
  const plan=lineDrillPlan(preflight,core())
  assert.equal(lineDrillStep(begin(plan),'confirm',100001,401).phase,'preview')
 }
})
test('simulation changes only an isolated value and cannot be confirmed twice',()=>{
 const proxy=fixture(),plan=lineDrillPlan(review(proxy),core())
 const run=begin(Object.freeze(plan))
 assert.equal(run.selected,'n2')
 assert.equal(plan.selected,'n1')
 assert.deepEqual(proxy,fixture())
 const result=lineDrillStep(run,'confirm',119999,20399)
 assert.equal(result.phase,'confirmed')
 assert.equal(result.selected,'n2')
 assert.equal(lineDrillStep(result,'cancel',120000,20400),result)
})
test('deadline is enforced on action even without timer ticks, on both clocks',()=>{
 const run=begin(lineDrillPlan(review(),core()))
 assert.equal(lineDrillStep(run,'tick',110000,10400).remaining,10000)
 for(const [now,tick,reason] of [[120000,400,'timeout'],[100000,20400,'timeout'],[99999,500,'clock'],[101000,399,'clock']]){
  const result=lineDrillStep(run,'confirm',now,tick)
  assert.equal(result.reason,reason)
  assert.equal(result.selected,'n1')
  assert.equal(result.phase,'reverted')
 }
})
test('cancel, invalidation and close restore the original choice exactly once',()=>{
 const run=begin(lineDrillPlan(review(),core()))
 for(const reason of ['cancel','refresh','failed','expired','path','draft','closed','simulate']){
  const result=lineDrillStep(run,reason,100001,401)
  assert.equal(result.reason,reason)
  assert.equal(result.selected,'n1')
  assert.equal(lineDrillStep(result,'confirm',100002,402),result)
 }
})
test('selected group shows only its observed exits, never inherited parent or unrelated traffic',()=>{
 const counts=(proxy,direct=0)=>({proxy,direct,unknown:0,reject:0})
 const apps=[
  {app:0,...counts(2,1),missing:1,linked:3,groupRoutes:[counts(2),counts(2,1)]},
  {app:1,...counts(1),missing:0,linked:0,groupRoutes:[counts(0),counts(0)]},
  {app:2,...counts(0),missing:0,linked:0,groupRoutes:[counts(0),counts(0)]}
 ]
 const s={status:'ok',apps,skipped:2,proxy:{groups:[{id:'g1'},{id:'g2'}]}}
 const one=lineGroupUsage(s,'g1',false)
 assert.equal(one.total,2)
 const expanded={...s,apps:apps.concat(Array.from({length:7},(_,i)=>({app:i+3,...counts(3,1),missing:0,linked:4,groupRoutes:[counts(3,1),counts(0)]})))}
 assert.deepEqual(lineGroupUsage(expanded,'g1',false),one)
 assert.equal(lineGroupUsage({...s,apps:[...expanded.apps,{}]},'g1',false).rows,undefined)
 assert.equal(one.unlinked,2)
 assert.equal(one.skipped,2)
 assert.equal(one.rows[0].counts.direct,0)
 assert.equal(one.rows[1].size,1)
 assert.equal(one.rows[2].size,0)
 assert.equal(lineGroupUsage(s,'g2',false).rows[0].counts.direct,1)
 assert.equal(lineGroupUsage(s,'g1',true).rows,undefined)
 assert.equal(lineGroupUsage(s,'g3',false).rows,undefined)
 assert.equal(lineGroupUsage({...s,status:'partial'},'g1',false).rows,undefined)
 assert.equal(lineGroupUsage({...s,status:'empty'},'g1',false).rows,undefined)
 const next={...s,apps:[{...apps[0],groupRoutes:[counts(0),counts(2,1)]},...apps.slice(1)]}
 assert.equal(lineGroupUsage(next,'g1',false).total,0)
 delete next.apps[0].groupRoutes
 assert.equal(lineGroupUsage(next,'g1',false).rows,undefined)
})
test('the modal renders aliases and blocks rehearsal when no draft is readable',()=>{
 const calls=[]
 const browser={
  proxyView:{current:{at:Date.now(),proxy:fixture(),counts:context.counts}},
  state:{active:[{}]},reference:['match'],snapshot:'',loading:false,problem:'',hide:true,modalKind:'',
  trialCore:['ChatGPT.exe','Codex.exe','codex-app-server.exe'],proxyApps:['ChatGPT','Codex','codex-app-server'],
  proxyDraftContext:()=>({draft:null,linked:false}),routesByName:{},setInterval:()=>1,
  lineGroupUsage,lineCoreAssessment,lineDrillPlan,lineDrillStep,
  proxyEvidence:()=>"",proxyAlias:id=>({'g1':'策略组 01','n1':'节点 01','n2':'节点 02'}[id]||'未读取'),
  esc:String,tag:title=>title,button:(key,label)=>`${key} ${label}`,
  dialog:(kind,title,body,actions)=>{browser.modalKind=kind;calls.push({kind,title,body,actions})},
  close:()=>calls.push('close'),go:page=>calls.push(page)
 }
 vm.createContext(browser)
 vm.runInContext(fs.readFileSync(require.resolve('../console/line-safety.js'),'utf8'),browser)
 vm.runInContext(fs.readFileSync(require.resolve('../console/line-review.js'),'utf8'),browser)
 vm.runInContext("openLineReview('g1','n2')",browser)
 const [{kind,title,body,actions}]=calls
 assert.equal(kind,'lineReview')
 assert.equal(title,'线路切换风险预检')
 for(const value of ['策略组 01','节点 01','节点 02','21 ms','内存快照'])assert.ok(body.includes(value))
 assert.ok(actions.includes('lineReview:health 前往健康中心')&&actions.includes('演练已阻止'))
 vm.runInContext("lineReviewAction('lineReview:start')",browser)
 vm.runInContext("lineReviewAction('lineReview:health')",browser)
 assert.deepEqual(calls.slice(1),['close',11])
})

const {inspectLineSafety,lineSafetyPin,lineSafetyDiff}=require('../console/line-safety.js')
function safetyInput(){
 const s=sample()
 return {
  context:{...context,localFresh:true,forward:1,mihomo:'运行中'},
  sample:{...s,proxy:fixture()},core:core(s),
  local:{counts:[3,0,0,0,0],more:0,apps:s.apps.map(({app})=>({app,via:1,other:0,v6:0,v6Other:0,unknown:0}))},
  preflight:review(),returnTypeKnown:true
 }
}
const states=input=>Object.fromEntries(inspectLineSafety(input).map(r=>[r.id,r.status]))
test('no combination of historical observations can establish end-to-end protection or an independent rollback',()=>{
 const input=safetyInput()
 const checks=states(input)
 assert.equal(Object.keys(checks).length,15)
 for(const id of ['mapping','protocols','rollback'])assert.equal(checks[id],'unknown')
 for(const id of ['path','pending','snapshot','service','local','link','app0','app1','app2','traffic','candidate','original'])assert.equal(checks[id],'ok',id)
 assert.equal(begin(lineDrillPlan(input.preflight,input.core)).phase,'waiting')
 assert.equal(states(input).rollback,'unknown')
})
test('a service failure, pending recovery, drift and stale readings have separate outcomes',()=>{
 for(const [change,id,expected] of [
  [{pending:true},'pending','blocked'],[{forward:0},'service','blocked'],[{mihomo:'未运行'},'service','blocked'],
  [{mihomo:null},'service','unknown'],[{local:'drift'},'path','blocked'],[{match:false},'app0','unknown'],
  [{localFresh:false},'app1','unknown'],[{stale:true},'traffic','unknown'],[{stale:true},'original','unknown'],
  [{counts:null},'traffic','unknown'],[{stale:true},'snapshot','unknown']
 ]){
  const input=safetyInput()
  Object.assign(input.context,change)
  assert.equal(states(input)[id],expected,id)
 }
})
test('independent app evidence covers missing observations, cross-interface routes and direct egress',()=>{
 const input=safetyInput()
 input.local.apps[0].via=0
 input.local.apps[1].v6Other=1
 input.sample.apps[2].direct=1
 input.core=core(input.sample)
 const result=states(input)
 assert.deepEqual([result.app0,result.app1,result.app2],['unknown','blocked','blocked'])
 input.local=null;input.sample=null
 assert.equal(states(input).app2,'unknown')
})
test('candidate risk and original fallback evidence never share the same result',()=>{
 for(const [change,expected] of [[{alive:false},'blocked'],[{type:'direct'},'blocked'],[{age:286},'unknown'],[{age:285},'ok']]){
  const input=safetyInput()
  Object.assign(input.sample.proxy.nodes[0],change)
  input.preflight=review(input.sample.proxy)
  assert.equal(states(input).original,expected)
  assert.equal(states(input).candidate,'ok')
 }
 const input=safetyInput()
 input.preflight=review(input.sample.proxy,{},'n3')
 assert.equal(states(input).candidate,'blocked')
})
test('pinned status excludes selector identifiers and details, missing evidence remains unknown',()=>{
 const input=safetyInput()
 const rows=inspectLineSafety(input)
 const pin=lineSafetyPin(rows)
 assert.equal(Object.keys(pin).length,13)
 assert.ok(Object.isFrozen(pin)&&!pin.original&&!pin.candidate)
 assert.ok(Object.values(pin).every(x=>['ok','blocked','unknown'].includes(x)))
 input.context.stale=true
 const changed=lineSafetyDiff(inspectLineSafety(input),pin).filter(r=>r.changed)
 assert.ok(changed.some(r=>r.id==='app1'&&r.previous==='ok'&&r.status==='unknown'))
 assert.ok(changed.every(r=>r.id!=='original'&&r.id!=='candidate'))
 assert.equal(pin.snapshot,'ok')
})

function healthContext(){
 const sandbox={document:{addEventListener(){}},TextEncoder,clearTimeout(){},setTimeout(){},
  resetLineSafety(){},invalidateLineReview(){},withSlots:require('../console/coverage.js').withSlots,lineAgeLimit:300,lineProxyTypes:new Set(['trojan']),lineReviewContext:()=>({age:0})}
 vm.createContext(sandbox)
 vm.runInContext(fs.readFileSync(require.resolve('../console/proxy.js'),'utf8')+`
 this.points=delayPoints
 this.reset=()=>proxyUpdate(null,true)
 this.measure=(delay,age=0,alive=true,name='Sample-A',id='n1',type='trojan')=>{
  const n={type,id,delay,age,alive}
  proxyUpdate({at:Date.now(),proxy:{groups:[],nodes:[n]}},false,[name])
  return lineHealth(n)
 }`,sandbox)
 return sandbox
}
test('line health: latency knots, age, unknown, unmeasured and excluded exits',()=>{
 const h=healthContext()
 for(const [ms,score] of [[1,40],[80,40],[130,35],[180,30],[265,22.5],[350,15],[575,9.5],[800,4],[801,0]])
  assert.equal(h.points(ms),score)
 for(const [age,score] of [[300,100],[301,92],[900,92],[901,84]]){
  h.reset();assert.equal(h.measure(50,age).score,score)
 }
 assert.equal(h.measure(1,0,false).score,0)
 assert.equal(h.measure(null,null,null).label,'待采样')
 h.reset();assert.equal(h.measure(50,1,null).score,60)
 h.reset();assert.equal(h.measure(null,null,true).score,40)
 for(const type of ['direct','reject','rejectdrop'])assert.equal(h.measure(1,1,true,'Sample-B','n1',type),null)
})
test('line health: rolling jitter, survival, alias rotation and reset',()=>{
 const h=healthContext()
 h.measure(40)
 assert.equal(h.measure(60).score,100)
 assert.equal(h.measure(70).score,99)
 assert.equal(h.measure(40,0,true,'Sample-A','n4').times.length,4)
 assert.equal(h.measure(60,0,true,'Sample-B','n4').times.length,1)
 h.reset();h.measure(40,1,false)
 assert.equal(h.measure(40).score,80)
 for(let i=0;i<16;i++)assert.ok(h.measure(55).times.length<=12)
 assert.equal(h.measure(50,0,true,'').times.length,1)
 assert.equal(h.measure(50,0,true,'').times.length,1)
 h.reset();assert.equal(h.measure(260).times.length,1)
 assert.equal(h.measure(40).score,80)
})
