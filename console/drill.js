'use strict'
// Educational timeline only. Has no transport, adapter, worker or saved profile access.
let drillTimer=null,exerciseState=null
const situations=['切换后连续失联','短暂超时后恢复','保留前复核失败','主窗口意外退出','入口稳定，等待确认']
const drillModes=['loss','transient','final_failure','parent_exit','stable']
const drillReasons={timeout:'确认超时',closed:'主动退出演练',cancelled:'主动撤销',parent_exit:'模拟主进程退出',loss:'连续两次失联',final_failure:'最后一次复核失败',confirmed:'最后一次复核通过'}
const drillHistory=[]
let drillIndex=0
function drill(){
 stopDrill()
 dialog('drill','断网自救演练',`<p class="notice">${icon('shield')}仅模拟保护规则，不连接服务，不改网，不创建真实快照。</p>
 <div class="runHead"><label class="scenario">失联场景 <select id="scenario">${situations.map((x,i)=>`<option value="${i}">${x}</option>`).join('')}</select></label>
 ${button('drillReport','查看报告','log','textBtn',!drillHistory.length)}</div>
 <div class="drillBox"><div class="drillHead"><b id="drillState" role="status">等待开始</b><strong id="seconds">20 秒</strong></div>
 <progress id="bar" max="20000" value="20000" aria-label="确认时间剩余"></progress>
 <div id="drillRows"><p>从切换后完成配置回读的时刻开始。连续两次成功可模拟保留，连续两次失败将提前模拟恢复。</p></div></div>`,
 button('startDrill','开始演练','play','primary')+button('undoDrill','模拟撤销','history','',true)+button('keepDrill','模拟保留','check','',true))
}
function stopDrill(){
 clearInterval(drillTimer);drillTimer=null;exerciseState=null
}
function control(key){return $('modal').querySelector('[data-act="'+key+'"]')}
function beginDrill(){
 if(modalKind!=='drill'||exerciseState)return
 $('scenario').disabled=control('startDrill').disabled=true
 control('drillReport').disabled=true
 control('undoDrill').disabled=false
 $('drillState').textContent='等待入口复核';$('drillRows').innerHTML=''
 exerciseState={mode:+$('scenario').value,t:performance.now(),round:0,ok:0,fail:0,checks:[]}
 drillRow('模拟配置已回读，独立确认期开始。','teal')
 drillTimer=setInterval(tickDrill,100)
 tickDrill()
}
function drillRow(text,col){
 const line=document.createElement('p');line.className=col
 line.textContent='+'+((performance.now()-exerciseState.t)/1000).toFixed(1)+' 秒　'+text
 $('drillRows').prepend(line)
 while($('drillRows').childElementCount>4)$('drillRows').lastChild.remove()
}
function endDrill(code){
 const s=exerciseState
 if(!s)return
 const elapsedMs=Math.floor(performance.now()-s.t)
 if(elapsedMs>=20000&&['closed','cancelled','confirmed','final_failure'].includes(code))code='timeout'
 if(s.mode===3&&elapsedMs>=2200&&elapsedMs<20000)code='parent_exit'
 const keep=code==='confirmed',reason=drillReasons[code]
 drillHistory.unshift({schema:'RouteDeck.Drill/1',source:demo?'demo':'desktop',simulated:true,
  scenario:drillModes[s.mode],elapsedMs,reason:code,outcome:keep?'kept':'restored',checks:s.checks,
  finalCheck:keep?true:code==='final_failure'?false:null})
 drillHistory.length=Math.min(10,drillHistory.length)
 let result=keep?'模拟保留完成':'已模拟恢复原配置'
 drillRow(reason+'，'+result+'。',keep?'teal':'amber')
 $('drillState').textContent=result
 $('seconds').textContent='演练结束';$('bar').value=0
 $('scenario').disabled=control('startDrill').disabled=false
 control('drillReport').disabled=false
 control('undoDrill').disabled=control('keepDrill').disabled=true
 note('断网演练 · '+reason+'，'+result,keep?'通过':'信息')
 stopDrill()
 if(page===5)draw()
}
function tickDrill(){
 let s=exerciseState
 if(!s)return
 const ms=performance.now()-s.t
 if(ms>=20000)return endDrill('timeout')
 $('seconds').textContent=Math.ceil((20000-ms)/1000)+' 秒';$('bar').value=20000-ms
 if(s.mode===3&&ms>=2200)return endDrill('parent_exit')
 if(ms<500+s.round*1500)return
 s.round++
 const passed=s.mode!==0&&(s.mode!==1||s.round!==1)
 s.checks.push({ms:Math.floor(ms),passed})
 if(!passed){
  s.ok=0;s.fail++
  drillRow('入口未通过，第 '+s.fail+' 次失败。','amber')
  if(s.fail===2)return endDrill('loss')
  $('drillState').textContent='等待重试'
 }else{
  s.ok++;s.fail=0
  drillRow('模拟入口可达，连续通过 '+s.ok+' 次。','teal')
  if(s.ok>=2&&s.mode!==3){$('drillState').textContent='可模拟保留';control('keepDrill').disabled=false}
 }
}
function keepDrill(){
 let s=exerciseState
 if(!s||s.ok<2||s.mode===3)return
 endDrill(s.mode===2?'final_failure':'confirmed')
}

