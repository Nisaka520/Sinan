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
if(typeof module==='object'&&module.exports)module.exports={lineCoreAssessment,lineDrillPlan,lineDrillStep}
