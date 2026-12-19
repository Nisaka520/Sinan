'use strict'
const assetKinds={router:['路由器','router'],windows:['Windows','pc'],linux:['Linux','linux'],switch:['交换机','port'],nas:['网络存储','dns'],cloud:['云服务器','globe'],mobile:['移动设备','radar'],other:['其他设备','overview']}
const book={version:-1,devices:[],error:'',pick:'',mode:0,bin:false,query:'',group:'',kind:'',tag:'',status:new Map()}
const assetFind=id=>book.devices.find(d=>d.id===id)
const assetName=d=>hide?'设备 '+String(book.devices.indexOf(d)+1).padStart(2,'0'):esc(d.name)
const assetLabel=d=>assetKinds[d.kind][0]
const assetIcon=d=>`<i class="assetIcon ${['router','switch'].includes(d.kind)?'amber':'teal'}">${icon(assetKinds[d.kind][1],19)}</i>`
const assetUnique=values=>Array.from(new Set(values)).sort((a,b)=>a.localeCompare(b,'zh'))
const assetOptions=(pairs,chosen)=>pairs.map(([v,label])=>`<option value="${esc(v)}" ${chosen===v?'selected':''}>${esc(label)}</option>`).join('')
const assetKindsList=()=>Object.entries(assetKinds).map(([k,[v]])=>[k,v])
function assetReset(){
 book.query=book.kind=book.group=book.tag=''
}
function assetHeading(){
 const reload=button('asset:reload','刷新设备库','reload')
 if(page===8)return reload+button('page7','设备资产','dns')
 return button('asset:reload','','reload','iconOnly',false,'刷新设备库')+button('ops:files','设备文件','files','',hide||book.version<0)+button('asset:bin',book.bin?'返回资产':'已归档 · '+book.devices.filter(d=>d.archived).length,book.bin?'back':'history','',book.version<0)+
 button('asset:new','添加设备','plus','primary',hide||book.version<0,hide?'请先关闭地址遮罩':'')
}
function assetPage(){
 if(book.version<0)return `<section class="panel blank">${esc(book.error||'正在打开设备库…')}</section>`
 const credentials=page===8
 const records=book.devices.filter(a=>credentials||a.archived===book.bin)
 const groups=assetUnique(records.map(d=>d.group)),tags=assetUnique(records.flatMap(d=>d.tags))
 if(!groups.includes(book.group))book.group=''
 if(!tags.includes(book.tag))book.tag=''
 const menu=(id,label,items,select)=>`<select aria-label="${label}" id="${id}">${assetOptions([['',label],...items],select)}</select>`
 const pairs=items=>items.map(x=>[x,x])
 return (credentials?`<section class="panel keyIntro">${icon('lock',24)}<div><h2>SSH 登录身份　${tag(book.devices.filter(d=>d.bound).length+' 台已绑定','teal')}</h2>
 <p>${demo?'演练只切换绑定标记，请勿填写真实凭据。':'登录用户、端口和本机密钥路径仅在原生窗口中编辑。保存时不会连接设备。'}</p></div>${tag(demo?'内存演练':'当前用户加密')}</section>`:'')+`
 <div class="assetTools">${!credentials&&!book.bin?seg(['列表','星型','网状','树状'],'asset:mode:',book.mode):''}
 <label class="lookup">${icon('search',16)}<input id="aSearch" type="search" autocomplete="off" aria-label="搜索设备" placeholder="${hide?'按类型或编号搜索':'名称、地址、标签或备注'}" value="${esc(book.query)}"></label>
 ${hide?'':menu('aGroupFilter','全部分组',pairs(groups),book.group)}
 ${menu('aKindFilter','全部类型',assetKindsList(),book.kind)}
 ${hide?'':menu('aTagFilter','全部标签',pairs(tags),book.tag)}
 ${button('asset:reset','重置','','textBtn')}</div>
 <div id="assetResults"></div>
 <div class="hint">${icon('lock',15)}${hide?'已遮罩名称、地址、分组、标签与备注。关闭遮罩后可编辑资料。':credentials?'凭据只关联当前设备。更换地址、类型或分组前需解除绑定。':'连接关系由你登记，未扫描网络。'}　${demo?'示例更改仅在本页保留。':'仅保存在当前 Windows 用户的本机设备库。'}</div>`
}
function assetRender(){
 if(!$('assetResults'))return
 $('aSearch').oninput=e=>{book.query=e.target.value;assetResults()}
 for(const [id,key] of [['aGroupFilter','group'],['aTagFilter','tag'],['aKindFilter','kind']]){
  if($(id))$(id).onchange=e=>{book[key]=e.target.value;assetResults()}
 }
 assetResults()
}
function assetMatches(){
 const words=book.query.toLowerCase().trim().split(/\s+/)
 return book.devices.filter(d=>{
  if(page!==8&&d.archived!==book.bin||book.group&&d.group!==book.group||book.tag&&!d.tags.includes(book.tag)||book.kind&&d.kind!==book.kind)return false
  const hay=[assetLabel(d),hide?assetName(d):[d.host,d.name,d.note,d.group,...d.tags].join(' ')].join(' ').toLowerCase()
  return words.every(s=>hay.includes(s))
 })
}
function assetResults(){
 const root=$('assetResults')
 if(!root)return
 const ds=assetMatches(),credentials=page===8
 const d=ds.find(x=>x.id===book.pick)||ds[0]
 book.pick=d?.id||''
 const filtered=!!(book.group||book.kind||book.query||book.tag)
 const mode=credentials||book.bin?0:book.mode
 if(!d){
  root.innerHTML=`<section class="panel assetEmpty">${icon(filtered?'search':'dns',36)}
   <h2>${filtered?'没有符合条件的设备':!credentials&&book.bin?'暂无归档设备':'设备库为空'}</h2>
   <p>${filtered?'试试更短的关键词或清除筛选条件。':!credentials&&book.bin?'归档后可在这里还原或永久删除。':'手动添加设备，或从「设备拓扑」选择一个地址登记。'}</p>
   ${filtered?button('asset:reset','清除筛选'):credentials?button('page7','前往设备资产','arrow'):book.bin?button('asset:bin','返回资产','back'):button('asset:new','添加第一台设备','plus','primary',hide)}</section>`
  return
 }
 if(!mode){
  root.innerHTML=credentials?assetList(ds,true):`<div class="assetSplit">${assetList(ds,false)}${assetDetail(d)}</div>`
 }else{
  root.innerHTML=`<div class="assetSplit ${mode===3?'':'withGraph'}"><section class="panel">${mode===3?assetTree(ds):assetGraph(ds,d,mode)}</section>${assetDetail(d)}</div>`
 }
}
function assetTitle(d){
 return `${assetIcon(d)}<span class="assetTitle"><b>${assetName(d)}</b><small>${assetLabel(d)}${d.archived?' · 已归档':''}</small></span>`
}
function assetList(ds,credentials){
 const rows=ds.map(d=>{
  const mark=d.bound?tag(icon('lock',12)+'已绑定','teal'):tag('未绑定')
  const fields=`<span class="assetCell">${assetTitle(d)}</span><span class="assetAddr">${ip(d.host)}</span><span>${hide?'•••':esc(d.group)}</span><span>${mark}</span>`
  if(credentials)return `<div class="assetRow">${fields}<span>${button('asset:key:'+d.id,d.bound?'管理身份':'绑定身份','lock','',hide||d.archived&&!d.bound)}</span></div>`
  return `<button class="assetRow" data-act="asset:select:${d.id}" aria-pressed="${d.id===book.pick}">${fields}</button>`
 }).join('')
 return `<section class="panel assetList ${credentials?'identityList':''}"><div class="assetRow colNames"><span>设备　${ds.length}</span><span>地址</span><span>分组</span><span>SSH 身份</span>${credentials?'<span>操作</span>':''}</div>
 <div class="assetScroll">${rows}</div></section>`
}
function assetDetail(d){
 const parent=assetFind(d.parent),children=book.devices.filter(x=>x.parent===d.id),status=book.status.get(d.id)
 const related=a=>button('asset:jump:'+a.id,assetName(a),'','assetLink')
 const count=(a,key)=>a.length?kv(key,`<div class="assetLinks">${a.map(related).join('')}</div>`):''
 const actions=d.archived?button('asset:restore','还原','back')+button('asset:purge','永久删除','','dangerText',d.bound,'解除绑定后可永久删除'):
 button('asset:edit','编辑资料','edit','',hide)+button('asset:archive','归档','files','',children.length>0,children.length?'请先调整下级设备的上级关系':'')
 const query=d.kind==='linux'&&!d.archived?button('asset:query',demo?'示例状态':'只读查询…','linux','textBtn',hide||!state||loading):''
 return `<section class="panel inspector"><div class="assetHero">${assetTitle(d)}${query}</div>
 <div class="assetMeta">${kv('地址',`<span class="number">${ip(d.host)}</span>`)}
 ${kv('分组',hide?'已隐藏':esc(d.group))}
 ${assetPolicyRow(d)}
 ${kv('SSH 身份',button('asset:key:'+d.id,d.bound?'已绑定 · 管理':'绑定身份','lock','textBtn',hide||d.archived&&!d.bound))}
 ${d.archived?'':kv('上级设备',parent?related(parent):'无')+count(children,'下级设备')+count(d.links.map(assetFind),'额外连接')}
 ${hide?'':`<div class="assetTags">${d.tags.map(t=>tag(esc(t))).join('')||'<small>暂无标签</small>'}</div>
 <p class="assetNote">${esc(d.note)||'暂无备注'}</p>`}
 ${status?button('asset:result','最近查询 · '+date(status.when),'clock','textBtn'):''}
 </div><div class="assetEnd">${actions}</div></section>`
}
function assetTree(ds){
 const ids=new Set(ds.map(d=>d.id))
 const branch=d=>{
  const children=ds.filter(x=>x.parent===d.id)
  return `<li><button class="assetBranch" data-act="asset:select:${d.id}" aria-pressed="${book.pick===d.id}">${assetIcon(d)}
   <b>${assetName(d)}</b><span>${assetLabel(d)}</span><small>${ip(d.host)}</small></button>
   ${children.length?'<ul>'+children.map(branch).join('')+'</ul>':''}</li>`
 }
 return `<div class="graphHead"><b>层级关系 · ${ds.length}</b><small>只显示筛选内的上下级</small></div><div class="assetScroll forest"><ul>${ds.filter(d=>!ids.has(d.parent)).map(branch).join('')}</ul></div>`
}

