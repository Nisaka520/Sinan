'use strict'
// Membership belongs to the draft, independent from device credentials and topology.
const deviceToken=d=>d.id+'@'+d.modified
const memberId=token=>token.split('@')[0]
const memberOwner=id=>profiles.list.findIndex(p=>p.members.some(token=>memberId(token)===id))
function membership(token){
 const device=assetFind(memberId(token))
 const status=book.version<0?'设备库未就绪':!device?'设备已移除':device.archived?'设备已归档':
  deviceToken(device)!==token?'资料已变化':''
 return {device,status}
}
function assetPolicyRow(d){
 if(!showPlanning())return ''
 if(hide)return kv('分流方案','已隐藏')
 const i=memberOwner(d.id),p=profiles.list[i],valid=p&&p.members.includes(deviceToken(d))&&!d.archived
 if(d.archived&&!p)return ''
 const text=p?(valid?p.name:'待核对 · '+p.name):'关联方案'
 return kv('分流方案',button('link:edit:'+d.id,esc(text),'branch','textBtn assetPolicy',ruleUI.locked))
}
let pendingLink=null
function openMembers(){
 const current=currentProfile()
 const list=current.members.map((token,i)=>{
  const {device:d,status}=membership(token)
  return `<div class="memberLine"><span>${d?assetName(d):'不可用设备 '+(i+1)}<small>${d?esc(d.group)+'　'+ip(d.host):'原记录未找到'}</small></span>
  ${status?tag(status,'amber'):tag('已关联','teal')}
  ${d?button('link:visit:'+d.id,'查看','right','textBtn'):''}${button('link:edit:'+memberId(token),status?'核对':'调整','edit','textBtn')}</div>`
 }).join('')
 const candidates=book.devices.filter(d=>!d.archived&&memberOwner(d.id)!==profiles.index)
 dialog('ruleMembers','关联设备',kv('当前分流方案',esc(current.name))+`<div class="memberList">${list||'<p>这套方案尚未关联设备。</p>'}</div>
 <label class="memberSelect">选择设备<select id="memberPick" ${!candidates.length?'disabled':''}>${assetOptions(candidates.map(d=>[d.id,d.name+' · '+d.group+' · '+d.host]),'')||'<option>没有可添加的设备</option>'}</select></label>
 <p>每台设备只关联一套方案。只在本机管理草稿，保存前可调整。不会下发规则、连接设备或改变网络。</p>`,
 button('link:assets','设备资产','dns')+button('link:choose','确认关联…','plus','primary',!candidates.length))
}
function editMember(id,requested){
 const d=assetFind(id),old=memberOwner(id)
 if(!d&&old<0)return
 const token=profiles.list[old]?.members.find(t=>memberId(t)===id)
 const status=token?membership(token).status:''
 const available=d&&!d.archived&&book.version>=0
 const options=[['-1','不关联']].concat(available?profiles.list.map((p,i)=>[String(i),p.name]):[])
 const choice=available?(requested??(old<0?profiles.index:old)):-1
 pendingLink={id,version:book.version,old,wire:profilesWire()}
 dialog('ruleLink','设备与分流方案',kv('设备',d?assetName(d):'原设备已移除')+
  (d?kv('分组与地址',esc(d.group)+'　'+ip(d.host)):'')+
  kv('原关联',old<0?'无':esc(profiles.list[old].name))+
  (status?`<div class="warning">${status}。${available?'请核对后重新确认。':'可解除旧关联。'}</div>`:'')+
  `<label class="memberSelect">目标方案<select id="memberChoice">${assetOptions(options,String(choice))}</select></label>
  <p id="memberAdvice"></p><p>确认只修改编辑区。${demo?'点击「暂存版本」保留到本页刷新。':'需在「代理分流」点击「保存全部」才写入本机。'}不会连接或操作设备。</p>`,
  (old<0?'':button('link:show','查看原方案','branch'))+button('link:confirm','更新草稿','check','primary'))
 const update=()=>{
  const next=Number($('memberChoice').value)
  control('link:confirm').disabled=old===next&&(!status||next<0)
  $('memberAdvice').textContent=next<0?(old<0?'此设备尚未关联。':'将解除与原方案的关联。'):
   old>=0&&next!==old?'这会将设备从原方案移到新方案。':status?'重新确认当前设备资料后，关联才能参与风险评估。':'按设备记录关联，改名不会改变方案归属。'
 }
 $('memberChoice').onchange=update;update()
}
function visitProfile(index){
 if(!profiles.list[index])return
 close();profiles.view=0
 if(profiles.index!==index)pickProfile(index)
 go(10)
}
function linkAction(key){
 if(hide||ruleUI.locked)return
 const [action,id]=key.split(':')
 const task=pendingLink
 switch(action){
 case 'list':openMembers();break
 case 'assets':close();assetReset();book.bin=false;go(7);break
 case 'visit':{
  const d=assetFind(id)
  if(!d)return
  close();assetReset();book.pick=id;book.bin=d.archived;go(7);assetReveal();break
 }
 case 'choose':if(modalKind==='ruleMembers'&&$('memberPick').value)editMember($('memberPick').value,profiles.index);break
 case 'edit':editMember(id);break
 case 'show':if(modalKind==='ruleLink'&&task)visitProfile(task.old);break
 case 'confirm':{
  if(modalKind!=='ruleLink'||!task||control('link:confirm').disabled)return
  if(task.version!==book.version||task.wire!==profilesWire())return $('feedback').textContent='数据已更新，请重新核对。'
  const next=Number($('memberChoice').value),d=assetFind(task.id)
  if(next!==-1&&(!profiles.list[next]||!d||d.archived))return
  const count=profiles.list.reduce((n,p)=>n+p.members.length,0)
  if(task.old<0&&next>=0&&count>=256)return $('feedback').textContent='请先清理失效的设备关联。'
  if(task.old>=0){
   const p=profiles.list[task.old]
   p.members=p.members.filter(token=>memberId(token)!==task.id)
  }
  if(next>=0)profiles.list[next].members.push(deviceToken(d))
  visitProfile(next>=0?next:task.old)
  toast(next>=0?'关联已写入草稿，请核对后保存':'已从草稿解除关联，请核对后保存')
  break
 }
 }
}
