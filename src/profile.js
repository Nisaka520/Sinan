'use strict'
const profileSchema='RouteDeck/Workspace/1'
function exact(object,fields){
 if(object===null||typeof object!=='object'||Array.isArray(object)||Object.keys(object).sort().join(',')!==fields)
  throw Error('发现多余字段或缺少必要字段，未载入任何内容')
}
function bool(value){
 if(typeof value!=='boolean')throw Error('开关状态必须为布尔值')
 return value
}
// Dependency injection keeps this codec usable in Node tests and a local page.
function workspaceCodec(assets,engine,inventoryCheck,ruleCheck){
 function build(includeNames=false){
  return {
   schema:profileSchema,devices:JSON.parse(assets.export(!includeNames)).devices,
   policy:engine.state(),client:{enabled:engine.enabled,...engine.ruleSet()}
  }
 }
 function parse(text){
  if(typeof text!=='string'||text.length>65536)throw Error('文件仅接受 64 KiB 以内的 JSON')
  let data
  try { data=JSON.parse(text.replace(/^\uFEFF/,'')) }catch{throw Error('方案 JSON 格式不正确')}
  exact(data,'client,devices,policy,schema')
  if(data.schema!==profileSchema)throw Error('方案版本不匹配，请选择 RouteDeck/Workspace/1 文件')
  inventoryCheck(data.devices)
  const {policy,client}=data
  exact(policy,'group,services')
  if(!['AUTO','A','B'].includes(policy.group))throw Error('策略组无效')
  exact(policy.services,'21,22,50')
  Object.values(policy.services).forEach(bool)
  exact(client,'enabled,fallback,rules')
  bool(client.enabled)
  if(!['DIRECT','PROXY','REJECT'].includes(client.fallback))throw Error('默认分流动作不受支持')
  if(!Array.isArray(client.rules)||client.rules.length>32)throw Error('每个方案最多包含 32 条规则')
  const seen=new Set()
  for(const row of client.rules){
   exact(row,'enabled,name,target')
   bool(row.enabled)
   if(typeof row.name!=='string'||typeof row.target!=='string')throw Error('规则格式不正确')
   ruleCheck(row.name,row.target)
   if(seen.has(row.name.toLowerCase()))throw Error('清单内有重复进程名')
   seen.add(row.name.toLowerCase())
  }
  return data
 }
 let previous=null,loaded=null
 function apply(profile){
  const next=parse(JSON.stringify(profile))
  assets.replace(next.devices,50)
  assets.previous=null
  engine.applyRules(next.client)
  engine.enabled=next.client.enabled
  engine.group=next.policy.group
  engine.services=next.policy.services
  engine.previousRules=null
  engine.previous=null
 }
 function canUndo(){
  return previous!==null&&JSON.stringify(build(true))===loaded
 }
 return {
  build,parse,canUndo,
  replace(profile){
   const backup=build(true)
   apply(profile)
   previous=backup
   loaded=JSON.stringify(build(true))
  },
  undo(){
   if(!canUndo())throw Error('当前内容已变更，不能覆盖后续编辑')
   apply(previous)
   previous=loaded=null
  }
 }
}
if(typeof module!=='undefined')module.exports={workspaceCodec}
