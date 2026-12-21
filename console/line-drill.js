'use strict'
// Compare both sources against the fixed proxy requirement, never against a predicted exit.
function lineCoreAssessment(targets,sample,linked,stale){
 const rows=targets.map((target,i)=>{
  const app=sample?.apps?.find(a=>a.app===i)
  const readable=app&&['proxy','direct','reject','unknown','missing'].every(k=>Number.isInteger(app[k])&&app[k]>=0)
  const counts=readable&&!stale?app:null
  const gap=stale?'快照已过期':!counts||!(counts.proxy+counts.direct+counts.reject+counts.unknown+counts.missing)?'无样本':
   counts.unknown+counts.missing?'未定 '+(counts.unknown+counts.missing):sample.skipped?'有遗漏':sample.status!=='ok'?'覆盖不完整':''
  const divergence=!!(counts?.direct||counts?.reject)
  return {target,counts,gap,divergence}
 })
 const draftBlocked=rows.length!==3||rows.some(r=>r.target!=='PROXY')
 const observedBlocked=rows.some(r=>r.divergence)
 return {rows,linked,draftBlocked,observedBlocked,uncertain:!linked||rows.some(r=>r.gap)}
}

const lineRouteCount=r=>r.proxy+r.direct+r.reject+r.unknown
function lineGroupUsage(sample,groupId,stale){
 if(stale)return {note:'快照已过期，请重新联查'}
 if(sample?.status==='empty')return {note:'本次没有已选 TCP 连接'}
 const groups=sample?.proxy?.groups
 const index=groups?.findIndex(g=>g.id===groupId)??-1
 const unavailable={note:'本次未取得完整的应用与策略组记录'}
 if(index<0||sample.status!=='ok'||!Array.isArray(sample.apps)||sample.apps.length<3||sample.apps.length>10)return unavailable
 let total=0,unlinked=0
 const rows=[]
 for(let i=0;i<3;i++){
  const a=sample.apps.find(r=>r.app===i)
  if(!a?.groupRoutes||a.groupRoutes.length!==groups.length)return unavailable
  const r=a.groupRoutes[index]
  if(!r||!['proxy','direct','reject','unknown'].every(k=>Number.isInteger(r[k])&&r[k]>=0&&r[k]<=a[k]))return unavailable
  const hits=lineRouteCount(r),size=lineRouteCount(a)+a.missing
  if(!Number.isInteger(a.linked)||a.linked<hits||a.linked>size-a.missing)return unavailable
  total+=hits
  unlinked+=size-a.linked
  rows.push({app:i,hits,size,counts:r})
 }
 return {total,unlinked,skipped:sample.skipped,rows}
}

const lineDuration=20000
function lineDrillPlan(preflight,core){
 const {current,candidate,level}=preflight
 const blocked=level==='blocked'||!current.id||!candidate.id||core.draftBlocked||core.observedBlocked
 return {phase:'preview',original:current.id,selected:current.id,candidate:candidate.id,
  blocked,review:level==='review'||core.uncertain,reason:''}
}
// Only this temporary value changes. No reference to a selector, host, or recovery snapshot.
function lineDrillStep(plan,event,now,monotonic){
 if(plan.phase==='preview'){
  if(event!=='start'||plan.blocked||!Number.isFinite(now)||!Number.isFinite(monotonic))return plan
  return {...plan,phase:'waiting',selected:plan.candidate,start:now,tick:monotonic,remaining:lineDuration}
 }
 if(plan.phase!=='waiting')return plan
 const elapsed=Math.max(now-plan.start,monotonic-plan.tick)
 const reason=!Number.isFinite(elapsed)||now<plan.start||monotonic<plan.tick?'clock':
  elapsed>=lineDuration?'timeout':event
 if(reason==='confirm')return {...plan,phase:'confirmed',reason}
 if(reason==='tick')return {...plan,remaining:Math.min(plan.remaining,lineDuration-elapsed)}
 return {...plan,phase:'reverted',selected:plan.original,reason}
}
if(typeof module==='object'&&module.exports)module.exports={lineGroupUsage,lineCoreAssessment,lineDrillPlan,lineDrillStep}
