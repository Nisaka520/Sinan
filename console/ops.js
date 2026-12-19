'use strict'
const hintsByKind=[
 ['router',/路由|网关|\b(?:gateway|router|openwrt|gw)\d*\b/i,'路由或网关'],
 ['windows',/工作站|台式机|\b(?:win(?:dows)?|desktop|pc)\d*\b/i,'Windows 或电脑'],
 ['linux',/小主机|树莓派|\b(?:linux|ubuntu|debian|raspberry|centos|fedora|rpi)\d*\b/i,'Linux 或小主机'],
 ['switch',/交换机|\b(?:switch|sw)\d*\b/i,'交换机'],
 ['nas',/存储|群晖|威联通|\b(?:nas|synology|qnap)\d*\b/i,'网络存储'],
 ['cloud',/云端|云主机|云服务器|\b(?:vps|cloud|ecs)\d*\b/i,'云服务器'],
 ['mobile',/手机|平板|\b(?:iphone|ipad|android|phone|tablet)\d*\b/i,'移动设备']
]
function classify(name,host,tags){
 const parts=[name,tags,host.split('.')[0]].map(x=>x.replace(/[_-]/g,' '))
 const matches=hintsByKind.map(([kind,re,hint])=>{
  const hits=parts.map(s=>re.test(s))
  return {kind,hint,via:['名称','标签','主机名'][hits.indexOf(true)],weight:hits.reduce((n,y,i)=>n+(y?[3,2,1][i]:0),0)}
 }).filter(x=>x.weight).sort((a,b)=>b.weight-a.weight)
 return matches[0]?.weight===matches[1]?.weight?null:matches[0]
}
function typeSuggestion(){
 return classify($('aName').value,$('aHost').value,$('aTags').value)
}
function bindSuggestion(){
 const redraw=()=>{
  const guess=typeSuggestion()
  $('aSuggest').innerHTML=!guess?'根据名称、标签和主机名在本机识别类型，多个类型并列时不推荐。':
   icon('radar',15)+`${guess.via}含有${guess.hint}特征，建议选用 <b>${assetKinds[guess.kind][0]}</b>${$('aKind').value===guess.kind?tag('已选用','teal'):button('ops:accept','采用建议','check','textBtn')}`
 }
 for(const id of ['aName','aTags','aHost','aKind'])$(id).oninput=redraw
 redraw()
}
const marks={ok:['通过','teal'],review:['需核对','amber'],blocked:['受阻','red'],unknown:['未判断','muted']}
const badge=s=>tag(dot(marks[s][1])+marks[s][0],marks[s][1])
function inspectLocal(){
 const online=!!state&&!loading,available=book.version>=0
 const active=book.devices.filter(d=>!d.archived)
 const parents=new Set(active.map(d=>d.parent))
 const isolated=active.filter(d=>!d.parent&&!d.links.length&&!parents.has(d.id)).length
 const connections=active.reduce((n,d)=>n+Number(!!d.parent)+d.links.length/2,0)
 const counts=available?{active:active.length,archived:book.devices.length-active.length,connections,isolated}:null
 const routeCount=state?.active?.length||0,dnsCount=state?.dns?.length||0
 const meta=[]
 const push=(id,title,status,explain,fix,target)=>meta.push({id,title,status,explain,fix,target})
 push('adapter','默认接口',loading?'unknown':!state?'blocked':problem?'review':'ok',
  loading?'等待读取网卡':!state?'未读到默认接口':problem?'当前接口不满足静态切换条件':'已取得默认接口配置',
  !state?'在 Windows 中核对网卡状态，再刷新配置。':problem?'打开总览核对网卡模式与限制，保留当前配置。':'网卡配置已读取。','page0')
 push('route','IPv4 默认路由',!online?'unknown':routeCount===0?'blocked':routeCount===1?'ok':'review',
  online?'已读取 '+routeCount+' 条活动默认路由':'缺少网卡快照','核对默认路由数量和当前网络路径。','page1')
 push('dns','DNS 配置',!online?'unknown':!dnsCount?'review':new Set(state.dns).size===dnsCount?'ok':'review',
  online?'已配置 '+dnsCount+' 个 IPv4 DNS 条目':'缺少网卡快照','检查 DNS 是否缺失或重复，此处不发送解析请求。','page1')
 push('plan','方案匹配',!online?'unknown':which()>=0?'ok':'review',
  !online?'等待网卡快照':which()>=0?'网关和 DNS 顺序与方案一致':plans.some(Boolean)?'当前路径与保存方案不同':'尚未保存网络方案','在总览核对网关和 DNS 顺序，再决定是否保存本机方案。','page0')
 push('recovery','恢复快照',snapshot==='pending'?'blocked':loading?'unknown':'ok',
  snapshot==='pending'?'存在待处理的恢复快照':snapshot==='last'?'已有历史快照，无待处理项':loading?'等待读取快照':'无待处理的恢复快照','优先查看离线救援中的原配置，核实当前状态。','rescue')
 push('meter','流量采样',!online||paused?'unknown':readingError?'review':samples.length?'ok':'unknown',
  !online?'缺少网卡快照':paused?'采样已暂停':readingError?'读取计数器失败':samples.length?'有可用的速率样本':'等待首个样本','打开实时流量页，核对采样与网卡状态。','page2')
 push('inventory','本机设备库',available?'ok':book.error?'blocked':'unknown',
  available?'在用 '+active.length+' 台，归档 '+counts.archived+' 台':book.error?'设备库读取失败':'正在打开设备库','查看设备库错误提示，保留原有文件。','page7')
 push('links','设备关联',!available||!active.length?'unknown':isolated?'review':'ok',
  !available?'设备库不可用':!active.length?'尚未登记设备':isolated?'有 '+isolated+' 台未登记任何连接':'已登记 '+connections+' 条连接','核对独立设备是否需要登记上级或额外连接。云端设备也可单独存在。','page7')
 const report={schema:'RouteDeck.Harness/1',readOnly:true,source:demo?'demo':'desktop',counts,checks:meta.map(({id,status})=>({id,status}))}
 return {report,meta}
}
function opsHeading(){
 return button('ops:refresh','刷新配置','reload','',loading||probing)+button('ops:report','Harness 报告','files','primary')
}
function opsPage(){
 const {meta,report}=inspectLocal(),c=report.counts
 const attention=meta.filter(d=>d.status==='blocked'||d.status==='review').sort((a,b)=>
  (a.id==='recovery'?-1:a.status==='blocked'?0:1)-(b.id==='recovery'?-1:b.status==='blocked'?0:1))
 const ok=meta.filter(d=>d.status==='ok').length,missing=meta.length-ok-attention.length
 const summary=attention.length?attention.length+' 项待处理':missing?'尚有未判断项':'本地检查通过'
 const row=({id,status,title,explain,target})=>`<button class="checkRow" data-check="${id}" data-state="${status}" data-act="${target}"><b>${title}</b><span>${explain}</span>${badge(status)}${icon('right',15)}</button>`
 return `<section class="panel opsSummary"><div class="score ${attention.length?'amber':'teal'}" style="--angle:${ok*45}deg"><strong>${ok}<small>/8</small></strong></div>
  <div><h2>${summary}</h2><p>${ok} 项通过　·　${missing} 项未判断　·　仅检查本地配置</p></div>
  <div class="opsTotals">${[['在用设备',c?.active],['已登记连接',c?.connections],['独立设备',c?.isolated]].map(([label,num])=>`<div><small>${label}</small><b>${num??'—'}</b></div>`).join('')}</div></section>
  <div class="opsGrid"><section class="panel">${panelHead('检查结果',tag(demo?'示例数据':'本机快照'))}${meta.map(row).join('')}</section>
  <div class="opsSide"><section class="panel content">${panelHead('处理建议',tag('本地规则'))}
  ${attention.length?attention.map(r=>`<button class="advice" data-act="${r.target}"><b>${r.title}${icon('arrow',16)}</b><span>${r.fix}</span></button>`).join(''):`<div class="clearOps">${icon(missing?'clock':'check',20)}${missing?'部分检查缺少数据，稍后可重新检查。':'当前没有需要处理的配置问题。'}</div>`}
  </section><section class="panel content">${panelHead('Harness 接口',tag('只读','teal'))}<p>导出 8 项状态与设备统计。不含地址、设备名、凭据或操作指令。</p>${button('ops:report','预览 JSON','files','textBtn')}</section></div></div>
  <div class="hint">${icon('info',15)}检查不会发送探测请求。结果不能证明外网、模型或代理线路可用。</div>`
}
let reportCopy=null
function opsAction(k){
 switch(k){
 case 'refresh':send('inv:read');act('refresh');break
 case 'accept':{
  const guess=typeSuggestion()
  if(guess&&!$('aKind').disabled){$('aKind').value=guess.kind;$('aKind').oninput()}
  break
 }
 case 'report':
  reportCopy=inspectLocal().report
  dialog('report','脱敏诊断报告',`<p>只读 JSON 快照，保存前可检查全部字段。${demo?'当前为示例数据。':''}</p>
   <pre class="codeBox" id="reportJSON" tabindex="0">${esc(JSON.stringify(reportCopy,null,2))}</pre>`,button('ops:export','保存 JSON','save','primary'));break
 case 'export':{
  if(!reportCopy||modalKind!=='report')return
  if(demo){
   const a=document.createElement('a')
   a.href=URL.createObjectURL(new Blob([JSON.stringify(reportCopy,null,2)],{type:'application/json'}))
   a.download='RouteDeck-Harness-Demo.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1500);close()
  }else send('report|'+(reportCopy.counts?Object.values(reportCopy.counts).join(','):'-')+'|'+reportCopy.checks.map(c=>c.status).join(','))
  break
 }
 case 'files':
  if(hide||book.version<0)return
  dialog('assetFiles','设备文件',`<p>${demo?'此演练只保留一份内存副本，刷新页面即清除。':'备份为 .rdassets 加密文件，仅支持当前 Windows 用户在本机恢复。请选择本地新文件。'}</p>
    ${kv('包含内容','设备资料、备注、归档和连接关系')+kv('排除内容','SSH 身份、网络方案和恢复快照')}
    <p>导入前会检查冲突。已有标识或同组地址的在用记录会跳过，不会连接或覆盖已有设备。</p>`,
    button('ops:merge','预览导入','files')+button('ops:backup',demo?'暂存副本':'导出备份','save','primary',!book.devices.length));break
 case 'backup':if(!hide&&modalKind==='assetFiles')send('inv:backup|'+book.version+'|');break
 case 'merge':{
  if(hide||modalKind!=='assetFiles')return
  if(!demo){send('inv:merge|'+book.version+'|');break}
  const p=window.sampleMerge()
  if(!p){$('feedback').textContent='请先暂存一份设备副本。';return}
  dialog('assetFiles','导入预览',kv('可新增设备',p.rows.length+' 台')+kv('跳过已有设备',p.skipped+' 台')+kv('忽略跨库连接',p.detached+' 条')+'<p>仅在当前演练页面合并，不恢复 SSH 身份。</p>',
   button('ops:confirmMerge','确认导入','plus','primary',!p.rows.length));break
 }
 case 'confirmMerge':if(demo&&!hide&&modalKind==='assetFiles')send('inv:merge|'+book.version+'|');break
 }
}
