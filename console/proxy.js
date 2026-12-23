'use strict'
// All group and node identifiers belong to one read. Never join aliases across snapshots.
const proxyView={current:null,tab:0,group:'',filter:0,sort:false,app:0,history:[],timer:0,previous:false,draft:null}
const proxyApps=['ChatGPT','Codex','codex-app-server']
const proxyTypes={selector:'手动选择',urltest:'自动测速组',fallback:'故障转移',loadbalance:'负载均衡',relay:'链式代理',
 hysteria2:'Hysteria2',hysteria:'Hysteria',vmess:'VMess',vless:'VLESS',trojan:'Trojan',tuic:'TUIC',wireguard:'WireGuard',
 shadowsocks:'Shadowsocks',shadowsocksr:'ShadowsocksR',socks5:'SOCKS5',ssh:'SSH',snell:'Snell',http:'HTTP',anytls:'AnyTLS',
 direct:'直连',reject:'拒绝',rejectdrop:'静默拒绝',other:'其他类型'}
const proxyType=t=>esc(proxyTypes[t]||t)
const proxyStale=()=>lineReviewContext(proxyView.current).stale
// Display only. Never merge these values into report, watch or proxy history objects.
let nodeLabels=new Map()
function proxyAlias(id){return esc(proxyName(id))}
function proxyName(id){
 if(!/^[ng][1-9]\d*$/.test(id||''))return '未知'
 if(!hide&&nodeLabels.has(id))return nodeLabels.get(id)
 return (id[0]==='g'?'策略组 ':'节点 ')+id.slice(1).padStart(2,'0')
}
// Anonymous IDs are snapshot-local. Only unique, validated names within the same
// protocol can join successive samples. No score or label is added to the wire model.
let lineSeries=new Map(),lineSamples=new WeakMap()
function collectLineSamples(data){
 const nodes=data?.nodes||[],next=new Map()
 lineSamples=new WeakMap()
 for(const node of nodes){
  if(!lineProxyTypes.has(node.type))continue
  const name=nodeLabels.get(node.id)
  const key=name&&nodes.filter(n=>nodeLabels.get(n.id)===name).length===1?node.type+'|'+name:null
  const rows=key&&lineSeries.get(key)||[]
  const current={alive:node.alive,delay:node.delay||null}
  const series=[...rows.slice(-11),current]
  lineSamples.set(node,series)
  if(key)next.set(key,series)
 }
 lineSeries=next
}
function delayPoints(ms){
 if(!ms||ms>800)return 0
 if(ms<=80)return 40
 if(ms<=180)return 40-(ms-80)/10
 if(ms<=350)return 30-(ms-180)*15/170
 return 15-(ms-350)*11/450
}
function lineHealth(node){
 if(!node||!lineProxyTypes.has(node.type))return null
 const rows=lineSamples.get(node)||[node]
 const known=rows.filter(r=>typeof r.alive==='boolean')
 const times=rows.map(r=>r.delay).filter(d=>d>0)
 if(node.alive==null&&!node.delay)return {score:null,label:'待采样',tone:'muted',times}
 const alive=node.alive===true?40*known.filter(r=>r.alive).length/known.length:0
 const age=proxyMeasurementAge(node)
 const fresh=!node.delay||age==null?0:age<=300?20:age<=900?12:4
 const range=times.length<2?0:Math.max(...times)-Math.min(...times)
 const stability=fresh*Math.max(0,1-Math.max(0,range-20)/200)
 const score=node.alive===false?0:Math.round(alive+delayPoints(node.delay)+stability)
 const [label,tone]=score>=85?['优','teal']:score>=65?['良','teal']:score>=40?['波动','amber']:['异常','red']
 return {score,label,tone,times}
}
function lineBadge(node){
 const h=lineHealth(node)
 if(!h)return ''
 const text=h.score==null?h.label:h.score+' '+h.label+(!node.delay?' · 未测速':'')
 return `<span class="lineBadge ${h.tone}" title="存活率 40 · 延迟 40 · 时效与稳定性 20">${text}</span>`
}
function lineTrend(node){
 const times=lineHealth(node)?.times.slice(-4)
 return times?.length>1?`<small class="lineTrend">最近 ${times.length} 次 · ${times.join(' → ')} ms</small>`:''
}
function proxyUpdate(sample,reset=false,labels=null,pending=false){
 nodeLabels.clear()
 if(sample?.proxy&&Array.isArray(labels)){
  const entries=[...sample.proxy.groups,...sample.proxy.nodes]
  if(entries.length===labels.length)entries.forEach(({id},i)=>{
   const name=labels[i]
   if(typeof name==='string'&&name.trim()&&new TextEncoder().encode(name).length<=48&&!/[\p{C}\p{Zl}\p{Zp}<>"]/u.test(name))nodeLabels.set(id,name)
  })
 }
 if(reset)lineSeries.clear()
 if(!pending)collectLineSamples(sample?.proxy)
 clearTimeout(proxyView.timer)
 invalidateLineReview(sample||reset?'refresh':'failed')
 if(reset)resetLineSafety()
 if(reset)Object.assign(proxyView,{history:[],tab:0,app:0,previous:false,draft:null})
 const v=proxyView
 if(sample&&v.current?.appNames?.join(',')!==sample.appNames?.join(','))v.app=0
 v.current=sample||null
 v.group=sample?.proxy?.groups[0]?.id||''
 v.filter=0;v.sort=false
 if(!sample)return
 v.previous=true
 v.history.unshift(withSlots({at:sample.at,status:sample.status,skipped:sample.skipped,size:sample.size,apps:sample.apps?.map(({groupRoutes,linked,...counts})=>counts)||null},sample.appNames))
 v.history.length=Math.min(60,v.history.length)
 if((!sample.proxy&&!sample.apps)||proxyStale())return
 // Re-evaluate freshness as each existing reading crosses the limit. Never poll the controller.
 const expires=sample.at+lineAgeLimit*1000+1
 const deadlines=[expires,...(sample.proxy?.nodes||[]).filter(n=>n.delay&&n.age!=null).map(n=>expires-n.age*1000)]
 function schedule(){
  const now=Date.now()
  const next=Math.min(...deadlines.filter(t=>t>now))
  if(!Number.isFinite(next))return
  v.timer=setTimeout(()=>{
   if(v.current!==sample)return
   if(modalKind==='lineReview'&&(proxyStale()||lineReviewExpired()))invalidateLineReview('expired')
   if(compact||page===0&&liveFull()&&!modalKind)draw()
   if(page===12){
    if(modalKind)watch.dirty=true
    else if(!document.hidden)proxyRedraw()
    else watch.dirty=true
   }
   schedule()
  },Math.max(1,next-now))
 }
 schedule()
}
function proxyRedraw(){
 const selector='.proxyGroups,.proxyMemberList,.proxyNodeList,.proxyRecordList,.lineSafetyList'
 const offsets=[...document.querySelectorAll(selector)].map(el=>el.scrollTop)
 const active=document.activeElement?.dataset.act
 draw()
 document.querySelectorAll(selector).forEach((el,i)=>el.scrollTop=offsets[i]||0)
 if(active)document.querySelector('[data-act="'+active+'"]')?.focus({preventScroll:true})
}
document.addEventListener('visibilitychange',()=>{
 if(!document.hidden&&page===12&&!modalKind&&(proxyView.current||proxyView.tab===4)){
  watch.dirty=false;proxyRedraw()
 }
})
function proxyMeasurementAge(node){
 return node?.age==null?null:node.age+Math.max(0,lineReviewContext(proxyView.current).age)
}
function proxyActions(){
 return button('page11','健康中心','pulse')+gatewayButtons('读取示例')
}
function proxyEmpty(){
 const failed={auth:'Mihomo 接口需要认证',missing:'小主机缺少 Python 3',partial:'代理表不可读',invalid:'代理响应不完整',unavailable:'本机代理接口不可达'}
 const g=proxyView.current
 const [title,desc,link]=gatewayBusy?['正在读取保护网关','等待本次只读联查完成。']:
  hide?['地址遮罩已开启','请先显示地址，再去原生窗口核实目标。']:
  reference[0]!=='match'?['请先核对保护路径','网卡、IPv4 网关和 DNS 顺序必须与保护基准一致。','page5']:
  g?[failed[g.status]||'没有取得策略组与节点快照','请核对小主机服务状态。无需为此开放局域网控制端口。','page4']:
  proxyView.previous?['联查未完成','上次的策略组与候选已失效。已采样的应用计数可在分流记录中查看。','page4']:
  ['等待首份线路快照',demo?'点击「读取示例」查看模拟策略组、节点延迟和按应用分类的记录。':'点击「读取线路」，在原生窗口确认保护网关后查询一次。也可以从健康中心授权定时联查。']
 return `<section class="panel proxyBlank">${icon('paths',30)}<h2>${title}</h2><p>${desc}</p>
 ${link?button(link,link==='page5'?'断网保护':'小主机状态','right','textBtn'):''}</section>`
}
function proxyDistribution(data){
 const values=data.nodes.filter(n=>lineProxyTypes.has(n.type)&&n.delay&&n.age!=null&&proxyMeasurementAge(n)<=lineAgeLimit&&!proxyStale()).map(n=>n.delay).sort((a,b)=>a-b)
 const count=values.length
 const median=count?(values[Math.floor((count-1)/2)]+values[Math.floor(count/2)])/2:null
 const ms=n=>n==null?'—':n+' ms'
 return [['近 5 分钟',count+' 项'],['最低',ms(values[0])],['中位数',ms(median)],['最高',ms(values[count-1])]]
}
function proxySummary(data){
 const g=proxyView.current
 const clipped=data.groups.length<data.totalGroups||data.nodes.length<data.totalNodes
 const distribution=proxyView.tab===1
 const cells=distribution?proxyDistribution(data):[['策略组',data.totalGroups],['节点与出口',data.totalNodes],['已选 TCP',g.size],['样本直连',g.counts?.[1]??'—']]
 return `<section class="panel proxySummary${distribution?' proxyStats':''}">${cells.map(([label,n],i)=>`<div><small>${label}</small><b class="${!distribution&&i===3&&n>0?'red':''}">${n}</b></div>`).join('')}
  <div class="proxyTime"><span>${tag(proxyStale()?'快照已过期':clipped?'部分展示':demo?'示例快照':'只读快照',proxyStale()||clipped?'amber':'teal')}</span>
  <time>${date(g.at)}</time></div></section>`
}
function proxyAgeLabel(n){
 if(n==null)return '时间未知'
 if(n<60)return '1 分钟内'
 if(n<3600)return Math.floor(n/60)+' 分钟前'
 if(n<86400)return Math.floor(n/3600)+' 小时前'
 return Math.floor(n/86400)+' 天前'
}
function proxyLatency(node){
 if(!node?.delay)return '<span class="proxyNoDelay">无记录</span>'
 const age=proxyMeasurementAge(node)
 const tone=age==null||age>lineAgeLimit||proxyStale()?'muted':node.delay>300?'amber':'teal'
 return `<div class="proxyDelay ${tone}"><b>${node.delay}<em> ms</em></b><span class="proxyTrack"><i style="width:${Math.max(2,Math.min(100,node.delay/5))}%"></i></span><small>${proxyAgeLabel(age)}</small></div>`
}
function proxyFlag(node){
 if(['reject','rejectdrop','direct'].includes(node.type))return tag(proxyType(node.type),'red')
 if(node.alive===true&&!node.delay)return tag('无历史','muted')
 if(node.alive==null)return tag('未报告','muted')
 return node.alive?tag('报告可用','teal'):tag('报告异常','amber')
}
function serviceRoute(data,group){
 const groups=data.groups
 if(!group){
  const children=new Set(groups.map(g=>g.now))
  const ranked=groups.filter(g=>g.now)
  const priority=g=>(children.has(g.id)?4:0)+(g.type==='selector'?0:g.type==='fallback'?1:g.type==='urltest'?2:3)
  group=ranked.sort((a,b)=>priority(a)-priority(b))[0]||groups[0]
 }
 const ids=[],seen=new Set()
 while(group){
  if(seen.has(group.id))return {ids,reason:'循环'}
  ids.push(group.id);seen.add(group.id)
  if(!group.now||!group.members.includes(group.now))break
  const node=data.nodes.find(n=>n.id===group.now)
  if(node)return {ids:[...ids,node.id],node}
  group=groups.find(g=>g.id===group.now)
 }
 return {ids,reason:'待核实'}
}
function routeTrail(route){
 const names=route.ids.map(proxyAlias)
 if(route.reason)names.push(route.reason)
 return names.map((name,i)=>`${i?icon('right',13):''}<span>${name}</span>`).join('')
}
function proxyChain(data,group){return routeTrail(serviceRoute(data,group))}
function serviceSummary(compact=false){
 const sample=proxyView.current,data=sample?.proxy
 const action=reference[0]!=='match'?button('page5','核对基准','shield','textBtn'):
  gatewayButtons('联查小主机','textBtn')
 if(!data)return compact?`<div class="serviceBox">${panelHead('当前服务节点',action,'未联查')}</div>`:''
 const route=serviceRoute(data),node=route.node,stale=proxyStale()
 const active=data.nodes.filter(n=>n.active>0).sort((a,b)=>b.active-a.active)
 const measured=data.nodes.some(n=>Number.isInteger(n.active))
 const title=stale?'历史节点快照':'当前服务节点'
 const when=stale?'已过期':date(sample.at)
 const details=node?[proxyType(node.type),node.alive==null?'存活未知':node.alive?'可用':'不可用',
  node.delay?node.delay+' ms'+(proxyMeasurementAge(node)==null||proxyMeasurementAge(node)>lineAgeLimit?'（历史）':''):'无延迟记录'].join(' · '):'无法确定当前落地节点'
 const chips=active.map(n=>`<span>${proxyAlias(n.id)} <b>${n.active} 条</b></span>`)
 const count=compact?chips.slice(0,2):chips
 if(count.length<chips.length)count.push(button('page12','另 '+(chips.length-count.length)+' 个','right','textBtn'))
 const bad=!stale&&lineHealth(node)?.tone==='red'
 const back=liveFull()&&which()===1&&!compactIssue()?button('sw:direct','切回主路由直连','','textBtn',switchBusy||gatewayBusy):''
 const warning=bad?`<div class="lineWarning amber">当前节点异常，请核对线路。${back}</div>`:''
 return `<div class="serviceBox">${panelHead(title,compact?action:'',when)}
 <div class="serviceInfo"><div><div class="serviceTrail">${routeTrail(route)}${lineBadge(node)}</div><small>${details}</small>${warning}</div>
 <div class="serviceLoads"><small>本机活跃连接 · TCP + UDP${data.nodes.length<data.totalNodes?' · 部分节点':''}</small>
 <div>${count.join('')||(measured?'未见可归属的代理连接':'无承载统计')}</div></div></div></div>`
}
function proxyMember(data,g,id,inputs){
 const group=data.groups.find(x=>x.id===id),n=group||data.nodes.find(x=>x.id===id)
 if(!n)return ''
 const live=id===g.now
 const plan=live?null:lineEvidence(g.id,id,inputs).plan
 const level=live?'current':plan.blocked?'blocked':plan.review?'review':'ok'
 const status=group?button('proxy:group:'+id,'展开组','right','textBtn'):proxyFlag(n)
 const text=live?tag('当前选择','teal'):button('lineReview:'+g.id+':'+id,'预检','shield','textBtn',false,'预检 '+proxyName(id))
 return `<div class="proxyMember ${live?'isCurrent':''}" data-member="${id}" data-level="${level}">
  <span class="proxyIdentity">${icon(group?'branch':'port',17)}<span><b>${proxyAlias(id)}</b><small>${proxyType(n.type)}</small></span></span>
  ${group?`<span class="proxyNoDelay">${n.total} 个候选</span>`:proxyLatency(n)}
  <span>${group?status:lineBadge(n)||status}</span><span class="proxyReview">${!live?dot({blocked:'red',review:'amber',ok:'teal'}[level]):''}${text}</span>${group?'':lineTrend(n)}
 </div>`
}
function proxyGroupSignal(id,stale){
 const {rows}=lineGroupUsage(proxyView.current,id,stale)
 if(!rows)return ''
 const count=k=>rows.reduce((sum,row)=>sum+row.counts[k],0)
 const direct=count('direct'),reject=count('reject'),unknown=count('unknown')
 const issues=[direct&&'直连 '+direct,reject&&'拒绝 '+reject,unknown&&'未定 '+unknown].filter(Boolean)
 return issues.length?`<small class="groupSignal ${direct||reject?'red':'amber'}">${issues.join(' · ')}</small>`:''
}
function proxyGroups(data){
 const g=data.groups.find(x=>x.id===proxyView.group)
 const inputs=lineInputs()
 if(!g)return `<section class="panel blank">没有识别到策略组。${button('proxy:tab:1','查看节点','right','textBtn')}</section>`
 return `<div class="proxySplit">
  <section class="panel proxySidebar">${panelHead('策略组',tag(data.groups.length+' / '+data.totalGroups))}
   <div class="proxyGroups">${data.groups.map(item=>`<button class="proxyGroup" data-act="proxy:group:${item.id}" aria-pressed="${item===g}">
    <span><b>${proxyAlias(item.id)}</b><small>${proxyType(item.type)}</small>${proxyGroupSignal(item.id,inputs.context.stale)}</span><span>${item.total} ${icon('right',14)}</span></button>`).join('')}</div>
  </section>
  <section class="panel proxyMembers">
   <div class="proxyFlow"><small>当前选择</small>${proxyChain(data,g)}</div>
   ${lineGroupPanel(proxyView.current,g.id,inputs.context.stale)}
   <div class="proxyMember proxyColumns"><span>候选 · ${g.members.length} / ${g.total}</span><span>最近延迟</span><span>线路健康</span><span>切换预检</span></div>
   <div class="proxyMemberList">${g.members.map(id=>proxyMember(data,g,id,inputs)).join('')||'<div class="blank">未取得候选记录</div>'}</div>
   <div class="proxyKey">${g.members.length<g.total?tag('候选已截断','amber'):''}${dot('teal')}未见阻断 ${dot('amber')}待核对 ${dot('red')}有阻断项<span class="flex"></span>${icon('lock',13)}${liveFull()?'仅核对，不修改线路':'仅离线演练'}</div>
  </section>
 </div>`
}
function proxyNodes(data){
 const v=proxyView
 let items=data.nodes.filter(n=>[true,n.delay!=null,n.alive===false,n.delay==null][v.filter])
 if(v.sort==='health')items.sort((a,b)=>(lineHealth(b)?.score??-1)-(lineHealth(a)?.score??-1))
 else if(v.sort)items.sort((a,b)=>(a.delay??Infinity)-(b.delay??Infinity))
 return `<section class="panel proxyNodes">${panelHead('节点与出口',seg(['全部','有延迟','异常','无延迟'],'proxy:filter:',v.filter),'显示 '+items.length+' / '+data.totalNodes)}
 <div class="proxyNode proxyColumns"><span>${!hide&&nodeLabels.size?'节点':'编号'}</span><span>类型</span>${button('proxy:sort',v.sort===true?'恢复原序':'延迟升序','chart','textBtn')}${button('proxy:healthSort',v.sort==='health'?'健康 ↓':'健康降序','','textBtn')}</div>
 <div class="proxyNodeList">${items.map(n=>`<div class="proxyNode" data-node="${n.id}"><span>${proxyAlias(n.id)}</span><span class="number">${proxyType(n.type)}</span>${proxyLatency(n)}<span>${lineBadge(n)||proxyFlag(n)}</span>${lineTrend(n)}</div>`).join('')||'<div class="blank">此条件下没有节点。</div>'}</div></section>`
}
function proxyRecords(){
 const rows=proxyView.history
 const slots=proxyView.current?.appNames||watched.names
 const names=slots.map((_,i)=>appCaption({appNames:slots},i))
 const select=proxyView.app<=slots.length?proxyView.app:0
 const visible=rows.flatMap(row=>(row.apps||[]).filter(a=>(!select||slots[select-1].toLowerCase()===appCaption(row,a.app,false).toLowerCase())&&
  a.proxy+a.direct+a.reject+a.unknown+a.missing>0).map(a=>({at:row.at,caption:appCaption(row,a.app),...a})))
 const choices=['全部',...names].map(esc)
 const filter=names.length===3?seg(choices,'proxy:app:',select):
  `<select id="appFilter" aria-label="筛选关注应用">${choices.map((name,i)=>`<option value="${i}" ${i===select?'selected':''}>${name}</option>`).join('')}</select>`
 return `<section class="panel proxyRecords">${panelHead('应用分流记录',appManagerButton()+filter,'最近 '+rows.length+' 次采样')}
 <div class="proxyRecord proxyColumns">${['采样时间','应用','代理','直连','拒绝','待核实','未匹配','相关域名'].map(x=>`<span>${x}</span>`).join('')}</div>
 <div class="proxyRecordList">${visible.map(a=>`<div class="proxyRecord" data-app="${a.app}">
 <time>${date(a.at)}</time><b>${esc(a.caption)}</b><span>${a.proxy}</span><span class="${a.direct?'red':''}">${a.direct}</span>
 <span class="${a.reject?'red':''}">${a.reject}</span><span>${a.unknown}</span><span>${a.missing}</span>
 <span title="相关域名中代理 ${a.relatedProxy} 条，直连 ${a.relatedDirect} 条">${a.related}${a.relatedDirect?tag('直连 '+a.relatedDirect,'red'):''}</span></div>`).join('')||'<div class="blank">还没有此应用的连接记录。请在应用连接时读取线路。</div>'}</div>
 <div class="proxyNote">${rows[0]?`最近一次选取 ${rows[0].size} 条，另有 ${rows[0].skipped} 条未纳入。${rows[0].apps?'':'该次没有应用明细。'}`:''}保留最近 60 次联查。各次可能包含同一连接，不能累加为独立请求数。</div></section>
 <div class="hint">${icon('info',15)}相关域名包含 OpenAI 及 ChatGPT 相关站点，与出口分类有重叠。未匹配不代表直连。仅覆盖所选应用的 IPv4 TCP 样本。</div>`
}
function proxyDraftMatch(app,expected,sample){
 if(!app||!sample)return ['无样本','muted']
 if(lineReviewContext(sample).stale)return ['快照已过期','amber']
 const known=app.proxy+app.direct+app.reject
 if(!known&&!app.unknown&&!app.missing)return ['无样本','muted']
 if(!known)return ['出口待核实','amber']
 if(known>app[expected.toLowerCase()])return ['存在偏差','red']
 if(app.unknown||app.missing||sample.skipped||sample.status!=='ok')return ['覆盖不完整','amber']
 return ['样本相符','teal']
}
function proxyDraftContext(){
 if(ruleUI.locked||!profiles.list.length)return {draft:null,linked:false}
 const devices=book.version<0||state?.active?.length!==1?[]:book.devices.filter(d=>!d.archived&&d.host===state.active[0].gateway)
 const linked=devices.length===1?profiles.list.find(p=>p.members.includes(deviceToken(devices[0]))):null
 const draft=profiles.list.includes(proxyView.draft)?proxyView.draft:linked||currentProfile()
 return {draft,linked:draft===linked}
}
function proxyEvidence(a,interactive=false){
 if(!a?.groupRoutes||proxyStale())return ''
 const hits=a.groupRoutes.flatMap((r,i)=>{
  const n=lineRouteCount(r),id='g'+(i+1)
  if(!n)return []
  const label=proxyAlias(id)+' × '+n
  return [interactive?`<button class="proxyJump" data-act="proxy:show:${id}" aria-label="查看${proxyAlias(id)}的关联应用">${label}</button>`:label]
 })
 const rest=lineRouteCount(a)+a.missing-a.linked
 if(rest)hits.push('未关联 '+rest)
 return hits.length?'<small style="white-space:normal">'+hits.join(' · ')+'</small>':''
}
function proxyCompare(){
 const {draft,linked}=proxyDraftContext()
 if(!draft)return '<section class="panel blank">本机草稿不可读取，无法核对。</section>'
 const sample=proxyView.current
 const opts=profiles.list.map((p,i)=>[String(i),hide?'方案 '+(i+1):p.name])
 const choice=`<select id="proxyDraft" aria-label="用于核对的草稿">${assetOptions(opts,String(profiles.list.indexOf(draft)))}</select>`
 const fresh=sample&&!proxyStale()
 const rows=proxyApps.map((app,i)=>{
  const expected=routeLookup(draft.model,app+'.exe')
  const a=sample?.apps?.find(row=>row.app===i)
  const [label,tone]=proxyDraftMatch(a,expected.target,sample)
  const details=a?['代理 '+a.proxy,`<span class="${a.direct?'red':''}">直连 ${a.direct}</span>`,`<span class="${a.reject?'red':''}">拒绝 ${a.reject}</span>`,'未定 '+(a.unknown+a.missing)].join('　'):'—'
  return `<div class="proxyDiff" data-compare="${i}">
   <b>${app}</b><span>${routesByName[expected.target]}<small>${expected.index<0?'默认路径':'规则 '+(expected.index+1)}</small></span>
   <span>${details}${proxyEvidence(a,true)}</span><span>${tag(label,tone)}</span></div>`
 }).join('')
 const scope=linked?'已关联当前网关':'仅供对照，未核实网关关联'
 const changed=ruleWire(draft.base)!==ruleWire(draft.model)
 return `<section class="panel proxyCompare">
  ${panelHead('草稿与出口',choice,scope+(changed?' · 含未保存修改':''))}
  <div class="proxyDiff proxyColumns"><span>应用</span><span>草稿试算</span><span>最新联查 · ${sample?date(sample.at):'尚无记录'}</span><span>核对结果</span></div>
  ${rows}
  <div class="proxyNote">${!sample?'请先读取线路。':!fresh?'快照已过期，请重新联查。':!sample.apps?'本次没有可比对的应用样本。':`本次另有 ${sample.skipped} 条连接未纳入。「未定」含待核实和未匹配。`} 点击组号查看本次关联应用。一条 TCP 可经过多个组，次数不能相加。未关联含未匹配和组未展示。</div>
 </section><div class="hint">${icon('info',15)}<span>试算依据本地进程名规则。样本相符不能证明草稿已下发或实际命中。红色出口数字表示观察到直连或拒绝，即使符合草稿也请核对。</span></div>`
}
document.addEventListener('change',event=>{
 if(page===12&&event.target.id==='appFilter')return proxyAction('app:'+event.target.value)
 if(page!==12||event.target.id!=='proxyDraft')return
 proxyView.draft=profiles.list[Number(event.target.value)]||null
 draw()
 $('proxyDraft')?.focus({preventScroll:true})
})
function proxyPage(){
 const data=proxyView.current?.proxy
 const v=proxyView
 const caption=v.tab===1?'统计取已展示代理节点最近 5 分钟内的最后一条有效延迟，不随筛选改变。未发起测速。':'组号只在本次快照中有效。既有连接的出口可能与当前选择不同。嵌套组的连接数不能相加。延迟取自历史记录。'
 const hint=data&&v.tab<2?`<div class="hint">${icon('info',15)}<span>${caption}</span></div>`:''
 return `<div class="proxyToolbar">${seg(showPlanning()?['策略组','节点延迟','分流记录','草稿核对','变更前核对']:['策略组','节点延迟','分流记录'],'proxy:tab:',v.tab)}
  <span class="flex"></span>${showPlanning()?button('page10','分流草稿','branch','textBtn'):''}${button('page4','小主机','linux','textBtn')}</div>
 ${data&&v.tab<2&&liveFull()?'<section class="panel servicePanel">'+serviceSummary()+'</section>':''}
 ${data&&v.tab!==4?proxySummary(data):''}
 ${v.tab===4?lineSafetyPage():v.tab===3?proxyCompare():v.tab===2?proxyRecords():!data?proxyEmpty():v.tab===0?proxyGroups(data):proxyNodes(data)}
 ${hint}`
}
function proxyAction(key){
 const v=proxyView,[what,arg]=key.split(':')
 if(what==='show'&&v.tab===3&&!proxyStale()&&v.current?.proxy?.groups.some(g=>g.id===arg)){
  v.group=arg;v.tab=0
  draw()
  document.querySelector('.proxyGroup[aria-pressed=true]')?.focus()
  return
 }
 if(what==='group'&&v.current?.proxy?.groups.some(g=>g.id===arg))v.group=arg
 else if(what==='tab'&&/^[01234]$/.test(arg)&&(showPlanning()||+arg<=2))v.tab=+arg
 else if(['pin','unpin','safety'].includes(what))return lineSafetyAction(what,arg)
 else if(what==='filter'&&/^[0-3]$/.test(arg))v.filter=+arg
 else if(what==='sort')v.sort=v.sort!==true
 else if(what==='healthSort')v.sort=v.sort==='health'?false:'health'
 else if(what==='app'&&/^(?:[0-9]|10)$/.test(arg))v.app=+arg
 else return
 draw()
}
