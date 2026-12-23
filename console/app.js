'use strict'
const $=id=>document.getElementById(id)
const demo=typeof window.sampleDeck==='object'
const bridge=demo?null:window.chrome?.webview
const esc=s=>String(s??'').replace(/[&<>"']/g,k=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[k]))
const pages=['总览与切换','设备拓扑','实时流量','运维日志','小主机','断网保护','系统设置','设备资产','凭据管理','智能运维','代理分流','健康中心','代理线路']
const symbols=['overview','topo','traffic','log','linux','shield','settings','dns','lock','radar','branch','pulse','paths']
const names=['主路由直连','小主机分流']
const date=t=>new Date(t).toLocaleTimeString('zh-CN',{hour12:false})
let state=null,plans=[null,null],problem='',page=0,loading=true,hide=false,tray=false,api=false
let canSwitch=false,switchBusy=false,hasProfiles=false
let compact=!!bridge&&document.body.classList.contains('compact'),compactTarget='',modeWarning=''
function liveFull(){return !demo&&canSwitch}
let switchData={rows:[],startup:null},switchMessage='',exitPair=null,exitBusy=false
let snapshot='',service=null,health=null,stamp=0,samples=[],paused=false,period=60,log=[],filter='全部',tree=false,tipTimer
let modalKind='',slot=0,oldFocus,hover=-1,readingError=false,revision=0,seq=0,probing=false
const ip=s=>!s?'—':hide?'•••.•••.•••.•••':esc(s)
const list=(arr,split=' → ')=>(arr||[]).map(ip).join(split)||'—'
const match=p=>p&&state&&state.active.length===1&&state.active[0].gateway===p.gateway&&p.dns.join(' ')===state.dns.join(' ')
const which=()=>plans.findIndex(match)
const path=()=>which()<0?'当前网关':names[which()]
const unit=(n,rate=true)=>{
 if(!Number.isFinite(n))return ['—',rate?'B/s':'B']
 let i=0;while(n>=1024&&i<4){n/=1024;i++}
 return [n.toFixed(i===0?0:2),['B','KiB','MiB','GiB','TiB'][i]+(rate?'/s':'')]
}
const button=(cmd,text,key='',type='',disabled=false,hint='')=>`<button type="button" data-act="${cmd}" class="${type}" ${disabled?'disabled':''} ${hint?'title="'+esc(hint)+'" aria-label="'+esc(hint)+'"':''}>${key?icon(key,16):''}${text}</button>`
const dot=col=>`<i class="dot ${col}"></i>`
const tag=(text,col='')=>`<span class="tag ${col}">${text}</span>`
const kv=(title,text)=>`<div class="kv"><span>${title}</span><b>${text}</b></div>`
const switcher=(cmd,on)=>`<button type="button" class="switch" role="switch" data-act="${cmd}" aria-checked="${on}" aria-label="${cmd==='tray'?'关闭到托盘':'隐藏网络地址'}"></button>`
function send(cmd){
 if(demo)window.sampleDeck.receive(cmd,receive)
 else if(bridge)bridge.postMessage(cmd)
}
function toast(text){
 if(compact)return
 $('toast').hidden=false;$('toast').textContent=text
 clearTimeout(tipTimer);tipTimer=setTimeout(()=>$('toast').hidden=true,3500)
}
function note(text,level='信息',tm=Date.now()){
 log.unshift({level,text,tm});log=log.slice(0,150)
}
function windowMode(m){
 if(demo||!bridge||(!canSwitch&&m.canSwitch!==true)||typeof m.compact!=='boolean')return
 const target=compactTarget
 compactTarget=''
 if(m.compact&&modalKind)close()
 compact=m.compact
 document.body.classList.toggle('compact',compact)
 $('toast').hidden=true
 modeWarning=m.saved===false?'窗口偏好未保存 · 请检查目录权限':''
 switchData.compactDefault=m.compactDefault
 header()
 if(compact||!target)draw()
 else{
  go(target==='pending'?5:0)
  if(target==='plans'&&state&&!pathIssue())edit()
  if(target==='adapter'&&state)adapter()
 }
 if(!compact&&modeWarning)toast(modeWarning)
}
function compactIssue(){
 if(loading||switchBusy)return ''
 if(snapshot==='pending')return 'pending'
 if(pathIssue())return 'adapter'
 if(!hasProfiles||plans.length!==2||!plans.every(Boolean))return 'plans'
 return ''
}
function drawCompact(){
 const issue=compactIssue(),busy=switchBusy||loading||probing||observing||gatewayBusy
 const active=loading||!state||pathIssue()||!hasProfiles?-1:which()
 const tone=issue==='plans'?'warn':issue?'bad':active===0?'direct':active===1?'split':''
 document.body.dataset.route=tone
 const alerts={pending:'快照待核对 · 打开断网保护',adapter:'网卡不可用 · 打开面板核对',plans:'尚未保存方案 · 前往管理方案'}
 const message=switchBusy?'切换中…':loading?'正在读取网卡…':alerts[issue]||modeWarning||
  (busy?'正在核对网络…':switchMessage.length>24?'请展开完整面板查看切换结果':switchMessage)||
  (active<0?'当前配置与常用方案不同':switchData.autoKeep==null?'已就绪':'已就绪 · '+(switchData.autoKeep?'自动保留已开启':'手动保留'))
 const routes=names.map((title,i)=>{
  const current=i===active
  return `<button type="button" class="quickRoute ${i?'split':'direct'}" data-act="sw:${i?'split':'direct'}" aria-label="${title}" aria-pressed="${current}" ${busy||issue||current?'disabled':''}>
   ${current?'<small>当前</small>':''}${icon(i?'linux':'router',34)}<strong>${title}</strong></button>`
 }).join('')
 const split=active===1&&!issue&&!switchBusy&&!loading&&!modeWarning
 const proxy=split&&proxyView.current?.proxy
 const node=proxy&&!proxyStale()?serviceRoute(proxy).node:null
 const measure=split&&canQuickGateway&&!watch.gateway.active&&!watch.gateway.pending
 const info=active>=0&&!issue&&!switchBusy&&!loading&&!modeWarning
 const locate=info&&(active===0||!canQuickGateway)
 const reading=info&&exitPair?.[active]
 const status=issue?button('compactIssue',esc(message),'','quickAlert'):
  node?`${dot(lineHealth(node)?.tone||'muted')}<span class="quickName">${proxyAlias(node.id)}</span>${node.delay?' · '+node.delay+' ms':''}`:
  reading?compactExit(reading,active):esc(split&&gatewayError?'联查失败 · 请展开核对设置':message)
 const refresh=measure?button('gatewayQuick',gatewayBusy?'联查中…':'测节点','reload','quickMeasure',!gatewayReady(true)):
  locate?button('sw:locate',exitBusy?'查询中…':'查出口','globe','quickMeasure',busy||exitBusy):''
 $('main').innerHTML=`<div class="quickRoutes">${routes}</div><div class="quickStatus" role="status"><span class="quickReading">${status}</span>${refresh}</div>`
}
function header(){
 if(compact){
  $('win').innerHTML=button('full','','expand','winBtn',false,'展开完整面板')+button('min','','min','winBtn',false,'最小化')+button('close','','close','winBtn',false,'关闭')
  return
 }
 $('environment').innerHTML=demo?dot('amber')+'示例演练 · RFC 5737':canSwitch?icon('shield',14)+'受保护的实机切换':icon('lock',14)+'网络只读 · 开发保护'
 $('environment').className='environment '+(demo?'sample':'')
 $('win').innerHTML=(liveFull()?button('compact','小窗口','compact','plain',false,'切换为极简小窗口'):'')+button('hide','',hide?'hidden':'eye','iconOnly',false,hide?'显示网络地址':'隐藏网络地址')+
 button('rescue','离线救援','rescue','plain')+(demo?'':`<span class="divider"></span>`+['min','max','close'].map((k,i)=>button(k,'',k,'winBtn',false,['最小化','最大化或还原','关闭'][i])).join(''))
}
function showPlanning(){return !liveFull()||switchData.advanced===true}
function dailyDestination(){
 if(showPlanning())return
 if(page===9||page===10)page=0
 if(proxyView.tab>2)proxyView.tab=0
}
function nav(){
 const item=i=>`<button class="nav ${page===i?'selected':''}" data-act="page${i}" title="${pages[i]}" aria-label="${pages[i]}" ${page===i?'aria-current="page"':''}>${icon(symbols[i],19)}<span>${pages[i]}</span>${i===5&&snapshot==='pending'?dot('red'):i===11&&watchStatus()?dot(watchStatus()):''}</button>`
 $('rail').innerHTML=`<nav><label>网络</label>${(showPlanning()?[0,11,1,2,12,10,9,3]:[0,12,2,11,3,1]).map(item).join('')}<hr><label>管理</label>${item(7)}${item(8)}${item(4)}${item(5)}</nav>
 <div class="railEnd"><button class="safeCard" data-act="page5" title="${canSwitch?'查看保护与恢复快照':'查看断网保护'}">${icon('shield',23)}<span><strong>${canSwitch?'切换保护':'开发保护已锁定'}</strong><small>${canSwitch?(snapshot==='pending'?'待核对快照':'管理员确认 · 可撤销'):'网关与 DNS 写入已禁用'}</small></span></button>${item(6)}</div>`
}
function footer(){
 $('foot').innerHTML=`<span>${dot(state&&!readingError?'teal':loading?'amber':'muted')}${loading?'读取中':readingError?'流量采样中断':state?'配置已读取':'未取得配置'}</span>
 <span class="footInfo">${state?esc(state.name)+'　/　'+(state.manual?'静态 IPv4':'自动 / 其他'):''}</span><span class="flex"></span>
 <span>${icon('clock',13)}${stamp?'上次刷新 '+date(stamp):'等待刷新'}</span><span class="version">Sinan　1.0.1</span>`
}
function heading(){
 const right=page===12?proxyActions():page===11?watchActions():page===10?ruleHeading():page===9?insightHeading():page>=7?assetHeading():page===0?button('refresh',loading?'读取中':'刷新配置','reload','',loading,'刷新配置  Ctrl+R')+(canSwitch?switchActions():noDirect()?button('risk:open','核对路径','shield','primary'):button('probe',probing?'检测中':'检测入口','radar','primary',!state||loading||probing,'检测 HTTPS 入口  Ctrl+Shift+T')):
 page===6?preferenceActions():page===1?seg(['连接图','层级图'],'topo',tree?1:0):page===2?coverageActions():page===3?button('clearLog','清空本次记录','history','',!log.length):''
 return `<div class="heading"><div><h1>${page===0?'网络总览':pages[page]}</h1>${page===0&&state?`<button class="link adapter" data-act="adapter" title="查看网卡详情">${icon('port',16)} ${esc(state.name)} <span>${ip(state.ip)}/${state.prefix}</span> ${icon('right',14)}</button>`:''}</div><div class="actions">${right}</div></div>`
}
function seg(labels,cmd,active){
 return `<div class="seg">${labels.map((x,i)=>`<button data-act="${cmd}${i}" aria-pressed="${active===i}">${x}</button>`).join('')}</div>`
}
function panelHead(title,right='',subtitle=''){
 return `<div class="panelHead"><h2>${title}</h2>${subtitle?`<small>${subtitle}</small>`:''}<span class="flex"></span>${right}</div>`
}
function banner(){
 if(liveFull())return checkBanner()
 if(snapshot==='pending')return `<div class="warning">${icon('alert')}存在待核对的恢复快照。请先核对原配置。${button('rescue','查看救援','right','plain')}</div>`
 if(!loading&&!state)return `<div class="warning">${icon('alert')}未能读取默认接口。请核对网卡和默认路由后刷新。${button('refresh','重试','reload','plain')}</div>`
 if(!loading&&noDirect()&&reference[0]!=='match')return `<div class="warning">${icon('alert')}${pinText[reference[0]]}。请先核对工作路径。${button('risk:open','查看风险','shield','plain')}</div>`
 if(state&&problem)return `<div class="warning soft">${icon('info')}${esc(problem)}</div>`
 return ''
}
function chain(){
 let s=state,current=which(),tone=current===0?'teal':current===1?'amber':'neutral'
 const gw=s?.active.map(x=>x.gateway)||[]
 const endpoints=[
  ['router','已配置路径',s?path():'等待网卡',gw.length?'网关　'+list(gw,' / '):'未读取默认网关',tone,'adapter'],
  ['dns','IPv4 DNS',ip(s?.dns[0]),s?.dns.length>1?'备用　'+list(s.dns.slice(1),' / '):s?'无备用服务器':'等待配置','teal','adapter'],
  ['topo','IPv6 路由',s?.v6Gateway.length?'已有默认路由':s?'无默认路由':'待读取','未托管 · 保持不变','muted','adapter'],
  liveFull()?checkSignal():noDirect()?['shield','工作路径',pinText[reference[0]],s?.v6Gateway.length?'IPv6 另有路径 · 需核对':'IPv4 网关和 DNS',reference[0]==='match'?'teal':'red','risk:open']:
   ['globe','服务入口',probing?'检测中':health?health.text:'尚未检测',health?date(health.time)+' · '+(api?'API':'ChatGPT'):(api?'api.openai.com':'chatgpt.com'),health?(health.ok?'teal':'red'):'muted','page5']
 ]
 return `<section class="panel signals">${endpoints.map(([symbol,title,value,sub,col,action],i)=>`<button type="button" data-act="${action}" class="signal ${col}" ${!state&&i<3?'disabled':''}>
 <div><span class="signalIcon">${icon(symbol,18)}</span>${title}<em>0${i+1}</em></div>
 <strong class="${i===1?'number':''}">${value}</strong><small>${sub}</small></button>`).join('')}</section>`
}
function switchActions(){
 const restore=snapshot?button('sw:restore','恢复上次配置','back','',loading||switchBusy):''
 return restore+button('sw:history','切换历史','history','',switchBusy)
}
function routeControls(i,active){
 const blocked=switchBusy||loading||probing||!!pathIssue()||snapshot==='pending'
 return '<div class="routeOps">'+
  button(i?'sw:split':'sw:direct',active?'当前配置':'立即切换',active?'check':'right',active?'routeCurrent':'primary',active||blocked)+'</div>'
}
function switchHistoryPane(){
 const rows=switchData.rows||[]
 return `<section class="panel switchBook">${panelHead('切换历史',button('sw:clear','清空历史…','history','textBtn',(!rows.length&&!switchData.damaged)||switchBusy),'最近 50 条 · 当前用户加密')}
 ${rows.length?'<div class="switchRows"><div class="switchRow muted"><span>本地时间</span><span>操作</span><span>结果</span><span>耗时</span><span>摘要</span></div>'+rows.map(r=>
 `<div class="switchRow"><time>${esc(new Date(r.when).toLocaleString('zh-CN',{hour12:false}))}</time><b>${esc(r.action)}</b><span>${tag(esc(r.result),['已保留','自动保留'].includes(r.result)?'teal':'amber')}</span><span class="number">${esc(r.ms)} ms</span><span>${esc(r.summary)}</span></div>`).join('')+'</div>':
 '<div class="blank">'+(switchData.damaged?'历史文件损坏，已保留原文件。清空后可重新记录。':'暂无切换记录')+'</div>'}</section>`
}
function switchAction(k){
 if(!canSwitch||demo||switchBusy||modalKind)return
 if(compact&&(!['direct','split','locate'].includes(k)||compactIssue()))return
 if(compact&&k==='locate'&&(modeWarning||probing||observing||gatewayBusy||which()<0||which()===1&&canQuickGateway))return
 if(k==='locate'){if(!exitBusy&&!loading&&!pathIssue()&&snapshot!=='pending')send('switch|locate');return}
 if(k==='history'){go(3);send('switch|read');return}
 if(k==='clear'){send('switch|clear');return}
 if(['keep','exit','startup','quiet','compact','advanced'].includes(k)){
  const old={advanced:switchData.advanced,compact:switchData.compactDefault,keep:switchData.autoKeep,exit:switchData.autoExit,startup:switchData.startup,quiet:switchData.quietPath}[k]
  if(typeof old==='boolean')send('switch|'+k+(old?'0':'1'))
  return
 }
 if(loading||probing||observing||gatewayBusy)return
 if(k==='restore'){if(!snapshot)return}
 else if(!['direct','split'].includes(k)||pathIssue()||snapshot==='pending'||match(plans[k==='direct'?0:1]))return
 send('switch|'+k)
}
const locationNames=Object.freeze({
 cn:'中国',china:'中国',hk:'中国香港','hong kong':'中国香港',tw:'中国台湾',taiwan:'中国台湾',
 mo:'中国澳门',macao:'中国澳门',macau:'中国澳门',jp:'日本',japan:'日本',sg:'新加坡',singapore:'新加坡',
 us:'美国',usa:'美国','united states':'美国','united states of america':'美国',kr:'韩国','south korea':'韩国',
 gb:'英国',uk:'英国','united kingdom':'英国',de:'德国',germany:'德国',nl:'荷兰',netherlands:'荷兰',
 fr:'法国',france:'法国',ca:'加拿大',canada:'加拿大',au:'澳大利亚',australia:'澳大利亚',
 in:'印度',india:'印度',ru:'俄罗斯',russia:'俄罗斯',it:'意大利',italy:'意大利',ch:'瑞士',switzerland:'瑞士',
 vn:'越南',vietnam:'越南',th:'泰国',thailand:'泰国',my:'马来西亚',malaysia:'马来西亚',
 tokyo:'东京',osaka:'大阪',seoul:'首尔',taipei:'台北','los angeles':'洛杉矶','san jose':'圣何塞',
 seattle:'西雅图','new york':'纽约',frankfurt:'法兰克福',london:'伦敦',amsterdam:'阿姆斯特丹',
 'san francisco':'旧金山',sydney:'悉尼',paris:'巴黎',toronto:'多伦多',vancouver:'温哥华',
 beijing:'北京',shanghai:'上海',hangzhou:'杭州',guangzhou:'广州',shenzhen:'深圳'
})
function localizeLocation(text){
 const parts=(text||'').split(/\s*·\s*/).map(part=>{
  const key=part.toLowerCase()
  return Object.prototype.hasOwnProperty.call(locationNames,key)?locationNames[key]:part
 })
 return [...new Set(parts)].join(' · ')
}
function exitRegion(text){
 const place=localizeLocation(text)
 if(!place)return ''
 if(/香港|澳门|台湾|台北/.test(place))return 'away'
 if(/^(中国|中华人民共和国|大陆|北京|上海|浙江|杭州|广东|广州|深圳)/.test(place))return 'home'
 const country=place.split(' · ')[0]
 return Object.values(locationNames).includes(country)?'away':''
}
function exitVerdict(local,abroad,active){
 if(!local?.address&&!abroad?.address)return tag('查询失败','red')
 if(!local?.address||!abroad?.address)return tag('单侧失败','amber')
 if(local.address!==abroad.address)return tag('已分流 · 国内外双出口','teal')
 if(active===0)return tag('直连一致','teal')
 if(active!==1)return tag('双出口一致','muted')
 const regions=new Set([exitRegion(local.location),exitRegion(abroad.location)].filter(Boolean))
 if(regions.size!==1)return tag('双出口一致','amber')
 return tag(regions.has('home')?'未分流 · 国际源走直连':'全局代理 · 国内源亦经代理','amber')
}
function exitTime(x){
 return Number.isInteger(x?.ms)&&x.ms>=0?' · '+x.ms+' ms':''
}
function compactExit(x,active){
 const label=active?'国际':'直连'
 if(!x.address)return dot('red')+label+'出口查询失败'
 const title=localizeLocation(x.location)||'已取得'+label+'出口'
 return dot(active?'amber':'teal')+'<span class="quickName">'+esc(title)+'</span>'+exitTime(x)
}
function exitItem(label,x){
 const heading='<div class="exitItem"><small>'+label+'出口</small>'
 if(!x?.address)return heading+'<b class="exitFailure">'+esc(x?.failure||'查询失败')+'</b></div>'
 const location=localizeLocation(x.location)
 const title=location||'已取得公网 IP（定位源暂不可用）'
 const org=location&&x.isp?'<span>'+esc(x.isp)+'</span>':''
 const meta=x.host?'<small class="exitMeta">'+esc(x.host)+exitTime(x)+'</small>':''
 return heading+'<b class="'+(location?'':'exitFallback')+'">'+esc(title)+'</b>'+org+'<code>'+ip(x.address)+'</code>'+meta+'</div>'
}
function exitPanel(){
 if(!liveFull())return ''
 const [local,abroad]=exitPair||[]
 const verdict=exitPair?exitVerdict(local,abroad,which()):''
 const query=button('sw:locate',exitBusy?'查询中…':'查出口与定位','globe','textBtn',exitBusy||loading||switchBusy||!!pathIssue()||snapshot==='pending')
 const detail=exitPair?'<div class="exitDetails">'+exitItem('国内',local)+exitItem('国际',abroad)+'</div>':''
 const note=exitPair?'<p class="exitNote">定位取自第三方 IP 库，广播 IP 可能与实际机房地存在差异，可结合右侧当前服务节点核对。</p>':''
 return '<section class="panel onlinePanel"><div class="exitBox">'+panelHead('当前出口',verdict+query)+detail+'</div>'+serviceSummary(true)+note+'</section>'
}
function routes(){
 return `<section class="panel routes">${panelHead('本机路径',(liveFull()?'':button('risk:open','风险评估','shield','textBtn'))+button('edit','管理方案','edit','textBtn',!state||loading),'IPv4')}
 <div class="routeList">${plans.map((p,i)=>{
  const active=match(p),col=i?'amber':'teal',label=active?'当前配置':p?'预检演练':'配置方案'
  return `<article class="route ${col} ${active?'active':''}"><div class="routeTop"><span class="routeIcon">${icon(i?'linux':'router',21)}</span><h3>${names[i]}</h3>${active?tag(icon('check',13)+'当前',col):''}</div>
  <div class="gateway number">${p?ip(p.gateway):'<span>尚未设置</span>'}</div>
  <div class="subDNS">${p?'DNS　'+list(p.dns):'添加网关及有序 DNS'}</div>
  ${liveFull()&&p?routeControls(i,active):button(p?'preview'+i:'edit'+i,label,active?'check':p?'play':'plus','routeBtn',!state||active||loading||!!(p&&problem))}</article>`
 }).join('')}</div>
 <div class="strip">${icon('shield',16)}<span>${demo?'仅在内存中演练，不读取本机网络':canSwitch?(switchBusy?'等待管理员确认及保护复核…':esc(switchMessage||'管理员确认后切换，20 秒保护期内可撤销')):'预检使用配置副本，不修改系统网络'}</span>${button('page5','保护详情 '+icon('right',13),'','textBtn')}</div></section>`
}
function traffic(full=false){
 return `<section class="panel flow ${full?'expanded':''}">${panelHead('实时流量',full?seg(['15 秒','30 秒','60 秒'],'period',[15,30,60].indexOf(period)):button('page2','','expand','iconOnly',false,'展开实时流量'),paused?'已暂停':full?'当前网卡':'最近 60 秒')}
 <div class="rates">${['下载','上传'].map((x,i)=>`<div class="${i?'amber':'teal'}"><span>${icon(i?'up':'down',15)}${x}</span><strong id="rate${i}" class="number">—</strong><small id="unit${i}">KiB/s</small></div>`).join('')}</div>
 <div class="plot" id="plot" aria-label="上下行速率曲线，左右方向键查看采样" tabindex="0"><div id="chart"></div><div id="tip" hidden></div></div>
 <div class="timeline"><span id="leftTick"></span><span id="midTick"></span><span id="rightTick"></span></div></section>`
}
function points(){
 let view=samples.slice(-(page===2?period:60))
 return view
}
function updateChart(){
 if(!$('plot'))return
 const data=points(),latest=data.at(-1),width=Math.max(150,Math.floor($('plot').clientWidth)),height=Math.max(60,$('plot').clientHeight),len=page===2?period:60
 const peak=Math.max(1024,...data.flatMap(v=>[v.down,v.up]))
 const step=width/(len-1),px=i=>width-step*(data.length-1-i),py=v=>height-3-(height-13)*v/(peak*1.08)
 const num=n=>unit(n).join(' ')
 let svg=`<svg width="100%" height="100%" viewBox="0 0 ${width} ${height}" preserveAspectRatio="none" aria-hidden="true">`
 for(let i=0;i<=4;i++)svg+=`<path d="M0 ${(height-2)*i/4+.5}h${width}" stroke="#343840" stroke-dasharray="${i===4?'none':'3 4'}"/>`
 for(let i=1;i<8;i++)svg+=`<path d="M${i*width/8} 0v${height}" stroke="#2b2f36"/>`
 ;['down','up'].forEach((key,k)=>{
  let [value,u]=unit(latest?.[key])
  $('rate'+k).textContent=value;$('unit'+k).textContent=u
  if(!data.length)return
  let shape=data.map((a,i)=>(i?'L':'M')+px(i).toFixed(1)+' '+py(a[key]).toFixed(1)).join('')
  let color=k?'#EBA34B':'#32BDAC'
  svg+=`<path d="${shape} L${width} ${height}H${px(0)}Z" fill="${color}" opacity=".075"/><path d="${shape}" stroke="${color}" stroke-width="1.8" fill="none" stroke-linejoin="round"/><circle cx="${width-2}" cy="${py(latest[key])}" r="2.4" fill="${color}"/>`
 })
 let t=$('tip')
 if(hover>=0&&data.length){
  const i=Math.min(data.length-1,hover),x=px(i),a=data[i]
  svg+=`<path d="M${x} 0v${height}" stroke="#abb1bc" stroke-dasharray="3 3"/>`
  t.innerHTML=date(a.time)+'<br>↓ '+num(a.down)+'<br>↑ '+num(a.up)
  t.style.left=Math.max(0,Math.min(width-135,x+10))+'px';t.hidden=false
 }else t.hidden=true
 $('chart').innerHTML=svg+'</svg>'+(!latest?`<span class="empty">${readingError?'网卡已离线，请刷新':state?'等待流量采样…':'未取得网卡'}</span>`:'')
 $('leftTick').textContent=(len)+' 秒前';$('midTick').textContent=(len/2)+' 秒前';$('rightTick').textContent=paused?'暂停':'现在'
 if($('stats')){
  $('stats').innerHTML=['down','up'].map((k,i)=>`<div>${kv((i?'上行':'下行')+'峰值',latest?num(Math.max(...data.map(x=>x[k]))):'—')}${kv('平均速率',latest?num(data.reduce((a,x)=>a+x[k],0)/data.length):'—')}${kv('接口累计',unit(latest?.[i?'sent':'received'],false).join(' '))}</div>`).join('')
 }
}

function events(full=false){
 const rows=log.filter(e=>!full||filter==='全部'||e.level===filter).slice(0,full?150:3)
 return `<section class="panel events">${panelHead(full?'本次会话':'最近事件',full?seg(['全部','信息','通过','警告'],'filter',['全部','信息','通过','警告'].indexOf(filter)):button('page3','查看全部 '+icon('right',15),'','textBtn'),full?'仅保留最近 150 条':'')}
 <div class="rows">${rows.map(e=>`<div class="row"><time>${date(e.tm)}</time><span class="${e.level==='通过'?'teal':e.level==='警告'?'amber':'muted'}">${dot('')}${e.level}</span><span>${esc(e.text)}</span></div>`).join('')||'<div class="blank">当前没有事件记录</div>'}</div>${full?'':button('page3','全部事件 '+icon('right',14),'','textBtn compactLog')}</section>`
}
function known(){
 let all=[...state.active.map(x=>x.gateway),...state.dns,...plans.flatMap(x=>x?[x.gateway,...x.dns]:[])]
 return [...new Set(all)].map(address=>{
  let roles=[],live=state.active.some(r=>r.gateway===address),dns=state.dns.indexOf(address)
  if(live)roles.push('默认网关')
  if(dns>=0)roles.push('DNS '+(1+dns))
  plans.forEach((p,i)=>{if(p?.gateway===address)roles.push(names[i]);else if(p?.dns.includes(address)&&dns===-1)roles.push((i?'分流':'直连')+' DNS')})
  let slot=plans.findIndex(x=>x?.gateway===address)
  return {address,live,roles,slot,dns,kind:slot===1?'linux':live||slot===0?'router':'dns'}
 })
}
function topology(){
 if(!state)return '<div class="panel blank">需要先读取网卡配置</div>'
 let assets=known()
 const host=`<button class="node root teal" data-act="adapter">${icon('pc',27)}<span><b>${esc(state.name)}</b><small>${ip(state.ip)}/${state.prefix}</small></span></button>`
 const nodes=assets.map((a,i)=>{
  let title=a.slot>=0?names[a.slot]:a.live?'默认网关':a.dns>=0?'DNS 服务器 '+(a.dns+1):'方案 DNS'
  let col=a.live?(a.slot===0?'teal':'amber'):'neutral'
  return `<button class="node leaf ${col}" data-act="node${i}" data-live="${a.live}" title="查看地址角色">${icon(a.kind,22)}<span><b>${title}</b><small>${ip(a.address)}</small></span>${a.live?dot(''):icon('right',14)}</button>`
 })
 return `<section class="panel map">${panelHead('本机与已知地址',tag('未扫描局域网'),'共 '+assets.length+' 个关联地址')}
 <div id="diagram" class="diagram ${tree?'tree':'hub'}"><svg id="wires" aria-hidden="true"></svg>${host}${nodes.join('')}</div></section>
 <section class="panel addresses">${panelHead('地址用途',button('asset:presenceOpen','设备资产与状态','dns','textBtn'),'状态来自本机缓存 · 未主动扫描')}
 ${assets.map((a,i)=>`<button class="address" data-act="node${i}">${icon(a.kind,16)}<b>${ip(a.address)}</b><span>${a.roles.map(role=>tag(role,role==='默认网关'?'amber':'')).join('')}${presenceKnown(a.address)}</span>${icon('right',15)}</button>`).join('')||'<div class="blank">没有已知地址</div>'}</section>`
}
function connectors(){
 let map=$('diagram')
 if(!map)return
 let nodes=[...map.querySelectorAll('.leaf')],host=map.querySelector('.root')
 const w=map.clientWidth,card=Math.min(213,Math.floor(w/3)-41),step=108
 const cols=Math.max(1,Math.min(4,Math.floor((w-32)/(card+24)),nodes.length))
 const h=Math.max(322,tree?170+Math.ceil(nodes.length/cols)*step:84+Math.ceil(nodes.length/2)*step)
 map.style.height=h+'px'
 function place(n,x,y){n.style.cssText=`width:${card}px;left:${x-card/2}px;top:${y-36}px`}
 const x=w/2,y=tree?61:h/2
 place(host,x,y)
 let wires=''
 nodes.forEach((n,i)=>{
  const side=i%2?1:-1,num=side>0?Math.floor(nodes.length/2):Math.ceil(nodes.length/2)
  const row=Math.floor(i/cols)
  const across=Math.min(cols,nodes.length-row*cols)
  const X=tree?x+(i%cols-(across-1)/2)*(card+25):x+side*(w/2-card/2-30)
  const Y=tree?207+step*row:y+(Math.floor(i/2)-(num-1)/2)*step
  place(n,X,Y)
  const color=n.classList.contains('amber')?'#e69b41':n.classList.contains('teal')?'#39b1a1':'#757e89'
  let path,tx,ty
  if(tree){
   tx=X;ty=Y-36
   const bus=x-(cols/2)*(card+25)
   path=row===0?`M${x} ${y+36}V134H${X}V${ty}`:`M${x} ${y+36}V134H${bus}V${ty-17}H${X}V${ty}`
  }else{
   tx=X-side*card/2;ty=Y
   const start=x+side*card/2,mid=(start+tx)/2
   path=`M${start} ${y}H${mid}V${Y}H${tx}`
  }
  wires+=`<path d="${path}" fill="none" stroke="${color}" stroke-width="1.6" ${n.dataset.live==='true'?'':'stroke-dasharray="4 4"'}/><circle cx="${tx}" cy="${ty}" r="4" fill="${color}"/>`
 })
 $('wires').innerHTML=wires
}
function showNode(index){
 const a=known()[index]
 if(!a)return
 const matches=hide?[]:book.devices.filter(d=>!d.archived&&d.host===a.address)
 dialog('node','地址用途',kv('IPv4 地址',ip(a.address))+(presenceKnown(a.address)?kv('本机缓存',presenceKnown(a.address)):'')+kv('当前默认网关',a.live?'是':'否')+kv('本机 DNS',a.dns<0?'未配置':'第 '+(1+a.dns)+' 位')+
 plans.map((p,i)=>kv(names[i],!p?'未配置':[p.gateway===a.address?'网关':'',p.dns.includes(a.address)?'DNS 第 '+(p.dns.indexOf(a.address)+1)+' 位':''].filter(Boolean).join(' · ')||'未使用')).join('')+
 '<p>这些角色来自当前网卡和本机方案，未对该地址执行网络探测。</p>', (matches.length===1?button('asset:locate:'+matches[0].id,'定位资产','dns'):'')+button('asset:from:'+index,'登记设备','plus','',hide||book.version<0)+(!liveFull()&&a.slot>=0&&!match(plans[a.slot])&&!problem?button('preview'+a.slot,'预检演练','play','primary'):''))
}
function safety(){
 if(liveFull()){
  const pending=snapshot==='pending'
  return `<section class="panel content">${panelHead('切换与恢复',button('rescue','离线救援','rescue'),tag('独立保护','teal'))}
  ${kv('恢复快照',pending?'待核对原配置':snapshot==='last'?'已保留上次配置':'无待处理快照')}
  ${kv('切换保护','管理员确认 · 20 秒内可撤销')}
  <p>连续两次检测通过后复核配置。连续失败、超时或执行进程异常退出时会尝试恢复原配置。若发现其他程序改动，将保留快照供核对。</p>
  ${snapshot?button('sw:restore',pending?'核对并恢复原配置':'恢复上次配置','back','',switchBusy||loading):''}</section>`+
  protectionPanel()+connectionPanel()
 }

 return protectionPanel()+connectionPanel()+`<section class="panel content">${panelHead('服务入口检查',button('probe',noDirect()?'直连检测已停用':probing?'检测中':'检测入口','radar','primary',noDirect()||probing||!state||loading))}
 ${kv('本次检测目标',seg(['ChatGPT','OpenAI API'],'api',api?1:0))}${kv('HTTPS 地址',api?'api.openai.com':'chatgpt.com')}
 ${kv('检测结果',probing?'检测中':health?esc(health.text)+'　'+date(health.time):'尚未检测')}
 <p>${demo?'当前仅模拟入口响应。':noDirect()?'已记录保护路径，控制台不会直接请求服务入口。':'手动检测前会请求确认。请求通过当前网卡的 IPv4 地址直连，不带账号、口令或令牌。'}入口可达不能证明模型可以回复。</p></section>
 <section class="panel content">${panelHead('断网自救',button('drill','失联演练','play','')+button('rescue','离线救援','rescue',''),tag(canSwitch?'独立保护':'开发保护已锁定','teal'))}
 ${kv('本次演练',button('drillReport','演练报告 · '+drillHistory.length,'log','textBtn',!drillHistory.length))}
 ${kv('网络写入',canSwitch?'独立执行组件，需管理员确认':'已从开发版移除') }${kv('配置快照',snapshot==='pending'?'待核对':snapshot==='last'?'已有历史快照':'尚无快照')}
 ${kv('独立恢复','RouteDeck.Rescue.exe')}<p>写入版在切换后提供 20 秒确认期。服务入口连续两次检测失败、主程序退出或确认超时将尝试恢复。开发版不会触发真实写入和回退。</p></section>`
}
function draw(reset=false){
 dailyDestination()
 if(compact)return drawCompact()
 const saved=$('main').scrollTop
 nav();footer()
 const pagesHtml=[()=>chain()+`<div class="middle">${routes()}${traffic()}</div>`+exitPanel()+events(),topology,
 ()=>coverageToolbar()+(coverage.tab?coveragePanel():traffic(true)+'<section class="panel">'+panelHead('采样统计','','当前网卡所有应用')+'<div id="stats" class="stats"></div></section><div class="hint">'+icon('info',16)+'悬停曲线或用方向键查看样本。接口累计值由系统维护，网卡重连后可能重置。</div>'),
 ()=>(canSwitch?switchHistoryPane():'')+events(true),linux,safety,settings,assetPage,assetPage,insightPage,rulePage,watchPage,proxyPage]
 $('main').innerHTML=`<div class="wrap p${page}">${heading()}${banner()}${pagesHtml[page]()}</div>`
 $('main').scrollTop=reset?0:saved
 connectors()
 if(page===7||page===8)assetRender()
 if(page===10)ruleBind()
 if(page===11)bindWatch()
 if(page===9)bindInsights()
 if(page===2)bindCoverage()
 if($('plot')){
  $('plot').onpointermove=e=>{
   let rect=$('plot').getBoundingClientRect()
   hover=Math.max(0,points().length-1-Math.round((1-(e.clientX-rect.left)/rect.width)*((page===2?period:60)-1)))
   updateChart()
  }
  $('plot').onpointerleave=$('plot').onblur=()=>{hover=-1;updateChart()}
  $('plot').onkeydown=e=>{
   if(!['ArrowLeft','ArrowRight'].includes(e.key))return
   e.preventDefault()
   hover=Math.max(0,Math.min(points().length-1,(hover<0?points().length-1:hover)+(e.key==='ArrowLeft'?-1:1)));updateChart()
  }
  updateChart()
 }
}
function dialog(kind,title,body,actions='',dismiss=button('dismiss',actions?'取消':'关闭')){
 const m=$('modal')
 if(!m.open)oldFocus=document.activeElement?.dataset?.act
 modalKind=kind
 m.innerHTML=`<div class="dialogTitle"><h2 id="dtitle">${esc(title)}</h2>${button('dismiss','','close','iconOnly',false,'关闭')}</div><div class="body">${body}</div>
 <div class="dialogEnd"><span id="feedback" role="alert"></span>${dismiss}${actions}</div>`
 if(!m.open)m.showModal()
 m.querySelector('input,select,.dialogEnd button')?.focus()
}
function close(){
 if(modalKind==='lineReview')disposeLineReview()
 if(modalKind==='ruleTrialSample'||modalKind==='ruleProtect')policyPanel.pending=null
 if(modalKind==='insightReport')insightUI.report=insightUI.frozen=null
 if(modalKind==='ruleLink')pendingLink=null
 if(modalKind==='ruleArchive'){journal.wire=null;journal.selected=''}
 if(modalKind==='ruleBatch'||modalKind==='ruleCase')journal.exported=null
 if(modalKind==='drill'){
  if(exerciseState)endDrill('closed')
  stopDrill()
 }
 if($('modal').open)$('modal').close()
 if(modalKind==='apps'){
  watched.draft=[];watched.scan=null;$('modal').replaceChildren()
 }
 if(modalKind==='lineReview')$('modal').replaceChildren()
 modalKind=''
 if(watch.dirty){watch.dirty=false;if([2,3,4,5,9,11,12].includes(page)||page===0&&liveFull())draw()}
 if(oldFocus)document.querySelector('[data-act="'+oldFocus+'"]')?.focus()
}
function adapter(){
 if(!state)return
 dialog('adapter','网卡详情',(liveFull()&&pathIssue()?'<p class="notice">'+esc(pathIssue())+'</p>':'')+kv('接口名称',esc(state.name))+
 kv('接口类型',state.hardware?'物理接口':'虚拟接口')+kv('IPv4 地址',ip(state.ip)+'/'+state.prefix)+kv('地址来源',state.manual?'静态配置':'自动 / 其他')+
 kv('默认网关',list(state.active.map(r=>r.gateway)))+kv('DNS 顺序',list(state.dns))+kv('IPv6 网关',list(state.v6Gateway))+kv('IPv6 DNS',list(state.v6Dns))+
 kv('接口标识',hide?'已隐藏':esc(state.guid))+'<p>状态来自最近一次系统读取。IPv6 仅展示。</p>')
}
function edit(p=plans,focus=0){
 if(!state)return
 if(hide){dialog('masked','地址已隐藏','<p>管理方案时需要核实完整地址。请先关闭地址遮罩。</p>',button('revealEdit','显示地址并编辑','eye','primary'));return}
 let body=p.map((x,i)=>`<div class="editGroup"><h3>${icon(i?'linux':'router')}${names[i]}</h3><div class="fields"><label>IPv4 网关<input id="gw${i}" value="${esc(x?.gateway)}" maxlength="15" autocomplete="off"></label><label>有序 DNS · 空格分隔<input id="dns${i}" value="${esc(x?.dns?.join(' '))}" maxlength="75" autocomplete="off"></label></div></div>`).join('')
 dialog('edit','管理本机方案',body+'<p>'+esc(problem||(demo?'修改只保留在演练内存中，不更改系统网络。':'方案仅加密保存在本机，保存不会应用到网卡。'))+'</p>',
 button('import',demo?'加载旧版样本':'从旧版导入','files','',!!problem)+button('save',demo?'保留演练方案':'加密保存','save','primary',!!problem))
 $('gw'+focus).focus()
}
function save(){
 let a=[0,1].map(i=>[$('gw'+i).value.trim(),$('dns'+i).value.trim().replace(/[\s,，;；]+/g,' ')])
 if(!a.every(([gw,dns])=>/^[0-9.]{7,15}$/.test(gw)&&/^[0-9. ]{7,63}$/.test(dns))){$('feedback').textContent='请填写两条方案的 IPv4 网关和 DNS';return}
 send(['save',revision,...a.flat()].join('|'))
}
function rehearsal(i){
 if(!state||!plans[i]||problem)return
 slot=i
 let p=plans[i]
 const delta=(title,a,b)=>`<div class="diff"><span>${title}</span><b>${a}</b>${icon('arrow',15)}<b>${b}</b></div>`
 dialog('trial','预检演练 · '+names[i],
 `<p class="notice">${icon('shield',16)}使用配置副本演练，不修改网关、DNS 或 IPv6。</p>
 ${delta('网关',list(state.active.map(x=>x.gateway)),ip(p.gateway))}${delta('DNS',list(state.dns),list(p.dns))}
 <div class="trialRisk">${riskLabel(riskRows(i+1))}<span>${pinText[reference[i+1]]}</span>${button('risk:tab:'+(i+1),'查看风险','right','textBtn')}</div>
 <div class="fault"><label>模拟中断点 <select id="fault"><option value="0">完整切换后撤销</option></select></label><label><input type="checkbox" id="separate"> 路由表分步生效</label></div><div id="steps">正在演练…</div>`)
 $('fault').onchange=runTrial;$('separate').onchange=()=>{$('fault').value='0';runTrial()}
 runTrial()
}
function runTrial(){
 send(['trial',revision,slot,$('fault').value,+$('separate').checked,++seq].join('|'))
}
function resultTrial(m){
 if(modalKind!=='trial'||seq!==m.seq)return
 let step=$('fault').value
 $('fault').innerHTML=`<option value="0">完整切换后撤销</option>`+Array.from({length:m.count},(_,i)=>`<option value="${i+1}">第 ${i+1} 步后中断</option>`).join('')
 $('fault').value=step
 const col=(title,lines,c)=>`<div><h3 class="${c}">${title}</h3>${lines.map((x,i)=>`<p>${i+1}. ${esc(hide?x.replace(/\d+\.\d+\.\d+\.\d+/g,'••••'):x)}</p>`).join('')}</div>`
 $('steps').innerHTML=`<div class="stepGrid">${col('模拟切换',m.forward,'amber')}${col('模拟恢复',m.back,'teal')}</div><p class="teal">${icon('check',16)} ${step==='0'?'演练完成':'已模拟中断'}，已核对原配置。</p>`
}
function rescue(){
 dialog('rescue','离线救援',`<p class="notice">${icon('shield')}此窗口仅查看快照，恢复请使用独立救援工具。</p>`+kv('本地快照',snapshot==='pending'?'待处理':snapshot==='last'?'有历史快照':'无可用快照')+
 '<div id="evidence"></div><p>保护窗口仍在时，请先点「立即撤销并恢复」。若程序已退出，可使用单独的 RouteDeck.Rescue.exe。核对原网卡和目标后才可授权恢复。</p><p>没有可信快照时请勿猜测地址。按 Win+R 输入 ncpa.cpl 可检查对应网卡属性。</p>',
 snapshot?button('evidence','查看原配置','history','primary'):'' )
}
function go(i){
 if(page===2&&i!==2){paused=false;coverage.tab=0}
 page=i;hover=-1;draw(true);$('main').focus({preventScroll:true})
}
function act(k){
 if(!showPlanning()&&(k==='insight:open'||k==='lineReview:policy'||k.startsWith('link:')))return
 if(k==='full'||k==='compactIssue'||k==='compact'){
  if(demo||modalKind||switchBusy||(!compact&&!liveFull()))return
  compactTarget=k==='compactIssue'?compactIssue():''
  send(k==='compact'?'compact|1':'compact|0')
  return
 }
 if(compact&&!['min','close','sw:direct','sw:split','sw:locate','gatewayQuick'].includes(k))return
 if(liveFull()&&(/^(drill|startDrill|keepDrill|undoDrill|preview)/.test(k)))return
 if(k.startsWith('sw:'))return switchAction(k.slice(3))
 if(switchBusy&&!k.startsWith('page')&&!['min','max','close','drag','dismiss'].includes(k))return
 if(k.startsWith('policy:'))return trialPanelAction(k.slice(7))
 if(k.startsWith('insight:'))return insightAction(k.slice(8))
 if(k.startsWith('apps:'))return appAction(k.slice(5))
 if(k.startsWith('cover:'))return coverageAction(k.slice(6))
 if(k.startsWith('proxy:'))return proxyAction(k.slice(6))
 if(k.startsWith('lineReview:')){
  const ids=k.match(/^lineReview:(g[1-9]\d*):([gn][1-9]\d*)$/)
  if(ids&&!modalKind&&page===12)return openLineReview(ids[1],ids[2])
  return lineReviewAction(k)
 }
 if(k.startsWith('watch:'))return watchAction(k.slice(6))
 if(k.startsWith('cloud:'))return cloudAction(k)
 if(k.startsWith('link:'))return linkAction(k.slice(5))
 if(k.startsWith('risk:'))return riskAction(k.slice(5))
 if(k.startsWith('pref:'))return prefAction(k.slice(5))
 if(k.startsWith('archive:'))return archiveAction(k.slice(8))
 if(k.startsWith('profile:'))return profileAction(k.slice(8))
 if(k.startsWith('ops:'))return opsAction(k.slice(4))
 if(k.startsWith('rule:'))return ruleAction(k.slice(5))
 if(k.startsWith('asset:'))return assetAction(k)
 if(k.startsWith('node'))return showNode(Number(k.slice(4)))
 if(k.startsWith('page'))return go(+k.slice(4))
 if(/^topo[01]$/.test(k)){tree=k==='topo1';draw();return}
 if(/^period[012]$/.test(k)){period=[15,30,60][+k.slice(-1)];draw();return}
 if(/^filter[0123]$/.test(k)){filter=['全部','信息','通过','警告'][+k.slice(-1)];draw();return}
 if(/^api[01]$/.test(k)){if(!probing){api=k==='api1';health=null;draw()}return}
 if(k.startsWith('edit'))return edit(plans,k==='edit1'?1:0)
 if(k.startsWith('preview'))return rehearsal(+k.slice(-1))
 switch(k){
 case 'drill':drill();break
 case 'startDrill':beginDrill();break
 case 'keepDrill':keepDrill();break
 case 'undoDrill':endDrill('cancelled');break
 case 'drillReport':openDrillReport();break
 case 'drillExport':exportDrillReport();break
 case 'drillClear':if(!exerciseState&&drillHistory.length)dialog('drillClear','清空演练报告','<p>清空本次会话中保留的演练报告。已导出的文件和运维日志不受影响。</p>',button('drillPurge','确认清空','','dangerText'));break
 case 'drillPurge':if(modalKind==='drillClear'){drillHistory.length=0;close();draw()};break
 case 'min':case 'max':case 'close':send(k);break
 case 'refresh':if(!loading&&!probing&&!observing&&!gatewayBusy){loading=true;exitPair=null;invalidatePresence();coverageReset();proxyUpdate(null,true);gatewaySample=null;observation=null;health=null;draw();send('refresh')}break
 case 'tray':send(tray?'tray0':'tray1');break
 case 'hide':if(modalKind==='apps')close();hide=!hide;proxyView.app=0;assetReset();header();draw();break
 case 'revealEdit':hide=false;close();header();draw();edit();break
 case 'adapter':adapter();break
 case 'rescue':rescue();break
 case 'evidence':send('evidence');break
 case 'dismiss':close();break
 case 'save':save();break
 case 'import':if(hide){toast('请先关闭地址遮罩再导入');break}send('import');break
 case 'gatewayQuick':
 case 'gateway':{
  const quick=k==='gatewayQuick'
  if((!quick||canQuickGateway)&&gatewayReady(quick)){
   gatewayBusy=true;gatewayError='';gatewaySample=null;proxyUpdate(null,false,null,true)
   draw();send(quick?'gateway|quick':'gateway')
  }
  break
 }
 case 'ssh':if(!hide)send('linux');break
 case 'probe':
  if(noDirect())return toast('已记录保护路径，不执行直连检测。')
  if(!state||loading||probing)return
  probing=true;draw();send(api?'probeApi':'probeChat');break
 case 'pause':paused=!paused;hover=-1;draw();break
 case 'clearLog':
  dialog('clear','清空本次记录','<p>只能清空当前会话的运维日志，保留本机配置和救援快照。</p>',button('clear','清空记录','','primary'));break
 case 'clear':log=[];close();draw();break
 case 'keys':dialog('keys','快捷键',kv('刷新配置','Ctrl + R')+kv('检测入口','Ctrl + Shift + T')+(liveFull()?'':kv('方案预检','Alt + 1 / 2'))+kv('关闭弹窗','Esc')+kv('查看流量采样','← / →'));break
 }
}
function receive(m){
 switch(m.kind){
 case 'apps':case 'appsScan':case 'appsError':receiveApps(m);break
 case 'windowMode':windowMode(m);break
 case 'switchBusy':if(canSwitch){switchBusy=true;exitPair=null;exitBusy=false;draw();toast('等待管理员确认及保护复核…')}break
 case 'switchStatus':if(canSwitch){
  const wasAdvanced=showPlanning()
  switchData=m
  if(wasAdvanced!==showPlanning())draw(true)
  else if(compact||[0,3,6].includes(page))draw()
 }break
 case 'switchNotice':if(canSwitch)toast(m.text);break
 case 'switchResult':if(canSwitch){switchBusy=false;switchMessage=m.text;note(m.text,m.ok?'通过':'警告');draw();toast(m.text)}break
 case 'exitBusy':if(liveFull()){exitBusy=m.busy;if(exitBusy)exitPair=null;if(compact||page===0)draw()}break
 case 'switchExits':if(liveFull()&&m.revision===revision&&!loading&&!switchBusy){exitPair=[m.domestic,m.international];if(compact||page===0)draw()}break
 case 'windowHidden':invalidateLineReview('closed');break
 case 'watch':case 'watchArchive':case 'watchAge':case 'watchNotify':case 'watchOpen':watchMessage(m);break
 case 'presence':receivePresence(m);break
 case 'cloudStatus':cloudMessage(m);break
 case 'gatewayCapability':canQuickGateway=!demo&&m.canQuickGateway===true;draw();break
 case 'pathSaved':canQuickGateway=!demo&&m.canQuickGateway===true;gatewaySample=null;proxyUpdate(null,true);reference=m.reference;health=null;close();draw();toast('路径基准已加密记录，网络未改变');break
 case 'gateway':
  if(m.revision!==revision){
   gatewaySample=null;gatewayError='';proxyUpdate(null)
   if(!modalKind)draw()
   break
  }
  gatewayBusy=false
  gatewayError=m.error||''
  if(m.fallback){
   canQuickGateway=false
   if(!compact&&!hide&&gatewayReady()){act('gateway');break}
  }
  if(gatewayError&&!compact)toast(gatewayError)
  gatewaySample=m.result&&reference[0]==='match'?withSlots({...m.result,at:Date.now()},m.appNames||m.result.appNames):null
  proxyUpdate(gatewaySample,false,m.labels)
  if(gatewaySample){
   recordHealth(gatewaySample,gatewaySample.at)
   coverageRecord(1,gatewaySample,gatewaySample.at)
  }
  if(gatewaySample)note('网关联查 · '+gatewayStatus(gatewaySample)[0],gatewayStatus(gatewaySample)[1]==='teal'?'通过':'警告')
  if(compact||page===0&&liveFull()||page===4||page===12||page===2&&coverage.tab)draw()
  if(page===9)insightChanged()
  break
 case 'connections':
  observing=false
  observation=m.revision!==revision?null:m.summary?withSlots({...m.summary,at:Date.now()},m.appNames||m.summary.appNames):{error:true}
  if(observation)coverageRecord(0,observation,observation.at||Date.now())
  invalidateLineReview('path')
  if(compact||page===5||page===12||page===2&&coverage.tab)draw()
  if(page===9)insightChanged()
  break
 case 'preferences':case 'settingsError':case 'archiveResult':case 'latest':case 'notices':receivePreferences(m);break
 case 'ruleVersion':case 'rulePruned':case 'policyFileError':receiveArchive(m);break
 case 'ruleDraft':case 'ruleNotice':
  receiveRules(m);invalidateLineReview('draft')
  if(page===12)proxyRedraw()
  break
 case 'fileSaved':if(['assetFiles','report','insightReport','ruleBatch','ruleCase','ruleTrialSample','drillReport'].includes(modalKind))close();toast(m.text);note(m.text,'通过');break
 case 'inventory':case 'inventoryError':case 'deviceStatus':assetMessage(m);break
 case 'config':{
  canQuickGateway=!demo&&m.canQuickGateway===true;gatewayError=''
  canSwitch=!demo&&m.canSwitch===true;hasProfiles=m.hasProfiles??m.plans?.every(Boolean);exitPair=null;exitBusy=false;switchMessage='';header()
  resetInsights()
  observation=null;gatewaySample=null;gatewayBusy=false;if(!m.keepWatches)watchReset();coverageReset();proxyUpdate(null,true);invalidatePresence()
  reference=m.reference||['unset','unset','unset']
  const changed=!state||!m.state||state.guid!==m.state.guid||state.ip!==m.state.ip
  if(changed||!m.saved){samples=[];service=null;health=null;paused=false}
  if(m.saved)service=null
  if(m.revision!==revision&&modalKind&&!modalKind.startsWith('asset')&&!modalKind.startsWith('rule')&&modalKind!=='report')close()
  state=m.state;revision=m.revision;problem=m.problem||'';plans=m.plans||[null,null];loading=false
  stamp=state?Date.now():0;snapshot=m.snapshot||'';readingError=false
  note(state?'网卡配置读取完成':'默认接口读取失败',state?'通过':'警告')
  if(state)note(which()>=0?'当前网关与 DNS 匹配「'+path()+'」':'当前配置尚未匹配已保存方案')
  if(m.info){note(m.info,liveFull()&&state?'信息':'警告');if(!liveFull())toast(m.info)}
  if(m.saved)toast('方案已保存，未改动网络')
  draw();break
 }
 case 'meter':
  if(m.revision!==revision)return
  if(m.failed){if(!readingError){note('流量采样中断，请检查网卡','警告');readingError=true;samples=[];draw()}break}
  {const refresh=page===9&&(readingError||!!samples.length!==!!m.samples.length)
   if(readingError){readingError=false;footer()}
   if(!paused){samples=m.samples;updateChart();if(refresh)draw()}}break
 case 'imported':edit(m.plans);$('feedback').textContent='已导入，请核对后保存';break
 case 'trial':resultTrial(m);break
 case 'evidence':if(modalKind==='rescue')$('evidence').innerHTML=kv('原网关',ip(m.gateway))+kv('原 DNS',list(m.dns))+kv('原接口',hide?'已隐藏':esc(m.name));break
 case 'health':
  probing=false
  if(m.result&&m.revision===revision){health={text:m.result,time:Date.now(),ok:m.ok};note('服务入口检测 · '+m.result,m.ok?'通过':'警告');toast(m.result)}
  draw();break
 case 'linux':service=m.value;if(service){service.time=service.time||Date.now();note('已读取小主机状态','通过')}draw();if(service&&page===4)$('main').scrollTop=$('main').scrollHeight;break
 case 'tray':tray=m.enabled;draw();break
 case 'error':probing=false;loading=false
  if(modalKind)$('feedback').textContent=m.text
  else{toast(m.text);draw()}break
 }
}
document.addEventListener('click',e=>{const b=e.target.closest('button[data-act]');if(b&&!b.disabled)act(b.dataset.act)})
document.addEventListener('keydown',e=>{
 if(compact||$('modal').open)return
 if(e.ctrlKey&&e.key.toLowerCase()==='r'){e.preventDefault();act('refresh')}
 if(e.ctrlKey&&e.shiftKey&&e.key.toLowerCase()==='t'){e.preventDefault();act('probe')}
 if(!liveFull()&&e.altKey&&['1','2'].includes(e.key)){
  e.preventDefault()
  let i=Number(e.key)-1
  if(state&&!loading){if(match(plans[i]))toast('此方案已与当前配置一致');else if(problem)toast(problem);else act(plans[i]?'preview'+i:'edit'+i)}
 }
})
$('modal').addEventListener('cancel',e=>{e.preventDefault();close()})
$('titlebar').addEventListener('mousedown',e=>{if(!demo&&e.button===0&&!e.target.closest('button'))send('drag')})
window.addEventListener('resize',updateChart)
window.addEventListener('resize',connectors)
if(bridge)bridge.addEventListener('message',e=>receive(e.data))
header();note(demo?'演练工作区已就绪 · 使用示例数据':'控制台已就绪 · 只读网卡信息');draw()
if(demo||bridge)send('ready')
else{loading=false;draw();toast('请通过桌面应用打开')}
