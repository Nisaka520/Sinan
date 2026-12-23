'use strict'
window.sampleExits=()=>({domestic:{address:'192.0.2.86',location:'中国 · 上海',isp:'示例宽带',host:'myip4.ipip.net',ms:180},
 international:{address:'192.0.2.122',location:'Japan · Tokyo',isp:'Example Transit',host:'ipwho.is',ms:420}})
window.sampleDeck=(()=>{
 let versions=[],turn=0
 function remember(wire,when){
  if(versions[0]?.wire===wire)return
  versions.unshift({id:String(++turn),when,wire,count:wire.split('\n').length-1,rules:wire.split('|').length-1})
  versions=versions.slice(0,10)
 }
 const metadata=()=>versions.map(({wire,...rest})=>rest)
 let plans=[{gateway:'192.0.2.1',dns:['192.0.2.1']},{gateway:'192.0.2.50',dns:['192.0.2.50','192.0.2.1']}]
 const state={name:'以太网 2',index:8,guid:'8a4c2b10-9f11-4e2a-9b01-000000008f3a',ip:'192.0.2.57',prefix:24,manual:true,hardware:true,active:[{gateway:'192.0.2.50',metric:1}],dns:['192.0.2.50','192.0.2.1'],v6Gateway:['fe80::1'],v6Dns:['2001:db8::1']}
 let revision=0,seed=22,buf=[],count=0,received=983014010,sent=224103763
 const random=()=>((seed=seed*16807%2147483647)/2147483647)
 function measure(){
  let i=count++,time=Date.now()-(59-i)*1000
  const down=1048576*Math.max(.05,2.2+.9*Math.sin(i/4)+.7*Math.cos(i/1.8)+random()*1.5+Math.pow(Math.max(0,Math.sin((i-8)/3)),6)*5.4)
  const up=1048576*(.65+.38*Math.sin(i/3.2)+random()*.65+Math.pow(Math.max(0,Math.sin(i/4)),9)*1.3)
  received+=down;sent+=up;buf.push({time,down,up,received,sent});buf=buf.slice(-60)
 }
 function exercise(p,at,separate){
  let steps=[],prior=state.active[0].gateway,changed=prior!==p.gateway
  if(changed){
   steps.push('添加路由　'+p.gateway)
   if(separate)steps.push('激活路由　'+p.gateway)
   steps.push('移除旧路由　'+prior)
  }
  const gate=steps.length
  if(p.dns.join()!=state.dns.join())p.dns.forEach((d,i)=>steps.push((i?'追加':'设置')+' DNS　'+d))
  let forward=steps.slice(0,at||steps.length),back=[]
  if(changed){
   if(forward.length>=gate){back.push('添加原路由　'+prior);if(separate)back.push('激活路由　'+prior)}
   back.push('移除新路由　'+p.gateway)
  }
  if(forward.length>gate)state.dns.forEach((d,i)=>back.push((i?'追加':'恢复')+' DNS　'+d))
  return {forward,back,count:steps.length}
 }
 const valid=x=>/^(?:0|[1-9]\d{0,2})(?:\.(?:0|[1-9]\d{0,2})){3}$/.test(x)&&x.split('.').every(v=>Number(v)<256)&&x!==state.ip&&/^192\.0\.2\./.test(x)&&!/\.(0|255)$/.test(x)
 let extra=[]
 function simulate(sample,local){
  if(!sample?.apps||!extra.length)return sample
  for(const [i] of extra.entries()){
   const app=i+3,count=[8,5,3,2,2,1,1][i]
   if(local)sample.apps.push({app,via:count,other:0,v6:0,loop:0,unknown:0,udp4:i%3,udp6:0,v6Other:0})
   else{
    sample.size+=count;sample.counts[0]+=count
    sample.apps.push({app,proxy:count,direct:0,reject:0,unknown:0,missing:0,related:0,relatedProxy:0,relatedDirect:0,
     linked:count,groupRoutes:sample.proxy.groups.map((_,index)=>({proxy:index?0:count,direct:0,reject:0,unknown:0})),
     measured:count,download:Math.round(86678432/(i+1)),upload:Math.round(3678043/(i+1))})
   }
  }
  return sample
 }
 return {receive(cmd,deliver){
  const emit=m=>{
   if(extra.length&&['connections','gateway','watch'].includes(m.kind)){
    m.appNames=[...coverageNames,...extra]
    simulate(m.summary||m.result||m.sample,m.kind==='connections'||m.source==='local')
   }
   deliver(m)
  }
  if(cmd==='apps|scan')return emit({kind:'appsScan',rows:['chrome','Code','Telegram','msedge','browser','meeting','music','sync','editor','player','reader','updater'].map((name,i)=>({name,count:[42,24,16,13,10,8,7,6,5,4,3,2][i]}))})
  if(cmd==='apps|read'||cmd.startsWith('apps|save|')){
   const saved=cmd!=='apps|read'
   if(saved){
    const next=cmd.slice(10)?cmd.slice(10).split(','):[]
    if(!validSlots([...coverageNames,...next]))return emit({kind:'appsError',text:'关注列表格式无效。'})
    extra=next
   }
   return emit({kind:'apps',appNames:[...coverageNames,...extra],saved})
  }
  if(cmd==='presence')return window.assetSample(cmd,emit,revision)
  if(cmd.startsWith('watch|'))return window.sampleWatch(cmd,emit,revision)
  if(cmd.startsWith('prefs|'))return emit({kind:'preferences',value:cmd.slice(6),locked:false,initial:false})
  if(cmd==='tray0'||cmd==='tray1')return emit({kind:'tray',enabled:cmd==='tray1'})
  if(cmd.startsWith('draft|')){
   remember(cmd.slice(6),Date.now())
   return emit({kind:'ruleNotice',saved:cmd.slice(6),versions:metadata(),text:'已暂存版本，刷新后重置'})
  }
  if(cmd.startsWith('version|')){
   const r=versions.find(v=>v.id===cmd.slice(8))
   if(r)emit({kind:'ruleVersion',id:r.id,wire:r.wire})
   return
  }
  if(cmd.startsWith('prune|')){
   versions=versions.slice(0,1)
   return emit({kind:'rulePruned',versions:metadata()})
  }
  if(cmd.startsWith('inv:'))return window.assetSample(cmd,emit)
  let [op,...args]=cmd.split('|')
 const config=saved=>emit({kind:'config',revision:++revision,state,plans,saved,snapshot:'last',reference:['match',...plans.map(p=>p.gateway!==state.active[0].gateway?'gateway':p.dns.join()!==state.dns.join()?'dns':'match')]})
  if(op==='ready'){
   ruleUI.model=parsePolicy('rules:\n  - PROCESS-NAME,browser.exe,PROXY\n  - PROCESS-NAME,meeting.exe,DIRECT\n  - PROCESS-NAME,sync.exe,PROXY\n  - PROCESS-NAME,updater.exe,REJECT\n  - MATCH,DIRECT',0)
   ruleUI.trial='browser.exe'
   installProfiles(0,[
    ['日常办公',ruleUI.model],
    ['专注模式',parsePolicy('PROCESS-NAME,browser.exe,DIRECT\nPROCESS-NAME,meeting.exe,DIRECT\nPROCESS-NAME,music.exe,REJECT\nPROCESS-NAME,sync.exe,REJECT\nMATCH,DIRECT',0)],
    ['云端协作',parsePolicy('PROCESS-NAME,meeting.exe,DIRECT\nPROCESS-NAME,sync.exe,PROXY\nMATCH,PROXY',0)]
   ])
   profiles.batch='browser.exe\nmeeting.exe\nsync.exe\nupdater.exe\nmusic.exe\neditor.exe'
   profiles.outputs=['PROXY','DIRECT, PROXY']
   window.assetSample('inv:read',emit)
   const attach=(i,end)=>profiles.list[i].members.push(deviceToken(book.devices.find(d=>d.host==='192.0.2.'+end)))
   attach(0,50);attach(0,57);attach(1,1);attach(2,81)
   remember('0\n日常办公\tDIRECT|1,meeting.exe,DIRECT',Date.now()-7200000)
   remember(profilesWire().split('\n').slice(0,3).join('\n'),Date.now()-3600000)
   remember(profilesWire(),Date.now())
   emit({kind:'ruleDraft',versions:metadata(),saved:profilesWire()})
   config(false)
   for(let i=0;i<60;i++)measure()
   const meter=()=>emit({kind:'meter',samples:[...buf],revision})
   meter();setInterval(()=>{measure();meter()},1000)
  }else if(op==='observe')emit({kind:'connections',revision,summary:{apps:window.coverageExample.local(true),counts:[6,0,1,0,0],more:0,peer:'different',ipv6:[1,0,0,2,1]}})
  else if(op==='refresh')setTimeout(()=>config(false),350)
  else if(op==='gateway')emit({kind:'gateway',revision,result:{...window.sampleProxy('once'),kernel:'6.6.32-amd64',seconds:1146300,states:['运行中','未找到服务','运行中','未运行'],cpu:32,stats:[1,0,28,4,38,41],size:12,skipped:1,status:'ok',counts:[10,0,0,1,1,9,8,11,9,0]}})
  else if(op==='linux')emit({kind:'linux',value:{kernel:'6.1.0-28-amd64',seconds:1128800,states:['运行中','未找到服务','运行中','未运行']}})
  else if(op==='probeChat'||op==='probeApi')setTimeout(()=>emit({kind:'health',revision,result:'模拟可达',ok:true}),420)
  else if(op==='evidence')emit({kind:'evidence',name:'以太网 2',gateway:'192.0.2.1',dns:['192.0.2.1']})
  else if(op==='import')emit({kind:'imported',plans:['192.0.2.1','192.0.2.50'].map(gateway=>({gateway,dns:[gateway]}))})
  else if(op==='trial')emit({kind:'trial',seq:+args[4],...exercise(plans[+args[1]],+args[2],args[3]==='1')})
  else if(op==='save'){
   let next=[1,3].map(i=>({gateway:args[i],dns:args[i+1].split(' ')}))
   if(next.some(p=>!valid(p.gateway)||!p.dns.every(valid)||new Set(p.dns).size!==p.dns.length||p.dns.length>4)||JSON.stringify(next[0])===JSON.stringify(next[1]))
    return emit({kind:'error',text:'请使用不同方案及有效示例网段地址'})
   plans=next;config(true)
  }
 }}
})()
