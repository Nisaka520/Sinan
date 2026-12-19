'use strict'
const profiles={list:[],index:0,view:0,compare:-1,all:false,batch:'',outputs:['',''],control:'Codex.exe'}
const cloneRules=d=>({rules:d.rules.map(r=>({...r})),fallback:d.fallback})
const currentProfile=()=>profiles.list[profiles.index]
const blankRules=()=>({rules:[],fallback:'DIRECT'})
function newProfile(name,model,members=[]){
 return {name,original:name,model:cloneRules(model),base:cloneRules(model),past:null,members:[...members],originalMembers:members.join(',')}
}
function installProfiles(index,pairs){
 profiles.list=pairs.map(([name,d,members])=>newProfile(name,validPolicy(d),members))
 profiles.index=index;profiles.compare=profiles.list.findIndex((_,i)=>i!==index)
}
installProfiles(0,[['默认方案',blankRules()]])
function parseProfiles(text){
 const [selected,...items]=text.split('\n')
 return [Number(selected),items.map(line=>{
  const [name,wire,refs]=line.split('\t')
  const [fallback,...rules]=wire.split('|')
  return [name,{fallback,rules:rules.map(item=>{
   const [enabled,name,target]=item.split(',')
   return {name,target,enabled:enabled==='1'}
  })},refs?refs.split(','):[]]
 })]
}
function loadProfiles(text){installProfiles(...parseProfiles(text))}
function profilesWire(){
 return [profiles.index,...profiles.list.map(p=>p.name+'\t'+ruleWire(p.model)+(p.members.length?'\t'+p.members.join(','):''))].join('\n')
}
function pickProfile(index,reference=profiles.index){
 profiles.index=index
 profiles.compare=profiles.list[reference]&&reference!==index?reference:-1
 ruleUI.trial=''
 draw(true)
}
function profileBar(){
 const p=currentProfile()
 const options=profiles.list.map((x,i)=>[String(i),hide?'方案 '+(i+1):x.name])
 const changed=p.name!==p.original||ruleWire(p.base)!==ruleWire()||p.originalMembers!==p.members.join(',')
 const title=ruleUI.legacy?'待迁移':changed?'已修改':''
 return `<div class="profileBar"><span class="profileLabel">方案</span>
  <select id="profilePick" aria-label="当前分流方案" ${hide?'disabled':''}>${assetOptions(options,String(profiles.index))}</select>
  ${button('profile:manage','管理','settings','',hide)}
  ${button('archive:list','历史','history','',hide||ruleUI.locked)}
  ${button('link:list',hide?'设备':'设备 '+p.members.length,'dns','memberBtn',hide||ruleUI.locked)}
  ${title?tag(title,'amber'):''}
  <span class="flex"></span>${seg(['规则编辑','差异对比','批量试算','接入检查','策略验证'],'profile:view:',profiles.view)}
 </div>${ruleUI.locked?'<div class="warning">本机方案无法读取。为保留原文件，本次禁止保存。</div>':''}`
}
function manageProfiles(){
 const p=currentProfile(),limit=profiles.list.length>=12
 dialog('ruleManage','管理分流方案',
  `<div class="profileManage">${kv('当前方案',esc(p.name))+kv('方案容量',profiles.list.length+' / 12')}
  <p>每套方案单独保留规则、默认路径和一步撤销记录。重命名保留关联，复制不会带入设备。</p>
  <div class="profileButtons">${button('profile:new','新建空白','plus','',limit)}${button('profile:copy','复制当前','files','',limit)}
  ${button('profile:rename','重命名','edit')}${button('profile:delete','删除当前','','dangerText',profiles.list.length===1)}</div>
  <p>${demo?'演练版本仅在当前页面保留更改。':'更改只在点击「保存全部」并确认后写入本机，包含删除操作。'}</p></div>`)
}
function profileAction(key){
 const [op,what]=key.split(':'),p=currentProfile()
 if(op==='view'){profiles.view=Number(what);draw(true);return}
 if(hide)return toast('请先关闭遮罩')
 switch(op){
 case 'manage':manageProfiles();break
 case 'new':case 'copy':case 'rename':{
  const title={new:'新建空白方案',copy:'复制当前方案',rename:'重命名方案'}[op]
  const value=op==='new'?'':op==='rename'?p.name:p.name.slice(0,21)+' 副本'
  dialog('ruleName',title,`<label class="profileField">方案名称<input id="profileName" maxlength="24" autocomplete="off" value="${esc(value)}"></label>
    <p>可使用中文、英文字母、数字、空格、句点、括号、下划线和短横线。请勿填写账号或凭据。</p>`,button('profile:commit:'+op,'确认','check','primary'))
  $('profileName').select();break
 }
 case 'commit':{
  if(modalKind!=='ruleName')return
  const name=$('profileName').value.trim(),rename=what==='rename'
  if(!/^[a-zA-Z0-9\u4e00-\u9fff _().（）-]{1,24}$/.test(name))return $('feedback').textContent='请填写 1 至 24 个支持的字符。'
  if(profiles.list.some(x=>(!rename||x!==p)&&x.name.toLowerCase()===name.toLowerCase()))return $('feedback').textContent='已有同名方案。'
  if(!rename&&profiles.list.length>=12)return $('feedback').textContent='最多保存 12 套方案。'
  close()
  if(rename){p.name=name;draw();return}
  profiles.list.push(newProfile(name,what==='copy'?p.model:blankRules()))
  profiles.view=0;pickProfile(profiles.list.length-1);break
 }
 case 'delete':if(profiles.list.length>1)dialog('ruleDelete','删除当前方案',kv('即将删除',esc(p.name))+kv('同时解除设备关联',p.members.length+' 条')+
  '<p>该方案和未保存的修改将从本次编辑中移除，其他方案不受影响。此操作无法在编辑器内撤销。</p>',button('profile:remove','确认删除','','dangerText'));break
 case 'remove':
  if(modalKind!=='ruleDelete'||profiles.list.length===1)return
  close();profiles.list.splice(profiles.index,1);pickProfile(Math.min(profiles.index,profiles.list.length-1),-1);break
 case 'showAll':profiles.all=!profiles.all;draw();break
 case 'fill':profiles.batch=unionNames(baseline().model,p.model).join('\n');$('batchNames').value=profiles.batch;renderBatch();break
 case 'clear':profiles.batch='';$('batchNames').value='';renderBatch();break
 case 'format':ruleUI.format=Number(what);draw();break
 }
}
function rulePage(){
 const view=profiles.view
 const hidden=hide&&view!==0
 return profileBar()+(journal.rollback&&!hide?restoreBanner():'')+(hidden?`<section class="panel assetEmpty">${icon('hidden',32)}<h2>分流详情已隐藏</h2><p>关闭标题栏的遮罩后可查看方案和试算结果。</p></section>`:
 [ruleEditorPage,diffPage,batchPage,preflightPage,policyTrialPage][view]())
}
function ruleBind(){
 $('profilePick').onchange=e=>pickProfile(Number(e.target.value))
 if(profiles.view===0){bindEditor();return}
 if(hide)return
 if($('profileBase'))$('profileBase').onchange=e=>{profiles.compare=Number(e.target.value);draw()}
 if(profiles.view===2){
  $('batchNames').oninput=e=>{profiles.batch=e.target.value;renderBatch()}
  renderBatch()
 }
 if(profiles.view===3){
  $('outputNames').oninput=e=>{profiles.outputs[ruleUI.format]=e.target.value;renderPreflight()}
  $('controlName').oninput=e=>{profiles.control=e.target.value;renderPreflight()}
  renderPreflight()
 }
}
function baseline(){
 if(profiles.compare!==-1)return profiles.list[profiles.compare]
 const p=currentProfile()
 return {name:p.original+' · 初始版本',model:p.base}
}
function baselineMenu(){
 const choices=[['-1','当前方案初始版本'],...profiles.list.map((p,i)=>[String(i),p.name]).filter(([i])=>+i!==profiles.index)]
 return `<div class="baselineMenu"><label for="profileBase">对比基准</label>
 <select id="profileBase">${assetOptions(choices,String(profiles.compare))}</select>${icon('arrow',17)}
 <span class="destName">${esc(currentProfile().name)}</span></div>`
}
function unionNames(a,b){
 return [...new Map([...a.rules,...b.rules].map(r=>[r.name.toLowerCase(),r.name])).values()]
}
function compareRules(a,b){
 const rows=unionNames(a,b).map(name=>{
  const find=d=>d.rules.find(r=>r.name.toLowerCase()===name.toLowerCase())
  const left=find(a),right=find(b)
  const from=routeLookup(a,name).target,to=routeLookup(b,name).target
  const state=!left?'新增':!right?'移除':left.enabled!==right.enabled||left.target!==right.target||left.name!==right.name?'修改':'相同'
  return {name,left,right,from,to,state}
 })
 return {rows,fallback:a.fallback!==b.fallback,changes:rows.filter(r=>r.state!=='相同').length,paths:rows.filter(r=>r.from!==r.to).length}
}
function ruleCell(r,target){
 return !r?`<span class="indirect">默认 · ${routesByName[target]}</span>`:r.enabled?routeBadge(target):`<span class="indirect">停用 · ${routesByName[r.target]}</span>`
}
function diffPage(){
 const left=baseline(),right=currentProfile(),{rows,fallback,changes,paths}=compareRules(left.model,right.model)
 const show=rows.filter(x=>profiles.all||x.state!=='相同'||x.from!==x.to)
 const result=show.map(x=>`<div class="diffRow"><b>${esc(x.name)}</b><span>${ruleCell(x.left,x.from)}</span><span>${ruleCell(x.right,x.to)}</span>
 <span>${tag(x.state,{'新增':'teal','移除':'red','修改':'amber'}[x.state])}</span>
 <span class="pathChange">${x.from===x.to?'不变':routesByName[x.from]+icon('arrow',14)+routesByName[x.to]}</span></div>`).join('')
 return `<section class="panel"><div class="reviewTop">${baselineMenu()}${button('profile:showAll',profiles.all?'只看差异':'显示全部','eye','textBtn')}</div>
 <div class="diffSummary"><span><strong>${changes}</strong> 条规则变化</span><span><strong>${paths}</strong> 个应用路径变化</span>
 <span>默认路径　${routeBadge(left.model.fallback)}${icon('arrow',14)}${routeBadge(right.model.fallback)}${fallback?tag('已修改','amber'):''}</span></div>
 <div class="diffRow tableTitle"><span>应用程序</span><span>基准规则</span><span>当前规则</span><span>变化</span><span>试算路径</span></div>
 <div class="reviewRows">${result||'<div class="emptyReview">没有需要显示的应用差异。</div>'}</div></section>
 <div class="hint">${icon('info',16)}只比较进程名、启用状态和路径，不计规则顺序。停用或未列出的应用使用默认路径。</div>`
}
function batchPage(){
 return `<section class="panel"><div class="reviewTop">${baselineMenu()}${button('archive:batch','导出报告','down')}</div>
 <div class="batchLayout"><div class="batchInput">
 <label for="batchNames">进程清单 <small>每行一个，最多 128 行</small></label>
 <textarea id="batchNames" autocomplete="off" spellcheck="false" placeholder="输入 .exe 文件名，或填入两套方案中的应用">${esc(profiles.batch)}</textarea>
 <div>${button('profile:fill','填入方案应用','files')}${button('profile:clear','清空','','textBtn')}</div>
 </div><div id="batchReport"></div></div></section>
 <div class="hint">${icon('lock',16)}试算保留输入顺序，不区分大小写。重复行单独计算。清单仅在本次会话使用。</div>`
}
function renderBatch(){
 const lines=batchLines()
 document.querySelector('[data-act="archive:batch"]').disabled=!lines?.length
 if(!lines){
  $('batchReport').innerHTML='<div class="emptyReview">清单超过 128 个非空行或 10000 个字符，请分批试算。</div>';return
 }
 let changed=0,invalid=0,defaults=0
 const rows=lines.map(({name,line,from,to,rule})=>{
  if(!name){
   invalid++
   return `<div class="batchRow badRow"><b>第 ${line} 行</b><span>文件名无效，请使用单个 .exe 文件名</span></div>`
  }
  if(from!==to)changed++
  if(!rule)defaults++
  return `<div class="batchRow ${from!==to?'different':''}"><b title="${esc(name)}">${esc(name)}</b>
   ${routeBadge(from)}${icon('arrow',14)}${routeBadge(to)}<span>${!rule?'默认路径':'第 '+rule+' 条'}</span></div>`
 }).join('')
 $('batchReport').innerHTML=`<div class="batchSummary">${lines.length} 条输入　·　${changed} 条改道　·　${defaults} 条默认　·　${invalid} 条无效</div>
 <div class="batchRow tableTitle"><span>应用程序</span><span>基准</span><span></span><span>当前</span><span>匹配来源</span></div>
 <div class="reviewRows">${rows||'<div class="emptyReview">填写清单后自动对比两套方案。</div>'}</div>`
}

