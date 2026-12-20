'use strict'
let reference=['unset','unset','unset'],riskTab=0
const pinText={match:'与保护基准一致',gateway:'偏离保护网关',dns:'DNS 顺序偏离基准',adapter:'默认网卡已变化',unknown:'无法核实当前路径',unreadable:'保护基准不可读',unset:'暂未记录保护路径'}
const noDirect=()=>!demo&&reference[0]!=='unset'
const currentRoute=()=>state?.active.length===1?{gateway:state.active[0].gateway,dns:state.dns}:null
// All input is already local. State.Problem() in the host checks the full route,
// adapter, static IPv4 and ordered DNS invariants. Never probe or relax a guard.
function pathIssue(){
 if(!state)return '未能读取默认网卡'
 if(state.connected===false)return '网卡已断开'
 if(problem)return problem
 if(state.manual===false||state.hardware===false)return '仅支持静态 IPv4 物理网卡'
 if(state.active.length!==1||!state.active[0].gateway)return '请核对 IPv4 默认路由'
 if(!state.dns.length||new Set(state.dns).size!==state.dns.length)return '请核对 IPv4 DNS'
 return ''
}
function systemCheck(){
 const status=(value,sub,tone='muted',action='page5',alert='')=>({value,sub,tone,action,alert})
 if(snapshot==='pending')return status('快照待核对','请先核对原配置','red','rescue','存在待核对的恢复快照，请先核对原配置。')
 if(loading||switchBusy)return status('正在核对',switchBusy?'等待切换结果':'正在读取网卡')
 if(!state)return status('读取失败','请检查默认网卡','red','refresh','未能读取默认网卡，请检查连接和默认路由。')
 if(state.connected===false)return status('网卡已断开','请检查连接后刷新','red','refresh','网卡已断开，请检查连接后刷新。')
 if(pathIssue())return status('暂不可切换','核对网卡、路由与 DNS','amber','adapter')
 const strict=switchData.quietPath===false,pin=reference[0]
 if(strict&&['adapter','gateway','dns','unreadable'].includes(pin))
  return status('路径待核对',pinText[pin],'amber','page5',pinText[pin]+'，请核对保护基准。')
 const level=watchStatus()
 if(level==='red'||(strict&&level==='amber'))return status('监测异常','查看健康中心',level,'page11')
 if(!hasProfiles||!plans.every(Boolean))return status('尚未保存方案','请先核对两条路径','muted','edit')
 if(which()<0)return status('当前为其他路径','网关或 DNS 与方案不同','muted','page5')
 return status('状态正常','无待处理快照 · 可随时切换','teal')
}
function checkSignal(){
 const c=systemCheck()
 return ['shield','系统自检',c.value,c.sub,c.tone,c.action]
}
function checkBanner(){
 const c=systemCheck()
 if(!c.alert)return ''
 const label={rescue:'查看救援',refresh:'重新读取',page5:'核对路径'}[c.action]
 return `<div class="warning pathAlert${c.tone==='amber'?' soft':''}" role="alert">${icon('alert')}${esc(c.alert)}${button(c.action,label,'right','plain')}</div>`
}
function riskRows(index){
 const rows=[],p=index?plans[index-1]:currentRoute(),pin=reference[index]
 const add=(id,title,status,detail)=>rows.push({id,title,status,detail})
 const valid=!loading&&!!state&&!problem&&state.active.length===1
 add('reference','保护路径',pin==='match'?'ok':pin==='unset'?'unknown':'blocked',
  (pinText[pin]||pinText.unknown)+(pin==='gateway'?'。该路径可能绕开小主机，保留当前配置。':pin==='dns'?'。请核对小主机是否仍为首选解析器。':pin==='match'?'。仅核对网卡、IPv4 网关和 DNS 顺序。':'。'))
 if(index&&reference[0]!=='unset'&&reference[0]!=='match')add('baseline','当前网络','blocked','当前路径无法匹配保护基准。请先在总览刷新核对。')
 add('snapshot','恢复快照',snapshot==='pending'?'blocked':loading?'unknown':'ok',
  snapshot==='pending'?'有待处理的恢复快照，请优先查看离线救援。':loading?'快照尚未就绪。':'没有待处理的恢复快照。')
 add('adapter','网卡与路由',loading?'unknown':valid?'ok':'blocked',loading?'网卡正在刷新。':valid?'当前为单一活动 IPv4 默认路由。':problem||'没有可核对的单一 IPv4 默认路由。')
 if(!p)add('target','路径资料','blocked',index?'还没有保存这条方案。':'当前路径未就绪。')
 if(p){
  const dns=p.dns,orig=state?.dns||[],moved=state?.active[0]?.gateway!==p.gateway
  const order=dns.join()!==orig.join()
  const diff=order?dns.slice().sort().join()===orig.slice().sort().join()?'仅顺序变化':'地址清单变化':'顺序不变'
  if(index&&valid)add('gateway','网关变更',moved?'review':'ok',moved?'下一跳将变化，现有连接可能中断。':'IPv4 默认网关不变。')
  const bad=!dns.length||new Set(dns).size!==dns.length
  add('dns','DNS',bad?'blocked':order||dns.length===1?'review':'ok',bad?'解析地址缺失或重复。':
   (index&&valid?diff+'。':'')+(dns.length===1?dns[0]===p.gateway?'网关也是唯一 DNS，主机失效可能同时影响路由和解析。':'仅有一个 DNS，缺少备用解析器。':dns.length+' 个有序解析地址。'))
  const matches=book.devices.filter(d=>!d.archived&&d.host===p.gateway)
  const device=matches.length===1?matches[0]:null
  const owner=device?memberOwner(device.id):-1
  const profile=profiles.list[owner],fresh=profile?.members.includes(deviceToken(device))
  const missing=book.version<0?'设备库不可用。':matches.length>1?'多个分组使用同一地址，无法唯一识别。':!device?'未登记此网关的在用设备。':'此网关没有关联分流草稿。'
  add('device','网关关联',fresh?'ok':profile||matches.length>1?'review':'unknown',
   !profile?missing:!fresh?'设备资料有变化，请在设备资产中核对关联。':hide?'已匹配关联草稿。':device.name+' → '+profile.name+(profilesWire()!==ruleUI.saved?'（含未保存内容）':'（本机草稿）'))
  if(fresh){
   const result=routeLookup(profile.model,profiles.control.trim())
   add('control','控制应用',!result?'unknown':result.target==='REJECT'||result.target==='DIRECT'&&isTrialCore(profiles.control.trim())?'blocked':'review',
    (hide||!result?'':profiles.control.trim()+' · ')+(!result?'请在分流接入检查填写进程名。':result.target==='REJECT'?'规则拒绝此进程，可能导致控制连接中断。':
    result.target==='PROXY'?'试算依赖代理，尚未验证出口。':isTrialCore(profiles.control.trim())?'核心应用试算为直连，不符合代理要求。':'试算为直连。不能据此确认经过小主机的代理。'))
  }
 }
 const v6=!!state?.v6Gateway?.length
 add('v6','IPv6',!state?'unknown':v6?'review':'ok',!state?'尚未读取。':v6?'存在独立 IPv6 默认路由，可能绕过受保护的 IPv4 路径。':'此网卡未发现 IPv6 默认路由。')
 const recent=health&&Date.now()-health.time<120000
 add('service','模型连接',recent&&!health.ok?'review':'unknown',recent&&!health.ok?'当前入口上次检查未通过。':recent?'当前入口有响应，不能证明模型可回复或候选路径可用。':'未验证模型请求和实际代理出口，本次不发起外部请求。')
 return rows.sort((a,b)=>['blocked','review','unknown','ok'].indexOf(a.status)-['blocked','review','unknown','ok'].indexOf(b.status))
}
function riskLabel(rows){
 const count=status=>rows.filter(r=>r.status===status).length
 return count('blocked')?tag(count('blocked')+' 项受阻','red'):count('review')?tag(count('review')+' 项需核对','amber'):tag('仍有未验证项','muted')
}
function riskDialog(index){
 riskTab=index
 const p=index?plans[index-1]:currentRoute(),rows=riskRows(index)
 const test=!liveFull()&&!!(index&&p&&state&&!loading&&!problem&&!match(p))
 const save=!demo&&reference[0]==='unset'&&!index
 dialog('gatewayRisk','路径风险评估',`<div class="riskTabs">${seg(['当前路径',...names],'risk:tab:',index)}${riskLabel(rows)}</div>
 <div class="riskLine"><span>IPv4 网关　${ip(p?.gateway)}</span><span>DNS　${p?list(p.dns):'—'}</span></div>
 <div class="riskList" tabindex="0">${rows.map(r=>`<div class="riskRow" data-risk="${r.id}" data-status="${r.status}"><b>${r.title}</b><span>${esc(r.detail)}</span>${badge(r.status)}</div>`).join('')}</div>
 <p>按最近读取的本机配置和分流草稿评估。只做静态比对，不连接设备、不改变网络。</p>`,
 (snapshot==='pending'?button('rescue','查看救援','rescue'):'')+(save?button('risk:pin','记录当前路径','lock','primary',!state||loading||!!problem||snapshot==='pending'||probing):'')+
 (test?button('preview'+(index-1),'仅做演练','play'):''))
}
function riskAction(action){
 if(action==='observe'&&reference[0]==='match'&&!loading&&!observing&&state){
  observing=true;observation=null;draw();send('observe');return
 }
 if(action==='open')riskDialog(0)
 else if(/^tab:[012]$/.test(action))riskDialog(Number(action.slice(-1)))
 else if(action==='pin'&&modalKind==='gatewayRisk'&&riskTab===0&&!demo&&reference[0]==='unset'&&snapshot!=='pending')send('pin|'+revision)
}
function protectionPanel(){
 const status=reference[0]
 return `<section class="panel content">${panelHead('工作路径保护',button('risk:open',liveFull()?'核对路径与基准':'风险评估','shield'))}
 ${kv('IPv4 基准',tag(pinText[status],status==='match'?'teal':status==='unset'||(liveFull()&&switchData.quietPath!==false)?'muted':'red'))}
 ${kv('IPv6 默认路由',!state?'未读取':state.v6Gateway.length?tag('另有路径 · 需核对','amber'):'此接口未发现')}
 <p>启动和刷新配置时核对网卡、网关和 DNS 顺序。只提供偏离提示，不能强制系统或应用选择代理。</p></section>`
}

