'use strict'
// Router and Windows reads have separate clocks, scopes and denominators.
const coverage={tab:0,source:0,range:24,pick:-1,rows:[[],[]],timer:0,example:false}
const coverageNames=['ChatGPT','Codex','codex-app-server']
const watched={names:coverageNames,draft:[],scan:null,busy:false,damaged:false}
function cleanAppName(raw){
 if(typeof raw!=='string'||/[\x00-\x1f\x7f-\x9f]/.test(raw))return ''
 const name=raw.trim().replace(/\.exe$/i,'')
 return /^[A-Za-z0-9._-]{1,48}$/.test(name)&&!/\.exe$/i.test(name)?name:''
}
function validSlots(names){
 return Array.isArray(names)&&names.length>=3&&names.length<=10&&coverageNames.every((n,i)=>names[i]===n)&&
  names.every(n=>n&&cleanAppName(n)===n)&&new Set(names.map(n=>n.toLowerCase())).size===names.length
}
// Keep names beside the sample for display, outside enumeration, spreads and JSON.
function withSlots(sample,names){
 if(!sample)return sample
 const valid=validSlots(names)&&(!sample.apps||sample.apps.length===names.length)
 return Object.defineProperty(sample,'appNames',{value:Object.freeze((valid?names:coverageNames).slice()),enumerable:false})
}
function appCaption(sample,i,masked=hide){
 if(i<3)return coverageNames[i]
 const name=sample?.appNames?.[i]
 return !masked&&name&&cleanAppName(name)===name?name:'自定义应用 '+(i-2)
}
function appManagerButton(){
 return button('apps:open','关注应用…','plus','textBtn',false,hide?'请先关闭隐私遮罩再管理关注应用':'管理关注应用')
}
function renderAppManager(){
 const v=watched,full=v.draft.length>=7
 const chosen=[...coverageNames,...v.draft]
 const selected=name=>chosen.some(x=>x.toLowerCase()===name.toLowerCase())
 const card=(name,i)=>`<div class="appChip ${i<3?'pinned':''}">${i<3?icon('lock',13):''}
  <span>${esc(name)}</span>${i<3?'':button('apps:remove:'+(i-3),'','close','iconOnly',false,'移除 '+name)}</div>`
 const rows=v.scan?.map(({name,count},i)=>`<button class="activeApp" data-act="apps:pick:${i}" ${selected(name)||full?'disabled':''}>
  <b>${esc(name)}</b><small>${count} 条</small>${icon(selected(name)?'check':'plus',15)}</button>`).join('')
 const input=full?'':$('appInput')?.value||''
 const body=`<div class="appManager">
  <div class="appHeading"><strong>当前关注</strong>${tag('自定义 '+v.draft.length+' / 7','teal')}</div>
  <div class="appChips">${chosen.map(card).join('')}</div>
  <div class="appEntry"><input id="appInput" autocomplete="off" spellcheck="false" maxlength="64" aria-label="进程名" placeholder="输入进程名，可带 .exe" ${full?'disabled':''}>
   ${button('apps:add','添加','plus','',full)}</div>
  <div class="appHeading"><strong>活跃联网进程</strong><small>TCP 连接数前 12 名</small><span class="flex"></span>
   ${button('apps:scan',v.busy?'扫描中…':'扫描活跃进程','reload','',v.busy)}</div>
  ${rows?`<div class="activeApps">${rows}</div>`:`<p>${v.scan?'未发现符合条件的活跃进程。':demo?'离线演示仅提供模拟进程。':'只读取当前进程名和已建立的 TCP 连接数。'}</p>`}
  <p>${demo?'仅本次演示有效。':'清单仅在本机加密保存。'}新清单从下次采样生效，已有记录保留采样时的名称。</p>
 </div>`
 dialog('apps','管理关注应用',body,button('apps:save','保存清单','check','primary',v.damaged))
 $('appInput').value=input
 $('appInput').onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing){e.preventDefault();appAction('add')}}
 if(v.damaged)$('feedback').textContent='清单损坏，已保留原文件。当前仅使用核心应用。'
}
function appAction(key){
 const v=watched
 if(hide)return toast('请先关闭隐私遮罩再管理关注应用')
 if(key==='open'&&!modalKind){
  v.draft=v.names.slice(3);v.scan=null
  renderAppManager();return
 }
 if(modalKind!=='apps')return
 if(key==='scan'&&!v.busy){v.busy=true;renderAppManager();send('apps|scan');return}
 if(key==='save'&&!v.damaged){
  if($('appInput').value.trim()){ $('feedback').textContent='请先添加输入的进程名，或清空输入框。';return }
  send('apps|save|'+v.draft.join(','));return
 }
 if(/^remove:[0-6]$/.test(key))v.draft.splice(+key.split(':')[1],1)
 else if(key==='add'||/^pick:(?:[0-9]|1[01])$/.test(key)){
  const name=cleanAppName(key==='add'?$('appInput').value:v.scan?.[+key.split(':')[1]]?.name)
  const error=!name?'仅支持 1–48 个英文字母、数字、点、下划线或连字符':
   [...coverageNames,...v.draft].some(x=>x.toLowerCase()===name.toLowerCase())?'此应用已在关注列表中':v.draft.length>=7?'最多添加 7 项':''
  if(error){$('feedback').textContent=error;return}
  v.draft.push(name)
  if(key==='add'||v.draft.length===7)$('appInput').value=''
 }else return
 renderAppManager()
}
function receiveApps(m){
 const v=watched
 if(m.kind==='apps'){
  if(!validSlots(m.appNames))return
  v.names=m.appNames.slice();v.damaged=!!m.damaged
  if(m.saved){
   if(modalKind==='apps')close()
   proxyView.app=0;draw();toast('已保存关注清单，下次采样生效')
  }
  return
 }
 v.busy=false
 if(hide||modalKind!=='apps')return
 if(m.kind==='appsError'){renderAppManager();$('feedback').textContent=m.text;return}
 v.scan=m.rows.filter(x=>x.name&&cleanAppName(x.name)===x.name&&Number.isSafeInteger(x.count)&&x.count>0).slice(0,12)
 renderAppManager()
}
const coverageKeys=[['其他 IPv4','IPv6 连接','路由未定'],['直连','拒绝','出口未定']]
function coverageBytes(apps,key){
 let total=0,present=false
 for(const app of apps||[]){
  if(!app.measured)continue
  const value=app[key]
  if(!Number.isSafeInteger(value)||value<0||!Number.isSafeInteger(total+value))return null
  total+=value;present=true
 }
 return present?total:null
}
function coveragePoint(source,sample,at){
 const c=sample?.counts
 const gap={at,values:null,main:null,extra:null,warning:false}
 if(!c)return gap
 if(source===1){
  if(!['ok','partial'].includes(sample.status))return gap
  const values=[c[1],c[2],c[3]+c[4]+sample.skipped]
  return {at,values,main:c[0],extra:sample.udp?.[1]??null,warning:values.some(Boolean)||!!sample.udp?.[1]}
 }
 if(!sample.apps?.length)return gap
 const sum=k=>sample.apps.reduce((n,x)=>n+x[k],0)
 const values=[sum('other'),sum('v6'),sum('unknown')]
 const extra=sample.apps.every(a=>a.v6Other!=null)?sum('v6Other'):null
 return {at,values,main:sum('via'),extra,warning:values.some(Boolean)}
}
function coverageRecord(source,sample,at){
 const rows=coverage.rows[source]
 rows.push(coveragePoint(source,sample,at))
 if(rows.length>120)rows.shift()
 if(coverage.source===source&&!coverage.example)coverage.pick=-1
}
function coverageReset(){
 clearTimeout(coverage.timer)
 coverage.rows=[[],[]];coverage.pick=-1;coverage.example=false
}
function coverageActions(){
 if(!coverage.tab)return button('pause',paused?'继续采样':'暂停显示',paused?'play':'pause')
 const localOff=reference[0]!=='match'||!state||loading||observing||gatewayBusy||probing||watch.local.pending||watch.local.active
 return button('risk:observe',watch.local.active?'本机监测中':observing?'核对中…':demo?'本机示例':'检查本机','radar','',localOff)+
  button('gateway',watch.gateway.active?'联查中':gatewayBusy?'读取中…':demo?'网关示例':'网关联查…','linux','primary',!gatewayReady())
}
function coverageToolbar(){
 return `<div class="covToolbar">${seg(['网卡速率','应用流量','IPv6 与 UDP','异常趋势'],'cover:tab:',coverage.tab)}
 <span class="flex"></span>${button('page11','健康中心','pulse','textBtn')}${button('page12','代理线路','paths','textBtn')}</div>`
}
function covStamp(sample){
 if(!sample?.at)return tag('未采样','muted')
 const age=Date.now()-sample.at
 const stale=age<0||age>300000
 return `<span class="covStamp">${tag(stale?'快照已过期':demo?'示例快照':'只读快照',stale?'amber':'muted')}<time>${date(sample.at)}</time></span>`
}
function covFormat(n){
 if(n==null)return '—'
 const units=['B','KiB','MiB','GiB','TiB','PiB']
 let i=0
 while(i<units.length-1&&n>=1024){n/=1024;i++}
 return n.toFixed(i?2:0)+' '+units[i]
}
const covHint=t=>`<div class="hint">${icon('info',15)}<span>${t}</span></div>`
function covEmpty(local){
 const needsPath=reference[0]!=='match'
 const label=needsPath?'先核对工作路径':!local&&hide?'地址已隐藏':local&&observation?.error?'本机核对未完成':
  !local&&gatewaySample?gatewayStatus(gatewaySample)[0]:local?'等待本机采样':'等待网关样本'
 const detail=needsPath?'请在断网保护中确认当前网卡、网关和 DNS 符合保护基准。':
  !local&&hide?'请先显示地址，在原生窗口核对保护网关。':
  local?demo?'点击「本机示例」查看关注应用的本机路径与 UDP 绑定。':'选择「检查本机」读取现有连接和本机路由，不建立网络连接。':
  gatewaySample?'本次未取得应用计数，详情见小主机页面。':
  demo?'点击「网关示例」查看已匹配连接的上下行字节数。':'选择「网关联查」并在原生窗口确认，或复用健康中心的定时联查结果。'
 return `<div class="covEmpty">${icon(local?'pc':'linux',25)}<b>${label}</b><span>${detail}</span>
 ${needsPath?button('page5','断网保护','shield','textBtn'):gatewaySample&&!local?button('page4','小主机','right','textBtn'):''}</div>`
}
function covApps(){
 const g=gatewaySample,apps=g?.apps
 if(!apps?.length)return `<section class="panel">${panelHead('应用流量',appManagerButton()+covStamp(g))}${covEmpty(false)}</section>`
 const measured=apps.reduce((n,a)=>n+(a.measured||0),0)
 const metric=(name,value,tone,ico)=>`<div class="${tone}"><small>${icon(ico,16)}${name}</small><b>${value}</b></div>`
 const values=['download','upload']
 const peak=Math.max(1,...apps.flatMap(a=>values.map(k=>a.measured?a[k]:0)))
 const meter=(a,k)=>`<div class="covMeter ${k==='download'?'teal':'amber'}">
 <b>${covFormat(a.measured?a[k]:null)}</b><span><i style="width:${a.measured&&a[k]?Math.max(1,100*a[k]/peak):0}%"></i></span></div>`
 const table=apps.map(a=>{
  const total=a.proxy+a.direct+a.reject+a.unknown+a.missing
  return `<div class="covApp" data-volume="${a.app}"><b>${esc(appCaption(g,a.app))}</b>${values.map(k=>meter(a,k)).join('')}
  <span>${a.measured??'—'} / ${total}</span><span>${a.proxy}</span><span class="${a.direct?'red':''}">${a.direct}</span><span class="${a.reject?'red':''}">${a.reject}</span>
  <span class="${a.unknown+a.missing?'amber':''}">${a.unknown+a.missing}</span></div>`
 }).join('')
 return `<section class="panel covTop">
  ${metric('下载量',covFormat(coverageBytes(apps,'download')),'teal','down')}
  ${metric('上传量',covFormat(coverageBytes(apps,'upload')),'amber','up')}
  ${metric('有字节计数 / 已选 TCP',measured+' / '+g.size,'neutral','port')}
  ${metric('未纳入 TCP',g.skipped,g.skipped?'amber':'neutral','branch')}
 </section>
 <section class="panel">${panelHead('活动连接流量',appManagerButton()+covStamp(g),'Mihomo · IPv4 TCP')}
 <div class="covApp covCols">${['应用','下载','上传','有计数 / 已选','代理','直连','拒绝','未定'].map(k=>`<span>${k}</span>`).join('')}</div>${table}
 <div class="covFoot">${measured===0?'本次没有可用的双向计数。':'仅统计两方向字节数都可用的唯一匹配记录。'}未定含待核实和未匹配的连接。
 <span class="flex"></span>${button('cover:records','查看分流记录','right','textBtn')}</div></section>
 ${covHint('数值为当前活动连接从建立至采样时的累计字节。连接关闭后会从样本中消失。请勿累加多次快照或用相邻差值估算速率。')}`
}
function covNetwork(){
 const o=observation,g=gatewaySample
 const val=(n,tone='')=>`<span class="${n?tone:''}">${n??'—'}</span>`
 const cols=['应用','保护网关','其他 IPv4','回环','路由未定','IPv6','IPv6 其他网卡','UDP v4','UDP v6']
 const rows=o?.apps?.map(a=>`<div class="covNet" data-path="${a.app}"><b>${esc(appCaption(o,a.app))}</b>
 ${val(a.via)}${val(a.other,'red')}${val(a.loop)}${val(a.unknown,'amber')}${val(a.v6,'amber')}${val(a.v6Other,'red')}${val(a.udp4)}${val(a.udp6)}</div>`).join('')
 const udp=g?.udp
 const summary=(name,n,tone='')=>`<div><small>${name}</small><b class="${n?tone:''}">${n??'—'}</b></div>`
 const sample=o?.ipv6
 const v6=sample?.[4]??o?.apps?.reduce((n,a)=>n+a.v6,0),different=o?.apps?.some(a=>a.v6Other>0)
 const label=different?'发现跨网卡路径':v6?'存在 IPv6 连接':sample?'未见应用 IPv6':'待核对'
 const text=sample||v6?different?'本机为部分 IPv6 目标选择了其他网卡。':v6?'IPv6 连接超出 IPv4 保护范围。':sample[2]?'存在 IPv6 分段路由。':'路由存在与否不能证明代理覆盖。':'等待本机 IPv6 路由和连接统计。'
 const udpText=udp?'按 SSH 来源地址汇总，含本机其他应用，无法逐项归属。':g?.status==='empty'?'没有已选 TCP，本次未读取网关连接表。':'等待网关联查取得连接表。'
 return `<section class="panel">${panelHead('应用路径与绑定',covStamp(o),'Windows · TCP 连接与 UDP 端点')}
 ${rows?`<div class="covNet covCols">${cols.map(k=>val(k)).join('')}</div>${rows}
 <div class="covFoot">IPv6 其他网卡为 IPv6 连接的子集。UDP 仅统计非回环本地绑定，含通配地址。破折号表示未核实。</div>`:covEmpty(true)}</section>
 <div class="covPair">
 <section class="panel">${panelHead('IPv6 路径',tag(label,different?'red':v6?'amber':'muted'))}
 <div class="covFacts">${summary('默认路由',sample?.[0])}${summary('其他网卡',sample?.[1],'amber')}${summary('分段路由',sample?.[2],'amber')}${summary('应用 TCP',v6,'amber')}</div>
 <div class="covFoot">${text}</div></section>
 <section class="panel">${panelHead('网关 UDP',covStamp(g))}
 <div class="covFacts">${['代理','直连','拒绝','未定'].map((k,i)=>summary(k,udp?.[i],['','amber','amber',''][i])).join('')}</div>
 <div class="covFoot">${udpText}</div></section></div>
 ${covHint('本机和网关独立采样。UDP 端点数不能推算流量、远端或出口，网关未见的 UDP 也可能绕开小主机。')}`
}

