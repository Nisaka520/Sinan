'use strict'
const {test}=require('node:test')
const assert=require('node:assert/strict')
const {inspectInsights}=require('../console/insight-engine')

const now=1800000000000
const sample=()=>({
 now,reference:'match',localChecks:['adapter','route','dns','recovery'].map(id=>({id,status:'ok'})),
 local:{at:now,counts:[2,0,0,0,0],more:0,ipv6:[0,0,0,0,0],
  apps:[{v6:0,v6Other:0,udp4:2,udp6:0}]},
 gateway:{at:now,status:'ok',counts:[2,0,0,0,0,1,0,0,1,0],size:2,skipped:0,udp:[2,0,0,0],
  cpu:20,stats:[1,0,null,null,45,30],states:['运行中']},
 localHistory:[],
 gatewayHistory:[]
})
const index=input=>Object.fromEntries(inspectInsights(input).map(card=>[card.id,card]))

test('fixed output contract and no positive result without data',()=>{
 const cards=inspectInsights()
 assert.deepEqual(cards.map(c=>c.id),['baseline','recovery','adapter','dns','tcp','ipv6','udp','egress','domain','service','resources','trend'])
 for(const card of cards){
  assert.deepEqual(Object.keys(card),['id','status','title','evidence','cause','steps','target'])
  assert.equal(card.status,'unknown')
  assert.ok(card.steps.length>=2&&card.steps.length<=3)
  assert.match(card.target,/^(overview|rescue|guard|coverage|apps|trend|gateway|proxy|health)$/)
 }
})

test('expired, future and mismatched readings cannot confirm network coverage',()=>{
 for(const patch of [{at:now-300001},{at:now+1},{at:null}]){
  const data=sample()
  Object.assign(data.local,patch)
  Object.assign(data.gateway,patch)
  for(const key of ['tcp','ipv6','udp','egress','domain','service','resources'])assert.equal(index(data)[key].status,'unknown',key)
 }
 const data=sample()
 data.reference='gateway'
 assert.equal(index(data).baseline.status,'blocked')
 for(const key of ['tcp','ipv6','udp','egress','domain','service','resources'])assert.equal(index(data)[key].status,'unknown',key)
})

test('later watch failures supersede earlier path and trend evidence',()=>{
 for(const [field,code,status] of [['localFinding','drift','blocked'],['localFinding','read','unknown'],['gatewayFinding','path','blocked']]){
  const input=sample()
  input[field]={code}
  if(field==='gatewayFinding')input.gateway=null
  const rows=index(input)
  assert.equal(rows.baseline.status,status)
  for(const id of ['adapter','dns','tcp','ipv6','udp','domain','egress','trend'])assert.equal(rows[id].status,'unknown',id)
 }
})

test('five-minute limit, read errors and unavailable gateway are handled explicitly',()=>{
 const input=sample()
 input.local.at=input.gateway.at=now-300000
 assert.equal(index(input).tcp.status,'ok')
 assert.equal(index(input).service.status,'ok')
 input.gateway.status='auth'
 assert.equal(index(input).egress.status,'blocked')
 assert.match(index(input).egress.evidence,/认证/)
 input.local={error:true}
 const rows=index(input)
 assert.equal(rows.baseline.status,'unknown')
 assert.equal(rows.egress.status,'unknown')
 assert.equal(rows.egress.target,'guard')
 input.local=sample().local
 input.gateway=null
 assert.equal(index(input).egress.target,'gateway')
})

test('verified TCP and domain samples differ from unmatched, empty and partial samples',()=>{
 const data=sample()
 assert.equal(index(data).egress.status,'ok')
 assert.equal(index(data).domain.status,'ok')
 data.gateway.counts=[1,0,0,0,1,1,0,0,1,0]
 assert.equal(index(data).egress.status,'review')
 assert.equal(index(data).domain.status,'unknown')
 data.gateway.status='partial'
 data.gateway.counts=[0,0,0,1,1,1,0,0,0,0]
 assert.equal(index(data).egress.status,'review')
 assert.equal(index(data).udp.status,'unknown')
 data.gateway.status='empty'
 assert.equal(index(data).egress.status,'unknown')
 data.local.counts=[0,0,0,2,0]
 assert.equal(index(data).tcp.status,'unknown')
})

test('IPv6 other interfaces, source-wide UDP and resource pressure use scope-specific evidence',()=>{
 const data=sample()
 data.local.apps=[{v6:2,v6Other:null,udp4:2,udp6:0},{v6:1,v6Other:1,udp4:0,udp6:0}]
 data.local.ipv6=[2,1,0,1,3]
 data.gateway.udp=[0,4,0,0]
 data.gateway.stats[5]=90
 data.gateway.cpu=null
 const cards=index(data)
 assert.equal(cards.ipv6.status,'review')
 assert.match(cards.ipv6.evidence,/至少 1/)
 assert.equal(cards.udp.status,'review')
 assert.match(cards.udp.cause,/应用归属未知/)
 assert.equal(cards.resources.status,'review')
 assert.match(cards.resources.evidence,/CPU 未读取/)
})

test('trends require current populated points from both sources and report gaps',()=>{
 const data=sample()
 const point=(at,values=[0,0,0])=>({at,values,main:1,extra:0,warning:false})
 data.localHistory=[point(now-60000),point(now)]
 assert.equal(index(data).trend.status,'unknown')
 data.gatewayHistory=[point(now-120000),point(now)]
 assert.equal(index(data).trend.status,'ok')
 data.gatewayHistory.push(point(now,null))
 assert.equal(index(data).trend.status,'unknown')
 assert.match(index(data).trend.evidence,/缺失 1 次/)
 data.localHistory.push(point(now,[1,0,0]))
 assert.equal(index(data).trend.status,'review')
})

test('prose omits all original addresses, status messages and nonnumeric fields',()=>{
 const data=sample()
 const secret='secret.example <script> 10.22.33.44'
 data.local.apps[0].udp4=secret
 data.local.detail=secret
 data.gateway.states[0]=secret
 data.gateway.cpu=secret
 data.gateway.host=secret
 data.gatewayFinding={code:'audit',title:secret,level:secret}
 data.localFinding={code:'read',title:secret}
 assert.doesNotMatch(JSON.stringify(inspectInsights(data)),/secret|script|10\.22\.33\.44/)
})
