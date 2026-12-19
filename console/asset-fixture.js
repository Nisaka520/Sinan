'use strict'
// Loaded only in the standalone demonstration. No storage or external requests.
window.assetSample=(()=>{
 let version=1,serial=100,backup=null
 const id=n=>n?String(n).padStart(32,'0'):''
 const row=(n,name,kind,g,parent,tags,note,links=[],bound=false)=>({
  id:id(n),name,kind,group:g?'云端':'家庭网络',parent:id(parent),tags:tags.split(' '),host:'192.0.2.'+n,
  note,links:links.map(id),bound,archived:false,modified:Date.now()
 })
 let devices=[
  row(1,'主路由','router',0,0,'网络核心 出口','客厅弱电箱，家庭网络的默认出口。',[80]),
  row(50,'分流小主机','linux',0,1,'网关 旁路','用于管理分流与本地解析。',[21,81],true),
  row(11,'书房交换机','switch',0,1,'有线 千兆','书房有线设备的上级交换机。'),
  row(57,'设计工作站','windows',0,11,'工作 有线','书房靠窗桌面。'),
  row(21,'家庭存储','nas',0,11,'备份 媒体','本地文件与照片归档。',[50,80]),
  row(80,'云端备份','cloud',1,0,'冷备 云端','离线演练中的异地备份节点。',[1,21],true),
  row(81,'应用服务器','cloud',1,0,'云端 开发','示例应用运行环境。',[50]),
  row(35,'随身平板','mobile',0,1,'无线','家庭无线网络中的移动设备。')
 ]
 window.sampleMerge=()=>{
  if(!backup)return null
  const add=backup.filter(a=>!devices.some(d=>a.id===d.id||!a.archived&&!d.archived&&a.group.toLowerCase()===d.group.toLowerCase()&&a.host===d.host))
  const ids=new Set(add.map(a=>a.id))
  let detached=0
  const rows=add.map(a=>{
   const parent=ids.has(a.parent)?a.parent:'',links=a.links.filter(id=>ids.has(id))
   detached+=(parent===a.parent?0:1)+a.links.length-links.length
   return {...a,parent,links,bound:false}
  })
  return {rows,detached,skipped:backup.length-add.length}
 }
 return (cmd,emit,revision)=>{
  if(cmd==='presence'){
   const examples=new Map([[id(1),'recent'],[id(50),'recent'],[id(11),'cached'],[id(21),'cached']])
   const items=devices.filter(d=>!d.archived&&d.host==='192.0.2.'+Number(d.id)&&examples.has(d.id))
    .map(d=>({id:d.id,status:examples.get(d.id)}))
   return emit({kind:'presence',revision,version,items})
  }
  if(cmd.startsWith('inv:cloud|')&&typeof cloudDemo==='function')return cloudDemo(cmd.split('|'),emit)
  const [op,v,...rest]=cmd.slice(4).split('|'),data=rest.join('|')
  const reply=(message='',selected='')=>emit({kind:'inventory',devices,version,message,selected})
  const fail=text=>emit({kind:'inventoryError',text})
  if(op==='read')return reply()
  if(Number(v)!==version)return fail('设备库已更新，请先刷新。')
  if(op==='backup'){
   backup=devices.map(({bound,...record})=>({...record,tags:[...record.tags],links:[...record.links]}))
   return emit({kind:'fileSaved',text:'已在当前页面暂存设备副本'})
  }
  if(op==='merge'){
   const plan=window.sampleMerge()
   if(!plan?.rows.length||devices.length+plan.rows.length>256)return fail('无可新增的设备或合并后超出容量。')
   devices.push(...plan.rows);version++
   return reply('已导入 '+plan.rows.length+' 台，跳过 '+plan.skipped+' 台',plan.rows[0].id)
  }
  let rows=devices.map(d=>({...d,links:d.links.slice()}))
  const find=id=>rows.find(d=>d.id===id)
  let d=find(data),message=''
  if(op==='put'){
   const a=JSON.parse(data)
   if(!/^192\.0\.2\.[1-9]\d{0,2}$/.test(a.host)||Number(a.host.split('.')[3])>254)return fail('演练仅接受 192.0.2.1 至 192.0.2.254。')
   if(/PRIVATE KEY-----|(?:password|passwd|secret|token|api[_-]?key|密码|私钥)\s*[:=：]|:\/\/|Bearer\s+[\w-]{8,}/i.test([a.name,a.group,a.note,...a.tags].join(' ')))return fail('请勿在设备资料中填写密码、令牌或私钥。')
   d=find(a.id)
   if(!d&&rows.length>=256)return fail('最多保存 256 台设备。')
   message=d?'已更新设备':'已添加设备'
   if(!d){d={archived:false,bound:false};a.id=id(++serial);rows.push(d)}
   Object.assign(d,a,{modified:Date.now()})
   d.tags=d.tags.filter((s,i,arr)=>arr.findIndex(t=>t.toLowerCase()===s.toLowerCase())===i)
   let p=d
   while(p.parent){
    p=find(p.parent)
    if(p===d)return fail('上级设备形成循环，请重新选择。')
   }
  }else if(!d)return fail('设备不存在。')
  else if(op==='identity'){
   d.bound=!d.bound;message=d.bound?'已模拟绑定 SSH 身份':'已模拟解除 SSH 绑定'
  }else if(op==='query'){
   return emit({kind:'deviceStatus',version,id:data,when:Date.now(),kernel:'6.1.0-28-amd64',seconds:1128800,states:['运行中','未找到服务','运行中','未运行']})
  }else if(op==='archive'||op==='restore'){
   if(rows.some(x=>x.parent===d.id))return fail('请先调整下级设备的上级关系。')
   d.archived=op==='archive';d.links=[];d.parent='';message=d.archived?'已归档设备':'已还原设备'
  }else if(op==='purge'&&d.archived&&!d.bound){
   rows=rows.filter(x=>x!==d);message='已永久删除设备'
  }else return fail('暂时无法完成操作。')
  if(!d.archived&&rows.some(x=>!x.archived&&x!==d&&x.host===d.host&&x.group.toLowerCase()===d.group.toLowerCase()))return fail('该分组已存在相同地址。')
  for(const peer of rows){
   peer.links=peer.links.filter(x=>x!==d.id)
   if(d.links.includes(peer.id))peer.links.push(d.id)
   if(peer.links.length>16)return fail('额外连接已达到 16 台。')
  }
  version++;devices=rows;reply(message,d.id)
 }
})()