function preflightPage(){
 return `<div class="checkGrid"><section class="panel content checkInputs">
  ${panelHead('检查条件',tag('仅本机','teal'))}
  <label>目标格式</label>${seg(['Clash','sing-box'],'profile:format:',ruleUI.format)}
  <label for="outputNames">${ruleUI.format?'已配置的出站标签':'已配置的策略组'}</label>
  <input id="outputNames" autocomplete="off" maxlength="180" placeholder="${ruleUI.format?'DIRECT, PROXY':'PROXY'}" value="${esc(profiles.outputs[ruleUI.format])}">
  <p>手动填写已有名称，用逗号分隔。仅核对引用，不读取配置文件。</p>
  <label for="controlName">需保持连接的应用</label><input id="controlName" maxlength="63" autocomplete="off" value="${esc(profiles.control)}">
  <p>初始值为示例进程名。此处按名称试算，不会识别应用的实际连接。</p>
  <div class="labActions">${button('archive:case','隔离校验','shield')}${button('insight:open','智能运维','radar','textBtn')}</div></section>
 <section class="panel" id="preflightReport" aria-live="polite"></section></div>
 <div class="hint">${icon('lock',16)}此处只做静态检查。未调用代理内核、访问端口或验证模型响应。不会应用方案。</div>`
}
function inspectProfile(d,format,declarations,control){
 const active=d.rules.filter(r=>r.enabled),rows=[]
 function add(id,title,status,text){rows.push({id,title,status,text})}
 const required=new Set([d.fallback,...active.map(r=>r.target)].filter(t=>t!=='REJECT'&&(format||t!=='DIRECT')))
 const declared=declarations.split(/[,，\s]+/).filter(Boolean)
 const missing=[...required].filter(x=>!declared.includes(x))
 const result=routeLookup(d,control.trim())
 const protectedDirect=result?.target==='DIRECT'&&isTrialCore(control.trim())
 const pending=snapshot==='pending'
 add('snapshot','恢复快照',pending?'blocked':loading?'unknown':'ok',pending?'有待核对的恢复快照，请先查看离线救援。':loading?'正在检查本机快照。':'没有待处理的恢复快照。')
 add('network','默认路由',loading?'unknown':!state?.active?.length?'blocked':state.active.length===1?'ok':'review',
  loading?'等待读取网卡。':!state?.active?.length?'没有可用的默认路由快照。':'已读取 '+state.active.length+' 条 IPv4 默认路由。')
 add('control','控制应用',!result?'unknown':protectedDirect||result.target==='REJECT'?'blocked':result.target==='PROXY'?'review':'ok',
  !result?'请填写有效的 .exe 进程名。':protectedDirect?'核心应用被分配到直连，请在策略验证中核对代理规则。':result.target==='REJECT'?'试算结果为拒绝，可能导致控制连接中断。':result.target==='PROXY'?'试算走代理。代理失效时可能失联。':'试算走直连，实际可达性仍需验证。')
 add('names','出站引用',!missing.length?'ok':declared.length?'blocked':'unknown',!required.size?'无外部策略组引用。':
  !declared.length?'未声明所需名称 '+[...required].join('、')+'。':missing.length?'缺少 '+missing.join('、')+'，请核对名称与大小写。':'所需名称均在手动填写的清单内。')
 add('fallback','默认路径',d.fallback==='PROXY'?'review':'ok',d.fallback==='PROXY'?'未匹配的应用都将依赖代理。':'未匹配的应用使用直连。')
 let same=false
 try{same=ruleWire(parsePolicy(showPolicy(d,format),format))===ruleWire({rules:active,fallback:d.fallback})}catch{}
 add('parse','规则互转',same?'ok':'blocked',same?active.length+' 条启用规则通过本地往返校验，忽略 '+(d.rules.length-active.length)+' 条停用规则。':'片段重读后有差异，请检查应用规则。')
 add('engine','内核与出口','unknown','未启动内核，出口和控制连接均未实测。')
 return rows
}
function renderPreflight(){
 const rows=inspectProfile(ruleUI.model,ruleUI.format,profiles.outputs[ruleUI.format],profiles.control)
 const blocked=rows.filter(r=>r.status==='blocked').length
 $('preflightReport').innerHTML=panelHead('接入前检查',tag(blocked?blocked+' 项受阻':'仅静态检查',blocked?'red':'amber'))+
  rows.map(r=>`<div class="preflightRow" data-id="${r.id}" data-status="${r.status}"><b>${r.title}</b><span>${esc(r.text)}</span>${badge(r.status)}</div>`).join('')
}
