'use strict'
const policyPanel={extra:'',filter:0,pending:null}
function currentTrial(){
 return policyTrial(baseline().model,ruleUI.model,policyPanel.extra,demo?'demo':'desktop')
}
function policyTrialPage(){
 const {rows,formats,patch,sample}=currentTrial()
 const core=rows.filter(r=>r.core&&r.miss).length,misses=rows.filter(r=>r.miss).length
 const changed=rows.filter(r=>r.changed).length
 const picked=rows.filter(r=>[true,r.miss,r.changed,!!r.goal][policyPanel.filter])
 const status=core?'草稿中有 '+core+' 个核心应用未选代理':misses?misses+' 项不符合预期':'草稿符合全部预期'
 const counter=(v,label,color)=>`<div class="${color}"><b>${v}</b><small>${label}</small></div>`
 const detail=rows.filter(r=>r.core&&r.to.index<0).length
 const summary=`<section class="panel trialSummary">
  <div class="trialStatus ${core?'red':misses?'amber':'teal'}">${icon(misses?'alert':'shield',23)}
   <div><h2>${status}</h2><p>${detail?'核心应用中有 '+detail+' 个使用默认路径':'三个核心应用均有启用的专用规则'} · 仅试算</p></div></div>
  ${counter(sample.expected.length-misses+' / '+sample.expected.length,'符合预期',misses?'amber':'teal')}
  ${counter(changed,'路径变化','neutral')}
  ${button('policy:plan',patch.changes.length?'预览保护规则':'已设置保护规则','shield','primary',!patch.changes.length||ruleUI.locked)}
 </section>`
 function route(hit){return `<span>${routeBadge(hit.target)}<small>${hit.index<0?'默认':'#'+(hit.index+1)}</small></span>`}
 const table=picked.map(r=>`<div class="trialRow ${r.miss?'miss':''}" data-slot="${r.slot}">
  <span>${r.core?icon('lock',14):''}<b title="${esc(r.name)}">${esc(r.name)}</b></span>
  ${route(r.from)}${route(r.to)}<span>${r.goal?routeBadge(r.goal):'—'}</span>
  <span>${r.miss?tag('不符合','red'):r.goal?tag('符合','teal'):tag('未设预期','muted')}${r.changed?tag('改道','amber'):''}</span></div>`).join('')
 const delta=sample.before.fallback!==sample.after.fallback
 const syntax=formats.map((ok,i)=>tag((i?'sing-box':'Clash')+(ok?' 往返一致':' 往返失败'),ok?'teal':'red')).join('')
 return summary+`<section class="panel trialTable">
  <div class="reviewTop">${baselineMenu()}<span class="flex"></span>${button('policy:expect','设置预期','edit')}${button('policy:sample','导出验证样本','down')}</div>
  <div class="trialOptions">${seg(['全部 '+rows.length,'不符合 '+misses,'改道 '+changed,'已设预期 '+sample.expected.length],'policy:filter:',policyPanel.filter)}
   <span class="flex"></span>默认路径 ${routeBadge(sample.before.fallback)}${icon('arrow',14)}${routeBadge(sample.after.fallback)}${delta?tag('已修改','amber'):''}</div>
  <div class="trialRow tableTitle"><span>应用程序</span><span>基准路径</span><span>当前草稿</span><span>预期</span><span>验证结果</span></div>
  <div class="trialScroll">${table||'<div class="emptyReview">当前筛选下没有应用。</div>'}</div>
  <div class="trialFoot">${syntax}<span class="flex"></span>${button('policy:compare','对照出口快照','paths','textBtn',ruleUI.locked)}${button('profile:view:3','接入检查','right','textBtn')}</div>
 </section>
 <div class="hint">${icon('info',15)}仅比较启用规则和预期清单中的应用。编号对应原草稿。未启动内核或验证小主机出口。</div>`
}
function trialPanelAction(key){
 if(hide||page!==10||profiles.view!==4)return
 const [op,value]=key.split(':')
 switch(op){
 case 'compare':
  if(ruleUI.locked)return
  proxyView.draft=currentProfile();proxyView.tab=3;go(12);break
 case 'filter':
  if(/^[0-3]$/.test(value)){policyPanel.filter=+value;draw()}
  break
 case 'expect':
  dialog('ruleGoals','设置应用预期',`<p>以下三项固定要求走代理，所有方案共用。附加清单仅保留到退出。</p>
   ${trialCore.map(name=>kv(name,routeBadge('PROXY'))).join('')}
   <label class="trialExtra" for="trialExtra">附加应用 · 最多 13 行</label>
   <textarea class="codeBox" id="trialExtra" autocomplete="off" spellcheck="false" placeholder="browser.exe,PROXY&#10;meeting.exe,DIRECT&#10;updater.exe,REJECT">${esc(policyPanel.extra)}</textarea>
   <p>每行填写进程文件名、逗号和目标。清空后仅检查固定项。</p>`,
   button('policy:accept','更新预期','check','primary'))
  $('trialExtra').focus();break
 case 'accept':
  if(modalKind!=='ruleGoals')return
  try{
   const extra=$('trialExtra').value
   trialExpectations(extra)
   policyPanel.extra=extra;policyPanel.filter=0;close();draw()
  }catch(e){$('feedback').textContent=e.message}
  break
 case 'plan':{
  if(ruleUI.locked)return
  const {patch}=currentTrial()
  if(!patch.changes.length)return
  const blocked=patch.shortage>0
  policyPanel.pending={profile:currentProfile(),wire:ruleWire()}
  dialog('ruleProtect','预览代理保护规则',`<p>只更新「${esc(currentProfile().name)}」的内存草稿。保留默认路径、其他应用和设备关联。已有停用项将重新启用。</p>
   ${patch.changes.map(c=>kv(esc(c.name),esc(c.was)+' → 代理 · '+(c.added?'新增':'修改'))).join('')}
   <p class="notice">${icon(blocked?'alert':'lock',16)}${blocked?'还缺 '+patch.shortage+' 个规则位置，请先整理草稿。不会部分写入。':'此操作可撤销一步，不会保存、下发规则或改变网络。'}</p>`,
   button('policy:apply','更新草稿','check','primary',blocked))
  break
 }
 case 'apply':{
  const p=policyPanel.pending
  if(modalKind!=='ruleProtect'||!p||ruleUI.locked)return
  if(currentProfile()!==p.profile||ruleWire()!==p.wire){close();toast('草稿已变化，请重新预览');return}
  const {patch}=currentTrial()
  if(!patch.next||!patch.changes.length)return
  policyPanel.filter=0;ruleUpdate(patch.next);toast('已更新当前草稿，网络未改变');break
 }
 case 'sample':{
  const {sample,wire}=currentTrial()
  policyPanel.pending={wire,text:JSON.stringify(sample,null,2)}
  dialog('ruleTrialSample','匿名策略验证样本',`<p>槽位 1 至 3 固定对应三个核心应用。其余名称替换为编号。两套方案的默认路径、启用规则顺序、目标和预期仍可见。</p>
   <pre class="codeBox" id="trialJSON" tabindex="0">${esc(policyPanel.pending.text)}</pre>
   <p>使用随附的 lab/replay.py 离线复核。导出内容固定为此次预览。</p>`,button('policy:download','保存 JSON','save','primary'))
  break
 }
 case 'download':
  if(modalKind!=='ruleTrialSample'||!policyPanel.pending)return
  if(demo)downloadLocal('PolicyTrial',policyPanel.pending.text,'json')
  else send('trialcase|'+policyPanel.pending.wire)
  break
 }
}
