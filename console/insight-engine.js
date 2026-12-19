'use strict'

function inspectInsights({now,localChecks,reference,local,gateway,localFinding,gatewayFinding,localHistory,gatewayHistory}={}){
 const cards=[]
 const add=(id,status,title,evidence,cause,steps,target)=>cards.push({id,status,title,evidence,cause,steps,target})
 const valid=n=>Number.isSafeInteger(n)&&n>=0
 const fields=(values,length)=>Array.isArray(values)&&values.length===length&&[...values].every(valid)
 const sum=values=>values.reduce((total,value)=>total+value,0)
 const shown=n=>valid(n)?String(n):'未读取'
 const fresh=(at,age=300000)=>Number.isFinite(now)&&Number.isFinite(at)&&at>0&&now>=at&&now-at<=age
 const check=id=>{
  const status=Array.isArray(localChecks)?localChecks.find(c=>c?.id===id)?.status:null
  return ['ok','review','blocked'].includes(status)?status:'unknown'
 }
 const checkText={ok:'检查通过',review:'检查发现待核对项',blocked:'检查受阻',unknown:'检查数据不足'}
 const descriptions={match:'当前路径与保护基准一致',adapter:'默认网卡与基准不同',gateway:'IPv4 下一跳与基准不同',
  dns:'DNS 顺序与基准不同',unreadable:'保护基准读取失败',unset:'尚未记录保护基准'}
 // A later watch failure supersedes the configuration shown on the overview.
 if(reference==='match'){
  if(localFinding?.code==='drift'||gatewayFinding?.code==='path'&&!gateway)reference='changed'
  else if(localFinding?.code==='read'||local?.error)reference='unverified'
 }
 descriptions.changed='最近一次监测发现路径变化，请刷新配置后重新核对'
 descriptions.unverified='最近一次本机检查无法核实路径，请刷新配置后重试'
 const matched=reference==='match'
 const drift=['adapter','gateway','dns','changed'].includes(reference)
 const baseline=matched?'ok':drift||reference==='unreadable'?'blocked':'unknown'
 add('baseline',baseline,'保护基准',Object.hasOwn(descriptions,reference)?descriptions[reference]:'当前路径尚未核实',
  '当前网卡、IPv4 下一跳和 DNS 顺序决定是否匹配基准，实际应用出口需要单独核对。',
  ['在断网保护查看当前路径与已保存基准。','逐项比对默认网卡、IPv4 下一跳和 DNS 顺序。'],'guard')

 const recovery=check('recovery')
 add('recovery',recovery,'恢复快照',recovery==='blocked'?'存在待处理的恢复快照':recovery==='ok'?'无待处理的恢复快照':'恢复快照状态待核对',
  '待处理快照可能来自尚未收尾的网络切换，当前配置仍需比对。',
  ['在离线救援查看快照状态和记录的原配置。','在总览对照当前接口、网关和 DNS。'],'rescue')

 const adapter=check('adapter'),route=check('route')
 const recheck=['changed','unverified'].includes(reference)
 const adapterStatus=reference==='adapter'?'blocked':['blocked','review','unknown','ok'].find(s=>[adapter,route,recheck?'unknown':null].includes(s))
 add('adapter',adapterStatus,'网卡与路由',recheck?'需要重新读取默认接口与路由':'默认接口'+checkText[adapter]+'，默认路由'+checkText[route],
  '断开的网卡、多条默认路由或接口模式限制都可能影响本机路径选择。',
  ['在总览核对当前默认接口和地址分配模式。','查看活动的 IPv4 默认路由及其接口。'],'overview')

 const dns=check('dns')
 add('dns',reference==='dns'?'review':dns==='ok'&&!matched?'unknown':dns,'DNS 配置',
  '本机 DNS '+checkText[dns]+'，'+(matched?'顺序与基准一致':reference==='dns'?'顺序偏离基准':'顺序尚未对照基准'),
  'DNS 条目可能缺失、重复或顺序变化，配置读取无法确认解析器响应。',
  ['在总览查看 DNS 条目及其顺序。','在断网保护对照基准中的首选和备用 DNS。'],'overview')

 const localReady=matched&&fresh(local?.at)&&!local.error
 const gatewayReady=matched&&fresh(gateway?.at)
 const noData=(sample,finding,source)=>{
  if(!matched)return '保护基准未匹配，'+source+'样本待核对'
  if(sample?.error||(!sample&&['read','drift','audit'].includes(finding?.code)))return source+'读取未完成'
  if(sample?.at&&!fresh(sample.at))return source+'样本过期或时间无效'
  return source+'缺少可用数据'
 }
 const localMissing=noData(local,localFinding,'本机')
 const gatewayMissing=noData(gateway,gatewayFinding,'网关')
 const localCounts=localReady&&fields(local.counts,5)&&valid(local.more)?local.counts:null
 const [via=0,other=0,,,unresolved=0]=localCounts||[]
 const localPending=unresolved+(localCounts?local.more:0)
 const tcp=other||localPending?'review':via?'ok':'unknown'
 add('tcp',tcp,'IPv4 TCP 下一跳',localCounts?`去重后，经保护网关的目标 ${via} 个，其他 IPv4 下一跳 ${other} 个，待核实 ${localPending} 个`:localMissing,
  '本机按目标地址去重，最多核对 32 个目标。具体路由可能改变下一跳，仍需核实代理出口。',
  ['在 IPv6 与 UDP 页按应用核对 IPv4 路径与连接数。','在断网保护对照默认网关与保护基准。'],'coverage')

 const apps=localReady&&Array.isArray(local.apps)&&local.apps.length?local.apps:null
 const appTotal=key=>apps?.every(a=>valid(a?.[key]))?sum(apps.map(a=>a[key])):null
 const ipv6=localReady&&fields(local.ipv6,5)?local.ipv6:null
 const v6Other=appTotal('v6Other')
 const knownV6Other=apps?sum(apps.filter(a=>valid(a?.v6Other)).map(a=>a.v6Other)):0
 const v6=ipv6?.[4]??appTotal('v6')??localCounts?.[2]
 const v6Alert=knownV6Other>0||v6>0||ipv6?.[1]>0||ipv6?.[2]>0
 add('ipv6',v6Alert?'review':ipv6&&v6Other===0&&localCounts&&localPending===0&&via>0?'ok':'unknown','IPv6 路径',
  localReady&&(ipv6||valid(v6)||knownV6Other)?
   `应用 IPv6 ${shown(v6)}，其他网卡连接 ${v6Other==null&&knownV6Other?('至少 '+knownV6Other):shown(v6Other)}，其他网卡默认路由 ${shown(ipv6?.[1])}，分段路由 ${shown(ipv6?.[2])}`:localMissing,
  'IPv6 路由可能选择其他网卡。其他网卡的连接数属于 IPv6 连接子集，实际出口仍需核对。',
  ['在 IPv6 与 UDP 页核对应用 IPv6 与其他网卡的连接计数。','在断网保护查看 IPv6 默认路由和分段路由。'],'coverage')

 const gatewayCounts=gatewayReady&&['ok','partial'].includes(gateway.status)&&fields(gateway.counts,10)&&
  valid(gateway.size)&&gateway.size>0&&sum(gateway.counts.slice(0,5))===gateway.size&&valid(gateway.skipped)?gateway.counts:null
 const udp=gatewayCounts&&fields(gateway.udp,4)?gateway.udp:null
 const udp4=appTotal('udp4'),udp6=appTotal('udp6')
 const udpStatus=udp?.slice(1).some(Boolean)?'review':udp?.[0]>0&&gateway.status==='ok'?'ok':'unknown'
 const udpLocal=valid(udp4)||valid(udp6)?`本机 UDP 绑定 IPv4 ${shown(udp4)}，IPv6 ${shown(udp6)}`:localMissing
 const udpGateway=udp?`网关来源级 UDP 代理 ${udp[0]}，直连 ${udp[1]}，拒绝 ${udp[2]}，未定 ${udp[3]}`:gatewayMissing
 add('udp',udpStatus,'UDP 绑定与出口',udpLocal+'。'+udpGateway,
  '网关按 SSH 来源地址汇总 UDP，应用归属未知。本机绑定数无法说明远端、流量或出口。',
  ['在 IPv6 与 UDP 页分别查看本机 UDP 绑定和网关来源级分类。','核对采样时间，避免把两端计数逐项对应。'],'coverage')

 const [proxy=0,direct=0,reject=0,unclear=0,absent=0,related=0,,,domainProxy=0,domainDirect=0]=gatewayCounts||[]
 const pending=unclear+absent+(gatewayCounts?gateway.skipped:0)
 const complete=!!gatewayCounts&&gateway.status==='ok'&&pending===0
 const auditErrors={auth:'网关接口需要认证',invalid:'网关返回的记录格式异常',unavailable:'网关接口不可达',missing:'网关缺少 Python 3'}
 const auditMissing=gatewayReady&&Object.hasOwn(auditErrors,gateway.status)
 const egress=direct||reject||pending?'review':complete&&proxy>0?'ok':auditMissing?'blocked':'unknown'
 add('egress',egress,'TCP 代理出口',gatewayCounts?`代理 ${proxy} 条，直连 ${direct} 条，拒绝 ${reject} 条，待核实 ${pending} 条`:
  auditMissing?auditErrors[gateway.status]:gatewayReady&&gateway.status==='empty'?'没有可比对的 IPv4 TCP 连接':gatewayMissing,
  auditMissing?'未读取到连接分类。服务正在运行也无法确认出口。':
  '规则可能选择直连或拒绝。连接结束、记录变化或采样上限也可能造成未匹配。',
  ['在代理线路查看已匹配记录和未核实分类。','在小主机页对照选取与未纳入的连接数。'],'proxy')

 const domainStatus=domainDirect>0?'review':related>domainProxy?'review':complete&&domainProxy>0?'ok':'unknown'
 add('domain',domainStatus,'OpenAI 相关域名出口',gatewayCounts?`识别到 OpenAI 相关域名连接 ${related} 条，其中代理 ${domainProxy} 条，直连 ${domainDirect} 条`:gatewayMissing,
  domainDirect?'相关域名有直连记录，可能与分流规则或策略选择有关。仅凭域名无法判断某次模型请求的去向。':
   '域名来自网关可识别的匹配记录，缺失记录或域名信息会缩小覆盖范围。域名无法确认模型请求是否成功。',
  domainDirect?['先保留当前网关和 DNS，在小主机页核实直连计数。','对照代理线路中的应用分流记录，复查时留意直连是否持续。']:
   ['在小主机页查看相关域名的出口计数。','与代理线路中的未匹配和类型待核实记录对照。'],'gateway')

 const mihomo=gatewayReady?gateway.states?.[0]:null
 const forwarding=gatewayReady?gateway.stats?.[0]:null
 const serviceStatus=['失败','未运行'].includes(mihomo)||forwarding===0?'blocked':
  mihomo==='运行中'&&forwarding===1?'ok':'unknown'
 const serviceEvidence=['失败','未运行','运行中'].includes(mihomo)?mihomo:'未确认'
 add('service',serviceStatus,'网关服务与转发',gatewayReady?`Mihomo ${serviceEvidence}，IPv4 转发 ${forwarding===1?'已开启':forwarding===0?'已关闭':'未读取'}`:gatewayMissing,
  '服务可能未启动或转发处于关闭状态。运行和转发状态无法确认代理线路可用性。',
  ['在小主机页查看 Mihomo 服务的状态。','在资源与转发区域核对 IPv4 转发开关读数。'],'gateway')

 const percent=n=>valid(n)&&n<=100?n:null
 const resources=gatewayReady?[gateway.cpu,gateway.stats?.[4],gateway.stats?.[5]].map(percent):[]
 const resourceLabels=['CPU','内存','根分区']
 const pressure=resources.some(n=>n>=90)
 add('resources',pressure?'review':resources.length&&resources.every(n=>n!=null)?'ok':'unknown','小主机资源',
  resources.some(n=>n!=null)?resources.map((n,i)=>resourceLabels[i]+' '+(n==null?'未读取':n+'%')).join('，'):gatewayMissing,
  '占用达到 90% 时可能出现资源压力。单次快照无法判断是否持续，也无法确定占用来源。',
  ['在健康中心检查 CPU、内存和根分区的历史曲线。','对照高占用读数的相邻样本和缺失区间。'],'health')

 function trend(rows,gatewaySource){
  const recent=matched&&Array.isArray(rows)?rows.slice(-120).filter(p=>fresh(p?.at,1800000)):[]
  const usable=recent.filter(p=>fields(p.values,3)&&valid(p.main))
  const warnings=usable.filter(p=>p.values.some(Boolean)||valid(p.extra)&&p.extra>0).length
  const latest=recent.length?Math.max(...recent.map(p=>p.at)):null
  const distinct=new Set(usable.map(p=>p.at)).size
  const complete=distinct>=2&&usable.length===recent.length&&fresh(latest)&&
   usable.every(p=>p.main>0&&(!gatewaySource||valid(p.extra)))
  return {warnings,missing:recent.length-usable.length,total:recent.length,complete}
 }
 const lt=trend(localHistory,false),gt=trend(gatewayHistory,true)
 const trendStatus=lt.warnings||gt.warnings?'review':lt.complete&&gt.complete?'ok':'unknown'
 const trendEvidence=(label,t)=>`${label} ${t.total} 次，待核对 ${t.warnings} 次，缺失 ${t.missing} 次`
 add('trend',trendStatus,'近期异常趋势',matched?trendEvidence('本机',lt)+'。'+trendEvidence('网关',gt):'保护基准未匹配，历史样本待核对',
  '仅统计过去 30 分钟两端各自的快照。缺失、应用无活动或采样间隔都可能影响判断。',
  ['在异常趋势中分别查看本机路径与网关出口。','对照重复出现的分类、最新读数和缺失位置。'],'trend')
 for(const row of cards){
  if(row.status!=='unknown'||!['tcp','ipv6','udp','egress','domain','service','resources','trend'].includes(row.id))continue
  if(!matched){
   row.steps=['先在断网保护核对网卡、网关和 DNS。','确认保护基准一致后，再检查本机路径与网关快照。']
   row.target='guard'
  }else if(row.id==='trend'){
   row.steps=['分别核对本机和网关近 30 分钟内的有效样本数。','两端各需至少两个不同采样时间，最新读数须在 5 分钟内。']
  }else if(['tcp','ipv6'].includes(row.id)&&!localReady){
   row.steps=['在综合诊断上方读取本机路径，或等待下一次本机监测。','在 IPv6 与 UDP 页核对应用路径和采样时间。']
  }else if(!['tcp','ipv6'].includes(row.id)&&!gatewayReady){
   row.steps=['在小主机页核对最近一次联查的时间和状态。','未授权联查时保留未判断，不能从本机下一跳推断网关出口。']
   row.target='gateway'
  }
 }
 return cards
}

if(typeof module==='object'&&module.exports)module.exports={inspectInsights}
