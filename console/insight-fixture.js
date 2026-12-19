// Isolated cases for the self-contained HTML preview.
window.insightExample=(mode,input)=>{
 const {now}=input
 const at=now-(mode==='expired'?360000:12000)
 const direct=mode==='direct',v6=mode==='ipv6',busy=mode==='pressure'
 const local={at,counts:[12,0,+v6,0,0],more:0,peer:'same',ipv6:[1,+v6,0,0,+v6],apps:window.coverageExample.local(v6)}
 const gateway={at:at-3000,states:['运行中','未找到服务','运行中','未运行'],cpu:busy?96:32,
  stats:[1,0,28,4,busy?91:38,41],size:12,skipped:0,status:'ok',udp:[8,0,0,0],
  counts:direct?[10,2,0,0,0,9,8,12,7,2]:[12,0,0,0,0,9,11,12,9,0]}
 const points=(source,sample)=>[2,1,0].map(n=>coveragePoint(source,sample,sample.at-n*60000))
 return {now,reference:'match',local,gateway,localChecks:input.localChecks.map(c=>({id:c.id,status:'ok'})),
  localHistory:points(0,local),gatewayHistory:points(1,gateway)}
}
