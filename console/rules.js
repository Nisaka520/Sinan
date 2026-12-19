'use strict'
// The only native operation here is saving an encrypted draft. Never enumerate or start processes.
const routesByName={DIRECT:'直连',PROXY:'代理',REJECT:'拒绝'}
const exactKeys=(obj,list)=>!!obj&&typeof obj==='object'&&!Array.isArray(obj)&&Object.keys(obj).sort().join(',')===list.split(',').sort().join(',')
const processPattern=/^[a-z0-9][a-z0-9._-]{0,58}\.exe$/i
function validPolicy(draft){
 if(!['DIRECT','PROXY'].includes(draft.fallback))throw Error('默认路径仅支持 DIRECT 或 PROXY。')
 if(!Array.isArray(draft.rules)||draft.rules.length>32)throw Error('最多添加 32 条应用规则。')
 const names=new Set()
 for(const item of draft.rules){
  if(typeof item.name!=='string'||!processPattern.test(item.name)||item.name.trim()!==item.name||item.name.includes('..'))throw Error('请填写英文进程文件名，以 .exe 结尾，不包含路径。')
  if(!Object.hasOwn(routesByName,item.target)||typeof item.enabled!=='boolean')throw Error('规则目标或启用状态无效。')
  const key=item.name.toLowerCase()
  if(names.has(key))throw Error('同一进程只能有一条规则，请编辑已有规则。')
  names.add(key)
 }
 return draft
}
function parsePolicy(text,format){
 if(text.length>16000||!text.trim())throw Error('请输入规则片段，最多 16000 个字符。')
 let rules=[],fallback=''
 if(format===0){
  for(const [i,s] of text.trim().split(/\r?\n/).entries()){
   if(!s.trim()||!i&&s.trim()==='rules:')continue
   if(fallback)throw Error('MATCH 必须是最后一条规则。')
   const a=s.trim().replace(/^-\s+/,'').split(',').map(x=>x.trim())
   if(a.length===2&&a[0]==='MATCH'&&a[1])fallback=a[1]
   else if(a.length===3&&a[0]==='PROCESS-NAME')rules.push({name:a[1],target:a[2],enabled:true})
   else throw Error('第 '+(i+1)+' 行无法转换，仅支持 PROCESS-NAME 与 MATCH。')
  }
  if(!fallback)throw Error('请在末尾添加 MATCH 默认路径。')
 }else{
  let j
  try{j=JSON.parse(text)}catch{throw Error('无法解析 JSON，请核对括号、引号与逗号。')}
  if(!exactKeys(j,'route')||!exactKeys(j.route,'rules,final')||!Array.isArray(j.route.rules))throw Error('仅支持含 rules 和 final 的 route 对象，不接收完整配置。')
  fallback=j.route.final
  for(const item of j.route.rules){
   const reject=item?.action==='reject'
   if(!exactKeys(item,reject?'process_name,action':'process_name,action,outbound')||!reject&&(item.action!=='route'||!['DIRECT','PROXY'].includes(item.outbound)))
    throw Error('只接受按进程名 route 至 DIRECT 或 PROXY，或使用 reject。')
   const names=Array.isArray(item.process_name)?item.process_name:[item.process_name]
   if(!names.length)throw Error('进程名不能为空。')
   for(const name of names)rules.push({name,target:reject?'REJECT':item.outbound,enabled:true})
  }
 }
 return validPolicy({rules,fallback})
}
function showPolicy(draft,format){
 const all=draft.rules.filter(x=>x.enabled)
 if(format===0)return ['rules:',...all.map(x=>'  - PROCESS-NAME,'+x.name+','+x.target),'  - MATCH,'+draft.fallback].join('\n')
 const rules=all.map(x=>x.target==='REJECT'?{process_name:[x.name],action:'reject'}:{process_name:[x.name],action:'route',outbound:x.target})
 return JSON.stringify({route:{rules,final:draft.fallback}},null,2)
}
function routeLookup(draft,name){
 if(!processPattern.test(name)||name.includes('..'))return null
 const index=draft.rules.findIndex(x=>x.enabled&&x.name.toLowerCase()===name.toLowerCase())
 return {index,target:index===-1?draft.fallback:draft.rules[index].target}
}
const ruleUI={
 format:0,trial:'',saved:null,legacy:false,locked:false,
 get model(){return currentProfile().model},set model(m){currentProfile().model=m},
 get past(){return currentProfile().past},set past(m){currentProfile().past=m}
}
function ruleWire(model=ruleUI.model){
 const d=validPolicy(model)
 return [d.fallback,...d.rules.map(r=>[Number(r.enabled),r.name,r.target].join(','))].join('|')
}
function receiveRules(m){
 if(m.versions)journal.versions=m.versions
 if(m.kind==='ruleDraft'){
  loadProfiles(m.saved);ruleUI.legacy=!!m.legacy
 }
 if(m.locked)ruleUI.locked=true
 if(m.saved){
  ruleUI.saved=m.saved
  if(m.kind==='ruleNotice'){
   journal.rollback=null
   ruleUI.legacy=false
   if(m.saved===profilesWire())for(const p of profiles.list){p.base=cloneRules(p.model);p.original=p.name;p.originalMembers=p.members.join(',')}
  }
 }
 if(m.text){note(m.text,m.saved?'通过':'警告');toast(m.text)}
 if(page===10)draw()
}
function ruleCopy(){return cloneRules(ruleUI.model)}
function ruleUpdate(next){
 validPolicy(next)
 ruleUI.past=ruleCopy();ruleUI.model=next
 if(modalKind.startsWith('rule'))close()
 draw()
}
function ruleHeading(){
 const same=!ruleUI.legacy&&ruleUI.saved===profilesWire()
 const save=button('rule:save',same?(demo?'已暂存':'已保存'):(demo?'暂存版本':'保存全部'),'save','',hide||ruleUI.locked||same)
 if(profiles.view)return (profiles.view===4?button('rule:undo','撤销','history','',hide||!ruleUI.past):'')+button('profile:view:0','返回编辑','back')+save
 return button('rule:undo','撤销','history','',hide||!ruleUI.past)+button('rule:import','导入片段','files','',hide)+save+
 button('rule:new','添加规则','plus','primary',hide||ruleUI.model.rules.length>=32)
}
function routeBadge(target){
 return tag(routesByName[target],{DIRECT:'teal',PROXY:'amber',REJECT:'red'}[target])
}
function ruleEditorPage(){
 const {rules,fallback}=ruleUI.model,total=rules.filter(r=>r.enabled).length
 const rows=rules.map((r,i)=>`<div class="processRow ${r.enabled?'':'offRule'}">
 <button class="switch" data-act="rule:toggle:${i}" role="switch" ${hide?'disabled':''} aria-checked="${r.enabled}" aria-label="切换第 ${i+1} 条规则"></button>
 <button class="procName" title="试算该进程" data-act="rule:try:${i}">${hide?'应用 '+(i+1):esc(r.name)}</button>${routeBadge(r.target)}
 ${button('rule:edit:'+i,'','edit','iconOnly',hide,'编辑第 '+(i+1)+' 条规则')}${button('rule:delete:'+i,'','close','iconOnly',hide,'移除第 '+(i+1)+' 条规则')}</div>`).join('')
 return `<div class="routingGrid">
 <div class="opsSide"><section class="panel">
 ${panelHead('应用规则',tag(total+' / '+rules.length+' 启用','teal'),tag('离线草稿'))}
 <div class="ruleRows">${rows||`<div class="startRules">${icon('branch',29)}<b>尚未添加应用规则</b><small>手动录入进程名，或导入规则片段。</small>${button('rule:new','添加第一条规则','plus','',hide)}</div>`}</div>
 <div class="ruleDefault"><label for="ruleFallback">未匹配应用</label><select id="ruleFallback" ${hide?'disabled':''}>${assetOptions([['DIRECT','默认直连'],['PROXY','默认代理']],fallback)}</select></div></section>
 <section class="panel content tryRule">${panelHead('路径试算',tag('本地匹配'))}
 <label for="trialProcess">Windows 进程名</label>
 <input id="trialProcess" maxlength="63" autocomplete="off" placeholder="输入 .exe 文件名" value="${hide?'':esc(ruleUI.trial)}" ${hide?'disabled':''}>
 <div id="ruleHit" aria-live="polite"></div></section></div>
 <section class="panel codePanel">${panelHead('规则预览',seg(['Clash','sing-box'],'rule:format:',ruleUI.format))}
 <pre id="rulePreview" class="codeBox" tabindex="0">${hide?'已隐藏进程与规则内容':esc(showPolicy(ruleUI.model,ruleUI.format))}</pre>
 <div class="codeFoot">${button('rule:select','全选片段','files','',hide)}<small>${ruleUI.format?'JSON':'YAML'}　·　仅含启用项</small></div>
 <p>${hide?'进程名称和规则内容已隐藏。':ruleUI.format?'DIRECT 与 PROXY 为出站标签，需与已有配置对应。':'PROXY 为策略组名，需与已有配置对应。'}片段未包含节点或订阅。</p></section></div>
 <div class="hint">${icon('lock',15)}${demo?'演练草稿仅保留到关闭。':'手动保存后下次自动载入，未保存的修改在退出时丢弃。'}未启动代理内核、读取进程或改动系统流量。${hide?'请先关闭遮罩再编辑或预览。':''}</div>`
}
function renderTrial(){
 const x=routeLookup(ruleUI.model,ruleUI.trial)
 const label=x?routeBadge(x.target)+(x.index<0?'使用未匹配应用的默认路径':'命中第 '+(x.index+1)+' 条规则'):''
 $('ruleHit').innerHTML=hide?'已开启遮罩':label||'填写进程名或点击上方应用进行试算。'
 document.querySelectorAll('.processRow').forEach((row,i)=>row.classList.toggle('matchRule',i===x?.index))
}
function bindEditor(){
 $('ruleFallback').onchange=e=>ruleUpdate({...ruleCopy(),fallback:e.target.value})
 $('trialProcess').oninput=e=>{ruleUI.trial=e.target.value.trim();renderTrial()}
 renderTrial()
}
function ruleEditor(i){
 const r=ruleUI.model.rules[i]
 dialog('ruleEdit',r?'编辑规则':'添加规则',`<div class="ruleFields"><label>进程文件名<input id="procInput" maxlength="63" autocomplete="off" placeholder="例如 browser.exe" value="${esc(r?.name||'')}"></label>
 <label>路径<select id="procRoute">${assetOptions(Object.entries(routesByName),r?.target||'PROXY')}</select></label></div><p>请填写英文文件名，支持数字、点、下划线和短横线。试算按文件名匹配，不区分大小写。</p>`,button('rule:store:'+i,'保存到草稿','save','primary'))
}
function ruleAction(key){
 const [op,n]=key.split(':'),i=Number(n),d=ruleCopy(),r=d.rules[i]
 if(hide&&op!=='format')return toast('请先关闭遮罩再操作')
 try{
  switch(op){
  case 'save':if(!ruleUI.locked)send('draft|'+profilesWire());break
  case 'format':ruleUI.format=i;draw();break
  case 'undo':if(ruleUI.past){ruleUI.model=ruleUI.past;ruleUI.past=null;draw()}break
  case 'new':ruleEditor(-1);break
  case 'edit':ruleEditor(i);break
  case 'try':ruleUI.trial=r.name;$('trialProcess').value=r.name;renderTrial();break
  case 'toggle':r.enabled=!r.enabled;ruleUpdate(d);break
  case 'delete':d.rules.splice(i,1);ruleUpdate(d);toast('已移除，可撤销上一步');break
  case 'store':{
   const next={name:$('procInput').value.trim(),target:$('procRoute').value,enabled:r?r.enabled:true}
   if(r)d.rules[i]=next
   else d.rules.push(next)
   validPolicy(d);ruleUI.trial=next.name;ruleUpdate(d);break
  }
  case 'select':{
   const selection=window.getSelection()
   selection.removeAllRanges();selection.selectAllChildren($('rulePreview'));toast('已全选，按 Ctrl+C 复制');break
  }
  case 'import':
   dialog('ruleImport','导入规则片段',`<p>手动粘贴路由规则，勿填写完整配置、节点或订阅。导入会替换当前草稿，可撤销上一步。</p>
   <select id="ruleType" aria-label="规则格式">${assetOptions([['0','Clash · PROCESS-NAME 与 MATCH'],['1','sing-box · route.rules 与 route.final']],String(ruleUI.format))}</select>
   <textarea class="codeBox" id="ruleRaw" spellcheck="false" maxlength="16000" placeholder="仅支持 DIRECT、PROXY 和 REJECT，默认路径需为 DIRECT 或 PROXY。"></textarea>
   <small id="ruleSummary" role="status">等待输入</small>`,button('rule:apply','替换草稿','check','primary',true))
   $('ruleRaw').oninput=$('ruleType').onchange=()=>{
    const apply=document.querySelector('[data-act="rule:apply"]')
    apply.disabled=true
    try{
     const p=parsePolicy($('ruleRaw').value,+$('ruleType').value)
     $('ruleSummary').textContent='将导入 '+p.rules.length+' 条应用规则，默认'+routesByName[p.fallback]+'。'
     apply.disabled=false
    }catch(e){$('ruleSummary').textContent=e.message}
   }
   break
  case 'apply':{
   const f=+$('ruleType').value,p=parsePolicy($('ruleRaw').value,f)
   ruleUI.format=f;ruleUpdate(p);break
  }
  }
 }catch(e){if($('modal').open)$('feedback').textContent=e.message;else toast(e.message)}
}
