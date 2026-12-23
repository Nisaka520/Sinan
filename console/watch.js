'use strict'
function newChannel(seconds){return {seconds,active:false,expired:false,pending:false,at:0,finding:null,sample:null}}
const watch={local:newChannel(60),gateway:newChannel(120),notify:false,events:[],history:[],range:30,alertsOnly:false,pick:-1}
const watchLabel={local:'本机路径',gateway:'小主机'}
const watchTone=level=>({ok:'teal',bad:'red',warn:'amber',idle:'muted'}[level]||'muted')
const watchAlert=x=>['warn','bad'].includes(x?.level)
const archive={rows:[],enabled:false,locked:false,source:'all',period:0}
function watchOld(c,now=Date.now()){
 return c.active&&!!c.finding&&(!c.at||now<c.at||now-c.at>300000)
}
function watchStatus(){
 const levels=[watch.local,watch.gateway].filter(x=>x.active||x.finding).map(x=>watchOld(x)?'idle':x.finding?.level||'idle')
 return levels.includes('bad')?'red':levels.includes('warn')?'amber':levels.includes('idle')?'muted':levels.length?'teal':''
}
function updateWatchAge(){
 let changed=false
 for(const key of ['local','gateway']){
  const c=watch[key],expired=watchOld(c)
  if(expired===c.expired)continue
  if(expired)watchLog(key,{code:'expired',level:'idle',title:'样本过期，等待复查'},Date.now())
  c.expired=expired;changed=true
 }
 if(!changed)return
 if(modalKind==='watchCases')renderCases()
 nav()
 if((page===11||page===0&&liveFull())&&!modalKind)draw()
 else if(page===9)insightChanged()
 else if(modalKind)watch.dirty=true
}
setInterval(updateWatchAge,1000)
setInterval(()=>{if(modalKind==='watchCases')renderCases()},15000)
function watchLog(source,finding,when){
 watch.events.unshift({source,...finding,when})
 watch.events.length=Math.min(120,watch.events.length)
 note(watchLabel[source]+' · '+finding.title,watchAlert(finding)?'警告':finding.level==='ok'?'通过':'信息',when)
}
function recordHealth(g,at){
 if(!g?.stats)return
 watch.history.push({at,values:[g.cpu??null,g.stats[4],g.stats[5]]})
 if(watch.history.length>120)watch.history.shift()
 watch.pick=-1
}
function watchReset(){
 if(typeof window.resetWatchDemo==='function')window.resetWatchDemo()
 for(const key of ['local','gateway'])watch[key]=newChannel(watch[key].seconds)
 watch.history=[];watch.pick=-1
}
function watchMessage(m){
 if(m.kind==='watchAge'){updateWatchAge();return}
 if(m.kind==='watchArchive'){
  Object.assign(archive,{rows:m.rows,enabled:m.enabled,locked:m.locked})
  if(modalKind==='watchCases')watchCases()
  if(m.locked)toast('监测历史不可写，保留原文件。请重新打开控制台核对。')
  return
 }
 if(m.kind==='watchOpen'){if(!modalKind)go(11);return}
 if(m.kind==='watchNotify'){watch.notify=m.enabled;if(page===11)draw();return}
 if(m.revision!==revision||!['local','gateway'].includes(m.source))return
 const {source,stage,sample,finding,when,interval}=m
 const channel=watch[source],prior=channel.finding
 const local=source==='local'
 if(stage==='sample'&&!channel.active)return
 const expired=channel.expired||watchOld(channel,when)
 if(expired&&!channel.expired)watchLog(source,{code:'expired',level:'idle',title:'样本过期，等待复查'},when)
 channel.expired=false;channel.pending=false
 if(stage==='started'||stage==='sample'){
  channel.active=true;channel.seconds=interval
  if(stage==='started')watchLog(source,{code:'started',level:'idle',title:'开始监测，每 '+interval/60+' 分钟一次'},when)
  channel.at=finding?when:0
  channel.finding=finding;channel.sample=sample
  if(finding&&(stage==='started'||expired||prior?.code!==finding.code))watchLog(source,finding,when)
  if(local&&finding){
   observation=sample?withSlots({...sample,at:when},m.appNames):{error:true}
   coverageRecord(0,observation,when)
  }
  if(!local&&sample){
   gatewayError='';gatewaySample=withSlots({...sample,at:when},m.appNames)
   proxyUpdate(gatewaySample,false,m.labels)
   recordHealth(sample,when)
   coverageRecord(1,sample,when)
  }
 }else{
  channel.active=false;channel.at=stage==='failed'?when:0
  channel.finding=finding;channel.sample=null
  if(stage==='failed'){
   if(!local){gatewaySample=null;proxyUpdate(null)}
   coverageRecord(local?0:1,null,when)
   watchLog(source,finding,when)
  }else if(stage==='stopped'){
   watchLog(source,{code:'stopped',level:'idle',title:'已停止监测'},when)
  }
 }
 const localChange=local&&prior?.code!==channel.finding?.code
 if(localChange&&['read','drift'].includes(channel.finding?.code)){
  gatewaySample=null;proxyUpdate(null)
 }else if(localChange&&modalKind==='lineReview'){
  invalidateLineReview('path')
 }
 if(modalKind==='watchCases')renderCases()
 if(compact){draw();return}
 if(page===9){insightChanged();return}
 const changed=page===0&&liveFull()||page===2&&coverage.tab||page===11||page===3||page===12&&proxyView.tab===4||((page===4||page===12)&&(!local||localChange))||(page===5&&local)
 if(changed&&!modalKind)draw()
 else{
  if(changed)watch.dirty=true
  nav()
 }
}
const archiveTitles={
 read:'无法读取路径',other:'其他 IPv4 下一跳',v6other:'IPv6 使用其他网卡',v6:'存在 IPv6 连接',scope:'部分路径未核实',drift:'接口或路径已变化',
 domain:'OpenAI 相关域名出现直连',direct:'应用出现直连',reject:'应用连接被拒绝',forward:'IPv4 转发关闭',service:'Mihomo 服务异常',
 disk:'根分区占用高',memory:'内存占用高',cpu:'CPU 占用高',udpDirect:'来源地址有 UDP 直连',audit:'出口未核实',incomplete:'部分连接未核实',
 path:'保护路径已变化',timeout:'网关联查超时',connection:'网关联查中断',unsupported:'缺少联查组件',identity:'主机身份待核对',auth:'认证失败',data:'响应无效',stopped:'网关监测中止'
}
function watchIncidents(events){
 const next=new Map(),rows=[]
 for(const e of events){
  const key=(e.run??'live')+'|'+e.source,end=next.get(key)
  next.set(key,e)
  if(!watchAlert(e))continue
  const active=e.run==null&&watch[e.source].active&&!watchOld(watch[e.source])
  const elapsed=(end?.when??Date.now())-e.when
  const ok=end?.level==='ok'&&elapsed>=0
  const label=ok?'已恢复':end?.code==='expired'?'样本过期，未确认恢复':end?'状态变化，未确认恢复':active?'待复查':'监测中断，未确认恢复'
  const seconds=Math.floor(elapsed/1000)
  const duration=elapsed<0||(!end&&!active)?'':seconds<60?seconds+' 秒':Math.floor(seconds/60)+' 分 '+seconds%60+' 秒'
  rows.push({...e,title:e.title||archiveTitles[e.code]||'监测异常',ok,
   result:label+(end?' · '+date(end.when):'')+(duration?' · '+duration:'')})
 }
 return rows
}
function renderCases(){
 const root=$('watchCaseList')
 if(!root||modalKind!=='watchCases')return
 const rows=watchIncidents([...watch.events,...archive.rows]).filter(e=>
  (archive.source==='all'||archive.source===e.source)&&(!archive.period||Date.now()-e.when<=archive.period*86400000))
 const recovered=rows.filter(r=>r.ok).length
 $('watchCounts').textContent=rows.length+' 次异常 · '+recovered+' 次已恢复 · '+(rows.length-recovered)+' 次未确认'
 root.innerHTML=rows.map(e=>`<div class="caseItem"><div>${tag(watchLabel[e.source],watchTone(e.level))} <b>${esc(e.title)}</b></div>
  <small>${new Date(e.when).toLocaleString('zh-CN',{hour12:false})} 起 · ${esc(e.result)}</small></div>`).join('')||'<p>当前范围内没有异常记录。</p>'
}
function watchCases(){
 const note=demo?'演练只保留本页事件。':archive.locked?'历史文件不可写，已保留原文件。':archive.enabled?'已加密保存最近 300 条状态变化。关闭保存会删除本机历史。':'跨会话保存默认关闭。开启后只保存时间、来源、状态编号和会话标记。'
 dialog('watchCases','异常事件中心',`<div class="caseTools">
 <select id="caseSource" aria-label="事件来源"><option value="all">全部来源</option><option value="local">本机路径</option><option value="gateway">小主机</option></select>
 <select id="casePeriod" aria-label="时间范围"><option value="0">全部时间</option><option value="1">近 24 小时</option><option value="7">近 7 天</option></select></div>
 <p id="watchCounts" role="status"></p><div id="watchCaseList"></div>
 <p>按同一来源的相邻状态变化计算时长。只在下一次状态明确通过时标记恢复。中断和跨会话不推断恢复。</p>
 <p>${note}</p>`,(demo?'':button('watch:archive',archive.enabled?'关闭并删除历史':'开启本机保存','lock','',archive.locked))+button('watch:report','当前诊断报告','files','primary'),button('dismiss','关闭'))
 $('caseSource').value=archive.source;$('casePeriod').value=archive.period
 $('caseSource').onchange=e=>{archive.source=e.target.value;renderCases()}
 $('casePeriod').onchange=e=>{archive.period=+e.target.value;renderCases()}
 renderCases()
}
function watchActions(){
 const stop=watch.local.active||watch.gateway.active||watch.gateway.pending||watch.local.finding||watch.gateway.finding
 return button('watch:notify',watch.notify?'通知已开':'通知已关',watch.notify?'bell':'quiet',watch.notify?'notifyOn':'',false,'切换本次会话的 Windows 异常通知')+
  button('watch:stop','全部停止','pause','',!stop)
}
function watchChannel(key){
 const c=watch[key],old=watchOld(c),f=old?{level:'idle',title:'样本过期，等待复查'}:c.finding,g=old?null:c.sample,local=key==='local',color=watchTone(f?.level)
 const options=local?[60,120,300]:[120,300,600]
 const ready=reference[0]==='match'&&!!state&&!loading&&!observing&&!gatewayBusy&&!probing&&(local||!hide)
 const secondary=!ready&&reference[0]!=='match'?'先在风险评估中核对保护基准':!local&&hide?'先关闭地址遮罩，以便核实登录目标':
   local?'核对网卡、网关、DNS 和应用 TCP 路径':'通过 SSH 读取 Mihomo 出口与主机资源'
 const title=f?f.title:c.active||c.pending?'正在等待采样':local?'应用连接路径':'代理与资源'
 const level=old?'已过期':c.active?'监测中':c.pending?'等待确认':f?'已中止':'未开启'
 let detail=secondary
 if(g&&local)detail=`保护网关 ${g.counts[0]}　其他 IPv4 ${g.counts[1]}　IPv6 ${g.counts[2]}　未核实 ${g.counts[3]+g.counts[4]+g.more}`
 if(g&&!local)detail=g.counts?`代理 ${g.counts[0]}　直连 ${g.counts[1]}　相关域名 ${g.counts[5]}　未纳入 ${g.skipped}`:'本次没有可核实的出口分布'
 if(f&&!g)detail=local?'未取得可用样本，请核对网卡与基准。':'已停止定时连接，核实后可手动重新开启。'
 if(old)detail='样本有效期为 5 分钟。上次结果仅供回看。'
 return `<section class="panel watchChannel" data-watch="${key}">
  <div class="watchTitle">${icon(local?'shield':'linux',17)}<h2>${watchLabel[key]}</h2>${tag(level,color)}
    <span class="flex"></span>${button(local?'page5':'page4','查看详情','right','textBtn')}</div>
  <div class="watchHeadline ${color}">${dot(color)}<strong>${esc(title)}</strong></div>
  <p>${esc(detail)}</p>
  <div class="watchControls">${c.active?
   `<span>每 ${c.seconds/60} 分钟 · ${c.at?'上次 '+date(c.at):'首次采样中'}</span>`:
   `<select aria-label="${watchLabel[key]}监测间隔" id="watch-${key}" ${c.pending?'disabled':''}>${options.map(n=>`<option value="${n}" ${c.seconds===n?'selected':''}>每 ${n/60} 分钟</option>`).join('')}</select>`}
   <span class="flex"></span>${button('watch:'+key,c.active?'停止监测':local?'开始监测':demo?'演示联查':'授权联查…',c.active?'pause':'play',!c.active&&local?'primary':'',c.pending||!c.active&&!ready)}
  </div></section>`
}
function watchSeries(points,k){
 const ticks=points.map(p=>p.at),a=ticks[0],duration=ticks.at(-1)-a
 const x=i=>duration?Math.round((ticks[i]-a)*400/duration):200
 const pick=watch.pick<0?points.length-1:Math.min(watch.pick,points.length-1)
 const n=points[pick]?.values[k],present=points.map(p=>p.values[k]).filter(Number.isFinite)
 const percent=v=>Number.isFinite(v)?v+'%':'—'
 let line='',fill='',start
 const y=v=>68-.63*v
 points.forEach((p,i)=>{
  if(!Number.isFinite(p.values[k]))return
  const left=i>0&&Number.isFinite(points[i-1].values[k])
  if(!left)start=x(i)
  const d=(left?' L':' M')+x(i)+' '+y(p.values[k])
  line+=d;fill+=d
  if(!Number.isFinite(points[i+1]?.values[k]))fill+=' L'+x(i)+' 70 L'+start+' 70 Z'
 })
 const marker=Number.isFinite(n)?`<line x1="${x(pick)}" x2="${x(pick)}" y1="1" y2="70" stroke="currentColor" opacity=".35"/><circle cx="${x(pick)}" cy="${y(n)}" r="3.8" fill="currentColor"/>`:''
 return `<div class="watchChart ${n>=90?'red':['teal','amber','watchBlue'][k]}">
   <div><strong>${['CPU','内存','根分区'][k]}</strong><b>${percent(n)}</b></div>
   <svg viewBox="-5 0 410 72" preserveAspectRatio="none" aria-hidden="true">
    <path d="M0 12H400M0 38H400M0 68H400" fill="none" stroke="var(--border-strong)" stroke-dasharray="3 5"/>
    <path d="${fill}" fill="currentColor" opacity=".09"/>
    <path d="${line}" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" vector-effect="non-scaling-stroke"/>${marker}
   </svg>
   <div><small>${points.length?date(points[pick].at):'等待联查'}</small><small>峰值 ${percent(present.length?Math.max(...present):null)}</small></div>
  </div>`
}
function watchCharts(){
 const rows=watch.history.slice(-watch.range)
 return [0,1,2].map(k=>watchSeries(rows,k)).join('')
}
function watchPage(){
 const n=watch.history.length
 const list=watch.alertsOnly?watchIncidents(watch.events):watch.events
 const tip=demo?'演练只使用示例数据，开启联查会载入一段模拟历史。':'本机监测不发包。网关联查需另行授权，失败后停止登录。'
 return `<div class="watchPair">${watchChannel('local')}${watchChannel('gateway')}</div>
 <section class="panel content watchTrend">
 ${panelHead('小主机资源',seg(['近 30 次','近 60 次','近 120 次'],'watch:range:',[30,60,120].indexOf(watch.range)),n?'仅本次会话 · '+n+' 次':'等待手动或定时联查')}
 <div class="watchCharts" id="watchCharts" tabindex="0" aria-label="资源占用，按左右方向键查看各次采样">${watchCharts()}</div>
 <div class="watchCaption">${icon('info',14)}<span>${n?'移动指针或用方向键查看采样。90% 及以上标红，缺失值留空。':'开启网关联查或从「小主机」手动查询后显示曲线。'}</span>
 <span class="flex"></span>${n?`<time>${date(watch.history.slice(-watch.range)[0].at)} — ${date(watch.history.at(-1).at)}</time>`:''}</div>
 </section>
 <section class="panel content watchHistory">
 ${panelHead('监测时间线',button('watch:cases','事件中心','history','textBtn')+(showPlanning()?button('insight:open','智能运维','radar','textBtn'):'')+button('watch:filter',watch.alertsOnly?'查看全部':'仅看异常','history','textBtn')+button('watch:clear','清空','','textBtn',!watch.events.length&&!n),'最近 120 条')}
 ${list.length?`<div class="watchList">${list.map(e=>`<div class="watchRow"><time>${date(e.when)}</time>${tag(watchLabel[e.source],watchTone(e.level))}<span>${esc(e.title)}${e.result?' · '+esc(e.result):''}</span></div>`).join('')}</div>`:
 `<div class="watchPlaceholder">${watch.alertsOnly?'没有异常记录':'监测开启后，在这里查看异常和恢复时间。'}</div>`}
 </section>
 <div class="hint">${icon('lock',15)}<span>${tip}仅本次会话有效。刷新配置或保存网关方案会停止监测。${tray?'关闭到托盘后继续监测。':'关闭窗口将退出，可在设置中开启「关闭到托盘」。'}</span></div>
 ${demo?`<div class="watchDemo">${button('watch:incident','模拟直连','alert','',!watch.gateway.active)}${button('watch:recover','模拟恢复','check','',!watch.gateway.active)}${button('watch:break','模拟联查失败','linux','',!watch.gateway.active)}</div>`:''}`
}
function bindWatch(){
 for(const key of ['local','gateway']){
  const select=$('watch-'+key)
  if(select)select.onchange=()=>{watch[key].seconds=+select.value}
 }
 const panel=$('watchCharts')
 function pick(index){
  if(index===watch.pick)return
  watch.pick=index;panel.innerHTML=watchCharts()
 }
 panel.onpointermove=e=>{
  const chart=e.target.closest('.watchChart'),rows=watch.history.slice(-watch.range)
  if(!chart||rows.length<2)return
  const r=chart.getBoundingClientRect()
  const target=rows[0].at+(rows.at(-1).at-rows[0].at)*(e.clientX-r.left)/r.width
  pick(rows.reduce((best,p,i)=>Math.abs(p.at-target)<Math.abs(rows[best].at-target)?i:best,0))
 }
 panel.onpointerleave=panel.onblur=()=>pick(-1)
 panel.onkeydown=e=>{
  const last=Math.min(watch.history.length,watch.range)-1
  if(!['ArrowLeft','ArrowRight'].includes(e.key)||last<0)return
  e.preventDefault()
  pick(Math.min(last,Math.max(0,(watch.pick<0?last:watch.pick)+(e.key==='ArrowRight'?1:-1))))
 }
}
function watchAction(k){
 if(k==='cases'){watchCases();return}
 if(modalKind==='watchCases'&&k==='archive'&&!demo&&!archive.locked){
  send(archive.enabled?'watch|forget':'watch|keep');return
 }
 if(modalKind==='watchCases'&&k==='report'){close();insightAction('open');insightAction('report');return}
 if(k==='local'||k==='gateway'){
  const c=watch[k]
  if(c.pending||(!c.active&&(!state||loading||reference[0]!=='match'||k==='gateway'&&hide)))return
  c.pending=true;draw();send('watch|'+k+'|'+(c.active?0:c.seconds));return
 }
 if(k==='notify'){send('watch|notify|'+Number(!watch.notify));return}
 if(k==='stop'){send('watch|stop');return}
 if(/^range:[012]$/.test(k)){watch.range=[30,60,120][+k.at(-1)];watch.pick=-1;draw();return}
 if(k==='filter'){watch.alertsOnly=!watch.alertsOnly;draw();return}
 if(k==='clear'){
  dialog('watchClear','清空监测记录','<p>将清空本次会话的监测时间线与资源曲线。正在进行的监测和运维日志会保留。</p>',button('watch:purge','确认清空','','dangerText'));return
 }
 if(k==='purge'&&modalKind==='watchClear'){watch.events=[];watch.history=[];watch.pick=-1;close();draw();return}
 if(demo&&['incident','recover','break'].includes(k)&&watch.gateway.active)send('watch|demo|'+k)
}
