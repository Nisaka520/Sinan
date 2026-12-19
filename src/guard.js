'use strict'
// Browser builds fall back to the monotonic page clock. Desktop guards also
// expire independently of renderer throttling or a closed window.
const independent = !!(window.chrome?.webview && window.routeDeckNative===1)
const guardClock = ()=>Math.floor(performance.now())
const protection = independent?'独立进程 · 仅保护模拟配置':'页面内计时 · 关闭即清空'
function profileCode(profile){
 if(profile.mode==='split')return profile.dns.length===2?'S':'P'
 return profile.dns.length===1?'D':'Q'
}
let bridgePending=null
function sendGuard(command){
 window.chrome.webview.postMessage('guard:'+command+':'+d.pending.id)
}
function armNative(apply){
 const target=configuration(d.target)
 if(d.scene==='partial')target.dns=d.target==='split'?[SPLIT]:[DIRECT,SPLIT]
 bridgePending={id:d.pending.id,apply,reason:'独立进程已结束演练',busy:false}
 const token=bridgePending
 token.expiry=setTimeout(()=>{
  if(bridgePending===token)endNative('error')
 },6000)
 window.chrome.webview.postMessage(['guard','arm',token.id,profileCode(d.pending),profileCode(target)].join(':'))
}
function nativeDecision(keepChoice,reason){
 if(!bridgePending||bridgePending.busy)return
 clearInterval(beat)
 bridgePending.busy=true
 bridgePending.reason=reason
 bridgePending.at=guardClock()
 bridgePending.lost=$('#lose')?.checked
 modal.querySelectorAll('button,input').forEach(el=>el.disabled=true)
 sendGuard(keepChoice&&bridgePending.at<d.deadline?'keep':'undo')
}
function endNative(code){
 const item=bridgePending
 if(!item||d.pending?.id!==item.id)return
 clearTimeout(item.expiry)
 bridgePending=null
 if(code==='kept'&&item.busy)return keep(item.at)
 if(code==='error'){
  record('独立进程未就绪或已断开 · 已取消提交','FAIL')
  if(d.phase==='writing'){
   d.phase='idle';d.pending=null
   dismiss();render();toast('保护进程未就绪，原配置未更改')
   return
  }
 }
 recover(code==='expired'?'确认超时':code==='error'?'保护进程断开':item.reason,item.lost)
}
if(independent)window.chrome.webview.addEventListener('message',event=>{
 if(typeof event.data!=='string')return
 const [prefix,id,state,,deadline]=event.data.split(':')
 if(prefix!=='guard'||!bridgePending||bridgePending.id!==id)return
 if(state==='ready'&&d.phase==='writing'){
  clearTimeout(bridgePending.expiry)
  const remaining=Math.min(20000,Math.max(0,Number(deadline)-Date.now()))
  bridgePending.apply(remaining)
  return
 }
 if(['kept','expired','undo','error'].includes(state))endNative(state)
})
