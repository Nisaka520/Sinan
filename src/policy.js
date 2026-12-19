'use strict'
const strategies={AUTO:'自动择优',A:'云端 A',B:'云端 B'}
const targets={DIRECT:'直连',PROXY:'共享代理',REJECT:'拒绝'}
const workloads=[
 {name:'browser.exe',rate:1040},{name:'meeting.exe',rate:435},
 {name:'sync.exe',rate:319},{name:'music.exe',rate:92}
]
const ruleName=/^[a-zA-Z0-9][a-zA-Z0-9_-]{0,35}\.exe$/i
function requireRule(name,action){
 if(!ruleName.test(name)||!Object.hasOwn(targets,action))throw Error('仅接受英文示例进程名与 DIRECT、PROXY 或 REJECT')
}
function parseRules(raw){
 if(raw.length>6000)throw Error('规则片段超长')
 const rules=[]
 let fallback=null
 for(const [i,source] of raw.split(/\r?\n/).entries()){
  if(!source.trim()||source.trim()==='rules:')continue
  if(fallback)throw Error('MATCH 必须是最后一行')
  const line=source.trim().replace(/^-\s+/,'')
  const [tag,val,target,...more]=line.split(',').map(x=>x.trim())
  if(tag==='MATCH'&&target===undefined&&Object.hasOwn(targets,val)){fallback=val;continue}
  if(tag!=='PROCESS-NAME'||more.length)throw Error('第 '+(i+1)+' 行不支持，仅允许 PROCESS-NAME 与 MATCH')
  requireRule(val,target)
  if(rules.some(r=>r.name===val.toLowerCase()))throw Error('存在重复进程规则')
  rules.push({name:val.toLowerCase(),target,enabled:true})
 }
 if(rules.length>32||(!rules.length&&!fallback))throw Error('规则为空或超过 32 条')
 return {rules,fallback:fallback||'DIRECT'}
}
class Policy {
 constructor(){
  this.group='AUTO'
  this.services={50:true,21:true,22:true}
  this.previous=null
  this.enabled=true
  this.previousRules=null
  this.applyRules(parseRules('PROCESS-NAME,browser.exe,PROXY\nPROCESS-NAME,meeting.exe,DIRECT\nPROCESS-NAME,sync.exe,PROXY\nMATCH,DIRECT'))
  this.previousRules=null
  this.seconds=0
  this.paused=false
  this.samples=[]
  this.totals={down:0,up:0,proxyDown:0,proxyUp:0,blocked:0}
 }
 state(){
  return {group:this.group,services:{...this.services}}
 }
 change(op,devices){
  const old=this.state()
  if(op==='restore'){
   if(!this.previous)throw Error('没有上一次策略')
   this.services={...this.previous.services};this.group=this.previous.group
   this.previous=null
   return
  }
  if(Object.hasOwn(strategies,op)){
   if(!this.endpoint(devices,op))throw Error('候选线路当前不可用，已保留原策略')
   this.group=op
  }else if([21,22,50].includes(op)){
   if(devices.get(op).status!=='up')throw Error('主机状态未确认，不能切换服务')
   this.services[op]=!this.services[op]
  }else throw Error('未知操作')
  this.previous=old
 }
 endpoint(devices,group=this.group){
  if(!this.services[50]||devices.get(50).status!=='up')return null
  const choices=group==='AUTO'?[21,22]:group==='A'?[21]:[22]
  return choices.find(id=>this.services[id]&&devices.get(id).status==='up')||null
 }
 plan(name){
  if(!this.enabled)return {target:'BYPASS',source:'客户端未启用'}
  const index=this.rules.findIndex(x=>x.enabled&&x.name===name.toLowerCase())
  return index<0?{target:this.fallback,source:'MATCH 默认规则'}:{target:this.rules[index].target,source:'第 '+(index+1)+' 条规则'}
 }
 ruleSet(){return {rules:this.rules.map(r=>({...r})),fallback:this.fallback}}
 applyRules(next){
  if(next.rules.length>32||!Object.hasOwn(targets,next.fallback))throw Error('规则上限为 32 条')
  const names=new Set()
  for(const r of next.rules){
   requireRule(r.name,r.target)
   if(names.has(r.name.toLowerCase()))throw Error('已存在同名规则，请直接编辑')
   names.add(r.name.toLowerCase())
  }
  if(this.rules)this.previousRules=this.ruleSet()
  this.rules=next.rules.map(r=>({...r,name:r.name.toLowerCase()}))
  this.fallback=next.fallback
 }
 export(){
  return ['rules:',...this.rules.filter(x=>x.enabled).map(r=>'  - PROCESS-NAME,'+r.name+','+r.target),'  - MATCH,'+this.fallback].join('\n')
 }
 tick(devices,offline,unverified=false){
  if(this.paused)return
  const t=++this.seconds
  const endpoint=unverified?null:this.endpoint(devices)
  const sample={t,down:0,up:0,proxyDown:0,proxyUp:0,blocked:0,apps:[]}
  for(const [i,app] of workloads.entries()){
   const plan=this.plan(app.name)
   const proxy=plan.target==='PROXY'
   const blocked=offline||plan.target==='REJECT'||(proxy&&!endpoint)
   const down=blocked?0:Math.round(app.rate*(1.25+0.44*Math.sin(t/6+i)+0.32*Math.cos(i+t/2.3)+0.4*Math.sin(t*1.7+i)))
   const up=blocked?0:Math.round((i===1?1.1:.24)*down*(.85+Math.sin(t*.36+i)*.3))
   sample.down+=down;sample.up+=up
   if(proxy){sample.proxyDown+=down;sample.proxyUp+=up}
   if(blocked)sample.blocked++
   sample.apps.push({...app,...plan,down,up,blocked,reason:offline?'网络中断':proxy&&!endpoint?'无可用出口':plan.target==='REJECT'?'规则拒绝':''})
  }
  for(const key of Object.keys(this.totals))this.totals[key]+=sample[key]
  this.samples.push(sample)
  if(this.samples.length>120)this.samples.shift()
 }
}
if(typeof module!=='undefined')module.exports={Policy,parseRules,requireRule}
