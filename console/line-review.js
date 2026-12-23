'use strict'
const lineAgeLimit=300
const lineProxyTypes=new Set([
 'shadowsocks','shadowsocksr','snell','socks5','http','vmess','vless','trojan','hysteria','hysteria2','wireguard',
 'tuic','ssh','mieru','anytls','sudoku','masque','trusttunnel','shadowquic','openvpn','tailscale','zerotier','easytier','gostrelay'
])
const lineGroupTypes=new Set(['selector','urltest','fallback','loadbalance','relay'])
const lineTypeOf=record=>typeof record?.type==='string'?record.type.toLowerCase():''
const lineId=id=>typeof id==='string'&&/^[gn][1-9]\d*$/.test(id)
const lineMembers=group=>Array.isArray(group?.members)?group.members:[]
const lineRefs=group=>new Set([...lineMembers(group),group.now])
const lineAge=age=>Number.isFinite(age)&&age>=0?age:null

function lineExit(id,groups,nodes,visited=new Set()){
 while(groups.has(id)){
  if(visited.has(id))return {node:null,issue:'cycle'}
  visited.add(id)
  const group=groups.get(id)
  const members=lineMembers(group)
  if(!lineId(group.now)||(!members.includes(group.now)&&!(group.total>members.length))||
     !lineGroupTypes.has(lineTypeOf(group)))return {node:null,issue:'unknown'}
  id=group.now
 }
 const node=nodes.get(id)||null
 return {node,issue:node?'':'unknown'}
}
function lineHasCycle(id,groups,active,done=new Set()){
 if(!groups.has(id)||done.has(id))return false
 if(active.has(id))return true
 active.add(id)
 const cyclic=[...lineRefs(groups.get(id))].some(member=>lineHasCycle(member,groups,active,done))
 active.delete(id)
 done.add(id)
 return cyclic
}
function lineDependents(id,groups){
 const seen=new Set([id]),pending=[id]
 const parents=new Map()
 for(const [parent,group] of groups){
  for(const member of lineRefs(group)){
   if(!groups.has(member))continue
   if(!parents.has(member))parents.set(member,[])
   parents.get(member).push(parent)
  }
 }
 for(const member of pending){
  for(const parent of parents.get(member)||[]){
   if(!seen.has(parent)){seen.add(parent);pending.push(parent)}
  }
 }
 return pending.slice(1)
}
function inspectLine(proxy,groupId,candidateId,context={}){
 const groups=new Map((Array.isArray(proxy?.groups)?proxy.groups:[]).filter(g=>lineId(g?.id)).map(g=>[g.id,g]))
 const nodes=new Map((Array.isArray(proxy?.nodes)?proxy.nodes:[]).filter(n=>lineId(n?.id)).map(n=>[n.id,n]))
 const group=groups.get(groupId)
 const age=lineAge(context.age)
 const reasons=[],unverified=[]
 const add=(code,level,text)=>reasons.push({code,level,text})
 const block=(code,text)=>add(code,'blocked',text)
 const review=(code,text)=>add(code,'review',text)
 if(context.ready===false)block('interface','本机接口尚未就绪，请先核对网卡。')
 if(context.match!==true)block('path','当前 IPv4 路径未匹配本机保护基准。')
 if(context.pending)block('pending','有待处理的恢复快照，请先在断网保护中核对。')
 if(context.local==='other')block('other','本机监测发现应用使用其他 IPv4 下一跳。')
 if(context.local==='v6other')block('v6other','本机监测发现 IPv6 目标的路由指向其他网卡。')
 if(context.local==='read'||context.local==='drift')block('localRead','本机路径核对未完成，请重新读取本机连接。')
 if(context.local==='stale')review('localAge','本机路径样本已超过 5 分钟，请重新核对。')
 if(context.udpDirect>0)review('udpDirect','网关见到同一来源地址的 UDP 直连，具体应用未知。')
 if(context.local==='v6'||context.local==='scope')review('coverage','本机监测发现 IPv6 或未核实的连接。')
 if(context.stale||age===null||age>lineAgeLimit)block('stale','联查快照已过期或时间无法确认，请重新联查。')

 const dependents=group?lineDependents(groupId,groups):[]
 const summarize=(id,exit)=>{
  const record=groups.get(id)||nodes.get(id)
  const node=exit.node
  const historyAge=lineAge(node?.age)
  return {id:lineId(id)?id:'',type:lineTypeOf(record),exitId:node?.id||'',exitType:lineTypeOf(node),
   alive:typeof node?.alive==='boolean'?node.alive:null,
   delay:lineAge(node?.delay),age:historyAge===null||age===null?null:historyAge+age}
 }
 const currentExit=lineExit(group?.now,groups,nodes,new Set(group?[groupId]:[]))
 const nextExit=lineExit(candidateId,groups,nodes,new Set(group?[groupId]:[]))
 const current=summarize(group?.now,currentExit),candidate=summarize(candidateId,nextExit)

 const selectorStart=reasons.length
 if(!group)block('group','快照中找不到该策略组。')
 else{
  if(lineTypeOf(group)!=='selector')block('selector','此组不属于手动选择型策略组。')
  if(group.total!==lineMembers(group).length||!Array.isArray(group.members)){
   block('members','该组的成员快照不完整，无法核对候选范围。')
  }
  if(!lineMembers(group).includes(candidateId))block('membership','候选未出现在该组的成员快照中。')
  if(group.now&&group.now===candidateId)block('current','该候选已被此策略组选用。')
  if(currentExit.issue==='cycle')review('currentCycle','当前选择链存在循环，当前出口待核实。')
  else if(currentExit.issue)review('currentUnknown','当前选择的最终节点尚未核实。')
 }

 if(groups.has(candidateId)){
  if(nextExit.issue==='cycle'||lineHasCycle(candidateId,groups,new Set(group?[groupId]:[]))){
   block('cycle','候选组的引用关系存在循环。')
  }
  review('nested','候选本身是策略组，其最终节点可能随子组策略变化。')
 }
 if(nextExit.issue==='unknown')block('candidate','快照不足以核实该候选的最终节点。')
 if(nextExit.node){
  const type=candidate.exitType
  if(['direct','pass','compatible'].includes(type))block('direct','候选指向直连或放行出口。')
  else if(['reject','rejectdrop'].includes(type))block('reject','候选指向拒绝出口，可能中断相关流量。')
  else if(!lineProxyTypes.has(type))review('protocol','候选协议尚未核实为本工具可识别的代理类型。')
  if(candidate.alive===false)block('inactive','候选节点在快照中标记为失活。')
  else if(candidate.alive===null)review('alive','候选节点的可用状态未知。')
  if(candidate.delay===null||candidate.age===null)review('delayMissing','候选没有可核对的延迟历史。')
  else if(candidate.age>lineAgeLimit)review('delayOld','候选的延迟历史已超过 5 分钟。')
 }
 if(dependents.length)review('dependents','其他策略组引用了此组，可能受选择变化影响。')
 if(proxy&&(proxy.totalGroups>groups.size||[...groups.values()].some(g=>g.total>lineMembers(g).length))){
  review('truncatedGroups','策略组快照有截断，影响范围可能更大。')
 }
 const selectorFindings=reasons.slice(selectorStart).filter(r=>!['currentCycle','currentUnknown'].includes(r.code))
 const domain=Array.isArray(context.counts)?context.counts[5]:null
 const viaDomain=Array.isArray(context.counts)?context.counts[8]:null
 const directDomain=Array.isArray(context.counts)?context.counts[9]:null
 if(Number.isInteger(directDomain)&&directDomain>0)block('domainDirect',`本次联查有 ${directDomain} 条相关域名样本直连。`)
 else if(Number.isInteger(domain)&&Number.isInteger(viaDomain)&&domain>0&&viaDomain>=0&&viaDomain<domain){
  review('domainUnknown',`有 ${domain-viaDomain} 条相关域名样本未确认走代理。`)
 }
 else if(!domain)review('domainMissing','本次联查没有可用于核对相关域名的样本。')
 const totals=context.counts||[]
 if(totals[1]>0&&!directDomain)block('sampleDirect','应用样本中有直连出口。')
 if(totals[2]>0)block('sampleReject','应用样本中有拒绝出口。')
 if(totals[3]+totals[4]>0||context.skipped>0)review('incomplete','有待核实、未匹配或未纳入的应用连接。')
 if(context.forward===0)block('forward','小主机的 IPv4 转发已关闭。')
 if(['失败','未运行'].includes(context.mihomo))block('service','小主机的 Mihomo 服务未正常运行。')
 unverified.push('代理出口、DNS 和 IPv6 的实际路径仍需独立核对。')

 const level=reasons.some(reason=>reason.level==='blocked')?'blocked':reasons.length?'review':'ok'
 const title={blocked:'预检未通过',review:'需人工复核',ok:'快照内未发现阻断项'}[level]
 return {level,title,reasons,selectorFindings,unverified,current,candidate,dependents,age}
}

