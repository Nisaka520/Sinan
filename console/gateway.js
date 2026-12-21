'use strict'
let gatewaySample=null,gatewayBusy=false
let canQuickGateway=false,gatewayError=''
function gatewayButtons(example,style='primary'){
 const quick=!demo&&canQuickGateway
 const label=watch.gateway.active?'定时联查中':gatewayBusy?'联查中…':demo?example:quick?'一键联查':'联查小主机…'
 return button(quick?'gatewayQuick':'gateway',label,'reload',style,!gatewayReady(quick))+
  (quick?button('gateway','联查设置…','','textBtn',!gatewayReady(),hide?'取消隐藏后可切换账户':'手动联查 / 切换账户…'):'')
}
const gatewayReady=(quick=false)=>reference[0]==='match'&&!!state&&!loading&&!observing&&!probing&&(!hide||quick&&canQuickGateway)&&!switchBusy&&!gatewayBusy&&!watch.gateway.active&&!watch.gateway.pending
function gatewayStatus(g){
 if(!g)return ['等待采样','muted']
 const failures={empty:'没有可比对的连接',auth:'接口需要认证',missing:'网关缺少 Python 3',invalid:'接口格式异常',unavailable:'接口不可达',partial:'出口类型不可读'}
 if(failures[g.status])return [failures[g.status],'amber']
 if(g.counts[9])return ['相关域名有直连','red']
 if(g.counts[1])return ['样本中有直连','red']
 if(g.counts[0]!==g.size||g.skipped)return ['仍有连接待核实','amber']
 return ['样本均匹配代理','teal']
}
function gatewayEvidence(g){
 if(!g){
  const text=hide?'请先关闭地址遮罩，在本机窗口核实目标网关。':reference[0]!=='match'?'先在「断网保护」核对工作路径，只有与保护基准一致的网关可以查询。':
   demo?'查看模拟的连接分布、主机资源和转发状态。演练不会连接任何设备。':'核对网关和账户后手动查询。只向保护网关发送采样端口对，连接明细留在小主机上，节点名称仅在本机内存中显示。'
  return `<div class="gwEmpty">${icon('branch',22)}<span>${text}</span>${button('page5','断网保护','shield','textBtn')}</div>`
 }
 const reason={
   empty:'所选网卡上没有适合比对的应用 IPv4 TCP 连接。有连接活动后可再次核对。',
   missing:'已读取基础状态。缺少 Python 3，无法取得扩展指标和分流结果。',
   auth:'网关的本地接口要求授权，本次停止读取。无需为此取消鉴权或开放端口。',
   invalid:'接口返回的连接数据不完整、超出大小限制或格式不受支持。',
   unavailable:'未能从网关回环接口读取连接。请确认 Mihomo 状态和本地接口设置。'
 }
 const info=`<p>${date(g.at)} 完成　·　选取 ${g.size} 条　·　另有 ${g.skipped} 条未纳入。只比对本机指定应用的 IPv4 TCP，最多 64 条。</p>`
 if(!g.counts)return `<div class="warning soft">${reason[g.status]}</div>`+info
 const [proxy,direct,reject,other,absent,domain,hy2,rules,viaDomain,directDomain]=g.counts
 const colors=['teal','red','amber','gwUnknown','gwAbsent']
 const titles=['代理','直连','拒绝','类型待核实','未匹配']
 const items=g.counts.slice(0,5)
 const warning=g.status==='partial'?'无法读取出口类型，匹配记录均列为待核实。':direct?'发现直连出口，请先核对分流规则。':reject?'样本包含拒绝出口，请核对分流规则。':other+absent?'连接结束、端口变化或记录重复都可能影响匹配。':''
 return `<div class="gwOutcome">
   <div class="gwRate"><b>${proxy}</b><span> / ${g.size}</span><small>匹配代理出口</small></div>
   <div class="gwPlot">
    <div class="gwBar" aria-hidden="true">${items.map((n,i)=>n?`<i class="${colors[i]}" style="flex:${n}"></i>`:'').join('')}</div>
    <div class="gwLegend">${items.map((n,i)=>`<span class="${colors[i]}">${dot(colors[i])}${titles[i]} <b>${n}</b></span>`).join('')}</div>
   </div>
  </div>
  <div class="gwDetail"><span>Hysteria2 <b>${hy2}</b></span><span>带规则信息 <b>${rules}</b></span><span>OpenAI 相关域名 <b>${domain}</b>${domain?'　其中代理 <b>'+viaDomain+'</b> · 直连 <b>'+directDomain+'</b>':''}</span></div>
  ${warning?`<div class="warning soft">${warning}</div>`:''}${info}`
}
function gatewayMetrics(g){
 const [v4,v6,load,cores,mem,disk]=g?.stats||[]
 const flag=n=>n==null?tag('未读取'):n?tag('已开启','teal'):tag('已关闭')
 const data=[['1 分钟负载',load==null?'—':(load/100).toFixed(2),cores?' / '+cores+' 核':''],['内存占用',mem,'%',mem],['根分区占用',disk,'%',disk]]
 return `<section class="panel content gwHealth">${panelHead('资源与转发',button('page11','健康中心','pulse','textBtn'),g?date(g.at):'')}
  <div class="gwMetrics">${data.map(([title,n,unit,x])=>`<div><small>${title}</small><b>${n??'—'}<em>${n==null?'':unit}</em></b>${x!=null?`<div class="gwBar"><i class="${x>=90?'amber':'teal'}" style="width:${x}%"></i></div>`:''}</div>`).join('')}</div>
  ${kv('IPv4 转发',flag(v4))}${kv('IPv6 转发',flag(v6))}
  ${kv('CPU 占用',g?.cpu==null?'—':g.cpu+'%')}
  ${kv('本机 IPv6 路径',button('page5','前往核对','right','textBtn'))}</section>`
}
function gatewayServices(s,title){
 const hours=s?Math.floor(s.seconds/3600):0
 const duration=hours>=24?Math.floor(hours/24)+' 天 '+hours%24+' 小时':hours?hours+' 小时':Math.floor((s?.seconds||0)/60)+' 分钟'
 return `<section class="panel content gwServices">${panelHead(title,tag('systemd'))}
 ${kv('Linux 内核',esc(s?.kernel||'—'))}${kv('运行时间',s?duration:'—')}
 ${['mihomo','sing-box','AdGuardHome','hostapd'].map((x,i)=>{
  const status=s?.states[i]
  return kv(x,tag(esc(status||'未查询'),status==='运行中'?'teal':status==='失败'?'red':''))
 }).join('')}</section>`
}
function linux(){
 const g=gatewaySample
 return `<section class="panel content gwAudit" id="gatewayAudit">
 ${panelHead('Mihomo 分流核对',gatewayButtons('查看联查示例'),tag(...gatewayStatus(g)))}
 <div class="gwSource">${icon('linux',16)}<span>保护网关　<b class="number">${reference[0]==='match'?ip(state?.active[0]?.gateway):'—'}</b></span>${tag(pinText[reference[0]],reference[0]==='match'?'teal':'amber')}<span class="flex"></span>${demo?'内置示例':'SSH 只读'}${button('page12','代理线路','paths','textBtn')}</div>
 ${gatewayEvidence(g)}</section>
 <div class="gwGrid">${gatewayMetrics(g)}${gatewayServices(g,'网关服务')}</div>
 <div class="hint">${icon('info',16)}端口对匹配只反映本次采样。未匹配不等于直连，应用连接还可能包含非模型流量。域名与规则计数可以重叠。</div>
 <section class="panel content gwBasic">${panelHead('其他 Linux 主机',button('ssh',demo?'查看示例状态':'基础查询…','linux','',!state||loading||hide),'独立查询 · 公钥登录')}
 ${service?`<p>基础查询完成于 ${date(service.time)}，结果与上方保护网关分开显示。</p>`:''}</section>
 ${service?gatewayServices(service,'基础查询结果'):''}`
}
function ipv6Evidence(o){
 const {ipv6:v,peer}=o
 if(!v)return '<p>IPv6 路由或地址信息不足，无法评估旁路条件。</p>'
 const [routes,other,halves,global,active]=v
 const different=peer==='different'||other>0
 const risk=active?'应用存在 IPv6 连接':halves?'发现分段路由':routes&&global&&different?'存在其他出口条件':routes&&!global?'有路由，未见优选全球地址':'未见应用 IPv6 连接'
 const detail=active?'这些连接不在 IPv4 保护基准内，实际代理出口仍需核对。':
  '当前样本中未见应用使用非回环 IPv6。默认路由或邻居缓存单独都无法证明绕行。'
 const labels=['默认路由','其他网卡默认路由','分段路由 /1','优选全球地址','应用 TCP']
 return `<div id="ipv6Evidence"><div class="obsSummary"><strong>IPv6 旁路核对</strong>${tag(risk,active||halves||routes&&global&&different?'amber':'muted')}</div>
  <div class="obsCards">${v.map((n,i)=>`<div><small>${labels[i]}</small><b>${n}</b></div>`).join('')}</div>
  <p>${detail} 地址按所有网卡统计，应用 TCP 按连接条数统计。</p></div>`
}
