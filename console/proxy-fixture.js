// Local preview only. All identifiers are specific to one synthetic read.
window.serviceLabels=['PROXY','AUTO','Backup','Media','JP-Node-A','JP-Node-B','JP-Node-C','JP-Node-D','DIRECT','JP-Node-E','JP-Node-F','REJECT','JP-Node-G']
window.sampleProxy=mode=>{
 const group=(id,type,now,...members)=>({id,type,now,members,total:members.length})
 const node=(id,type,alive,delay=null,age=null)=>({id,type,alive,delay,age})
 const proxy={
  totalGroups:4,totalNodes:9,
  groups:[group('g1','selector','n1','n1','n2','n3','g2','n4','n5'),
   group('g2','urltest','n6','n6','n1','n7'),
   group('g3','fallback','g2','g2','n3','n8'),
   group('g4','selector','n9','n9','g3','n5')],
  nodes:[node('n1','hysteria2',true,46,78),node('n2','trojan',true,98,34),node('n3','vless',true,216,541),
   node('n4','wireguard',false),node('n5','direct',true),node('n6','shadowsocks',true,29,33),
   node('n7','tuic',true,356,122),node('n8','reject',true),node('n9','vmess',null)]
 }
 if(mode==='service'){
  proxy.groups[0].now='g2'
  Object.assign(proxy.groups[1],{type:'fallback',now:'n1',members:['n1','n2','n7']})
  proxy.nodes.forEach((node,i)=>node.active=[8,3,0,0,0,0,0,0,0][i])
 }
 const row=(app,proxy,related,direct=0,unknown=0,missing=0)=>({app,proxy,direct,reject:0,unknown,missing,related,relatedProxy:related-direct,relatedDirect:direct})
 const apps=mode==='once'?[row(0,5,5),row(1,4,4,0,1),row(2,1,0,0,0,1)]:
  [row(0,5,5),row(1,mode==='direct'?3:5,4,mode==='direct'?2:0),row(2,2,0)]
 // The same TCPs traverse g2 and g3. Only g4 carries the simulated direct incident.
 const via=(proxy=0,direct=0)=>({proxy,direct,reject:0,unknown:0})
 const incident=mode==='direct'
 const routes=[[via(4),via(1),via(1),via()],[via(),via(3),via(3),incident?via(0,2):via(1)],[via(1),via(),via(),via()]]
 apps.forEach((a,i)=>Object.assign(a,{groupRoutes:routes[i],linked:[5,incident?5:4,1][i]}))
 const bytes=[[3407872,126615552],[5452595,80740352],[730112,11665408]]
 apps.forEach((a,i)=>Object.assign(a,{upload:bytes[i][0],download:bytes[i][1],measured:a.proxy+a.direct}))
 return {proxy,apps,udp:mode==='once'?[7,1,0,2]:[8,0,0,1]}
}
