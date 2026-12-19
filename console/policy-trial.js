'use strict'
// Shared validation set: the three process names already used by ConnectionSummary.ps1.
const trialCore=['ChatGPT.exe','Codex.exe','codex-app-server.exe']
const isTrialCore=name=>trialCore.some(s=>s.toLowerCase()===name.toLowerCase())
function trialExpectations(extra){
 const list=trialCore.map(name=>({name,target:'PROXY'}))
 if(extra.length>4096)throw Error('验证清单最多 4096 个字符。')
 for(const [i,line] of extra.split(/\r?\n/).entries()){
  if(!line.trim())continue
  if(list.length>=16)throw Error('最多补充 13 个应用。')
  const parts=line.trim().split(/[,，]/),name=parts[0].trim(),target=parts[1]?.trim().toUpperCase()
  if(parts.length!==2||!processPattern.test(name)||name.includes('..')||!Object.hasOwn(routesByName,target))
   throw Error('第 '+(i+1)+' 行需要有效的 .exe 文件名和 DIRECT、PROXY 或 REJECT。')
  if(list.some(x=>x.name.toLowerCase()===name.toLowerCase()))throw Error('第 '+(i+1)+' 行与已有应用重复。')
  list.push({name,target})
 }
 return list
}
function trialPatch(model){
 const next=cloneRules(model),changes=[]
 for(const name of trialCore){
  const r=next.rules.find(x=>x.name.toLowerCase()===name.toLowerCase())
  if(r?.enabled&&r.target==='PROXY')continue
  changes.push({name:r?.name||name,was:r?(r.enabled?'':'停用 · ')+routesByName[r.target]:'默认 · '+routesByName[next.fallback],added:!r})
  if(r)Object.assign(r,{target:'PROXY',enabled:true})
  else next.rules.push({name,target:'PROXY',enabled:true})
 }
 const shortage=Math.max(0,next.rules.length-32)
 return {changes,shortage,next:shortage?null:validPolicy(next)}
}
function policyTrial(before,after,extra,source){
 const expected=trialExpectations(extra)
 const slots=new Map()
 function assign({name,target}){
  const key=name.toLowerCase()
  if(!slots.has(key))slots.set(key,{slot:slots.size+1,name})
  return {slot:slots.get(key).slot,target}
 }
 // Only enabled rules receive slots. Keep one mapping across both drafts.
 const goals=expected.map(assign)
 const project=d=>({fallback:d.fallback,rules:validPolicy(d).rules.filter(r=>r.enabled).map(assign)})
 const sample={schema:'RouteDeck.PolicyTrial/1',source,before:project(before),after:project(after),expected:goals}
 const rows=[...slots.values()].map(({slot,name})=>{
  const from=routeLookup(before,name),to=routeLookup(after,name),goal=goals[slot-1]?.target
  return {slot,name,from,to,goal,core:slot<=3,changed:from.target!==to.target,miss:!!goal&&goal!==to.target}
 })
 const formats=[0,1].map(format=>[before,after].every(d=>{
  try{
   const parsed=parsePolicy(showPolicy(d,format),format)
   return ruleWire(parsed)===ruleWire({fallback:d.fallback,rules:d.rules.filter(x=>x.enabled)})&&
    rows.every(r=>routeLookup(parsed,r.name).target===routeLookup(d,r.name).target)
  }catch{return false}
 }))
 const encode=items=>items.map(x=>x.slot+':'+x.target)
 const wire=[sample.before,sample.after].map(d=>[d.fallback,...encode(d.rules)].join(',')).concat(encode(goals).join(',')).join('|')
 return {rows,formats,sample,wire,patch:trialPatch(after)}
}