function lineReviewContext(sample){
 const now=Date.now()
 const age=Number.isFinite(sample?.at)?(now-sample.at)/1000:null
 const recent=typeof observation==='object'?observation:null
 let local=typeof watch==='object'?watch.local.finding?.code:null
 const localFresh=!!recent?.counts&&!recent.error&&Number.isFinite(recent.at)&&recent.at<=now&&now-recent.at<=lineAgeLimit*1000
 if(recent?.error)local='read'
 else if(recent?.counts&&!['read','drift'].includes(local)){
  local=!localFresh?'stale':recent.counts[1]?'other':
   recent.apps?.some(a=>a.v6Other>0)?'v6other':recent.counts[2]||recent.ipv6?.[4]?'v6':
   !recent.ipv6||recent.more||recent.counts[3]||recent.counts[4]?'scope':null
 }
 const drift=!sample&&typeof watch==='object'&&watch.gateway.finding?.code==='path'
 return {match:reference[0]==='match'&&!drift,pending:snapshot==='pending',ready:state?.active?.length===1&&!loading&&!problem,localFresh,
  stale:age===null||age<0||age>lineAgeLimit,age,counts:sample?.counts,skipped:sample?.skipped,
  forward:sample?.stats?.[0],udpDirect:sample?.udp?.[1],mihomo:sample?.states?.[0],local}
}
const lineTypeLabels={
 selector:'Selector',urltest:'URLTest',fallback:'Fallback',loadbalance:'LoadBalance',relay:'Relay',
 direct:'DIRECT',reject:'REJECT',rejectdrop:'REJECT-DROP',hysteria2:'Hysteria2',wireguard:'WireGuard',
 shadowsocks:'Shadowsocks',shadowsocksr:'ShadowsocksR',vmess:'VMess',vless:'VLESS',tuic:'TUIC'
}
const lineTypeLabel=type=>Object.hasOwn(lineTypeLabels,type)?lineTypeLabels[type]:lineProxyTypes.has(type)?type.toUpperCase():'待核实'
function lineReviewCard(title,selection){
 const alias=id=>id?proxyAlias(id):'未读取'
 const measured=selection.delay===null?'未读取':selection.delay+' ms'
 const elapsed=selection.age===null?'时间未知':Math.floor(selection.age)+' 秒前'
 const health=selection.alive===false?'快照标记为失活':selection.alive!==true?'状态待核实':
  selection.delay===null?'无可核对的延迟历史':'快照标记为可用'
 return `<section class="lineReviewCard"><small>${title}</small><h3>${alias(selection.id)}</h3>
  <span>${lineTypeLabel(selection.type)}</span>
  ${selection.exitId&&selection.exitId!==selection.id?`<span>样本终点　${alias(selection.exitId)} · ${lineTypeLabel(selection.exitType)}</span>`:''}
  <div class="lineReviewReading"><b>${measured}</b><small>${elapsed}</small></div><small>${health}</small></section>`
}
let lineReview=null
const lineReasons={
 refresh:'联查快照已更新',failed:'联查失败或样本已失效',expired:'快照或线路延迟已过期',
 path:'本机路径或保护条件已变化',draft:'草稿或网关关联已变化',closed:'窗口已关闭',
 cancel:'已取消演练',timeout:'20 秒内未确认',clock:'计时异常',simulate:'模拟联查失败'
}
function lineReviewExpired(){return Date.now()>=lineReview.expiry}
function advanceLine(event){
 lineReview.plan=lineDrillStep(lineReview.plan,event,Date.now(),performance.now())
}
function disposeLineReview(reason='closed'){
 if(!lineReview)return
 clearInterval(lineReview.timer)
 if(lineReview.plan.phase==='waiting'){
  advanceLine(reason)
  toast(lineReasons[lineReview.plan.reason]+'，已回退模拟选择。网络未改变。')
 }else if(reason!=='closed')toast(lineReasons[reason]+'，请重新预检。')
 lineReview=null
}
function invalidateLineReview(reason){
 if(modalKind!=='lineReview')return
 disposeLineReview(reason)
 close()
}
function lineInputs(){
 const sample=proxyView.current
 const context=lineReviewContext(sample)
 const {draft,linked}=proxyDraftContext()
 const targets=trialCore.map(name=>draft?routeLookup(draft.model,name).target:null)
 const core=lineCoreAssessment(targets,sample,linked,context.stale)
 const wire=draft?ruleWire(draft.model):''
 return {context,draft,wire,core}
}
function lineEvidence(groupId,candidateId,inputs=lineInputs()){
 const preflight=inspectLine(proxyView.current.proxy,groupId,candidateId,inputs.context)
 const plan=lineDrillPlan(preflight,inputs.core)
 return {...inputs,preflight,plan}
}
function lineGroupPanel(sample,groupId,stale){
 const {note,total,rows,unlinked,skipped}=lineGroupUsage(sample,groupId,stale)
 if(note)return `<div class="groupUsage muted">本组关联 · ${note}</div>`
 const items=rows.map(({app,hits,size,counts:r})=>{
  const breakdown=[['代理',r.proxy],['直连',r.direct,'red'],['拒绝',r.reject,'red'],['未定',r.unknown,'amber']]
   .filter(([,n])=>n).map(([name,n,tone])=>`<span class="${tone||''}">${name} ${n}</span>`).join('　')
  return `<div data-usage="${app}"><b>${proxyApps[app]}</b><div>${hits?breakdown:size?'未见本组记录':'无样本'}</div></div>`
 }).join('')
 const gaps=[unlinked&&`${unlinked} 条未关联展示组`,skipped&&`${skipped} 条未纳入`].filter(Boolean)
 return `<section class="groupUsage" aria-label="本组关联应用">
  <div class="groupUsageHead"><strong>本组关联 · ${total} 条 TCP</strong><span>${gaps.length?'整份快照另有 '+gaps.join('、'):'仅统计本次连接链'}</span></div>
  <div class="groupUsageRows">${items}</div></section>`
}
function lineCoreTable({draft,core,wire}){
 const name=draft?(hide?'方案 '+(profiles.list.indexOf(draft)+1):esc(draft.name)):'无法读取草稿'
 const scope=core.linked?'已关联当前网关':'未核实网关关联'
 const changed=draft&&wire!==ruleWire(draft.base)?' · 含未保存修改':''
 const rows=core.rows.map(({target,counts,gap,divergence},i)=>{
  const observed=counts?`代理 ${counts.proxy}　直连 ${counts.direct}　拒绝 ${counts.reject}`:'—'
  const label=divergence?'存在偏差':gap||'均为代理'
  return `<tr data-core="${i}"><th scope="row">${proxyApps[i]}</th>
   <td class="${target==='PROXY'?'':'red'}">${routesByName[target]||'未知'}</td>
   <td class="${divergence?'red':''}">${observed}${proxyEvidence(counts)}</td>
   <td>${tag(label,divergence?'red':gap?'amber':'teal')}${divergence&&gap?' '+gap:''}</td></tr>`
 }).join('')
 return `<section class="lineCore"><h3>核心应用 · 均需代理</h3><p>${name} · ${scope}${changed}</p>
  <table><thead><tr><th>应用</th><th>草稿试算</th><th>全部出口 · TCP</th><th>样本核对</th></tr></thead>
  <tbody>${rows}</tbody></table>
  <p>组号仅表示本次连接链中的记录，嵌套组可重复计数，无法预测切换后的出口。</p></section>`
}
function openLineReview(groupId,candidateId){
 const sample=proxyView.current
 if(!sample?.proxy||lineReview)return
 const evidence=lineEvidence(groupId,candidateId)
 const {preflight,core,draft,plan}=evidence
 const expiry=Math.min(...[preflight.current,preflight.candidate].map(choice=>{
  const node=sample.proxy.nodes.find(n=>n.id===choice.exitId)
  return choice.age!=null&&choice.age<=lineAgeLimit&&node?.delay?sample.at+(lineAgeLimit-node.age)*1000+1:Infinity
 }))
 const safety=lineSafetyRows(evidence)
 const reviewOnly=typeof liveFull==='function'&&liveFull()
 lineReview={reviewOnly,...evidence,sample,groupId,candidateId,expiry,masked:hide,safety}
 const tone=plan.blocked?'red':plan.review?'amber':'teal'
 const groups=preflight.dependents.map(proxyAlias).join('、')
 const guard=preflight.reasons.some(x=>['interface','path','pending'].includes(x.code))
 const list=items=>`<ul>${items.map(item=>`<li>${esc(item)}</li>`).join('')}</ul>`
 const reasons=preflight.reasons.slice().sort((a,b)=>Number(b.level==='blocked')-Number(a.level==='blocked')).map(r=>r.text)
 if(!plan.original)reasons.unshift(reviewOnly?'当前选择未知，请重新读取线路。':'当前选择未知，无法模拟回退。')
 if(core.observedBlocked)reasons.unshift('核心应用已观察到直连或拒绝。')
 if(core.draftBlocked)reasons.unshift(draft?'草稿未保护全部核心应用，请先在策略验证中核对。':'草稿不可读，无法核实代理要求。')
 const policy=draft&&!hide&&core.draftBlocked&&showPlanning()?button('lineReview:policy','策略验证','branch','textBtn'):''
 dialog('lineReview',reviewOnly?'线路变更前核对':'线路切换风险预检',`<div class="lineReview">
  <div class="lineReviewHead"><div><strong>${proxyAlias(groupId)}</strong><small>${preflight.age===null?'时间未知':`联查快照 · ${Math.floor(preflight.age)} 秒前`}</small></div>
   ${tag(plan.blocked?(reviewOnly?'核对未通过':'演练预检未通过'):plan.review?'需人工复核':reviewOnly?'核对通过':'可离线演练',tone)}</div>
  ${lineSafetyDetails(safety,reviewOnly)}
  <div class="lineReviewCompare">${lineReviewCard('当前选择',preflight.current)}${lineReviewCard('候选选择',preflight.candidate)}</div>
  ${groups?`<section><h3>可能受影响的策略组</h3><p>${groups}</p></section>`:''}
  ${lineGroupPanel(sample,groupId,evidence.context.stale)}
  ${lineCoreTable(evidence)}
  ${reasons.length?`<section><h3>预检依据</h3>${list(reasons)}</section>`:''}
  <p class="lineReviewNote">只读内存快照。${reviewOnly?'此处不会更改策略组。':'演练仅模拟选择和 20 秒回退。'}${preflight.unverified.map(esc).join('')}</p></div>`,
  button(guard?'lineReview:guard':'lineReview:health',guard?'查看断网保护':'前往健康中心',guard?'shield':'pulse','textBtn')+
  policy+(reviewOnly?'':button('lineReview:start',plan.blocked?'演练已阻止':'开始离线演练','clock','primary',plan.blocked)),button('dismiss','关闭'))
 lineReview.timer=setInterval(checkLineReview,500)
}
function checkLineReview(){
 const view=lineReview
 if(!view)return false
 if(proxyView.current!==view.sample){invalidateLineReview('refresh');return false}
 const evidence=lineEvidence(view.groupId,view.candidateId)
 const {preflight,draft,wire,core,context,plan}=evidence
 const prior=view.preflight
 let reason=''
 if(context.stale!==view.context.stale||view.context.localFresh&&!context.localFresh||lineReviewExpired())reason='expired'
 else if(draft!==view.draft||wire!==view.wire||core.linked!==view.core.linked||hide!==view.masked)reason='draft'
 else if(plan.blocked!==view.plan.blocked||preflight.current.id!==prior.current.id||preflight.candidate.exitId!==prior.candidate.exitId||
  JSON.stringify(preflight.reasons)!==JSON.stringify(prior.reasons)||JSON.stringify(core)!==JSON.stringify(view.core))reason='path'
 else if(JSON.stringify(lineSafetyRows(evidence))!==JSON.stringify(view.safety))reason='path'
 if(reason){invalidateLineReview(reason);return false}
 if(view.plan.phase==='waiting'){
  advanceLine('tick')
  if(view.plan.phase!=='waiting'){renderLineDrill();return false}
  $('lineCountdown').textContent=Math.ceil(view.plan.remaining/1000)
 }
 return true
}
function renderLineDrill(){
 const {plan,groupId}=lineReview
 const waiting=plan.phase==='waiting',confirmed=plan.phase==='confirmed'
 const status=waiting?'等待确认':confirmed?'已确认模拟选择':'已回退模拟选择'
 const detail=waiting?`<div class="lineClock"><b id="lineCountdown" role="timer">${Math.ceil(plan.remaining/1000)}</b> 秒后自动回退</div>
  <p>取消、关闭窗口或联查失效时，模拟选择将恢复为${proxyAlias(plan.original)}。</p>`:
  `<p role="status">${confirmed?'已在倒计时内确认。关闭后丢弃本次模拟结果。':lineReasons[plan.reason]+'，模拟选择已恢复。'}</p>`
 const actions=waiting?button('lineReview:simulate','模拟联查失败','alert','textBtn')+button('lineReview:confirm','确认模拟选择','check','primary'):''
 dialog('lineReview','线路切换 · 离线演练',`<div class="lineReview">
  <div class="lineReviewHead"><strong>${proxyAlias(groupId)}</strong>${tag(status,confirmed&&!plan.review?'teal':'amber')}</div>
  <div class="lineSimulation">${kv('演练前',proxyAlias(plan.original))}${kv('候选',proxyAlias(plan.candidate))}${kv('当前模拟值',proxyAlias(plan.selected))}</div>
  ${detail}${plan.review?'<strong class="amber">仍有待核对项，演练不会消除证据缺口。</strong>':''}
  ${waiting?'':lineSafetyDetails(lineReview.safety)}
  <p class="lineReviewNote">实际变更已锁定。演练不访问网关，不修改网络或草稿。</p></div>`,
  actions,waiting?button('lineReview:cancel','取消并回退'):button('dismiss','关闭'))
}
function lineReviewAction(key){
 if(modalKind!=='lineReview'||!checkLineReview())return
 const {plan,draft}=lineReview
 if(plan.phase==='preview'){
  if(key==='lineReview:guard'){close();go(5);return}
  if(key==='lineReview:health'){close();go(11);return}
  if(key==='lineReview:policy'&&draft&&!hide){
   close();profiles.view=4
   if(currentProfile()!==draft)pickProfile(profiles.list.indexOf(draft))
   go(10);return
  }
  if(lineReview.reviewOnly||key!=='lineReview:start'||plan.blocked)return
 }else if(plan.phase!=='waiting'||!['lineReview:confirm','lineReview:cancel','lineReview:simulate'].includes(key))return
 advanceLine(key.slice('lineReview:'.length))
 renderLineDrill()
}
if(typeof window!=='undefined'){
 window.addEventListener('pagehide',()=>invalidateLineReview('closed'))
 window.addEventListener('pageshow',checkLineReview)
}
if(typeof module==='object'&&module.exports)module.exports={inspectLine}