function coverageHistory(){
 const v=coverage
 const rows=v.example&&demo?window.coverageExample.history(v.source):v.rows[v.source]
 return rows.slice(-v.range)
}
function covTrends(){
 const v=coverage,source=v.source
 const rows=coverageHistory()
 const controls=seg(['本机路径','网关出口'],'cover:source:',source)
 const periods=v.example?tag('独立示例 · 24 次','amber'):seg(['24 次','60 次','120 次'],'cover:range:',[24,60,120].indexOf(v.range))
 const menu=`<div class="covFoot">${button('page11','监测设置','pulse','textBtn')}
 ${demo?button('cover:demo',v.example?'返回本次记录':'演练趋势','play','textBtn'):''}
 <span class="flex"></span>${button('cover:clear','清空趋势','history','textBtn',!v.rows.some(r=>r.length)||v.example)}</div>`
 const head=`<div class="panelHead"><h2>${v.example?'趋势演练':'异常趋势'}</h2>${controls}<span class="flex"></span>${periods}</div>`
 if(!rows.length)return `<section class="panel">${head}<div class="covEmpty">${icon('chart',26)}<b>尚无${source?'网关出口':'本机路径'}记录</b>
 <span>执行一次${source?'网关联查':'本机检查'}，或在健康中心启用相应监测。${demo?'也可点击「演练趋势」查看独立示例。':''}</span></div>${menu}</section>`
 const keys=coverageKeys[source]
 const width=Math.max(rows.length,1)
 const peak=Math.max(1,...rows.flatMap(p=>p.values||[]))
 const current=rows[v.pick]||rows.at(-1)
 const n=rows.indexOf(current)
 const markers=rows.map((p,i)=>{
  const bars=p.values?.map((count,k)=>`<i class="${['red','amber','muted'][k]}" style="height:${count?Math.max(3,count/peak*88):0}%"></i>`).join('')
  return `<span data-idx="${i}" class="covColumn ${i===n?'chosen':''} ${!p.values?'gap':p.warning?'':'clean'}">${bars||''}${p.extra>0?'<em></em>':''}</span>`
 }).join('')
 const missing=rows.filter(p=>!p.values).length
 return `<section class="panel">${head}
 <div class="covLegend">${keys.map((key,k)=>dot(['red','amber','muted'][k])+key).join('')}<em></em>${source?'UDP 直连':'IPv6 其他网卡'}
 <span class="flex"></span>${rows.length} 次采样　${missing} 次缺失</div>
 <div id="covTrend" class="covTrend" role="slider" tabindex="0" aria-label="按采样顺序查看趋势" aria-valuemin="1" aria-valuemax="${rows.length}" aria-valuenow="${n+1}" style="--length:${width}">
 <div class="covScale"><span>${peak}</span><span>0</span></div><div class="covBars" id="covBars">${markers}</div></div>
 <div class="covLabels"><time>${date(rows[0].at)}</time><span>按采样顺序　·　斜纹为缺失，菱形为额外提示</span><time>${date(rows.at(-1).at)}</time></div>
 <div class="covInspect" id="covInspect" aria-live="polite"></div>${menu}</section>
 ${covHint('方向键或点击图表核对每次采样。三组柱形共用刻度，按连接条数计。'+(source?'出口未定含未匹配、类型不明与未纳入样本。UDP 为同一来源地址的记录，应用未知。':'路由未定包含超出查询上限的连接。IPv6 使用其他网卡的条数已计入 IPv6 连接。')+'每个来源在本次会话各保留 120 次。')}`
}
function coveragePanel(){return [null,covApps,covNetwork,covTrends][coverage.tab]()}
function coverageAction(key){
 const [action,arg]=key.split(':'),v=coverage
 if(action==='open'){v.tab=2;go(2);return}
 if(page!==2)return
 if(action==='tab'&&/^[0-3]$/.test(arg)){
  v.tab=Number(arg);paused=false;hover=-1
  if(v.tab!==3)v.example=false
 }else if(action==='records'){proxyView.tab=2;go(12);return}
 else if(action==='range'&&/^[012]$/.test(arg))v.range=[24,60,120][Number(arg)]
 else if(action==='source'&&/^[01]$/.test(arg))v.source=Number(arg)
 else if(action==='demo'&&demo)v.example=!v.example
 else if(action==='clear'){
  dialog('covClear','清空异常趋势','<p>清空本机与网关的趋势样本。保留最新读数、分流记录和健康中心的时间线，不中止监测。</p>',button('cover:purge','确认清空','','dangerText'))
  return
 }else if(action==='purge'&&modalKind==='covClear'){coverageReset();close()}
 else return
 v.pick=-1
 draw(true)
}
function bindCoverage(){
 const v=coverage
 clearTimeout(v.timer)
 if(v.tab===1||v.tab===2){
  const now=Date.now()
  const expiry=Math.min(...[gatewaySample?.at,observation?.at].filter(Number.isFinite).map(t=>t+300001).filter(t=>t>now))
  if(Number.isFinite(expiry))v.timer=setTimeout(()=>{
   if(page===2&&(v.tab===1||v.tab===2)){
    if(modalKind)watch.dirty=true
    else draw()
   }
  },expiry-now)
 }
 const chart=$('covTrend')
 if(!chart)return
 const rows=coverageHistory()
 const keys=coverageKeys[v.source]
 function pick(i){
  i=Math.max(0,Math.min(rows.length-1,i))
  v.pick=i
  const p=rows[i]
  const fields=[v.source?'代理':'保护网关',...keys,v.source?'UDP 直连':'IPv6 其他网卡']
  const values=[p.main,...(p.values||[null,null,null]),p.extra]
  const reading=fields.map((k,j)=>`<div><small>${k}</small><b class="${values[j]?['teal','red','amber','muted','amber'][j]:''}">${values[j]??'—'}</b></div>`).join('')
  $('covInspect').innerHTML=`<div><small>${p.values?'采样时间':'数据缺失'}</small><time>${date(p.at)}</time></div>${reading}`
  chart.setAttribute('aria-valuenow',String(i+1))
  chart.setAttribute('aria-valuetext',$('covInspect').innerText)
  for(const el of chart.querySelectorAll('.covColumn'))el.classList.toggle('chosen',+el.dataset.idx===i)
 }
 chart.onclick=e=>{const el=e.target.closest('[data-idx]');if(el)pick(+el.dataset.idx)}
 chart.onkeydown=e=>{
  if(!['ArrowLeft','ArrowRight','Home','End'].includes(e.key))return
  e.preventDefault()
  pick(e.key==='Home'?0:e.key==='End'?rows.length-1:v.pick+(e.key==='ArrowLeft'?-1:1))
 }
 pick(v.pick<0?rows.length-1:v.pick)
}
if(typeof module==='object'&&module.exports)module.exports={cleanAppName,validSlots,appCaption,withSlots,coveragePoint,coverageBytes,covFormat,coverageRecord,coverageReset,coverage}
