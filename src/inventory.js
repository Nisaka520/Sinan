'use strict'
// No IP, script, URL or credential fields are accepted in an imported inventory.
// Each node has a permanent ID independent of its label and position on the map.
const roles={router:'路由器',host:'Linux 主机',pc:'工作站',mobile:'移动设备',ap:'无线热点',storage:'存储设备',cloud:'云服务器',other:'其他设备'}
const availability={up:'在线',down:'离线',unknown:'未知'}
const fixture=[
 [1,'主路由','router',0],[50,'小主机','host',1],[57,'此电脑','pc',1],
 [6,'无线热点','ap',50],[8,'家庭存储','storage',1],[9,'工作手机','mobile',6],
 [10,'平板','mobile',6,'down'],[11,'客厅终端','other',50],
 [21,'云端 A','cloud',0],[22,'云端 B','cloud',0,'unknown']
]
const keyNodes=new Set([1,50,57,21,22])
const deviceAddr=n=>(n.role==='cloud'?'203.0.113.':'192.0.2.')+n.id
function initialInventory(){
 return fixture.map(([id,name,role,parent,status='up'])=>({id,name,role,parent,status,archived:false}))
}
function checkName(s){
 return typeof s==='string' && /^[\u4e00-\u9fffA-Za-z0-9 _-]{1,16}$/.test(s) && s===s.trim()
}
function validateInventory(data){
 if(!Array.isArray(data)||data.length>48)throw Error('设备总数最多 48 台')
 const ids=new Map(),names=new Set()
 const fields='archived,id,name,parent,role,status'
 for(const n of data){
  if(!n||Object.keys(n).sort().join(',')!==fields||typeof n.archived!=='boolean')throw Error('设备记录字段不符合示例格式')
  if(!Number.isInteger(n.id)||n.id<1||n.id>250||ids.has(n.id))throw Error('设备编号不合法或重复')
  if(!checkName(n.name)||names.has(n.name.toLowerCase()))throw Error('名称须为 1–16 个汉字、字母、数字、空格或短横线，且不能重复')
  if(typeof n.role!=='string'||typeof n.status!=='string'||!Object.hasOwn(roles,n.role)||!Object.hasOwn(availability,n.status)||!Number.isInteger(n.parent))throw Error('设备类型、上级或状态不合法')
  names.add(n.name.toLowerCase());ids.set(n.id,n)
 }
 for(const n of initialInventory().filter(x=>keyNodes.has(x.id))){
  const actual=ids.get(n.id)
  if(!actual||JSON.stringify([actual.role,actual.name,actual.parent,actual.archived])!==JSON.stringify([n.role,n.name,n.parent,false]))throw Error('不能替换核心示例设备的身份或上级')
 }
 for(const n of data){
  const seen=new Set([n.id])
  let here=n
  while(here.parent){
   const parent=ids.get(here.parent)
   if(!parent||parent.archived&&!n.archived)throw Error('上级不存在或已归档，请先恢复上级')
   if(seen.has(parent.id))throw Error('上联关系形成环路，已拒绝保存')
   if(seen.size>=6)throw Error('层级最多 6 层')
   seen.add(parent.id)
   here=parent
  }
 }
 return data
}
function fromJSON(text){
 if(text.length>32000)throw Error('示例清单过长')
 let raw
 try{raw=JSON.parse(text)}catch{throw Error('JSON 无法解析')}
 if(!raw||raw.format!=='RouteDeck/1'||Object.keys(raw).sort().join(',')!=='devices,format')throw Error('仅支持 RouteDeck/1 设备清单')
 return validateInventory(raw.devices)
}
class Inventory{
 constructor(){
  this.devices=initialInventory()
  this.selected=50
  this.previous=null
 }
 get active(){return this.devices.filter(n=>!n.archived)}
 get(id){return this.devices.find(n=>n.id===id)}
 get nextId(){let id=60;while(this.get(id))id++;return id}
 replace(data,select){
  validateInventory(data)
  this.previous={nodes:this.devices,id:this.selected}
  this.devices=data
  this.selected=select
 }
 save(n){
  const all=this.devices.filter(x=>x.id!==n.id)
  this.replace([...all,{...n}].sort((a,b)=>a.id-b.id),n.id)
 }
 undo(){
  if(!this.previous)return false
  this.devices=this.previous.nodes;this.selected=this.previous.id
  this.previous=null;return true
 }
 export(publicNames=false){
  return JSON.stringify({format:'RouteDeck/1',devices:this.devices.map(n=>
   publicNames&&!keyNodes.has(n.id)?{...n,name:'设备-'+n.id}:n)},null,2)
 }
 descendants(id){
  const members=new Set([id])
  for(let i=0;i<6;i++)for(const n of this.active)if(members.has(n.parent))members.add(n.id)
  return this.active.filter(n=>n.id!==id&&members.has(n.id))
 }
 impact(mode){
  return this.descendants(50).concat(mode==='split'?[this.get(57)]:[]).filter(n=>n.status==='up')
 }
}
// Small fixed training set for a character n-gram nearest-neighbor suggestion.
// No network lookup or external inference. Unmatched text always abstains.
const trainingLabels={
 router:'主路由 家用路由器 旁路由 router gateway',
 host:'小主机 迷你主机 linux debian ubuntu mini 主机',
 mobile:'手机 平板 tablet iphone ipad android pixel',
 storage:'家庭存储 网络硬盘 云盘 nas diskstation',
 pc:'电脑 工作站 笔记本 desktop laptop windows macbook',
 cloud:'云主机 云端 云服务器 vps cloud',
 ap:'无线热点 热点 wifi hotspot'
}
function classify(label){
 const name=label.toLowerCase()
 const ranked=[]
 for(const [role,examples] of Object.entries(trainingLabels)){
  for(const term of examples.split(' ')){
   const tokens=Array.from({length:term.length-1},(_,i)=>term.slice(i,i+2))
   const overlap=tokens.filter(g=>name.includes(g)).length
   const score=name.includes(term)?1+term.length/100:overlap/tokens.length
   if(score>=0.75)ranked.push({role,term,score})
  }
 }
 ranked.sort((a,b)=>b.score-a.score)
 if(!ranked.length||ranked.some(n=>n.role!==ranked[0].role&&n.score===ranked[0].score))return null
 return ranked[0]
}
if(typeof module!=='undefined')module.exports={Inventory,fromJSON,validateInventory,deviceAddr,classify}
