'use strict'
// A checklist describes available evidence only. It never yields a write permission.
function inspectLineSafety({context,core,sample,local,preflight,returnTypeKnown}){
 const rows=[]
 const add=(id,title,status,detail)=>rows.push({id,title,status,detail})
 const valid=n=>Number.isSafeInteger(n)&&n>=0
 const path=context.ready&&context.match&&!['drift','read'].includes(context.local)
 const fresh=path&&!!sample&&!context.stale
 const usable=context.localFresh&&path&&!!local
 add('path','保护路径',path?'ok':'blocked',path?'网卡、IPv4 网关和 DNS 顺序匹配基准':'请在断网保护核对接口、网关和 DNS 基准')
 add('pending','待恢复快照',context.pending?'blocked':context.ready?'ok':'unknown',
  context.pending?'有未处理快照，先核对原配置':context.ready?'没有待处理的恢复快照':'尚未读取接口配置')
 const captured=fresh&&sample.status==='ok'&&!!sample.proxy
 add('snapshot','网关联查',captured?'ok':'unknown',!sample?'没有联查结果，请在健康中心核对':!path?'路径未确认，停用旧样本':
  context.stale?'快照超过 5 分钟或时间无效':captured?'已取得 5 分钟内的线路与出口快照':'本次未取得完整的线路与出口快照')
 const down=fresh&&(context.forward===0||['未运行','失败'].includes(context.mihomo))
 const running=fresh&&context.forward===1&&context.mihomo==='运行中'
 add('service','转发与服务',down?'blocked':running?'ok':'unknown',down?'转发关闭或代理服务异常，请核对小主机':running?'IPv4 转发开启，Mihomo 运行中':'缺少有效的转发或服务状态')
 add('link','方案关联',core.linked&&path?'ok':'unknown',core.linked&&path?'对照草稿已关联当前网关':'在草稿核对中确认方案与当前网关的关联')
 const offPath=['other','v6other'].includes(context.local)
 const localOK=usable&&local?.counts?.[0]>0&&!context.local
 add('local','本机路径样本',offPath?'blocked':localOK?'ok':'unknown',offPath?'存在其他下一跳或跨网卡连接':
  !usable?'请在实时流量核对 5 分钟内的本机连接':localOK?'本次已核对的 IPv4 下一跳符合基准':'本机目标存在未核实项或没有有效样本')
 for(const [i,title] of ['ChatGPT','Codex','codex-app-server'].entries()){
  const row=core.rows[i]
  const app=usable?local.apps?.find(a=>a.app===i):null
  const known=app&&['via','other','v6','unknown','v6Other'].every(k=>valid(app[k]))
  const route=app?.other>0||app?.v6Other>0
  const partial=!known||!app.via||app.unknown||app.v6||local.more
  const gap=!captured||row?.gap||!row?.counts?.proxy
  const flags=[]
  if(row?.target!=='PROXY')flags.push(row?.target?'草稿未选代理':'草稿不可读')
  if(route)flags.push('本机路径偏离')
  if(fresh&&row?.divergence)flags.push('直连 '+row.counts.direct+'，拒绝 '+row.counts.reject)
  const blocked=flags.length>0
  if(!route&&partial)flags.push('本机样本不足')
  if(gap)flags.push('网关出口证据不足')
  add('app'+i,title,blocked?'blocked':flags.length?'unknown':'ok',flags.join(' · ')||'草稿选代理，两端 IPv4 样本分别符合预期')
 }
 const c=fresh?context.counts:null
 const conflict=c&&(c[1]>0||c[2]>0||c[9]>0)
 const complete=captured&&Array.isArray(c)&&c.length===10&&c.every(valid)&&c[5]>0&&c[8]===c[5]&&!c[3]&&!c[4]&&sample.skipped===0
 add('traffic','连接与相关域名',conflict?'blocked':complete?'ok':'unknown',conflict?'样本出现直连或拒绝，请查看分流记录':
  complete?'本次相关域名样本均走代理，无未定连接':'缺少完整的连接或相关域名样本')
 if(preflight){
  const {current,candidate,dependents,selectorFindings}=preflight
  const issue=selectorFindings.find(r=>r.level==='blocked')||selectorFindings[0]
  add('candidate','候选与引用',!fresh?'unknown':issue?.level==='blocked'?'blocked':issue||!candidate.exitId?'unknown':'ok',
   !fresh?'当前快照不可用':(issue?.text||(!candidate.exitId?'候选终点未知':'可见成员完整，候选有近期历史记录'))+(dependents.length?' · 引用组 '+dependents.length:''))
  const bad=current.alive===false||['direct','pass','compatible','reject','rejectdrop'].includes(current.exitType)
  const history=returnTypeKnown&&current.alive===true&&current.delay>0&&current.age!=null&&current.age<=300
  add('original','原线路回退条件',!fresh?'unknown':bad?'blocked':history?'ok':'unknown',!fresh?'当前快照不可用':
   bad?'原出口失活、直连或拒绝，不能作为可靠回退目标':history?'原出口有近期代理记录，实际回退未验证':'原出口、可用状态或近 5 分钟的延迟记录未核实')
 }
 const mapped=captured&&sample.apps?.every(a=>a.groupRoutes)?sample.apps.reduce((n,a)=>n+a.linked,0):null
 add('mapping','应用与策略组','unknown',mapped==null?'暂无有效连接链记录，无法预测候选出口':
  `本次 ${sample.size} 条 TCP 中有 ${mapped} 条关联到展示组，详见草稿核对。候选出口仍待验证`)
 add('protocols','DNS、IPv6 与 UDP','unknown',fresh&&context.udpDirect>0?'同一来源出现 UDP 直连，无法归属应用':'缺少 DNS、IPv6 和 UDP 的端到端路径证据')
 add('rollback','独立回退','unknown','未验证远端回退和失联恢复，离线确认不能替代实测')
 return rows
}

