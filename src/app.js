'use strict'
const $=sel=>document.querySelector(sel)
const modal=$('dialog'),host=window.chrome?.webview
const d=new Deck()
const paths={
 mobile:'M7 2h10v20H7zM10 18h4',storage:'M4 4h16v16H4zM4 12h16M7 8h2m-2 8h2',
 cloud:'M7 18a5 5 0 0 1 0-10 6 6 0 0 1 11 2 4 4 0 0 1 0 8Z',
 wifi:'M2 8q10-8 20 0M5 12q7-6 14 0M8 16q4-4 8 0M12 19v1',
 home:'M3 4h7v7H3zM14 4h7v7h-7zM3 15h7v5H3zM14 15h7v5h-7z',
 map:'M9 3h6v5H9zM2 16h6v5H2zM16 16h6v5h-6zM12 8v4m-7 4v-4h14v4',
 shared:'M12 3 2 8l10 5 10-5zM2 12l10 5 10-5M2 16l10 5 10-5',
 fork:'M3 12h6q5 0 5-6h7m-4-4 4 4-4 4M9 12q5 0 5 6h7m-4-4 4 4-4 4',
 traffic:'M2 12h5l3-8 4 16 3-8h5',
 logs:'M5 3h14v18H5zM8 8h8M8 12h8M8 16h5',
 settings:'M10 3h4l.8 2.5 2.3 1.2 2.4-.5 2 3.4-1.8 1.9v2.1l1.5 1.9-2 3.1-2.4-.6-2 1.2-.8 2H10l-.8-2-2-1.2-2.4.6-2-3.1 1.5-1.9v-2.1L2.5 9.6l2-3.4 2.4.5 2.3-1.2zM15.5 12a3.5 3.5 0 1 0-7 0 3.5 3.5 0 0 0 7 0',
 tray:'M3 15v4h18v-4M12 3v11m-4-4 4 4 4-4',
 shield:'M12 2 4 5v6q0 7 8 11 8-4 8-11V5zM12 3v18M4 11h16',
 roll:'M4 10a8 8 0 1 1 2 8M4 4v6h6M12 7v6l3 2',
 min:'M4 12h16',max:'M5 5h14v14H5z',close:'M5 5l14 14M5 19 19 5',
 lab:'M9 3h6m-5 0v6l-6 10q0 2 2 2h12q2 0 2-2L14 9V3M8 13h8',
 down:'M6 9l6 6 6-6',right:'M4 12h16l-5-5m5 5-5 5',
 nic:'M3 5h18v14H3zM7 9h10v5h-2v2H9v-2H7zM10 9v2m4-2v2',
 refresh:'M20 10a8 8 0 1 0-2 8M20 4v6h-6',
 probe:'M12 2v4m0 12v4M2 12h4m12 0h4M20 12a8 8 0 1 1-16 0 8 8 0 1 1 16 0M14 12a2 2 0 1 1-4 0 2 2 0 1 1 4 0',
 info:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 11v5m0-9v.5',
 warn:'M12 3 1.5 21h21zM12 9v5m0 3v.5',
 direct:'M3 9h18v10H3zM7 9V3m10 6V3M6 14h1m3 0h1m4 0h3',
 split:'M3 3h18v7H3zM3 14h18v7H3zM6 6.5h1m-1 11h1m6-11h5m-5 11h5',
 lock:'M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3m-4 4v3',
 check:'M4 12l5 5L20 6',
 rescue:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M16 12a4 4 0 1 1-8 0 4 4 0 1 1 8 0M6 6l3 3m6 6 3 3m-3-9 3-3M6 18l3-3',
 copy:'M9 8h11v13H9zM15 8V3H4v13h5',
 pc:'M3 4h18v13H3zM8 21h8m-4-4v4',more:'M5 12h1m5 0h1m5 0h1'
}
const icon=(k,size=16)=>`<svg aria-hidden="true" class="icon" width="${size}" height="${size}" viewBox="0 0 24 24"><path d="${paths[k]}"/></svg>`
const brand=(n=26)=>`<svg width="${n}" height="${n}" aria-hidden="true" viewBox="0 0 64 64" fill="none">
  <rect x="1" y="1" width="62" height="62" rx="15" fill="#191D23" stroke="#49505B" stroke-width="2"/>
  <path d="M11 39a22 22 0 1 1 14 14" stroke="#70808B" stroke-width="3" stroke-linecap="round"/>
  <path d="M32 10v4M54 32h-4M32 54v-4M10 32h4" stroke="#ACBAC2" stroke-width="3" stroke-linecap="round"/>
  <path fill="#FFB343" d="M19 39c5-2 8-6 8-11 0-8 7-13 14-11 7 2 10 11 6 17-3 5-8 6-13 5-5-1-8 3-11 6-3 3-8-3-4-6Z"/>
  <path fill="#744119" d="M32 30c-1-5 3-9 8-8 4 1 6 5 4 9-2 4-10 5-12-1Z"/>
  <path d="M34 31q5 2 9-4" stroke="#FFCE70" stroke-width="2.5" stroke-linecap="round"/>
  <circle cx="13" cy="51" r="5" fill="#41D9BD"/>
</svg>`
const button=(id,html,cl='',disabled=false,props='')=>`<button data-do="${id}" class="${cl}" ${disabled?'disabled':''} ${props}>${html}</button>`
const tool=(k,label)=>button(k,icon(k,15),'window',false,`title="${label}" aria-label="${label}"`)
const dot=cls=>`<i class="dot ${cls}"></i>`
const nav=['总览与切换','设备拓扑','共享策略','进程分流','实时流量','运维日志','系统设置']
const glyphs=['home','map','shared','fork','traffic','logs','settings']
const log=[]
let page=0,tray=false,dialogType='',origin,beat,toastId,probing=false,probeId
let compactEvents=true
let folded=matchMedia('(max-height:680px)').matches
matchMedia('(max-height:680px)').onchange=e=>{folded=e.matches;eventsView()}
function record(msg,level='INFO'){
 log.unshift([new Date().toLocaleTimeString('zh-CN',{hour12:false}),level,msg])
 if(log.length>100)log.pop()
}
function toast(text){
 clearTimeout(toastId)
 $('output').hidden=false
 $('output').textContent=text
 toastId=setTimeout(()=>$('output').hidden=true,2800)
}
function header(){
 $('#titlebar').innerHTML=`<div class="brand">${brand()}司南 <b>Sinan</b></div>
 ${button('env',dot('')+(d.readonly?'本机只读探测':'示例演练环境 · RFC 5737')+icon('down',13),'capsule '+(d.readonly?'direct':'split'),d.locked)}
 <div class="controls">${button('manual',icon('roll')+'恢复上次配置','manual',!d.backup||!!d.reason)}
 ${tool('tray','托盘预览')}<span></span>${tool('min','最小化')+tool('max','最大化或还原')+tool('close','关闭')}</div>`
 const entry=i=>button('nav'+i,icon(glyphs[i],18)+`<span>${nav[i]}</span>`,i===page?'selected':'',false,`aria-label="${nav[i]}" title="${nav[i]}" ${page===i?'aria-current="page"':''}`)
 $('aside').innerHTML=`<nav>${nav.slice(0,6).map((_,i)=>entry(i)).join('')}</nav><div class="foot">${entry(6)}<div class="perm" title="普通权限 · 仅提交时提权">${icon('shield',15)}<span>普通权限 · 仅提交时提权</span></div></div>`
}
function banner(){
 let warning='',tone=d.readonly?'direct':'split'
 if(d.phase==='failed'){
  $('#status').innerHTML=`<div class="banner rescue danger">${icon('warn')}<b>演练 · 原网卡离线，恢复失败。所有切换已锁定。</b><div>${button('retry','重新检测网卡并重试恢复')+button('evidence','查看离线人工恢复命令与快照证据')+button('ncpa','打开系统网络适配器')}</div></div>`
  return
 }
 if(d.phase==='restoring')warning='正在恢复原配置并回读网关与 DNS…'
 else if(d.phase==='writing')warning='快照已锁定，正在模拟写入网关与 DNS…'
 else if(d.scene==='offline'){warning='网络中断 · 网关配置仍在，暂时无法验证连通性';tone='danger'}
 else if(d.dnsFailed){warning='DNS 部分写入 · 当前 DNS 与目标方案不一致';tone='danger'}
 else if(d.scene==='unknown'){warning='小主机未验证 · 请确认主机可达后再依赖此路径';tone='warn'}
 else if(d.reason&&!d.locked){warning=d.reason}
 else if(d.exit==='timeout'){warning='出口检测超时 · 实际出口未知，不影响保留或撤销';tone='warn'}
 const msg=d.readonly?'本机只读探测 · 脱敏样本，未读取本机。':'示例演练环境 · '
 $('#status').innerHTML=`<div class="banner ${tone}">${icon(warning?'warn':'info')}<span>${msg}${warning||(d.readonly?'禁止写入':'所有操作仅在内存中模拟，不会修改真实网络配置。')}</span></div>`
}
function toolbar(){
 const opt=(n,i)=>`<option value="${i}" ${d.nic===i?'selected':''}>${n.name} (${n.kind})　${n.ip}　 ·　${n.guid.slice(1,9)}…</option>`
 return `<div class="toolbar"><label class="picker" title="${NIC[d.nic].guid}">${icon('nic',18)}
 <select aria-label="选择网卡" ${d.locked?'disabled':''} id="nic"><optgroup label="物理网卡">${NIC.slice(0,2).map(opt).join('')}</optgroup><optgroup label="虚拟网卡">${NIC.slice(2).map((n,i)=>opt(n,i+2)).join('')}</optgroup></select>${icon('down',14)}</label>
 ${button('refresh',icon('refresh')+'刷新配置 <kbd>Ctrl+R</kbd>','',d.locked)}
 ${button('probe',icon('probe')+(probing?'探测中…':'按需检测出口')+'<kbd>Ctrl+Shift+T</kbd>','',d.locked||probing)}</div>`
}
function signals(){
 const c=d.config,invalid=d.nic!==0,amb=d.scene==='ambiguous'&&!invalid
 const off=d.scene==='offline'||d.phase==='failed'
 const no=invalid||amb
 const signal=(i,label,cl,main,details)=>`<div class="signal ${cl}"><div class="sigTitle"><span>${'①②③④'[i]}</span>${dot('')}${label}</div>
 <strong>${main}</strong>${details}${i<3?icon('right',14):''}</div>`
 const status=no?'未知':off?'解析不可用':d.dnsFailed?'DNS 部分写入':'解析正常'
 const ip=(key,val)=>`<div class="ip"><span>${key}</span><code>${val}</code></div>`
 const ok=exitStatus()==='ok'&&!no&&!off&&!probing
 return `<section class="signals">
 ${signal(0,'已配置路径',no?'unknown':c.mode,amb?'多默认网关':invalid?'仅展示':PLANS[c.mode].name,invalid?ip('接口',NIC[d.nic].ip):ip('网关',amb?DIRECT+' / '+SPLIT:c.gw))}
 ${signal(1,'DNS 健康',no?'unknown':off||d.dnsFailed?'danger':'direct',status,no?ip('主','—'):c.dns.map((val,i)=>ip(i?'备':'主',val)).join(''))}
 ${signal(2,'IPv6 路由','unknown',invalid?'未采集':'未托管',invalid?'':ip('地址',V6)+ip('网关',V6GW)+'<small>本操作不改动 IPv6</small>')}
 ${signal(3,'实际出口',probing||!ok?'unknown':'direct',probing?'检测中…':ok?'已探测':d.exit==='timeout'?'未知 · 检测超时':'未知', (ok?ip('国内','198.51.100.14')+ip('境外',c.mode==='split'?'203.0.113.88':'198.51.100.14'):ip('出口','—'))+'<small>仅反映探测请求，不代表全部应用</small>')}
 </section>`
}
function localPlan(mode){
 const active=!d.nic&&d.scene!=='ambiguous'&&d.config.mode===mode
 const plan=PLANS[mode],bad=d.phase==='failed'||d.scene==='offline'||d.dnsFailed||d.scene==='unknown'&&mode==='split'
 return `<article class="plan ${mode} ${active?'current':''}">
 <div class="row"><h3>${icon(mode,20)}${plan.name}</h3><kbd>Alt+${mode==='direct'?1:2}</kbd></div>
 <div class="gateway">${plan.gw}</div>
 <div class="detail">DNS　<code>${plan.dns.join(' → ')}</code></div>
 ${active?`<div class="latch ${bad?'warn':''}">${icon(bad?'warn':'check')}${bad?'已配置 · 待核验':'运行中'}</div>`:button('plan-'+mode,icon('shield')+'预览并切换…','switch',!!d.reason)}
 </article>`
}
function stage(){
 return `<div class="stage"><section class="local">
 <div class="sectionTitle"><h2>${icon('pc',18)}本机切换</h2><span class="badge">仅本机 · 当前网卡 IPv4 网关与 DNS</span></div>
 <div class="plans">${localPlan('direct')+localPlan('split')}</div>
 ${d.reason?`<div class="reason">${icon('lock',14)}${d.reason}</div>`:''}
 ${d.readonly?'':`<div class="scenes"><h4>${icon('lab',15)}演练场景</h4><div>${Object.entries(SCENES).map(([key,t])=>button('case-'+key,t,d.scene===key?'chosen':'',d.locked,`aria-pressed="${d.scene===key}"`)).join('')}</div></div>`}
 </section>
 <section class="shared"><div class="sectionTitle"><h2>${icon('shared',19)}全网共享线路</h2></div>
 <span class="risk">${icon('warn',14)}影响局域网与热点设备</span>
 <dl><div><dt>共享网关</dt><dd>${SPLIT}</dd></div><div><dt>在线下挂设备</dt><dd>${impacted().length} <span>台</span></dd></div><div><dt>当前分流策略组</dt><dd>${policy.group}</dd></div></dl>
 <small>本机切换不会更改此处的共享策略。</small>${button('nav2',icon('lock')+'进入共享策略'+icon('right'),'sharedBtn')}</section></div>`
}
function rows(count){
 return log.slice(0,count).map(([time,level,text])=>`<div class="log"><time>${time}</time><b class="${level}">${level}</b><span>${text}</span></div>`).join('')
}
function eventsView(){
 const collapsed=page?compactEvents:folded
 $('#events').innerHTML=`<div class="row">${button('fold',icon('down',14)+'最近事件','fold '+(collapsed?'folded':''),false,`aria-expanded="${!collapsed}"`)}<small>内存示例 · 默认不导出</small>
 ${button('evidence',icon('rescue')+'离线救援与快照证据','evidence')}</div>${collapsed?'':rows(3)}`
}
function trayInfo(){
 return `<div class="trays">${[false,true].map(light=>`<div class="${light?'light':''}">${[16,24,32].map(n=>`<span>${brand(n)}${n}px</span>`).join('')}</div>`).join('')}</div>
 <p>默认关闭退出，可选最小化到托盘。托盘不承担回滚职责。退出桌面版会清空演练记录。</p>
 <label class="toggle"><input type="checkbox" class="trayOption" ${tray?'checked':''}>关闭时最小化到托盘 · 本次有效</label>
 <p>${host?'双击托盘图标恢复窗口，右键菜单可完全退出。':'浏览器只模拟窗口与托盘行为。'}</p>`
}
function render(){
 const prev=document.activeElement?.dataset.do
 $('main').classList.toggle('subpage',page!==0)
 header()
 banner()
 $('#view').innerHTML=page?labPage():toolbar()+signals()+stage()
 eventsView()
 if(prev&&!modal.open)document.querySelector('[data-do="'+prev+'"]')?.focus({preventScroll:true})
}
function cancelProbe(){
 clearTimeout(probeId)
 probing=false
}
function openBox(type,title,body,focus,cl=''){
 if(!modal.open)origin=document.activeElement?.dataset.do
 dialogType=type
 modal.className=cl
 const fixed=['guard','waiting'].includes(type)
 modal.innerHTML=`<div class="modalHead"><h2 id="modalTitle">${title}</h2>${fixed?'':tool('close','关闭')}</div>${body}`
 if(!modal.open)modal.showModal()
 modal.scrollTop=0
 const next=modal.querySelector(focus||'button')||modal
 next.focus({preventScroll:true})
 if(next!==modal)next.scrollIntoView({block:'nearest'})
}
function dismiss(){
 modal.close()
 dialogType=''
 if(origin)document.querySelector('[data-do="'+origin+'"]')?.focus({preventScroll:true})
}
function scope(){
 return '<p class="scope">示例演练 · 仅变更以太网 2 的 IPv4 网关与 DNS，IPv6 不变，不影响全网。</p>'
}
function diff(before,after,lock){
 const unchanged='以太网 2 · 静态'
 const fields=[
  ['接口',unchanged,unchanged],['IPv4 / 前缀',NIC[0].ip,NIC[0].ip],
  ['默认网关',before.gw,after.gw],['有序 DNS',before.dns.join(' → '),after.dns.join(' → ')],
  ['IPv6 未托管',V6,V6],['IPv6 网关',V6GW,V6GW],['快照锁',lock?'待锁定':d.pending?'已锁定':d.backup?'可回退':'无快照',lock?'写入前锁定':(d.pending||d.backup)?'回读后释放':'仅展示']
 ]
 return `<table><thead><tr><th>配置项</th><th>当前值</th><th>目标值</th></tr></thead><tbody>${fields.map(([label,a,b])=>`<tr><th>${label}</th><td>${a}</td><td class="${a===b?'':'delta'}">${b}</td></tr>`).join('')}</tbody></table>`
}
function preview(mode){
 if(d.reason||d.config.mode===mode)return toast(d.reason||'已经是当前路径')
 const target=PLANS[mode]
 openBox('preview','切换预览 · '+target.name,scope()+diff(d.config,target,true)+
 `<p>提交后有 20 秒确认时间，未确认将自动恢复。${d.backup?'保留后将替换上次快照。':''}</p>
 <footer>${button('cancel','取消 <kbd>Esc</kbd>')+button('commit-'+mode,icon('shield')+'确认并写入配置 <kbd>Enter</kbd>','primary')}</footer>`,'[data-do^="commit-"]')
}
function manual(){
 if(!d.backup||d.reason)return
 openBox('manual','恢复上次配置 · '+d.backup.id,scope()+diff(d.config,d.backup,false)+
 `<footer>${button('cancel','取消')+button('restore','确认恢复','primary')}</footer>`,'[data-do="restore"]')
}
function waitView(text){
 render()
 openBox('waiting',text,`<div class="activity" role="status">${icon('refresh',22)}<span>快照 ${d.pending.id} · 已锁定</span></div>`)
}
function commit(mode){
 if(dialogType!=='preview'||!d.begin(mode))return
 cancelProbe()
 record(d.pending.id+' 快照已锁定 · 开始模拟写入')
 waitView('正在写入并回读…')
 const activate=(remaining=20000)=>{
  if(!d.apply(guardClock()))return
  d.deadline-=20000-remaining
  record('已写入 '+PLANS[mode].name+'，等待确认','CHECK')
  render()
  guard()
 }
 setTimeout(()=>independent?armNative(activate):activate(),400)
}
function guard(){
 const bad=d.dnsFailed||!!hostIssue()||d.scene==='unknown'
 const checks=[
 ['网关回读',d.config.gw,'direct'],
 ['DNS 有序写入',d.dnsFailed?'部分写入':d.config.dns.join(' → '),d.dnsFailed?'danger':'direct'],
 ['主机可达',hostIssue()||'可达',hostIssue()?'warn':'direct'],
 ['外部出口探测',d.exit==='timeout'?'未知 · 检测超时':d.exit==='offline'?'未知 · 断网':exitStatus()==='ok'?'已探测':'未知 · 待核验',exitStatus()==='ok'?'direct':'unknown']]
 openBox('guard','保留新配置？',`<div class="guardHead"><div>${PLANS[d.target].name}<small>快照 ${d.pending.id} · 未确认自动恢复 · ${protection}</small></div><b id="seconds">20 s</b></div>
 <div id="countLive" class="sr" aria-live="assertive" aria-atomic="true"></div><div class="meter"><div></div></div><div class="checks">${checks.map(([k,v,t])=>`<div>${k}<b class="${t}">${dot('')}${v}</b></div>`).join('')}</div>
 <p>${d.exit==='timeout'?'外部出口未知，仍可手动保留或撤销。':bad?'核验存在异常，建议立即恢复。':'仅影响当前网卡。按 Esc 可立即恢复。'}</p>
 <label class="toggle"><input type="checkbox" id="lose">演练撤销时原网卡离线</label>
 <footer>${button('undo','立即撤销并恢复',bad?'primary':'')+button('keep','保留新配置',bad?'':'primary')}</footer>`,bad?'[data-do="undo"]':'[data-do="keep"]')
 let last
 const tick=()=>{
  if(d.phase!=='guard')return
  const ms=Math.max(0,d.deadline-guardClock())
  const n=Math.ceil(ms/1000)
  $('.meter div').style.transform='scaleX('+ms/20000+')'
  if(n!==last){
   $('#seconds').textContent=n+' s'
   if([20,10,5,3,1,0].includes(n))$('#countLive').textContent=n? n+' 秒后自动恢复':'时间已到，正在恢复'
   last=n
  }
  if(!ms)recover('确认超时')
 }
 clearInterval(beat)
 beat=setInterval(tick,100)
 tick()
}
function keep(now=guardClock()){
 if(bridgePending)return nativeDecision(true,'确认超时')
 if(!d.keep(now))return recover('确认超时')
 clearInterval(beat)
 const msg='已保留'+PLANS[d.config.mode].name+' · 上次配置可恢复'
 record(msg,'OK')
 dismiss();render();toast(msg)
 $('[data-do="manual"]').focus({preventScroll:true})
}
function recover(reason,lost=$('#lose')?.checked){
 if(bridgePending)return nativeDecision(false,reason)
 if(!d.restore())return
 clearInterval(beat)
 cancelProbe()
 record(reason+' · 开始恢复 '+d.pending.id,'CHECK')
 waitView('正在恢复并核验原配置…')
 setTimeout(()=>{
  if(lost)d.fail()
  const result=!lost&&d.verifyRestore()
  const msg=result?'已恢复原配置 · 网关及有序 DNS 回读一致':'恢复失败 · 原网卡离线，快照保留'
  record(msg,result?'OK':'FAIL')
  dismiss();page=0;render()
  $('main').scrollTop=0
  $('#announce').textContent=msg
  if(result){
   toast(msg)
   $('.switch:not(:disabled)')?.focus({preventScroll:true})
  }
  else $('[data-do="retry"]').focus()
 },800)
}
function recoveryText(s){
 // Only the static documentation fixture is eligible. Never execute these lines.
 return [
 '# 仅限示例接口。请在管理员 PowerShell 中逐项核实后执行。',
 "$ErrorActionPreference = 'Stop'",
 "$nic = Get-NetAdapter | Where-Object { $_.InterfaceGuid -eq [guid]'"+s.guid+"' }",
 "if (@($nic).Count -ne 1 -or $nic.Name -ne '以太网 2') { throw '接口不匹配' }",
 "$i = $nic.ifIndex",
 "$ip = @(Get-NetIPAddress -InterfaceIndex $i -AddressFamily IPv4)",
 "if ($ip.Count -ne 1 -or $ip[0].IPAddress -ne '192.0.2.57' -or $ip[0].PrefixLength -ne 24 -or $ip[0].PrefixOrigin -ne 'Manual') { throw '地址或来源不匹配' }",
 'netsh interface ipv4 set address name=$i source=static address=192.0.2.57 mask=255.255.255.0 gateway='+s.gw,
 "if ($LASTEXITCODE -ne 0) { throw '网关恢复失败' }",
 'netsh interface ipv4 set dnsservers name=$i source=static address='+s.dns[0]+' validate=no',
 "if ($LASTEXITCODE -ne 0) { throw '首选 DNS 恢复失败' }",
 ...s.dns.slice(1).flatMap((ip,i)=>['netsh interface ipv4 add dnsservers name=$i address='+ip+' index='+(i+2)+' validate=no',"if ($LASTEXITCODE -ne 0) { throw '备用 DNS 恢复失败' }"]),
 'Get-NetIPConfiguration -InterfaceIndex $i',
 'Get-DnsClientServerAddress -InterfaceIndex $i -AddressFamily IPv4'
 ].join('\n')
}
function evidence(){
 if(!d.pending&&!d.backup&&(d.nic||d.scene==='ambiguous')){
  const n=NIC[d.nic]
  openBox('drawer','离线救援与快照证据',
   '<p>当前网卡未生成可恢复的静态配置快照。为避免误用其他接口的网关，已停用命令复制。</p>'+
   '<pre id="json"></pre><p>请在网卡列表中选择已绑定的静态接口，或载入正常场景后重试。</p>',null,'drawer')
  $('#json').textContent=JSON.stringify({interface:n.name,guid:n.guid,ipv4:n.ip,reason:d.reason},null,2)
  return
 }
 const snap=d.pending||d.backup||makeSnapshot(d.config,0)
 openBox('drawer','离线救援与快照证据',`<p>以太网 2 · ${snap.id} · ${d.pending?'锁定中':d.backup?'可回退快照':'当前配置样本，尚无回退快照'}</p>
 ${diff(d.config,snap,false)}
 <div class="row"><h3>快照 JSON</h3>${button('copy-json',icon('copy')+'复制快照')}</div><pre id="json"></pre>
 <div class="row"><h3>PowerShell / netsh</h3>${button('copy-cmd',icon('copy')+'复制命令')}</div>
 <p>仅用于文档示例网卡。请勿在真实网络运行。页面只复制文本，不会执行命令。</p><pre id="cmd"></pre>
 <div id="copyResult" role="status"></div>`,null,'drawer')
 $('#json').textContent=JSON.stringify(snap,null,2)
 $('#cmd').textContent=recoveryText(snap)
}
async function copy(id){
 const names={devices:'deviceJSON',rules:'ruleText'}
 id=names[id]||id
 const el=$('#'+id),label=$('#copyResult')
 try{
  await navigator.clipboard.writeText(el.value??el.textContent)
 }catch{
  if(el.tagName==='TEXTAREA'){
   el.select()
   label.textContent=document.execCommand('copy')?'已复制文本':'已选中文本，请按 Ctrl+C'
   return
  }
  const range=document.createRange()
  range.selectNodeContents(el)
  const selection=getSelection()
  selection.removeAllRanges();selection.addRange(range)
  if(!document.execCommand('copy')){label.textContent='已选中文本，请按 Ctrl+C';return}
  selection.removeAllRanges()
 }
 label.textContent=id==='json'?'快照已复制':id==='cmd'?'命令已复制':'已复制文本'
}
function environment(){
 if(d.locked)return
 openBox('env','选择环境',`<p>两种视图都只使用文档示例数据，不读取系统网卡。</p>
 <div class="envs">${button('demo',dot('')+'示例演练环境 · RFC 5737','split')+button('readonly',dot('')+'本机只读探测','direct')}</div>`)
}
function probe(){
 if(probing||d.locked)return
 probing=true
 render()
 probeId=setTimeout(()=>{
  probing=false;d.exit=d.measure()
  record('按需 HTTPS 出口检测（模拟） · '+(exitStatus()==='ok'?'已返回示例结果':d.exit==='timeout'?'超时，出口未知':'出口未知'),exitStatus()==='ok'?'OK':'WARN')
  render()
  toast(log[0][2])
 },650)
}
function act(k){
 clearTimeout(toastId)
 $('output').hidden=true
 if(k==='cancel'||(k==='close'&&modal.open)){
  if(dialogType==='guard')return recover('已撤销')
  if(dialogType!=='waiting')dismiss()
  return
 }
 if(k.startsWith('nav')){
  page=Number(k.slice(3));render();$('main').scrollTop=0;return
 }
 if(k.startsWith('case-')){
  const key=k.slice(5)
  if(d.readonly||d.locked)return
  if(d.backup&&dialogType!=='reset')return openBox('reset','重置演练场景？',`<p>将清除当前可回退快照，载入新的演练场景。</p><footer>${button('cancel','取消')+button(k,'载入场景','primary')}</footer>`)
  if(modal.open)dismiss()
  if(!d.reset(key))return
  cancelProbe()
  record('已载入场景 · '+SCENES[key],d.phase==='failed'?'FAIL':'INFO')
  render()
  if(d.locked){$('main').scrollTop=0;$('[data-do="retry"]').focus()}
  return
 }
 if(k.startsWith('plan-'))return preview(k.slice(5))
 if(k.startsWith('commit-'))return commit(k.slice(7))
 if(k.startsWith('copy-'))return copy(k.slice(5))
 switch(k){
  case 'env':return environment()
  case 'demo':case 'readonly':
   cancelProbe()
   d.readonly=k==='readonly'
   record(d.readonly?'只读样本 · 已禁用写入':'已返回演练环境')
   dismiss();page=0;render();break
  case 'keep':return keep()
  case 'undo':return recover('已撤销')
  case 'manual':return manual()
  case 'restore':return recover('手动回退')
  case 'retry':return recover('原网卡已重新接入')
  case 'evidence':return evidence()
  case 'ncpa':return openBox('ncpa','打开系统网络适配器','<p>模拟提示 · 按 Win + R 输入 <code>ncpa.cpl</code> 可查看系统网络适配器。本演练不会打开系统工具。</p>')
  case 'probe':return probe()
  case 'refresh':
   if(d.locked)return
   record('已刷新配置 · '+NIC[d.nic].name+' · 模拟回读')
   render();toast('已刷新示例配置');break
  case 'fold':if(page)compactEvents=!compactEvents;else folded=!folded;eventsView();$('[data-do="fold"]').focus();break
  case 'tray':return openBox('tray','托盘图标与行为',trayInfo(),null,'bubble')
  case 'max':
   if(host)host.postMessage(k)
   else {document.body.classList.toggle('maximized');toast(document.body.classList.contains('maximized')?'模拟最大化 · 紧凑导航':'已还原')}
   break
  case 'close':case 'min':
   if(host)return host.postMessage(k)
   return openBox('window',k==='min'||tray?'已模拟最小化':'已模拟关闭窗口',`<p>浏览器演练会保留当前会话，未关闭此标签页。</p><footer>${button('cancel','恢复窗口','primary')}</footer>`)
  default:
   try {labAction(k)} catch(err){errorHint(err)}
 }
}
document.addEventListener('click',e=>{
 const el=e.target.closest('[data-do]')
 if(el&&!el.disabled)act(el.dataset.do)
})
document.addEventListener('change',e=>{
 try {onLabChange(e.target)}catch(err){errorHint(err)}
 if(e.target.id==='nic'&&!d.locked){
  $('output').hidden=true
  d.nic=Number(e.target.value);cancelProbe();d.exit=d.measure()
  record('已选择 '+NIC[d.nic].name+' · '+NIC[d.nic].kind)
  render();$('#nic').focus()
 }
 if(e.target.classList.contains('trayOption')){
  tray=e.target.checked
  host?.postMessage(tray?'tray:on':'tray:off')
  document.querySelectorAll('.trayOption').forEach(x=>x.checked=tray)
 }
})
modal.addEventListener('cancel',e=>{e.preventDefault();act('cancel')})
document.addEventListener('keydown',e=>{
 const key=e.key.toLowerCase()
 if(e.ctrlKey&&(key==='r'||(key==='t'&&e.shiftKey))){
  e.preventDefault()
  if(!modal.open&&!e.repeat)act(key==='r'?'refresh':'probe')
  return
 }
 if(e.altKey&&['1','2'].includes(key)){
  e.preventDefault()
  if(!modal.open&&!e.repeat){page=0;render();preview(key==='1'?'direct':'split')}
  return
 }
 if(!modal.open)return
 if(key==='escape'){
  e.preventDefault()
  if(!e.repeat)act('cancel')
 }
 if(key==='enter'&&e.repeat)e.preventDefault()
 if(key==='tab'){
  const items=[...modal.querySelectorAll('button:not(:disabled),input:not(:disabled),select:not(:disabled),textarea:not(:disabled),[tabindex="0"]')]
  e.preventDefault()
  if(items.length)items[(items.indexOf(document.activeElement)+(e.shiftKey?-1:1)+items.length)%items.length].focus()
 }
})
$('#titlebar').addEventListener('mousedown',e=>{
 if(e.button===0&&!e.target.closest('button'))host?.postMessage('drag')
})
record('演练环境已就绪 · 不读取系统配置')
record('以太网 2 · 网关与有序 DNS 回读一致','OK')
record('模拟出口探测完成 · 国内直连 / 境外分流','CHECK')
startLab()
render()
