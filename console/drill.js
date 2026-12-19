'use strict'
// Educational timeline only. Has no transport, adapter, worker or saved profile access.
let drillTimer=null,exerciseState=null
const situations=['切换后连续失联','短暂超时后恢复','保留前复核失败','主窗口意外退出','入口稳定，等待确认']
function drill(){
 stopDrill()
 dialog('drill','断网自救演练',`<p class="notice">${icon('shield')}仅模拟保护规则，不连接服务，不改网，不创建真实快照。</p>
 <label class="scenario">失联场景 <select id="scenario">${situations.map((x,i)=>`<option value="${i}">${x}</option>`).join('')}</select></label>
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
 control('undoDrill').disabled=false
 $('drillState').textContent='等待入口复核';$('drillRows').innerHTML=''
 exerciseState={mode:+$('scenario').value,t:performance.now(),round:0,ok:0,fail:0}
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
function endDrill(reason,keep=false){
 if(!exerciseState)return
 let result=keep?'模拟保留完成':'已模拟恢复原配置'
 drillRow(reason+'，'+result+'。',keep?'teal':'amber')
 $('drillState').textContent=result
 $('seconds').textContent='演练结束';$('bar').value=0
 $('scenario').disabled=control('startDrill').disabled=false
 control('undoDrill').disabled=control('keepDrill').disabled=true
 note('断网演练 · '+reason+'，'+result,keep?'通过':'信息')
 stopDrill()
}
function tickDrill(){
 let s=exerciseState
 if(!s)return
 const ms=performance.now()-s.t
 if(ms>=20000)return endDrill('确认超时')
 $('seconds').textContent=Math.ceil((20000-ms)/1000)+' 秒';$('bar').value=20000-ms
 if(s.mode===3&&ms>=2200)return endDrill('模拟主进程退出')
 if(ms<500+s.round*1500)return
 s.round++
 if(s.mode===0||s.mode===1&&s.round===1){
  s.ok=0;s.fail++
  drillRow('入口未通过，第 '+s.fail+' 次失败。','amber')
  if(s.fail===2)return endDrill('连续两次失联')
  $('drillState').textContent='等待重试'
 }else{
  s.ok++;s.fail=0
  drillRow('模拟入口可达，连续通过 '+s.ok+' 次。','teal')
  if(s.ok>=2){$('drillState').textContent='可模拟保留';control('keepDrill').disabled=false}
 }
}
function keepDrill(){
 let s=exerciseState
 if(!s||s.ok<2)return
 if(performance.now()-s.t>=20000)return endDrill('确认超时')
 if(s.mode===2)return endDrill('最后一次复核失败')
 if(s.mode===3&&performance.now()-s.t>=2200)return endDrill('模拟主进程退出')
 endDrill('最后一次复核通过',true)
}
