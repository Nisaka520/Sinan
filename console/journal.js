'use strict'
const journal={versions:[],selected:'',wire:null,rollback:null,after:'',exported:null}
function receiveArchive(m){
 if(m.kind==='policyFileError'){
  if($('modal').open)$('feedback').textContent=m.text
  else toast(m.text)
  return
 }
 if(m.kind==='rulePruned'){
  journal.versions=m.versions
  if(modalKind==='rulePrune')close()
  toast('已清除旧版本，保留最近一次保存的方案')
  return
 }
 if(modalKind!=='ruleArchive'||journal.selected!==m.id)return
 journal.wire=m.wire
 const [selected,entries]=parseProfiles(m.wire)
 const existing=profiles.list
 const inBoth=entries.filter(([name])=>existing.some(p=>p.name.toLowerCase()===name.toLowerCase())).length
 const removal=existing.length-inBoth
 const preview=entries.map(([name,model,members],i)=>{
  const found=existing.find(p=>p.name.toLowerCase()===name.toLowerCase())
  const linksChanged=found&&found.members.join(',')!==members.join(',')
  const label=!found?tag('将新增','teal'):ruleWire(found.model)!==ruleWire(model)||name!==found.name||linksChanged?tag('将修改','amber'):tag('相同')
  return `<div class="revProfile"><span>${esc(name)} ${i===selected?icon('check',15):''}${linksChanged?'<small> · 关联变化</small>':''}</span><small>${model.rules.length} 条 · ${members.length} 台设备</small>${label}</div>`
 }).join('')
 const lost=existing.filter(p=>!entries.some(([name])=>name.toLowerCase()===p.name.toLowerCase())).map(p=>
  `<div class="revProfile"><span>${esc(p.name)}</span><small>仅在当前草稿中</small>${tag('将移除','red')}</div>`).join('')
 $('revPreview').innerHTML=`<div class="revTitle"><b>恢复预览</b><small>${entries.length-inBoth} 套新增　${removal} 套移除</small></div>
  <div class="revProfiles">${preview}${lost}</div>
  <p>按名称对比全部方案。勾选标记为保存时选中的方案。恢复只替换编辑内容，保存前可撤销。</p>`
 const same=profilesWire()===m.wire
 $('feedback').textContent=same?'该版本和当前草稿一致。':''
 document.querySelector('[data-act="archive:restore"]').disabled=same
}
function openVersions(){
 const data=journal.versions
 if(!data.length){
  dialog('ruleArchive','方案历史','<div class="emptyReview">尚无历史记录。点击「保存全部」即可创建首个版本。</div>')
  return
 }
 const items=data.map((v,i)=>`<button data-act="archive:pick:${i}" aria-pressed="false">
  <span>${v.when?esc(new Date(v.when).toLocaleString('zh-CN',{month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hour12:false})):'旧版导入'} ${i===0?tag('最新','teal'):''}</span>
  <small>${v.count} 套方案　·　${v.rules} 条规则</small></button>`).join('')
 dialog('ruleArchive','方案历史',`<div class="archiveHead">${tag(demo?'页面暂存':'当前用户加密','teal')}<small>保留最近 ${data.length} / 10 个版本</small>
  ${button('archive:prune','清除旧版本','history','textBtn',data.length<2)}</div>
  <div class="revGrid"><div class="revList">${items}</div><div id="revPreview"></div></div>`,
  button('archive:restore','恢复到草稿','back','primary',true))
 archiveAction('pick:'+(data.length>1&&data[0].id&&ruleUI.saved===profilesWire()?1:0))
}
function restoreBanner(){
 return `<div class="restoreBanner">${icon('history',17)}已恢复到编辑区。${demo?'刷新后将重置。':'保存后才会写入本机。'}${button('archive:undo','撤销恢复','back','textBtn')}</div>`
}
function rollbackDraft(){
 const old=journal.rollback
 if(!old)return
 profiles.list=old.list;profiles.index=old.index;profiles.compare=old.compare;ruleUI.trial=old.trial
 journal.rollback=null;draw(true)
}
function batchLines(){
 const lines=profiles.batch.split(/\r?\n/).map((s,i)=>({name:s.trim(),line:i+1})).filter(x=>x.name)
 if(lines.length>128||profiles.batch.length>10000)return null
 const left=baseline().model,right=currentProfile().model
 return lines.map(({line,name})=>{
  const a=routeLookup(left,name),b=routeLookup(right,name)
  return a&&b?{line,from:a.target,to:b.target,rule:b.index+1,name}:{line,from:null,to:null,rule:null,name:null}
 })
}
function trialExport(rows,named,format){
 const values=rows.map(r=>({...r,name:named?r.name:null}))
 const csv=format==='csv'
 const data={schema:'RouteDeck.Batch/1',source:demo?'demo':'desktop',includesNames:named,rows:values}
 const text=csv?'line,from,to,rule,name\r\n'+values.map(r=>[r.line,r.from,r.to,r.rule,r.name].join(',')+'\r\n').join(''):JSON.stringify(data,null,2)
 const wire='batch|'+format+'|'+Number(named)+'|'+values.map(r=>r.from?[r.line,r.from,r.to,r.rule,r.name].join(','):r.line).join(';')
 return {wire,text,format}
}
function downloadLocal(name,text,format){
 const a=document.createElement('a')
 a.href=URL.createObjectURL(new Blob([format==='csv'?'\uFEFF':'',text],{type:format==='json'?'application/json':'text/csv;charset=utf-8'}))
 a.download='RouteDeck-'+name+'-Demo.'+format
 a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1500);close()
}
function exportBatch(){
 const rows=batchLines()
 if(!rows?.length)return
 const bad=rows.filter(x=>x.from===null).length
 dialog('ruleBatch','导出批量试算报告',`<div class="exportHead"><select id="batchType" aria-label="报告格式"><option value="csv">CSV 表格</option><option value="json">JSON</option></select>
 <label><input type="checkbox" id="batchNamesOpt"> 包含进程名</label><small>${rows.length} 条输入 · ${bad} 条无效</small></div>
 <pre tabindex="0" id="batchPreview" class="codeBox"></pre>
 <p>行号对应原始输入。rule 为当前规则编号，0 表示使用默认路径。无效行仅保留行号。不会导出方案名称、地址或凭据。</p>`,
 button('archive:download','保存报告','down','primary'))
 const update=()=>{
  const named=$('batchNamesOpt').checked
  journal.exported=trialExport(rows,named,$('batchType').value)
  $('batchPreview').textContent=journal.exported.text
  $('feedback').textContent=named?'明文包含有效的进程文件名。':'进程文件名已隐藏。'
 }
 $('batchType').onchange=$('batchNamesOpt').onchange=update
 update()
}
function exportCase(){
 const model=ruleUI.model,targets=model.rules.filter(x=>x.enabled).map(x=>x.target)
 const sample={schema:'RouteDeck.CoreCase/1',fallback:model.fallback,targets}
 journal.exported={format:'json',wire:'case|'+[model.fallback,...targets].join(','),text:JSON.stringify(sample,null,2)}
 dialog('ruleCase','隔离校验样本',`<p>仅保留默认路径和启用规则的目标序列。独立校验工具会生成虚构进程名，不会读取原始进程名或节点配置。</p>
 <pre id="casePreview" class="codeBox" tabindex="0">${esc(journal.exported.text)}</pre>
 <p>此处只导出 JSON。独立工具默认离线检查样本结构。真实内核需要另行准备本地镜像，控制台不会启动它。</p>`,
 button('archive:download','保存样本','down','primary'))
}
function archiveAction(key){
 if(hide)return
 const [action,i]=key.split(':')
 switch(action){
 case 'list':openVersions();break
 case 'pick':{
  const v=journal.versions[Number(i)]
  if(!v||modalKind!=='ruleArchive')return
  journal.selected=v.id;journal.wire=null
  document.querySelectorAll('.revList button').forEach((b,n)=>b.setAttribute('aria-pressed',String(n===Number(i))))
  $('revPreview').textContent='读取中…'
  document.querySelector('[data-act="archive:restore"]').disabled=true
  send('version|'+v.id);break
 }
 case 'restore':
  if(modalKind!=='ruleArchive'||!journal.wire||journal.wire===profilesWire())return
  journal.rollback={list:profiles.list,index:profiles.index,compare:profiles.compare,trial:ruleUI.trial}
  loadProfiles(journal.wire);journal.after=profilesWire();ruleUI.trial='';profiles.view=0
  close();draw(true);break
 case 'undo':
  if(profilesWire()===journal.after)rollbackDraft()
  else dialog('ruleUndoRestore','撤销恢复','<p>恢复后又编辑过方案。撤销会丢弃这些修改，并回到恢复前的草稿。</p>',button('archive:confirmUndo','撤销恢复','','primary'))
  break
 case 'confirmUndo':if(modalKind==='ruleUndoRestore'){close();rollbackDraft()}break
 case 'prune':
  if(modalKind!=='ruleArchive'||journal.versions.length<2)return
  journal.wire=null;journal.selected=''
  dialog('rulePrune','清除旧版本','<p>仅保留最新保存的版本。清除后无法撤销，当前草稿和旧版独立文件不变。</p>',button('archive:confirmPrune','确认清除','','dangerText'));break
 case 'confirmPrune':if(modalKind==='rulePrune')send('prune|'+journal.versions[0].id);break
 case 'batch':exportBatch();break
 case 'case':exportCase();break
 case 'download':{
  if(!['ruleCase','ruleBatch'].includes(modalKind)||!journal.exported)return
  const {format,text,wire}=journal.exported
  if(demo)downloadLocal(modalKind==='ruleCase'?'CoreCase':'Batch',text,format)
  else send(wire)
  break
 }
 }
}
