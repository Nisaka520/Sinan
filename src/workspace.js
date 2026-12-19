'use strict'
const inventory=new Inventory()
const deviceView={search:'',filter:'all',layout:1,zoom:1}
const lockedLab=()=>d.readonly||d.locked
const escape=s=>String(s).replace(/[<>&"']/g,x=>({'<':'&lt;','>':'&gt;','&':'&amp;','"':'&quot;',"'":'&#39;'}[x]))
function changed(text){
 record(text,'OK')
 if(modal.open)dismiss()
 render()
 toast(text)
}
function errorHint(err){
 const box=$('#errorHint')
 if(box)box.textContent=err.message
 else toast(err.message)
}
function chooser(id,label,items,value,disabled=false){
 return `<select id="${id}" aria-label="${label}" ${disabled?'disabled':''}>${Object.entries(items).map(([key,text])=>`<option value="${escape(key)}" ${String(value)===key?'selected':''}>${escape(text)}</option>`).join('')}</select>`
}
function kv(items){
 return '<dl>'+items.map(([k,v])=>`<div><dt>${k}</dt><dd>${v}</dd></div>`).join('')+'</dl>'
}
function pageHeading(index,msg,tools=''){
 return `<div class="pageTitle"><div><h2>${icon(glyphs[index],19)}${nav[index]}</h2><small>${msg}</small></div><div class="actions">${tools}</div></div>`
}
function flag(status){
 return `<span class="tag ${status==='up'?'direct':status==='down'?'danger':'unknown'}">${dot('')}${availability[status]}</span>`
}
function deviceIcon(role){
 return {router:'direct',host:'split',pc:'pc',mobile:'mobile',storage:'storage',cloud:'cloud',ap:'wifi',other:'nic'}[role]
}
function treeLayout(nodes){
 const shown=new Set(nodes.map(n=>n.id)),pos={}
 let row=0,levels=0
 const visit=(node,depth)=>{
  levels=Math.max(levels,depth)
  const kids=nodes.filter(n=>n.parent===node.id)
  const y=kids.length?kids.map(k=>visit(k,depth+1)).reduce((s,v)=>s+v,0)/kids.length:40+row++*74
  pos[node.id]=[depth*166+83,y]
  return y
 }
 nodes.filter(n=>!shown.has(n.parent)).forEach(n=>visit(n,0))
 return {pos,w:166*(levels+1),h:Math.max(275,row*74+10)}
}
function radialLayout(nodes,central){
 const center=nodes.find(n=>n.id===central)||nodes[0]
 const others=nodes.filter(n=>n!==center)
 const pos={},total=others.length
 const rx=Math.max(208,total*19),ry=Math.max(133,total*14)
 const x=rx+90,y=ry+49
 pos[center.id]=[x,y]
 others.forEach((n,i)=>{
  const a=i/total*2*Math.PI-Math.PI/2
  pos[n.id]=[x+rx*Math.cos(a),y+ry*Math.sin(a)]
 })
 return {pos,w:x*2,h:y*2}
}
function meshLayout(nodes){
 const columns=[[1,57,8],[50,6,9,10,11],[21,22]]
 const known=columns.flat()
 const extra=nodes.map(n=>n.id).filter(id=>!known.includes(id))
 if(extra.length)return treeLayout(nodes)
 const pos={1:[240,49],57:[85,148],8:[163,241],50:[334,148],6:[344,241],9:[249,328],10:[438,328],11:[560,250],21:[558,50],22:[558,148]}
 return {pos,w:654,h:371}
}
function drawMap(nodes){
 const layout=deviceView.layout
 if(!nodes.length)return '<div class="empty">没有匹配的设备。可调整筛选条件或新增示例资产。</div>'
 const {pos,w,h}=layout===0?radialLayout(nodes,50):layout===2?treeLayout(nodes):meshLayout(nodes)
 const shown=new Set(nodes.map(n=>n.id))
 const links=[]
 function edge(a,b,cls=''){
  if(!shown.has(a)||!shown.has(b)||a===b)return
  const [x1,y1]=pos[a],[x2,y2]=pos[b]
  const mid=(x1+x2)/2
  const path=layout===2?`M${x1} ${y1} H${mid} V${y2} H${x2}`:`M${x1} ${y1} L${x2} ${y2}`
  links.push(`<path class="${cls}" d="${path}"/>`)
 }
 if(layout===0){
  const hub=shown.has(50)?50:nodes[0].id
  nodes.forEach(n=>edge(hub,n.id,'proximity'))
 }else{
  nodes.forEach(n=>edge(n.parent,n.id))
  if(layout===1){
   edge(50,21,'egress');edge(50,22,'egress')
   edge(57,d.config.mode==='direct'?1:50,'currentLink')
  }
 }
 const sizes=`style="width:${w*deviceView.zoom}px;height:${h*deviceView.zoom}px"`
 return `<div class="mapScroll" tabindex="0" role="region" aria-label="设备关系图"><div class="zoomSpace" ${sizes}>
 <div class="canvasMap" style="width:${w}px;height:${h}px;transform:scale(${deviceView.zoom})">
 <svg width="${w}" height="${h}" aria-hidden="true">${links.join('')}</svg>
 ${nodes.map(n=>{
  const [x,y]=pos[n.id]
  return button('device-'+n.id,icon(deviceIcon(n.role),17)+`<span>${n.name}<code>${deviceAddr(n)}</code></span>`+dot(n.status==='up'?'direct':n.status==='down'?'danger':'unknown'),
   'node '+(n.id===inventory.selected?'picked':''),false,`style="left:${x}px;top:${y}px" title="${n.name} · ${availability[n.status]}" aria-pressed="${n.id===inventory.selected}"`)
 }).join('')}</div></div></div>`
}
function visibleDevices(){
 const {search,filter}=deviceView
 return inventory.devices.filter(n=>
  (filter==='archived'?n.archived:!n.archived&&(filter==='all'||filter===n.status))&&
  [n.name,roles[n.role],deviceAddr(n)].join(' ').toLowerCase().includes(search.toLowerCase().trim()))
}
function detailNode(n){
 if(!n)return '<div class="empty">未选中设备</div>'
 const hub=inventory.get(n.parent)
 const key=keyNodes.has(n.id)
 const count=inventory.descendants(n.id).length
 return `<div class="nodeHead">${icon(deviceIcon(n.role),21)}<h3>${n.name}</h3>${flag(n.status)}</div>
 ${kv([['设备编号','RD-'+String(n.id).padStart(3,'0')],['类型',roles[n.role]],['示例地址',deviceAddr(n)],['上联设备',hub?.name||'独立节点'],['下挂设备',count+' 台']])}
 ${key?'<small>核心设备保留固定名称、角色和上级，可调整示例状态。</small>':''}
 ${n.id===50||n.role==='cloud'?button('inspect-'+n.id,icon('logs')+'主机服务快照','inspector'):''}
 <div class="actions">${button('edit-'+n.id,'编辑','',lockedLab()||n.archived)}
 ${button('archive-'+n.id,n.archived?'恢复归档':'归档','',lockedLab()||key||!!count)}</div>
 ${count&&!key?'<small>归档前请先移走下挂设备。</small>':''}`
}
function mapBody(){
 const nodes=visibleDevices()
 const selected=nodes.find(n=>n.id===inventory.selected)||nodes[0]
 if(selected)inventory.selected=selected.id
 const layout=deviceView.layout
 const desc=['围绕中心设备排列 · 连线仅表示同组','实线上联 · 虚线为云端候选 · 琥珀为本机路径','按上联关系分层 · 独立节点分开显示','共 '+nodes.length+' 台设备'][layout]
 return `<section class="mapCard"><div class="row"><small>${desc}</small>
 ${layout===3?'':`<div class="actions zoom">${button('zoom-less','−','',deviceView.zoom<=.6,'aria-label="缩小"')+button('zoom-reset',Math.round(deviceView.zoom*100)+'%')+button('zoom-plus','+','',deviceView.zoom>=1.6,'aria-label="放大"')}</div>`}</div>
 ${layout===3?`<div class="assetList">${nodes.map(n=>button('device-'+n.id,icon(deviceIcon(n.role))+`<span>${n.name}</span><code>${deviceAddr(n)}</code>${flag(n.status)}`,n.id===selected.id?'picked':'')).join('')||'<div class="empty">没有匹配项目</div>'}</div>`:drawMap(nodes)}</section>
 <section class="assetDetail">${detailNode(selected)}</section>`
}
function inventoryPage(){
 const nodes=inventory.active,online=nodes.filter(n=>n.status==='up').length
 return pageHeading(1,`已登记 ${nodes.length} 台 · 在线 ${online} 台 · 仅使用文档地址`,
  button('undo-inventory',icon('roll')+'撤销编辑','',!inventory.previous||lockedLab())+button('exchange','导入 / 导出')+button('newDevice','＋ 新增设备','primary',lockedLab()))+
 `<div class="listTools"><div class="tabs">${['星型','网状','树状','列表'].map((t,i)=>button('topo'+i,t,i===deviceView.layout?'chosen':'',false,`aria-pressed="${i===deviceView.layout}"`)).join('')}</div>
 <input type="search" placeholder="搜索名称、类型或地址" id="deviceSearch" value="${escape(deviceView.search)}" maxlength="40" aria-label="搜索设备">
 ${chooser('deviceFilter','状态筛选',{all:'全部设备',...availability,archived:'已归档'},deviceView.filter)}</div>
 <div class="assetWorkspace" id="mapBody">${mapBody()}</div>`
}
function refreshMap(){
 const map=$('#mapBody'),el=$('.mapScroll')||$('.assetList')
 const pos=[el?.scrollLeft||0,el?.scrollTop||0]
 const prev=document.activeElement?.dataset.do
 map.innerHTML=mapBody()
 const after=$('.mapScroll')||$('.assetList')
 if(after)after.scrollTo(...pos)
 if(prev)map.querySelector('[data-do="'+prev+'"]')?.focus({preventScroll:true})
}
function deviceEditor(n){
 if(lockedLab())return
 const key=n&&keyNodes.has(n.id)
 const banned=new Set(n?[n.id,...inventory.descendants(n.id).map(x=>x.id)]:[])
 const parent={0:'独立节点'}
 inventory.active.filter(x=>!banned.has(x.id)).forEach(x=>parent[x.id]=x.name)
 const id=n?.id||inventory.nextId
 openBox('device',n?'编辑示例设备':'新增示例设备',
 `<form id="deviceForm" data-id="${id}" class="formGrid">
 <label class="full">设备名称<input type="text" id="deviceName" placeholder="例如 书房电脑" required maxlength="16" autocomplete="off" value="${n?.name||''}" ${key?'readonly':''}></label>
 <label>设备类型${chooser('deviceRole','设备类型',roles,n?.role||'other',key)}</label>
 <label>上联设备${chooser('deviceParent','上联设备',parent,n?.parent??1,key)}</label>
 <label>示例状态${chooser('deviceStatus','示例状态',availability,n?.status||'unknown')}</label>
 <label>固定编号<code>RD-${String(id).padStart(3,'0')}</code></label>
 <div id="advice" class="full"></div>
 <small class="full">只填写示例名称。地址按编号自动分配，不能输入真实 IP、密钥或订阅。</small>
 <div id="errorHint" class="full" role="alert"></div></form>
 <footer>${button('cancel','取消')+button('saveDevice','保存设备','primary')}</footer>`,key?'#deviceStatus':'#deviceName')
}
function proposeRole(){
 const pick=classify($('#deviceName').value)
 $('#advice').innerHTML=pick?`本地分类建议　${roles[pick.role]} · 匹配「${pick.term}」 ${button('suggest-'+pick.role,'采用建议')}`:'暂无充分依据，请手动选择设备类型。'
}
function saveDevice(){
 if(lockedLab()||dialogType!=='device')return
 const id=+$('#deviceForm').dataset.id
 inventory.save({id,name:$('#deviceName').value.trim(),role:$('#deviceRole').value,parent:+$('#deviceParent').value,status:$('#deviceStatus').value,archived:false})
 deviceView.filter='all';deviceView.search=''
 changed('设备 RD-'+id+' 已保存')
}
function exchange(){
 openBox('exchange','设备清单 · RouteDeck/1',
 `<p>默认隐藏自定义名称。只复制清单，不含运维日志、凭据或进程规则。导入仅接受本工具的文档示例，替换前会验证拓扑。</p>
 <label class="toggle"><input type="checkbox" id="includeNames">包含自定义名称</label>
 <textarea spellcheck="false" id="deviceJSON" aria-label="设备清单 JSON" maxlength="32000"></textarea>
 <div id="errorHint" role="alert"></div><div id="copyResult" role="status"></div>
 <footer>${button('copy-devices',icon('copy')+'复制清单')+button('load-devices','检查导入','primary',lockedLab())}</footer>`)
 $('#deviceJSON').value=inventory.export(true)
}
let incoming
function checkImport(){
 if(lockedLab()||dialogType!=='exchange')return
 incoming=fromJSON($('#deviceJSON').value)
 const added=incoming.filter(n=>!inventory.get(n.id)).length
 openBox('replace','替换演练清单？',`<p>清单有 ${incoming.length} 条记录，其中 ${added} 条为新编号。替换会保留一次撤销机会。</p><footer>${button('cancel','取消')+button('replace-devices','确认替换','primary')}</footer>`)
}
const policy=new Policy()
const getDevice=id=>inventory.get(id)
function actualEndpoint(){
 if(['offline','unknown'].includes(d.scene)||d.phase==='failed')return null
 return policy.endpoint(inventory)
}
function exitStatus(){
 if(d.exit==='ok'&&d.config.mode==='split'&&!actualEndpoint())return 'unknown'
 return d.exit
}
function hostIssue(){
 if(d.scene==='offline')return '不可达'
 if(d.config.mode==='split'&&d.scene==='unknown')return '未验证'
 const gateway=getDevice(d.config.mode==='split'?50:1)
 return gateway.status==='down'?'不可达':gateway.status==='unknown'?'未验证':null
}
function impacted(){
 return inventory.impact(d.config.mode)
}
function serviceInfo(n){
 const active=policy.services[n.id]
 return n.status!=='up'||d.scene==='offline'||n.id===50&&d.scene==='unknown'?'未知':active?'运行中':'已停止'
}
function inspectHost(id){
 const n=getDevice(id)
 const primary=id===50
 const tracked=primary||id===21||id===22
 const details=primary?[['角色','Linux · 旁路由'],['Mihomo',serviceInfo(n)],['DNS',n.status==='up'&&!d.dnsFailed&&d.scene!=='offline'?'示例解析正常':'待核验'],['热点',inventory.get(6)?.status==='up'?'示例已启用':'未知']]:
 [['角色','云端出口'],['sing-box',serviceInfo(n)],['策略组',policy.group],['当前使用',actualEndpoint()===n.id?'是':'否']]
 openBox('inspect',n.name+' · 主机服务快照',
 `<p class="scope">仅展示演练清单，未发起 SSH 或控制接口请求。</p>
 ${kv([['设备地址',deviceAddr(n)],['主机状态',availability[n.status]],...(tracked?details:[['托管服务','未登记']])])}
 <p>主机在线、服务运行和实际出口分别核验。仅在共享策略页可模拟服务变更。</p>
 <footer>${button('cancel','关闭')+button('gotoPolicy',icon('lock')+'查看共享策略')}</footer>`)
}
function sharedPage(){
 const endpoint=getDevice(actualEndpoint())
 const list=impacted()
 const host=getDevice(50)
 const disabled=lockedLab()||['offline','unknown'].includes(d.scene)
 const serviceRow=(n,key)=>`<div class="service">
 <span>${icon(deviceIcon(n.role))} ${n.name}</span><code>${key}</code>${flag(n.status)}
 <span>${serviceInfo(n)}</span>
 ${button('inspect-'+n.id,'详情')+button('service-'+n.id,policy.services[n.id]?'模拟停止':'模拟启动','',disabled||n.status!=='up')}</div>`
 return pageHeading(2,'共享变更单独确认 · 此处不修改 Windows 网关与 DNS',
 button('sharedUndo',icon('roll')+'恢复上一次策略','',lockedLab()||!policy.previous))+
 `<section class="shared panel"><div class="sectionTitle"><h2>${icon('warn',19)}全网共享线路</h2><span class="risk">影响局域网与热点设备</span></div>
 <div class="stats"><div>共享网关<strong>${deviceAddr(host)}</strong></div><div>当前策略<strong>${policy.group}</strong></div><div>可用出口<strong>${endpoint?endpoint.name:'尚未验证'}</strong></div><div>可能受影响<strong>${list.length} 台</strong></div></div>
 <div class="tokens">${list.map(n=>`<span>${n.name}</span>`).join('')||'无在线下挂设备'}</div>
 </section><section class="panel"><h2>${icon('fork')}选择策略</h2><div class="choices">
 ${Object.entries(strategies).map(([k,t])=>{
  const chosen=k===policy.group
  const pick=getDevice(policy.endpoint(inventory,k))
  return button('strategy-'+k,`<span>${t}</span><small>${k==='AUTO'?'按 A、B 顺序选择已就绪节点':deviceAddr(getDevice(k==='A'?21:22))}</small><b>${chosen?'✓ 当前策略':!pick?'暂不可用':'预览变更 →'}</b>`,chosen?'picked':'',disabled||!pick||chosen)
 }).join('')}</div>
 <small>候选服务就绪只表示模拟的控制状态，实际出口以总览中的独立检测为准。</small></section>
 <section class="panel"><h2>${icon('split')}服务状态</h2>
 ${serviceRow(host,'Mihomo')+serviceRow(getDevice(21),'sing-box')+serviceRow(getDevice(22),'sing-box')}
 <small>状态为「未知」时，需先在设备拓扑核实示例主机。只读环境与恢复锁定期间禁止变更。</small></section>`
}
let sharedOperation
function reviewPolicy(op){
 if(lockedLab())return
 const name=op==='restore'?'恢复上一次共享策略及服务状态':typeof op==='number'?
  (policy.services[op]?'停止':'启动')+getDevice(op).name+' · '+(op===50?'Mihomo':'sing-box'):
  '从 '+policy.group+' 切换至 '+op
 sharedOperation=op
 openBox('shared','全网变更 · 仅限演练',`<div class="warningBlock">${icon('warn',20)}影响局域网与热点设备</div><h3>${name}</h3>
 <p>模拟变更可能使共享线路中断。不会修改本机的网关、DNS、进程规则或真实远程服务。</p>
 ${kv([['影响范围',impacted().map(n=>n.name).join('、')||'无在线关联设备'],['当前策略',policy.group],['可回退状态',op==='restore'?'恢复后消耗该快照':'保留变更前的共享策略和服务状态']])}
 <label class="toggle"><input id="policyLoss" type="checkbox">模拟控制连接中断，自动撤销本次变更</label>
 <div id="errorHint" role="alert"></div><footer>${button('cancel','取消')+button('confirm-policy',icon('lock')+'确认共享演练','caution')}</footer>`,'[data-do="cancel"]')
}
function confirmPolicy(){
 if(dialogType!=='shared'||lockedLab())return
 const op=sharedOperation
 const before=policy.state(),backup=policy.previous
 policy.change(op,inventory)
 if($('#policyLoss').checked){
  Object.assign(policy,before);policy.previous=backup
  dismiss();record('共享控制连接中断 · 已恢复变更前的策略与服务状态','WARN')
  render();toast(log[0][2]);return
 }
 if(d.config.mode==='split'){cancelProbe();d.exit='unknown'}
 changed('已在演练环境更新共享策略 · '+policy.group)
}
function routeResult(name){
 const plan=policy.plan(name)
 const dest=getDevice(actualEndpoint())
 const via=plan.target==='PROXY'?dest?'经 '+dest.name:'代理出口未就绪':
  plan.target==='REJECT'?'已阻止':d.config.mode==='split'?'交由上游小主机分流':'经主路由直连'
 return `<b>${targets[plan.target]||'未接管'}</b>　${plan.source} · ${via}`
}
function processPage(){
 return pageHeading(3,'按进程名匹配 · 离线规则引擎，不拦截系统流量',
 button('restoreRules',icon('roll')+'撤销','',lockedLab()||!policy.previousRules)+button('rulesIO','导入 / 导出')+button('addRule','＋ 添加规则','primary',lockedLab()))+
 `<section class="panel"><div class="row"><h2>${icon('fork')}本地客户端模拟</h2>
 ${button('toggleClient',policy.enabled?'停止模拟':'启动模拟','',lockedLab())}</div>
 <p>直连仅绕过本地规则引擎，仍遵循当前网卡路径。客户端停止时所有应用均标记为未接管。</p>
 <div class="testRule"><label>规则试算</label><input id="testApp" aria-label="示例进程名" maxlength="40" value="browser.exe" spellcheck="false"><div id="testHit">${routeResult('browser.exe')}</div></div></section>
 <section class="panel"><div class="row"><h2>匹配顺序</h2><small>从上到下，命中后停止</small></div>
 <div class="rules">${policy.rules.map((r,i)=>`<div class="ruleRow">
 <code>${String(i+1).padStart(2,'0')}</code><code>${r.name}</code>
 ${chooser('rule'+i,'规则策略 '+r.name,targets,r.target,lockedLab())}
 ${button('enable-'+i,r.enabled?'已启用':'已停用',r.enabled?'enabled':'',lockedLab(),`aria-label="切换规则 ${r.name}" aria-pressed="${r.enabled}"`)}
 ${button('raise-'+i,'↑','',lockedLab()||i===0,'aria-label="提高优先级"')+button('lower-'+i,'↓','',lockedLab()||i===policy.rules.length-1,'aria-label="降低优先级"')+button('deleteRule-'+i,'移除','',lockedLab())}
 </div>`).join('')||'<p>暂无应用规则，所有进程使用默认策略。</p>'}</div>
 <div class="defaultRule">未命中时 · MATCH ${chooser('fallback','默认策略',targets,policy.fallback,lockedLab())}</div></section>
 <section class="panel"><h2>示例进程</h2>${workloads.map(a=>`<div class="testLine"><code>${a.name}</code><span>${routeResult(a.name)}</span></div>`).join('')}</section>`
}
function rulesIO(){
 openBox('rulesIO','Clash 规则片段',`<p>仅支持 PROCESS-NAME 和末尾 MATCH，策略限 DIRECT、PROXY、REJECT。导出忽略停用项。不要粘贴订阅、节点或完整配置。</p>
 <textarea id="ruleText" spellcheck="false" aria-label="规则片段" maxlength="6000"></textarea>
 <div id="errorHint" role="alert"></div><div id="copyResult" role="status"></div>
 <footer>${button('copy-rules',icon('copy')+'复制片段')+button('replaceRules','校验并替换','primary',lockedLab())}</footer>`)
 $('#ruleText').value=policy.export()
}
function addRule(){
 openBox('newRule','添加应用规则',`<div class="formGrid"><label>示例进程名<input id="ruleName" autocomplete="off" maxlength="40" placeholder="player.exe"></label><label>策略${chooser('ruleTarget','目标策略',targets,'DIRECT')}</label></div>
 <p>每个进程只保留一条精确规则。规则仅作用于演练流量。</p><div id="errorHint" role="alert"></div>
 <footer>${button('cancel','取消')+button('saveRule','添加规则','primary')}</footer>`,'#ruleName')
}
function mutateRules(op,index,value){
 if(lockedLab())return
 const set=policy.ruleSet()
 if(op==='fallback')set.fallback=value
 if(op==='editRule')set.rules[index].target=value
 if(op==='enable')set.rules[index].enabled=!set.rules[index].enabled
 if(op==='deleteRule')set.rules.splice(index,1)
 if(op==='raise'||op==='lower'){
  const pos=index+(op==='raise'?-1:1)
  if(!set.rules[pos])return
  set.rules.splice(pos,0,...set.rules.splice(index,1))
 }
 if(op==='add')set.rules.push(value)
 policy.applyRules(set)
 changed('进程分流规则已更新 · '+policy.rules.length+' 条')
}
function observe(){
 const down=d.scene==='offline'||d.phase==='failed'||getDevice(57).status==='down'||!!hostIssue()
 const services=inventory.get(50).status==='up'&&d.scene!=='unknown'
 policy.tick(inventory,down,!services)
}
function amount(kib){
 if(kib>=1048576)return (kib/1048576).toFixed(2)+' GiB'
 if(kib>=1024)return (kib/1024).toFixed(2)+' MiB'
 return Math.round(kib)+' KiB'
}
let windowSec=60,scopeMeter='all'
function meterBody(){
 const traffic=policy.samples.slice(-windowSec)
 const last=traffic.at(-1)
 const vals=scopeMeter==='all'?['down','up']:['proxyDown','proxyUp']
 const peak=Math.max(256,Math.ceil(Math.max(...traffic.flatMap(s=>vals.map(k=>s[k])))/256)*256)
 const lines=vals.map((k,i)=>{
  const pts=traffic.map((sample,j)=>[(windowSec-traffic.length+j)*780/(windowSec-1),167-158*sample[k]/peak])
  return `<polyline points="${pts.map(pair=>pair.join(',')).join(' ')}" class="trace t${i}"/>`
 }).join('')
 const tiles=vals.map((k,i)=>`<div>${i?'↑ 上传':'↓ 下载'}<strong class="t${i}">${amount(last[k])}/s</strong></div>`).join('')+
  vals.map((k,i)=>`<div>累计${i?'上传':'下载'}<strong>${amount(policy.totals[k])}</strong></div>`).join('')
 return `<div class="stats">${tiles}</div>
 <div class="chart"><div class="axis">${[4,3,2,1,0].map(i=>`<span>${amount(peak*i/4)}</span>`).join('')}</div>
 <svg viewBox="0 0 780 176" preserveAspectRatio="none" aria-label="下载与上传速率，单位每秒" role="img">
 ${[0,1,2,3,4].map(i=>`<path d="M0 ${9+i*39.5}h780"/>`).join('')}${lines}</svg></div>
 <div class="row chartLabel"><small>−${windowSec} 秒</small><small>模拟采样 · ${policy.seconds} 秒</small></div>
 <h3>示例进程 · 最近一个采样点</h3>
 ${last.apps.map(a=>`<div class="appRate"><code>${a.name}</code><span>${a.reason||targets[a.target]||'未接管'}</span><code>↓ ${amount(a.down)}/s</code><code>↑ ${amount(a.up)}/s</code></div>`).join('')}`
}
function trafficPage(){
 return pageHeading(4,'每秒生成一个合成样本 · 网卡总量已包含代理子集，请勿相加',
  chooser('meterScope','统计来源',{all:'网卡总量',proxy:'代理子集'},scopeMeter)+chooser('meterWindow','统计时间',{30:'近 30 秒',60:'近 60 秒',120:'近 120 秒'},windowSec)+button('pause',policy.paused?'继续采样':'暂停采样'))+
 `<section class="panel" id="traffic">${meterBody()}</section>`
}
let logFilter='all'
function diagnoses(){
 const result=[]
 const add=(label,reason,fix)=>result.push({label,reason,fix})
 if(d.phase==='failed')add('恢复锁定','锁定快照 '+d.pending.id+' 等待原网卡。','先核对接口编号和快照，重试成功前不要切换路径。')
 if(d.nic||d.scene==='ambiguous')add('接口限制',d.reason,'返回静态以太网示例后再预览变更。')
 if(d.scene==='offline')add('链路中断','网关配置仍存在，当前探测未连通。','先检查本地链路，再核验网关与 DNS。')
 if(d.dnsFailed)add('DNS 顺序不一致','当前 '+d.config.dns.join(' → ')+'，预期 '+PLANS[d.config.mode].dns.join(' → ')+'。','对照已锁定快照，优先恢复原配置。')
 if(d.exit==='timeout')add('实际出口未知','外部请求超时，网关和 DNS 单独核验。','稍后按需重试。单点超时无法证明线路故障。')
 if(!actualEndpoint())add('共享路径待核实','主机、Mihomo 或候选出口未同时就绪。','到共享策略页查看服务状态，核实在线节点和策略选择。')
 if(!policy.enabled)add('本地客户端已停止','进程分流当前未接管应用。','需要演练按进程分流时，可在进程分流页重新启动。')
 if(!result.length)add('未发现配置冲突','当前示例网关、DNS 顺序与候选服务状态一致。','IPv6 未托管，不能据此推断所有流量均走 IPv4 分流。')
 return result
}
function filteredRows(){
 return log.map(([time,level,text])=>logFilter!=='all'&&logFilter!==level?'':`<div class="log"><time>${time}</time><b class="${level}">${level}</b><span>${escape(text)}</span></div>`).join('')||'<div class="empty">该级别没有事件</div>'
}
function logsPage(){
 return pageHeading(5,'本地规则诊断 · 仅提供排查建议，不代为操作',button('harness',icon('copy')+'Harness 快照'))+
 `<section class="panel"><h2>${icon('probe')}诊断依据</h2>
 ${diagnoses().map(x=>`<div class="finding"><b>${x.label}</b><div>${x.reason}<small>${x.fix}</small></div></div>`).join('')}</section>
 <section class="panel"><div class="row"><h2>会话事件 · ${log.length} / 100</h2>
 ${chooser('logFilter','事件等级',{all:'全部事件',OK:'完成',INFO:'信息',CHECK:'核验',FAIL:'失败',WARN:'警告'},logFilter)}</div>
 <div class="logList">${filteredRows()}</div></section>`
}
function report(){
 return {schema:'RouteDeck/Harness/1',mode:'simulated',permissions:['read'],interface:{kind:NIC[d.nic].kind,writable:false},
  state:{phase:d.phase,selected:d.nic||d.scene==='ambiguous'?null:d.config.mode,dns:d.nic||d.scene==='ambiguous'?'unknown':d.dnsFailed?'partial':d.scene==='offline'||d.phase==='failed'?'unavailable':'matched',ipv6Managed:false,exit:exitStatus()},
  assets:inventory.active.map(({id,role,status,parent})=>({id,role,status,parent})),
  proxy:{group:policy.group,eligible:actualEndpoint(),clientEnabled:policy.enabled,ruleCount:policy.rules.length},
  findings:diagnoses().map(x=>x.label)}
}
function harness(){
 openBox('harness','Harness · 只读数据契约',`<p>仅含演练状态、设备编号和关系。已排除自定义名称、进程名、凭据、请求地址及原始日志。不会建立外部连接。</p>
 <div class="row">RouteDeck/Harness/1 ${button('copy-report',icon('copy')+'复制 JSON')}</div>
 <pre id="report"></pre><div id="copyResult" role="status"></div>`,null,'drawer')
 $('#report').textContent=JSON.stringify(report(),null,2)
}
function settingsPage(){
 return pageHeading(6,'RouteDeck 0.3.0 · 离线演练版')+fileSection()+
 `<section class="panel"><h2>窗口与托盘</h2>${trayInfo()}</section>
 <section class="panel"><h2>运行边界</h2>
 ${kv([['确认保护',protection],['超时恢复','20 秒'],['设备数据','内存 · 仅主动复制'],['主机连接','仅状态样本 · 无 SSH'],['应用程序','仅精确进程名示例'],['远程更新','关闭 · 离线包']])}
 <p>切换、服务控制和流量均为演练。未启用网络写入或提权。关闭演练会话会清空设备与规则修改。</p>
 ${button('help','快捷键说明')}</section>`
}
function labPage(){
 return [null,inventoryPage,sharedPage,processPage,trafficPage,logsPage,settingsPage][page]()
}
function labAction(k){
 if(k.startsWith('file-'))return fileAction(k)
 const [op,raw]=k.split('-')
 const id=Number(raw)
 if(/^topo[0-3]$/.test(k)){deviceView.layout=Number(k.slice(4));render();return}
 const viewOnly=['device','zoom','inspect','exchange','copy','gotoPolicy','rulesIO','pause','harness','help']
 if(lockedLab()&&!viewOnly.includes(op))return
 switch(op){
  case 'device':inventory.selected=id;refreshMap();break
  case 'zoom':deviceView.zoom=raw==='reset'?1:Math.round((deviceView.zoom+(raw==='less'?-.2:.2))*10)/10;refreshMap();break
  case 'newDevice':return deviceEditor()
  case 'edit':return deviceEditor(inventory.get(id))
  case 'saveDevice':return saveDevice()
  case 'suggest':$('#deviceRole').value=raw;$('#advice').textContent='已采用分类建议，可继续调整';break
  case 'archive':{
   const n=getDevice(id)
   if(!n||keyNodes.has(id)||inventory.descendants(id).length)return
   inventory.save({...n,archived:!n.archived})
   changed(n.archived?'设备已恢复':'已归档 · 可从已归档列表恢复')
   break
  }
  case 'undo':
   if(k==='undo-inventory'&&inventory.undo()){deviceView.filter='all';deviceView.search='';changed('已撤销上一次清单变更')}
   break
  case 'exchange':return exchange()
  case 'load':return checkImport()
  case 'replace':
   if(dialogType==='replace'){inventory.replace(incoming,50);deviceView.search='';deviceView.filter='all';changed('设备清单已替换')}
   break
  case 'inspect':return inspectHost(id)
  case 'gotoPolicy':dismiss();act('nav2');break
  case 'strategy':return reviewPolicy(raw)
  case 'service':return reviewPolicy(id)
  case 'sharedUndo':return reviewPolicy('restore')
  case 'confirm':return confirmPolicy()
  case 'toggleClient':policy.enabled=!policy.enabled;changed('进程规则模拟已'+(policy.enabled?'启动':'停止'));break
  case 'enable':case 'raise':case 'lower':case 'deleteRule':return mutateRules(op,id)
  case 'addRule':return addRule()
  case 'saveRule':return mutateRules('add',null,{name:$('#ruleName').value.trim(),target:$('#ruleTarget').value,enabled:true})
  case 'rulesIO':return rulesIO()
  case 'replaceRules':policy.applyRules(parseRules($('#ruleText').value));changed('已校验并载入规则片段');break
  case 'restoreRules':
   if(policy.previousRules){policy.applyRules(policy.previousRules);policy.previousRules=null;changed('已恢复上一版规则')}
   break
  case 'pause':policy.paused=!policy.paused;render();break
  case 'harness':return harness()
  case 'help':openBox('help','键盘操作',kv([['Alt + 1 / 2','直连 / 分流预览'],['Ctrl + R','刷新示例'],['Ctrl + Shift + T','检测出口'],['Tab / Shift + Tab','移动焦点'],['Esc','取消或恢复'],['Enter','执行当前按钮']]));break
 }
}
function onLabChange(el){
 const {id,value}=el
 if(id==='deviceFilter'){deviceView.filter=value;refreshMap()}
 if(id==='includeNames')$('#deviceJSON').value=inventory.export(!el.checked)
 if(id==='meterScope'){scopeMeter=value;render();$('#meterScope').focus()}
 if(id==='meterWindow'){windowSec=Number(value);render();$('#meterWindow').focus()}
 if(id==='logFilter'){logFilter=value;$('.logList').innerHTML=filteredRows()}
 if(lockedLab())return
 if(/^rule\d+$/.test(id))mutateRules('editRule',Number(id.slice(4)),value)
 if(id==='fallback')mutateRules('fallback',null,value)
}
document.addEventListener('input',e=>{
 const {id,value}=e.target
 if(id==='deviceSearch'){deviceView.search=value;refreshMap()}
 if(id==='deviceName')proposeRole()
 if(id==='testApp')$('#testHit').innerHTML=ruleName.test(value)?routeResult(value):'请输入示例进程名，如 browser.exe'
})
document.addEventListener('submit',e=>{e.preventDefault();if(e.target.id==='deviceForm')act('saveDevice')})
function startLab(){
 for(let t=0;t<60;t++)observe()
 setInterval(()=>{
  if(policy.paused||document.hidden)return
  observe()
  if(page===4&&$('#traffic'))$('#traffic').innerHTML=meterBody()
 },1000)
}
