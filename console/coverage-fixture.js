// Only the standalone preview registers these synthetic examples.
window.coverageExample={
 local:risk=>[
  {app:0,via:5,other:0,loop:0,v6:0,unknown:0,v6Other:0,udp4:3,udp6:1},
  {app:1,via:5,other:0,loop:0,v6:risk?1:0,unknown:0,v6Other:risk?1:0,udp4:2,udp6:1},
  {app:2,via:2,other:0,loop:0,v6:0,unknown:0,v6Other:0,udp4:0,udp6:0}
 ],
 history(source){
  const now=Date.now()
  return Array.from({length:24},(_,i)=>{
   const values=source?[i>=6&&i<=8?i-5:i===17?1:0,i===12?1:0,i%4===0?2:i%5===3?1:0]:
    [i===10?2:i===11?1:0,i>11&&i<18?2:0,i%7===1?1:0]
   const at=now-(23-i)*(source?120000:60000)
   const extra=source?Number(i===8):Number(i===12)
   return i===14?{at,values:null,main:null,extra:null,warning:false}:
    {at,values,main:7+i%5,extra,warning:values.some(Boolean)||extra>0}
  })
 }
}
