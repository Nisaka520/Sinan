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
 return {level,title,reasons,unverified,current,candidate,dependents,age}
}

function lineReviewContext(sample){
 const age=Number.isFinite(sample?.at)?(Date.now()-sample.at)/1000:null
 const recent=typeof observation==='object'?observation:null
 let local=typeof watch==='object'?watch.local.finding?.code:null
 if(recent?.error)local='read'
 else if(recent?.counts){
  const elapsed=Date.now()-recent.at
  local=elapsed<0||elapsed>300000?'stale':recent.counts[1]?'other':
   recent.apps?.some(a=>a.v6Other>0)?'v6other':recent.counts[2]||recent.ipv6?.[4]?'v6':
   !recent.ipv6||recent.more||recent.counts[3]||recent.counts[4]?'scope':null
 }
 return {match:reference[0]==='match',pending:snapshot==='pending',ready:!!state&&!loading&&!problem,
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
 const alias=id=>esc(id?proxyAlias(id):'未读取')
 const measured=selection.delay===null?'未读取':selection.delay+' ms'
 const elapsed=selection.age===null?'时间未知':Math.floor(selection.age)+' 秒前'
 const health=selection.alive===false?'快照标记为失活':selection.alive!==true?'状态待核实':
  selection.delay===null?'无可核对的延迟历史':'快照标记为可用'
 return `<section class="lineReviewCard"><small>${title}</small><h3>${alias(selection.id)}</h3>
  <span>${lineTypeLabel(selection.type)}</span>
  ${selection.exitId&&selection.exitId!==selection.id?`<span>样本终点　${alias(selection.exitId)} · ${lineTypeLabel(selection.exitType)}</span>`:''}
  <div class="lineReviewReading"><b>${measured}</b><small>${elapsed}</small></div><small>${health}</small></section>`
}
let lineDelayExpiry=Infinity
function lineReviewExpired(){return Date.now()>=lineDelayExpiry}
function openLineReview(groupId,candidateId){
 const sample=proxyView.current
 if(!sample?.proxy)return
 const preflight=inspectLine(sample.proxy,groupId,candidateId,lineReviewContext(sample))
 const age=preflight.candidate.age
 const node=sample.proxy.nodes.find(n=>n.id===preflight.candidate.exitId)
 lineDelayExpiry=age!=null&&age<=lineAgeLimit&&node?.delay?sample.at+(lineAgeLimit-node.age)*1000+1:Infinity
 const tone={blocked:'red',review:'amber',ok:'teal'}[preflight.level]
 const groups=preflight.dependents.map(id=>esc(proxyAlias(id))).join('、')
 const guard=preflight.reasons.some(x=>['interface','path','pending'].includes(x.code))
 const list=items=>`<ul>${items.map(item=>`<li>${item}</li>`).join('')}</ul>`
 const reasons=preflight.reasons.slice().sort((a,b)=>Number(b.level==='blocked')-Number(a.level==='blocked'))
 dialog('lineReview','线路切换风险预检',`<div class="lineReview">
  <div class="lineReviewHead"><div><strong>${esc(proxyAlias(groupId))}</strong><small>${preflight.age===null?'时间未知':`联查快照 · ${Math.floor(preflight.age)} 秒前`}</small></div>
   ${tag(preflight.title,tone)}</div>
  <div class="lineReviewCompare">${lineReviewCard('当前选择',preflight.current)}${lineReviewCard('候选选择',preflight.candidate)}</div>
  ${reasons.length?`<section><h3>预检依据</h3>${list(reasons.map(item=>esc(item.text)))}</section>`:''}
  ${groups?`<section><h3>可能受影响的策略组</h3><p>${groups}</p></section>`:''}
  <section><h3>尚未核实</h3>${list(preflight.unverified.map(esc))}</section>
  <p class="lineReviewNote">本次预检只读取内存快照。实际切换和出口均未经验证。</p></div>`,
  button(guard?'lineReview:guard':'lineReview:health',guard?'查看断网保护':'前往健康中心',guard?'shield':'pulse','textBtn'))
}
function lineReviewAction(key){
 if(modalKind!=='lineReview')return
 if(key==='lineReview:guard'){close();go(5)}
 if(key==='lineReview:health'){close();go(11)}
}
if(typeof module==='object'&&module.exports)module.exports={inspectLine}