function drillWire(r){
 return ['exercise',drillModes.indexOf(r.scenario),r.reason,r.elapsedMs,r.checks.map(c=>c.ms).join(',')].join('|')
}
function openDrillReport(){
 if(exerciseState||!drillHistory.length)return
 dialog('drillReport','自救演练报告',`<div class="recordMenu"><select id="runSelect" aria-label="选择本次会话的演练">${drillHistory.map((r,i)=>`<option value="${i}">${i===0?'最近一次':'前 '+i+' 次'} · ${situations[drillModes.indexOf(r.scenario)]} · ${drillReasons[r.reason]}</option>`).join('')}</select>
 ${button('drillClear','清空记录','history','textBtn')}</div><div id="runBody"></div>
 <p>仅为模拟结果。最近 10 份报告保留到程序退出。导出不含地址、设备名、进程名、凭据或真实时间戳。</p>`,
 button('drill','再演练','play')+button('drillExport','导出 JSON','down','primary'))
 $('runSelect').onchange=showDrillReport
 showDrillReport()
}
function showDrillReport(){
 drillIndex=Number($('runSelect').value)
 const r=drillHistory[drillIndex],kept=r.outcome==='kept'
 const elapsed=n=>(n/1000).toFixed(2)+' 秒'
 const line=(ms,title,label,tone)=>`<div class="checkLine"><time>+${elapsed(ms)}</time><span>${title}</span>${tag(label,tone)}</div>`
 $('runBody').innerHTML=`<div class="runSummary">${tag(kept?'模拟保留':'模拟恢复',kept?'teal':'amber')}<b>${drillReasons[r.reason]}</b><small>${elapsed(r.elapsedMs)} · ${r.checks.length} 次入口检查</small></div>
 <div class="checksList" tabindex="0">${line(0,'配置回读完成，开始 20 秒确认期','开始','teal')}
 ${r.checks.map((c,i)=>line(c.ms,'第 '+(i+1)+' 次模拟入口检查',c.passed?'通过':'未通过',c.passed?'teal':'amber')).join('')}
 ${r.finalCheck===null?'':line(r.elapsedMs,'保留前复核',r.finalCheck?'通过':'未通过',r.finalCheck?'teal':'red')}
 ${line(r.elapsedMs,drillReasons[r.reason],kept?'已模拟保留':'已模拟恢复',kept?'teal':'amber')}</div>
 <details class="drillData"><summary>预览导出字段</summary><pre id="drillJSON" class="codeBox" tabindex="0">${esc(JSON.stringify(r,null,2))}</pre></details>`
}
function exportDrillReport(){
 if(modalKind!=='drillReport'||!drillHistory[drillIndex])return
 const r=drillHistory[drillIndex]
 if(demo)downloadLocal('Drill',JSON.stringify(r,null,2),'json')
 else send(drillWire(r))
}