let observation=null,observing=false
function connectionPanel(){
 const ready=reference[0]==='match'&&!!state&&!loading
 const subtitle=demo?'示例数据':!ready?'先核对保护路径':'只读 · 按需检查'
 let body=''
 if(observation?.error)body='<div class="warning">无法完成核对，可能是网络已变化或本机查询超时。请刷新网卡后再试。</div>'
 if(observation?.counts){
  const {counts,more,peer,at}=observation
  const total=counts.reduce((n,x)=>n+x,0)
  const peerText={none:'没有默认路由',unknown:'缓存信息不足',same:'两种协议的下一跳硬件地址相同',different:'与 IPv4 下一跳的硬件地址不同'}
  const attention=counts.slice(1).some(Boolean)||more>0
  body=`<div class="obsSummary">${tag(!total?'未发现目标':attention?'有其他路径或未核实项':'样本下一跳一致',!total?'muted':attention?'amber':'teal')}<small>${date(at)}　·　${total} 个目标${more?'，另有 '+more+' 个未核对':''}</small></div>
  <div class="obsCards">${['保护网关','其他 IPv4','IPv6','本地回环','未判断'].map((label,i)=>`<div><small>${label}</small><b>${counts[i]}</b></div>`).join('')}</div>
  ${kv('IPv6 邻居缓存',tag(peerText[peer],peer==='different'?'amber':'muted'))}
  ${ipv6Evidence(observation)}`
 }
 return `<section id="connectionSummary" class="panel content">${panelHead('GPT 连接路径',button('risk:observe',observing?'核对中…':demo?'查看示例':'检查现有连接','radar','',!ready||observing),subtitle)}
 ${body}<p>仅比对 ChatGPT、Codex 和 codex-app-server 现有 TCP 连接的目标地址，去重后最多核对 32 个。只读本机路由和邻居缓存，不发起探测。下一跳一致也不能证明代理规则命中。</p>${button('page4','到小主机核对分流','right','textBtn')}${button('cover:open','查看 IPv6 与 UDP','traffic','textBtn')}</section>`
}