// Retain only fixed check keys and states. A new read may assign the same alias to a different node.
function lineSafetyPin(rows){
 return Object.freeze(Object.fromEntries(rows.filter(r=>r.id!=='candidate'&&r.id!=='original').map(r=>[r.id,r.status])))
}
function lineSafetyDiff(rows,pin){
 return rows.map(row=>({...row,previous:pin?.[row.id]||'',changed:!!pin?.[row.id]&&pin[row.id]!==row.status}))
}
if(typeof module==='object'&&module.exports)module.exports={inspectLineSafety,lineSafetyPin,lineSafetyDiff}

const lineSafetyUI={pin:null,filter:0,timer:0}
const lineSafetyLabels={blocked:'阻断',unknown:'未核实',ok:'符合'}
function lineSafetyRows(inputs){
 const preflight=inputs.preflight
 const local=typeof observation==='object'?observation:null
 return inspectLineSafety({...inputs,sample:proxyView.current,local,
  returnTypeKnown:preflight&&lineProxyTypes.has(preflight.current.exitType)})
}
function lineSafetySummary(rows){
 const count=status=>rows.filter(r=>r.status===status).length
 return `<span class="lineSafetyCounts">${tag('阻断 '+count('blocked'),count('blocked')?'red':'muted')}${tag('未核实 '+count('unknown'),'amber')}${tag('符合 '+count('ok'),'teal')}</span>`
}
function lineSafetyList(rows){
 const tone={blocked:'red',unknown:'amber',ok:'teal'}
 const rank={blocked:0,unknown:1,ok:2}
 return rows.slice().sort((a,b)=>rank[a.status]-rank[b.status]).map(r=>`<div class="lineSafetyRow" data-safety="${r.id}" data-state="${r.status}">
  <b>${r.title}</b><span>${tag(lineSafetyLabels[r.status],tone[r.status])}</span>
  <span>${r.changed?`<strong>固定时为「${lineSafetyLabels[r.previous]}」</strong>`:''}${esc(r.detail)}</span></div>`).join('')||
  '<div class="blank">当前筛选下没有变化。</div>'
}
function lineSafetyDetails(rows,reviewOnly=false){
 return `<details class="lineSafetyDetails"><summary><b>变更前核对</b>${lineSafetySummary(rows)}<span>实际变更已锁定</span></summary>
  <p>以下条件用于核对真实变更风险。${reviewOnly?'':'离线演练只改变模拟值。'}</p>
  ${lineSafetyList(rows)}</details>`
}
function resetLineSafety(){
 clearTimeout(lineSafetyUI.timer)
 lineSafetyUI.pin=null;lineSafetyUI.filter=0
}
function lineSafetyPage(){
 const v=lineSafetyUI
 const inputs=lineInputs()
 const rows=lineSafetyDiff(lineSafetyRows(inputs),v.pin)
 const changed=rows.filter(r=>r.changed)
 const shown=v.filter===2?changed:v.filter===1?rows.filter(r=>r.status!=='ok'):rows
 const draft=inputs.draft
 const label=draft?hide?'方案 '+(profiles.list.indexOf(draft)+1):esc(draft.name):'草稿不可读'
 const buttons=button('proxy:pin',v.pin?'更新对照':'固定对照','clock','',false,'仅在内存中记录本次检查状态')+
  (v.pin?button('proxy:unpin','清除对照','','textBtn'):'')
 const filters=['全部 '+rows.length,'待处理 '+rows.filter(r=>r.status!=='ok').length]
 if(v.pin)filters.push('有变化 '+changed.length)
 clearTimeout(v.timer)
 const now=Date.now()
 const deadline=Math.min(...[observation?.at,proxyView.current?.at].filter(Number.isFinite)
  .flatMap(at=>[at,at+lineAgeLimit*1000+1]).filter(t=>t>now))
 if(Number.isFinite(deadline))v.timer=setTimeout(()=>{
  if(page===12&&proxyView.tab===4){
   if(modalKind||document.hidden)watch.dirty=true
   else proxyRedraw()
  }
 },Math.min(deadline-now,300001))
 return `<section class="panel lineSafetyPanel">
  <div class="lineSafetyBar">${icon('lock',20)}<h2>实际变更已锁定</h2>${lineSafetySummary(rows)}
   <span class="flex"></span>${buttons}</div>
  <div class="lineSafetyBar">${seg(filters,'proxy:safety:',v.filter)}<span class="flex"></span>
   <small>对照草稿 · ${label}</small>${button('proxy:tab:3','选择草稿','branch','textBtn')}</div>
  <div class="lineSafetyList" tabindex="0" aria-label="变更前核对结果">${lineSafetyList(shown)}</div>
  <div class="lineSafetyBar"><small>${v.pin?'仅比较固定时和当前的检查状态，草稿或样本可能不同。':'只读取已有样本。固定对照只保留检查项状态，刷新配置后清除。'}</small>
  <span class="flex"></span>${button('proxy:tab:0','查看候选预检','right','textBtn')}</div>
 </section>
 <div class="hint">${icon('info',15)}两端样本独立统计，不能认定为同一连接。候选和原线路的回退条件请在单次预检内核对。</div>`
}
function lineSafetyAction(what,arg){
 if(page!==12||proxyView.tab!==4||modalKind)return
 const v=lineSafetyUI
 if(what==='pin'){
  v.pin=lineSafetyPin(lineSafetyRows(lineInputs()))
  v.filter=0
  toast('已固定本次核对状态，仅保留在内存中')
 }else if(what==='unpin')resetLineSafety()
 else if(what==='safety'&&/^[012]$/.test(arg)&&(+arg!==2||v.pin))v.filter=+arg
 else return
 draw()
}