function assetGraph(ds,center,mode){
 const star=mode===1
 const adjacent=(a,b)=>a.parent===b.id||b.parent===a.id||a.links.includes(b.id)
 const nodes=star?[center,...ds.filter(d=>adjacent(d,center))]:ds.slice()
 const n=nodes.length-1,wide=n<=7?454:130+54*n,high=n<=7?294:80+32*n
 if(!star){
  const degree=new Map(ds.map(a=>[a,ds.filter(b=>adjacent(a,b)).length]))
  nodes.sort((a,b)=>degree.get(b)-degree.get(a))
  // Put connected devices close on the rim. Long chords can look like links to the hub.
  if(n>3&&n<=32){
   const score=(a,i,j)=>{
    let cost=0
    for(let k=1;k<=n;k++)if(k!==i&&k!==j&&adjacent(a,nodes[k])){
     const gap=Math.abs(k-i)
     cost+=Math.min(gap,n-gap)**2
    }
    return cost
   }
   for(let pass=0;pass<4;pass++){
    let changed=false
    for(let i=1;i<n;i++)for(let j=i+1;j<=n;j++){
     const a=nodes[i],b=nodes[j]
     if(score(a,i,j)+score(b,j,i)>score(a,j,i)+score(b,i,j)){
      nodes[i]=b;nodes[j]=a;changed=true
     }
    }
    if(!changed)break
   }
  }
 }
 const points=nodes.map((d,i)=>{
  const angle=2*Math.PI*(i-1)/(n||1)-Math.PI/2
  return {d,x:wide/2+(i?Math.cos(angle)*(wide/2-64):0),y:high/2+(i?Math.sin(angle)*(high/2-39):0)}
 })
 let edges='',count=0
 points.forEach((p,i)=>points.slice(i+1).forEach(q=>{
  if(star&&i||!adjacent(p.d,q.d))return
  const peer=p.d.links.includes(q.d.id)
  const lit=p.d===center||q.d===center
  const line=`x1="${p.x}" y1="${p.y}" x2="${q.x}" y2="${q.y}"`
  edges+=`<line ${line} stroke="${peer?'#39b7a4':'#e29b48'}" stroke-width="1.6" vector-effect="non-scaling-stroke" opacity="${lit?1:0.48}" ${peer?'stroke-dasharray="5 5"':''}/>`
  count++
 }))
 const buttons=points.map(({d,x,y})=>`<button class="graphNode" style="left:${x/wide*100}%;top:${y/high*100}%" aria-pressed="${d===center}" data-act="asset:select:${d.id}" title="${assetName(d)}">
  ${assetIcon(d)}<b>${assetName(d)}</b></button>`).join('')
 return `<div class="graphHead"><b>${star?'直接相连':'全网关系'} · ${count} 条</b><small><i></i>上下级　<i></i>额外连接</small></div>
 <div class="assetScroll graphScroll"><div class="assetMap" style="min-width:${wide}px;min-height:${high}px">
 <svg viewBox="0 0 ${wide} ${high}" preserveAspectRatio="none" aria-hidden="true">${edges}</svg>${buttons}</div></div>
 ${star?`<div class="graphFoot"><label for="aCenter">中心设备</label><select id="aCenter">${assetOptions(ds.map(a=>[a.id,hide?assetName(a):a.name+' · '+a.host]),center.id)}</select></div>`:''}`
}
document.addEventListener('change',e=>{
 if(e.target.id==='aCenter')assetAction('asset:select:'+e.target.value)
})
function assetEdit(existing,from){
 if(hide||book.version<0)return
 const d=existing||{id:'',name:'',host:from?.address||'',kind:from?.kind==='dns'?'other':from?.kind||'linux',group:book.group||'默认分组',tags:[],parent:'',links:[],note:''}
 const peers=book.devices.filter(x=>x.id!==d.id&&!x.archived)
 const isChild=x=>d.id&&x.parent===d.id
 const options=peers.filter(p=>!isChild(p)).map(p=>[p.id,p.name+' · '+p.group+' · '+p.host])
 const lock=d.bound?'disabled':''
 const peerChecks=peers.filter(p=>!isChild(p)).map(p=>`<label><input type="checkbox" name="peer" value="${p.id}" ${d.links.includes(p.id)?'checked':''}>${assetName(p)} <small>${esc(p.group)} · ${ip(p.host)}</small></label>`).join('')
 dialog('assetEdit',d.id?'编辑设备':'添加设备',`<div class="assetForm" data-id="${d.id}" data-version="${book.version}">
 <label>设备名称<input id="aName" maxlength="48" autocomplete="off" value="${esc(d.name)}" placeholder="如 书房小主机"></label>
 <label>设备类型<select id="aKind" ${lock}>${assetOptions(assetKindsList(),d.kind)}</select></label>
 ${d.bound?'':'<div id="aSuggest" class="wideField"></div>'}
 <label>管理地址<input id="aHost" ${lock} maxlength="160" value="${esc(d.host)}" autocomplete="off" placeholder="${demo?'示例网段内的 IPv4':'IPv4、IPv6 或主机名'}"></label>
 <label>设备分组<input id="aGroup" ${lock} maxlength="28" value="${esc(d.group)}" list="groupList" autocomplete="off">
 <datalist id="groupList">${assetUnique(peers.map(p=>p.group)).map(v=>`<option value="${esc(v)}"></option>`).join('')}</datalist></label>
 <label>上级设备<select id="aParent">${assetOptions([['','无上级设备'],...options],d.parent)}</select></label>
 <label>标签<input id="aTags" maxlength="168" autocomplete="off" value="${esc(d.tags.join(' '))}" placeholder="最多 8 个，空格分隔"></label>
 ${peerChecks?`<details ${d.links.length?'open':''}><summary>额外连接　<small>双向关联，最多 16 台</small></summary><div>${peerChecks}</div></details>`:''}
 <label class="wideField">备注<textarea id="aNote" maxlength="400" rows="2" placeholder="仅填写用途或位置，请勿填写密码、令牌和私钥">${esc(d.note)}</textarea></label>
 <small class="wideField">${d.bound?'已有 SSH 绑定。请先解除绑定再修改地址、类型或分组。':demo?'演练中仅接受示例网段地址。请勿输入真实资料。':'保存仅更新本机设备库，不探测地址或修改网卡。'}</small></div>`,button('asset:save','保存设备','save','primary'))
 $('aParent').onchange=()=>{
  for(const box of document.querySelectorAll('.assetForm [name=peer]')){
   box.disabled=box.value===$('aParent').value
   if(box.disabled)box.checked=false
  }
 }
 $('aParent').onchange()
 if(!d.bound)bindSuggestion()
}
function assetSave(){
 const form=document.querySelector('.assetForm')
 if(!form||hide)return
 const value=id=>$(id).value.trim()
 const a={id:form.dataset.id,name:value('aName'),kind:value('aKind'),host:value('aHost'),group:value('aGroup'),parent:value('aParent'),
  tags:value('aTags').split(/[\s,，]+/).filter(Boolean),links:Array.from(form.querySelectorAll('[name=peer]:checked'),n=>n.value),note:value('aNote')}
 const feedback=$('feedback')
 if(!a.name||!a.group||!a.host){feedback.textContent='请填写名称、地址与分组。';return}
 if(a.tags.length>8||a.tags.some(t=>t.length>20)||a.links.length>16){feedback.textContent='最多 8 个标签，每个 20 字，额外连接最多 16 台。';return}
 send('inv:put|'+form.dataset.version+'|'+JSON.stringify(a))
}
function assetStatus(d){
 const s=book.status.get(d.id)
 if(!s)return
 const unitNames=['mihomo','sing-box','AdGuardHome','hostapd']
 dialog('assetStatus',demo?'示例状态':'最近一次查询',kv('设备',assetName(d))+kv('查询时间',date(s.when))+kv('内核',esc(s.kernel))+kv('运行时间',Math.floor(s.seconds/3600)+' 小时')+s.states.map((v,i)=>kv(unitNames[i],esc(v))).join(''))
}
function assetAction(k){
 const [,action,arg]=k.split(':'),d=assetFind(book.pick)
 const post=(op,id=d?.id)=>{if(id)send(`inv:${op}|${book.version}|${id}`)}
 switch(action){
 case 'reload':send('inv:read');break
 case 'mode':book.mode=Number(arg);draw();assetReveal();break
 case 'reset':assetReset();draw();break
 case 'select':{
  const scroll=document.querySelector('.assetScroll')
  const pos=[scroll?.scrollLeft||0,scroll?.scrollTop||0]
  book.pick=arg;assetResults()
  document.querySelector('.assetScroll')?.scrollTo(...pos)
  if(book.mode===1)assetReveal()
  document.querySelector('[data-act="asset:select:'+book.pick+'"]')?.focus({preventScroll:true})
  break
 }
 case 'jump':assetReset();book.pick=arg;draw();assetReveal();break
 case 'from':{
  const info=known()[+arg]
  if(!info||hide)return
  close();assetReset();book.bin=false;go(7);assetEdit(null,info);break
 }
 case 'new':assetEdit();break
 case 'edit':if(d&&!d.archived)assetEdit(d);break
 case 'save':assetSave();break
 case 'bin':book.bin=!book.bin;assetReset();draw();break
 case 'archive':if(d)dialog('assetArchive','归档设备',kv('设备',assetName(d))+'<p>归档会移除与其他设备的连接关系，保留资料和凭据绑定。还原时需要重新建立关系。</p>',button('asset:confirmArchive','确认归档','files','primary'));break
 case 'confirmArchive':if(modalKind==='assetArchive')post('archive');break
 case 'restore':post('restore');break
 case 'purge':
  if(d&&!d.bound&&d.archived&&!hide)dialog('assetPurge','永久删除设备',kv('设备',assetName(d))+'<p>设备资料将永久移除，此操作无法撤销。</p>',button('asset:confirmPurge','永久删除','','dangerText'))
  else if(hide)toast('请先关闭地址遮罩')
  break
 case 'confirmPurge':if(modalKind==='assetPurge'){close();post('purge')}break
 case 'key':if(!hide&&assetFind(arg))post('identity',arg);break
 case 'query':if(!hide&&d?.kind==='linux')post('query');break
 case 'result':if(d)assetStatus(d);break
 }
}
function assetMessage(m){
 if(m.kind==='inventoryError'){
  if(m.initial){book.error=m.text;book.version=-1;book.devices=[];book.status.clear();if(page>=7&&page<=10)draw()}
  if(modalKind.startsWith('asset')||modalKind==='report')$('feedback').textContent=m.text
  else toast(m.text)
  return
 }
 if(m.kind==='deviceStatus'){
  if(m.version===book.version&&assetFind(m.id)){book.status.set(m.id,m);assetStatus(assetFind(m.id));assetResults()}
  return
 }
 if(m.version!==book.version)book.status.clear()
 if(m.message&&modalKind.startsWith('asset'))close()
 book.devices=m.devices;book.version=m.version;book.error=''
 if(m.selected)book.pick=m.selected
 if(m.message){
  if(page===7){
   assetReset()
   if(assetFind(m.selected)&&!assetFind(m.selected).archived)book.bin=false
  }
  note(m.message,'通过');toast(m.message)
 }
 if(page>=7&&page<=10){
  draw()
  assetReveal()
 }
}
function assetReveal(){
 const scroller=document.querySelector('.assetScroll'),target=scroller?.querySelector('[aria-pressed="true"]')
 if(!target)return
 const a=scroller.getBoundingClientRect(),b=target.getBoundingClientRect()
 if(a.top>b.top||a.bottom<b.bottom)scroller.scrollTop+=(b.top+b.bottom-a.top-a.bottom)/2
 if(a.left>b.left||a.right<b.right)scroller.scrollLeft+=(b.left+b.right-a.left-a.right)/2
}
