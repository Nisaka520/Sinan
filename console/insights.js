'use strict'
const insightUI={tab:0,filter:'all',pick:'',mode:'current',pinned:null,report:null,timer:0}
const insightModes={current:'当前示例',direct:'相关域名直连',ipv6:'IPv6 跨网卡',pressure:'网关资源紧张',expired:'采样过期',clear:'复查通过'}
const insightOrder=['blocked','review','unknown','ok']
const insightTargets={
 overview:['网络总览',0],guard:['断网保护',5],coverage:['IPv6 与 UDP',2,2],
 trend:['异常趋势',2,3],gateway:['小主机',4],proxy:['代理线路',12],health:['健康中心',11],rescue:['离线救援']
}
function resetInsights(){
 clearTimeout(insightUI.timer)
 Object.assign(insightUI,{pinned:null,filter:'all',pick:'',mode:'current'})
}
function insightData(){
 const data={now:Date.now(),localChecks:inspectLocal().report.checks,reference:reference[0],
  local:observation,gateway:gatewaySample,localFinding:watch.local.finding,gatewayFinding:watch.gateway.finding,
  localHistory:coverage.rows[0],gatewayHistory:coverage.rows[1]}
 const input=demo&&insightUI.mode!=='current'?window.insightExample(insightUI.mode,data):data
 return {input,cards:inspectInsights(input)}
}
function insightSnapshot(){
 const {input,cards}=insightData()
 return {at:input.now,mode:insightUI.mode,checks:cards.map(({id,status})=>({id,status}))}
}
function insightHeading(){
 if(insightUI.tab===1)return opsHeading()
 const pinned=insightUI.pinned
 const disabled=reference[0]!=='match'||!state||loading||observing||gatewayBusy||probing||watch.local.pending||watch.local.active
 const read=insightUI.mode!=='current'?'':button('risk:observe',watch.local.active?'本机监测中':observing?'检查中…':demo?'本机示例':'检查本机','radar','',disabled,
  reference[0]!=='match'?'请先核对断网保护中的路径基准':demo?'查看本机路径样本':'只读本机已有连接和路由，不发起探测')
 return read+(pinned&&insightUI.tab===2?button('insight:clear','清除对照','history'):
  pinned?button('insight:tab:2','查看对照','history'):button('insight:pin','设为对照','history','',loading))+
  button('insight:report','脱敏报告','files','primary',loading)
}
function insightPage(){
 const {tab,mode}=insightUI
 const scenario=!demo||tab===1?'':`<label>演练场景<select id="insightScenario">${Object.entries(insightModes).map(([key,value])=>`<option value="${key}" ${mode===key?'selected':''}>${value}</option>`).join('')}</select></label>`
 const bar=`<div class="insightBar">${seg(['综合诊断','本机检查','复查对比'],'insight:tab:',tab)}<span class="flex"></span>${scenario}${tab===1?'':button('page11','健康中心','pulse','textBtn')}</div>`
 if(tab===1)return bar+opsPage()
 const {input,cards}=insightData()
 const describe=(label,sample)=>{
  const age=input.now-sample?.at
  const ok=age>=0&&age<=300000
  return `<span>${label} <time>${sample?.at?date(sample.at):'未采样'}</time>${sample?.at&&!ok?tag('已失效','amber'):''}</span>`
 }
 const foot=`<div class="insightFoot">${icon('clock',15)}${describe('本机',input.local)}${describe('网关',input.gateway)}
 <span class="flex"></span>${mode!=='current'?'独立演练，仅影响本页结果':'本地规则 · 样本有效期 5 分钟 · 不发起探测'}</div>`
 return bar+(tab===2?insightCompare(cards):insightList(cards))+foot
}
function insightList(cards){
 const {filter,pick}=insightUI
 const filters=['all',...insightOrder].map(s=>{
  const total=s==='all'?cards.length:cards.filter(r=>r.status===s).length
  const [name,color]=marks[s]||['全部','neutral']
  return `<button class="${color}" data-act="insight:filter:${s}" aria-pressed="${filter===s}">${s==='all'?icon('radar',16):dot(color)}${name}<b>${total}</b></button>`
 }).join('')
 const rank=r=>insightOrder.indexOf(r.status)*2-Number(
  r.id==='recovery'&&r.status==='blocked'||r.id==='domain'&&r.status==='review')
 const rows=cards.filter(r=>filter==='all'||r.status===filter).sort((a,b)=>rank(a)-rank(b))
 const current=rows.find(r=>r.id===pick)||rows[0]
 const list=rows.map(r=>`<button class="insightItem" data-act="insight:pick:${r.id}" data-id="${r.id}" data-state="${r.status}" aria-pressed="${current===r}">${esc(r.title)}<span class="flex"></span>${badge(r.status)}${icon('right',14)}</button>`).join('')
 return `<div class="panel insightFilters">${filters}</div>`+(current?
  `<div class="insightGrid"><section class="panel" id="insightList" aria-label="诊断项目">${list}</section>${insightDetail(current)}</div>`:
  `<section class="panel insightEmpty">${icon('check',23)}当前没有「${marks[filter][0]}」项${button('insight:filter:all','查看全部','right','textBtn')}</section>`)
}
function insightDetail(row){
 const {title,status,evidence,cause,steps,target:dest}=row
 const link=insightUI.mode==='current'?button('insight:link:'+dest,'查看 '+insightTargets[dest][0],'arrow','textBtn'):tag('独立演练','amber')
 return `<section class="panel insightDetail" aria-live="polite">
  ${panelHead(esc(title),badge(status))}
  <div class="insightFact ${marks[status][1]}"><h3>观察依据</h3><p>${esc(evidence)}</p></div>
  <h3>可能原因与限制</h3><p>${esc(cause)}</p>
  <h3>核对步骤</h3><ol>${steps.map(s=>'<li>'+esc(s)+'</li>').join('')}</ol>
  <div class="insightNext">${icon('lock',14)}仅供核对，未执行修复<span class="flex"></span>${link}</div>
 </section>`
}
function insightChanged(){
 if(page!==9)return
 if(modalKind){watch.dirty=true;nav();return}
 const focused=document.activeElement
 const act=focused?.dataset?.act
 draw()
 if(act)document.querySelector('[data-act="'+act+'"]')?.focus({preventScroll:true})
 else if(focused?.id==='insightScenario')$('insightScenario')?.focus({preventScroll:true})
}
function bindInsights(){
 clearTimeout(insightUI.timer)
 if(insightUI.tab===1)return
 const scenario=$('insightScenario')
 if(scenario)scenario.onchange=()=>{
  if(!Object.hasOwn(insightModes,scenario.value))return
  Object.assign(insightUI,{mode:scenario.value,filter:'all',pick:''})
  insightChanged()
 }
 const selected=document.querySelector('.insightItem[aria-pressed="true"]')
 if(selected){
  const list=$('insightList')
  list.scrollTop=selected.offsetTop-(list.clientHeight-selected.offsetHeight)/2
 }
 if(insightUI.mode!=='current')return
 const times=[observation?.at,gatewaySample?.at].map(t=>t+300001)
 for(const rows of coverage.rows)for(const row of rows)times.push(row.at+1800001,row.at+300001)
 const now=Date.now(),next=Math.min(...times.filter(t=>t>now))
 if(Number.isFinite(next))insightUI.timer=setTimeout(insightChanged,Math.min(next-now,300000))
}
const diagnosticTips=["核对网卡和保护基准","核对待处理快照与离线救援说明","检查默认接口连接状态","对照已保存的 DNS 顺序","复查应用 IPv4 下一跳","核对 IPv6 网卡与路由","分开核对本机绑定和网关 UDP 出口","复查 TCP 代理与直连计数","核对相关域名的直连样本","复查服务状态和 IPv4 转发","检查 CPU、内存和根分区","在相同路径下重新采样并对照趋势"]
function buildDiagnostic(){
 const {input,cards}=insightData()
 const checks=cards.map(({id,status})=>({id,status}))
 const base={schema:'RouteDeck.Insight/1',source:demo?'demo':'desktop',readOnly:true,checks}
 const stamp=s=>Number.isSafeInteger(s?.at)&&s.at>0&&s.at<=input.now?s.at:0
 const summary=Object.fromEntries(insightOrder.map(k=>[k,checks.filter(c=>c.status===k).length]))
 const actions=checks.flatMap((r,i)=>r.status==='ok'?[]:[{id:r.id,step:diagnosticTips[i]}])
 return {base,titles:cards.map(r=>r.title),detail:{...base,schema:'RouteDeck.Insight/2',capturedAt:input.now,localAt:stamp(input.local),gatewayAt:stamp(input.gateway),summary,actions}}
}
function diagnosticWire(report){
 const states=report.checks.map(r=>r.status).join(',')
 return report.summary?[states,report.capturedAt,report.localAt,report.gatewayAt].join('|'):states
}
function showDiagnostic(detail){
 const {base,titles,detail:full}=insightUI.frozen
 const steps=full.checks.map((r,i)=>({...r,title:titles[i],step:diagnosticTips[i]}))
  .filter(r=>r.status!=='ok').sort((a,b)=>insightOrder.indexOf(a.status)-insightOrder.indexOf(b.status))
 const report=insightUI.report=detail?full:base
 const {blocked,review,unknown,ok}=full.summary
 const time=v=>v?new Date(v).toLocaleString('zh-CN',{hour12:false})+(full.capturedAt-v>300000?' · 过期':''):'无有效时间'
 dialog('insightReport','脱敏运维报告',`<p>${demo?'示例演练 · '+insightModes[insightUI.mode]+'。':''}已固定打开时的 12 项状态。受阻 ${blocked} · 待核对 ${review} · 未判断 ${unknown} · 通过 ${ok}</p>
 ${detail?kv('本机采样',time(full.localAt))+kv('小主机采样',time(full.gatewayAt))+
 `<p>详细版含生成和采样时间。缺少读数时请先复查。</p>
 <div class="reportSteps">${steps.map(r=>`<div>${badge(r.status)}<strong>${esc(r.title)}</strong><span>${esc(r.step)}</span></div>`).join('')||'<p>本次检查全部通过。</p>'}</div>`:'<p>精简版不含时间。详细版增加采样时间、统计和排查建议。两种版本均不含地址、日志和设备名称。</p>'}
 <pre class="codeBox" id="insightJSON" tabindex="0">${esc(JSON.stringify(report,null,2))}</pre>`,
 button('insight:format',detail?'切换精简版':'详细版与建议','files')+button('insight:export','保存 JSON','save','primary'))
}
function insightAction(k){
 if(k==='open'){Object.assign(insightUI,{tab:0,filter:'all',pick:'',mode:'current'});go(9);return}
 if(page!==9)return
 const [action,value]=k.split(':')
 switch(action){
 case 'tab':
  if(['0','1','2'].includes(value)){insightUI.tab=+value;draw(true)}
  break
 case 'filter':
  if(value==='all'||insightOrder.includes(value)){insightUI.filter=value;insightUI.pick='';insightChanged()}
  break
 case 'pick':{
  const compare=insightUI.tab===2
  insightUI.tab=0;insightUI.pick=value
  if(compare)insightUI.filter='all'
  draw(compare)
  document.querySelector('.insightItem[aria-pressed="true"]')?.focus({preventScroll:true})
  break
 }
 case 'pin':
  if(!loading&&!insightUI.pinned){
   insightUI.pinned=insightSnapshot()
   draw();toast('已记录 12 项状态，刷新配置或退出时清除')
  }
  break
 case 'clear':
  if(insightUI.pinned)dialog('insightClear','清除本次对照','<p>仅清除本次会话保存的 12 项对照状态，保留当前诊断结果与采样记录。</p>',button('insight:confirm','确认清除','','primary'))
  break
 case 'confirm':
  if(modalKind==='insightClear'){insightUI.pinned=null;close();draw()}
  break
 case 'link':
  if(insightUI.mode!=='current'||!Object.hasOwn(insightTargets,value))return
  if(value==='rescue'){rescue();return}
  if(insightTargets[value][1]===2)coverage.tab=insightTargets[value][2]
  go(insightTargets[value][1])
  break
 case 'report':
  if(loading)return
  insightUI.frozen=buildDiagnostic()
  showDiagnostic(false)
  break
 case 'format':
  if(modalKind==='insightReport')showDiagnostic(!insightUI.report.summary)
  break
 case 'export':{
  const report=insightUI.report
  if(!report||modalKind!=='insightReport')return
  if(!demo){send('insight|'+diagnosticWire(report));return}
  const a=document.createElement('a')
  a.href=URL.createObjectURL(new Blob([JSON.stringify(report,null,2)],{type:'application/json'}))
  a.download='RouteDeck-Insight-Demo.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1500);close()
  break
 }
 }
}
function insightCompare(cards){
 const pin=insightUI.pinned
 if(!pin)return `<section class="panel insightEmpty">${icon('history',24)}<h2>尚未设置对照</h2>
  <p>先保存当前 12 项状态，${demo?'再采样或切换演练场景':'再采样核对变化'}。刷新配置或退出后清除对照。</p>${button('insight:pin','设为对照','history','',loading)}</section>`
 const name=mode=>demo?' · '+insightModes[mode]:''
 const rows=cards.map((r,i)=>{
  const before=pin.checks[i].status,after=r.status
  const delta=before===after?['无变化','muted',4]:after==='unknown'?['缺少数据','muted',1]:
   after==='ok'?(before==='unknown'?['已核实','teal',3]:['转为通过','teal',2]):
   before==='blocked'?['仍需核对','amber',0]:[after==='blocked'?'转为受阻':'转为需核对',marks[after][1],0]
  return {r,before,delta}
 }).sort((a,b)=>a.delta[2]-b.delta[2])
 const changed=rows.filter(d=>d.delta[2]!==4).length
 return `<section class="panel insightCompare">${panelHead('复查结果',tag(changed+' 项变化',changed?'amber':'muted'),'仅本次会话')}
  <div class="insightDiff"><span>诊断项目</span><span>对照 ${date(pin.at)}${name(pin.mode)}</span><span>当前${name(insightUI.mode)}</span><span>状态变化</span></div>
  ${rows.map(({r,before,delta})=>`<button class="insightDiff" data-diff="${r.id}" data-act="insight:pick:${r.id}"><span>${esc(r.title)}</span><span>${badge(before)}</span><span>${badge(r.status)}</span><span class="${delta[1]}">${delta[0]}${icon('right',14)}</span></button>`).join('')}
 </section>`
}
