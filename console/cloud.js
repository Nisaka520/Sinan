'use strict'
function cloudReady(d){
 return d?.kind==='cloud'&&d.bound&&!d.archived&&!hide&&!!state&&!loading&&reference[0]==='match'
}
function cloudPanel(d){
 if(d.kind!=='cloud'||d.archived)return ''
 const hint=d.bound?'核对保护路径后可查询已登记的自有云 Linux 主机。':'绑定 SSH 身份后可查询自有云 Linux 主机。'
 return `<div class="cloudPanel"><small>${hint}</small>${button('cloud:query:'+d.id,demo?'演练云状态':'查询云状态…','globe','textBtn',!cloudReady(d))}</div>`
}
function cloudAction(key){
 const [,action,id]=key.split(':'),d=assetFind(id)
 if(!cloudReady(d))return
 const request=()=>send(`inv:cloud|${book.version}|${id}`)
 if(action==='query'){
  if(!demo){request();return}
  dialog('cloudConfirm','确认云状态演练',kv('设备',assetName(d))+kv('示例地址',ip(d.host))+
   '<p class="cloudExplanation">演练模拟一次只读查询。真实版需通过 Windows 原生窗口确认自有 Linux 主机，并在查询前后核对 IPv4 下一跳。</p>',
   button('cloud:confirm:'+id,'确认演练一次','globe','primary'))
 }
 if(action==='confirm'&&demo&&modalKind==='cloudConfirm')request()
}
function cloudDemo(parts,emit=cloudMessage){
 const [command,version,id]=parts,d=assetFind(id)
 if(command!=='inv:cloud'||Number(version)!==book.version||!cloudReady(d)||
    !/^192\.0\.2\.[1-9]\d{0,2}$/.test(d.host)||Number(d.host.split('.')[3])>254)return
 emit({kind:'cloudStatus',id,version:Number(version),revision,error:'',result:{
  when:Date.now(),kernel:'6.8.0-52-generic',seconds:361298,load:0.18,
  memoryKiB:4194304,availableKiB:2752512,diskKiB:83886080,diskAvailableKiB:60293120}})
}
function cloudMessage(m){
 const d=assetFind(m.id)
 if(!cloudReady(d)||m.version!==book.version||m.revision!==revision||page!==7||book.pick!==m.id)return
 if(m.error){toast(m.error);return}
 const s=m.result
 if(!s)return
 const capacity=(available,total)=>`${(available/1048576).toFixed(2)} / ${(total/1048576).toFixed(2)} GiB`
 const days=Math.floor(s.seconds/86400),hours=Math.floor(s.seconds/3600)%24
 dialog('cloudStatus',demo?'云主机状态 · 离线演练':'云主机状态',`<div class="cloudStatus">
  ${kv('设备',assetName(d))}${kv('查询时间',date(s.when))}
  ${kv('Linux 内核',esc(s.kernel))}${kv('运行时间',days+' 天 '+hours+' 小时')}
  ${kv('负载 · 1 分钟',s.load.toFixed(2))}${kv('内存可用 / 总量',capacity(s.availableKiB,s.memoryKiB))}
  ${kv('根文件系统可用 / 总量',capacity(s.diskAvailableKiB,s.diskKiB))}
  </div><p class="cloudExplanation">${demo?'显示固定示例，不会连接网络。':'查询前后均匹配 IPv4 保护接口与下一跳。代理出口未经验证。'}</p>`)
}
