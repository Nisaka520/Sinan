// The shipping executable contains neither these simulated timers nor the scenario controls.
window.sampleWatch=(()=>{
 const jobs={local:0,gateway:0},periods={local:0,gateway:0}
 let enabled=false,count=0
 function stop(key){
  clearInterval(jobs[key]);jobs[key]=0;periods[key]=0
 }
 window.resetWatchDemo=()=>{stop('local');stop('gateway')}
 return (cmd,emit,revision)=>{
  const [,key,n]=cmd.split('|')
  const send=(source,stage,finding,sample,when=Date.now())=>emit({kind:'watch',revision,stage,source,interval:periods[source],notify:enabled,finding,sample,when})
  const end=source=>{
   if(jobs[source]||watch[source].finding){stop(source);send(source,'stopped',null,null)}
  }
  const gateway=(stage,when,direct=false)=>{
   const v=++count
   const sample={...window.sampleProxy(direct?'direct':'ok'),kernel:'6.6.32-amd64',seconds:1146300+v*120,states:['运行中','未找到服务','运行中','未运行'],
    cpu:Math.round(26+Math.sin(v*.73)*10+Math.cos(v*3.5)*6+(v%7?0:27)),stats:[1,0,32,4,Math.round(38+Math.sin(v*.41)*4),41+v%3],
    size:12,skipped:0,status:'ok',counts:direct?[10,2,0,0,0,9,8,12,7,2]:[12,0,0,0,0,9,11,12,9,0]}
   send('gateway',stage,direct?{code:'domain',level:'bad',title:'OpenAI 相关域名出现直连'}:{code:'proxy',level:'ok',title:'本次样本均匹配代理'},sample,when)
  }
  if(key==='stop'){end('local');end('gateway');return}
  if(key==='notify'){enabled=n==='1';emit({kind:'watchNotify',enabled});return}
  if(key==='demo'&&jobs.gateway){
   if(n==='break'){stop('gateway');send('gateway','failed',{level:'bad',code:'timeout',title:'联查超时，定时联查已停止。'},null)}
   else gateway('sample',Date.now(),n==='incident')
   return
  }
  if(!['local','gateway'].includes(key))return
  if(n==='0'){end(key);return}
  if(jobs[key])return
  periods[key]=Number(n)
  const readLocal=()=>send('local','sample',{code:'same',level:'ok',title:'样本下一跳与基准一致'},{apps:window.coverageExample.local(false),counts:[6,0,0,0,0],more:0,peer:'different',ipv6:[1,0,0,0,0]})
  if(key==='local'){send(key,'started',null,null);readLocal()}
  else{
   if(!watch.history.length){
    for(let i=22;i>=1;i--)recordHealth({cpu:Math.round(29+Math.sin(i*.83)*10+Math.cos(i*3.5)*6+(i%7?0:29)),stats:[1,0,32,4,Math.round(38+Math.sin(i*.41)*4),41+i%3]},Date.now()-i*Number(n)*1000)
   }
   gateway('started',Date.now())
  }
  jobs[key]=setInterval(key==='local'?readLocal:()=>gateway('sample',Date.now()),Number(n)*1000)
 }
})()
