'use strict'
const test=require('node:test')
const assert=require('node:assert/strict')
const {coverageBytes,coveragePoint,covFormat,coverage,coverageRecord,coverageReset}=require('../console/coverage.js')
const gw={status:'ok',counts:[5,1,0,2,1],skipped:1,udp:[1,2,0,4]}
const local={counts:[3,0,1,0,0],apps:[{via:4,other:0,v6:2,unknown:1,v6Other:1},{via:6,other:0,v6:0,unknown:0,v6Other:0}]}
test('zero bytes, missing metrics and partially measured rows differ',()=>{
 assert.equal(coverageBytes([],'upload'),null)
 assert.equal(coverageBytes([{measured:0,download:0}],'download'),null)
 assert.equal(coverageBytes([{measured:1,download:0}],'download'),0)
 assert.equal(coverageBytes([{measured:0,upload:199},{measured:2,upload:51},{measured:1,upload:10}],'upload'),61)
 assert.equal(covFormat(0),'0 B')
 assert.equal(covFormat(null),'—')
 assert.equal(covFormat(12582912),'12.00 MiB')
})
test('byte totals do not overflow safe integer range',()=>{
 for(const n of [Number.MAX_SAFE_INTEGER,Infinity,NaN,-4,0.1,null]){
  assert.equal(coverageBytes([{measured:1,download:1},{measured:1,download:n}],'download'),null)
 }
})
test('gateway classification keeps UDP separate from all TCP buckets',()=>{
 assert.deepEqual(coveragePoint(1,gw,17),{at:17,main:5,values:[1,0,4],extra:2,warning:true})
 assert.equal(coveragePoint(1,{...gw,counts:[4,0,0,0,0],skipped:0},17).warning,true)
 assert.equal(coveragePoint(1,{...gw,udp:null},17).extra,null)
 assert.equal(coveragePoint(1,{...gw,status:'partial'},17).main,5)
})
test('local observations count connections, not unique targets',()=>{
 assert.deepEqual(coveragePoint(0,local,20),{at:20,main:10,values:[0,2,1],extra:1,warning:true})
 assert.equal(coveragePoint(0,{...local,apps:[...local.apps,{via:0,other:0,v6:1,unknown:0,v6Other:null}]},20).extra,null)
})
test('unavailable observations are gaps rather than zeros',()=>{
 for(const x of [null,{error:true},{status:'empty',counts:null},{status:'missing',counts:gw.counts}]){
  assert.equal(coveragePoint(1,x,12).values,null)
 }
 assert.equal(coveragePoint(0,{counts:[0,0,0,0,0]},12).values,null)
})
test('source histories remain independent, bounded and reset together',()=>{
 coverageReset()
 for(let i=0;i<140;i++)coverageRecord(0,local,i)
 coverageRecord(1,gw,35)
 assert.equal(coverage.rows[0].length,120)
 assert.equal(coverage.rows[0][0].at,20)
 assert.equal(coverage.rows[1].length,1)
 assert.equal(coverage.rows[1][0].at,35)
 assert.ok(coverage.rows.flat().every(x=>!x.apps&&!x.proxy&&!x.counts))
 coverageReset()
 assert.deepEqual(coverage.rows,[[],[]])
})

test('watched slots retain sample identities without serializing names',()=>{
 const {cleanAppName,validSlots,appCaption,withSlots}=require('../console/coverage.js')
 const base=['ChatGPT','Codex','codex-app-server']
 const extras=['chrome','Code','Telegram','One','Two','Three','Four']
 assert.equal(cleanAppName(' Code.EXE '),'Code')
 for(const raw of ['not good','a|b','a,b','a;','*','bad\n','a'.repeat(49)])assert.equal(cleanAppName(raw),'')
 for(const n of [3,6,7,8,9,10]){
  const names=[...base,...extras.slice(0,n-3)]
  assert.equal(validSlots(names),true)
  const snap=withSlots({apps:names.map((_,app)=>({app}))},names)
  const original=names.slice()
  names.reverse()
  for(let i=0;i<n;i++){
   assert.equal(appCaption(snap,i,false),original[i])
   assert.equal(appCaption(snap,i,true),i<3?base[i]:'自定义应用 '+(i-2))
  }
  assert.equal(JSON.stringify(snap),JSON.stringify({apps:snap.apps}))
 }
 assert.equal(validSlots([...base,...extras,'extra']),false)
 assert.equal(validSlots([...base,'codex']),false)
 assert.equal(appCaption({},3,false),'自定义应用 1')
})
