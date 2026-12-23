'use strict'
const pref={saved:'0|0|60',locked:false,release:null,latest:null}
function prefsWire(){return [Number(hide),Number(tray),period].join('|')}
function restoreWire(){
 return liveFull()?(pref.locked?'1|1|60':'0|1|60'):pref.saved
}
function preferenceActions(){
 const same=pref.saved===prefsWire()
 return button('pref:undo','还原偏好','back','',restoreWire()===prefsWire())+
  button('pref:save',demo?'暂存偏好':'记住当前设置','save','primary',pref.locked||same)
}
function switchPreferences(){
 if(!canSwitch)return ''
 const option=(key,label,on)=>kv(label,`<button type="button" class="switch" role="switch" data-act="sw:${key}" aria-label="${label}" aria-checked="${on===true}" ${switchBusy||typeof on!=='boolean'?'disabled':''}></button>`)
 return `<section class="panel content switchPrefs">${panelHead(icon('shield',18)+'切换与启动',tag('自动保存','teal'))}
 ${option('compact','默认以小窗口启动',switchData.compactDefault)}
 ${option('keep','常用方案检测通过后自动保留',switchData.autoKeep)}
 ${option('exit','保留后后台测出口 IP 与定位',switchData.autoExit)}
 ${option('startup','登录时静默启动到托盘',switchData.startup)}
 ${option('quiet','仅在异常时提示路径风险',switchData.quietPath)}
 ${liveFull()?option('advanced','显示高级草稿与规划页',switchData.advanced):''}
 ${liveFull()&&switchData.advanced===null?'<p class="amber">导航偏好无法读取，已保留原文件。当前仅显示日常页面。</p>':''}
 <p>${switchData.quietPath===null?'提醒偏好无法读取，已保留原文件。':switchData.quietPath===false?'严格提醒已开启。偏离保护基准时会提示，包括切到另一条常用方案。':'关闭「仅在异常时提示路径风险」可严格对照单条基准。快照待处理和网卡断开始终会提醒。'}</p>
 <p>${switchData.startup===null?'无法读取当前用户的启动项。':'自动保留仍需管理员确认。连续两次检测通过后复核，期间可撤销。'}</p></section>`
}
function latestNotice(){
 const r=pref.latest
 if(!r)return ''
 const message=r.busy?'正在核对 GitHub 正式版…':r.error?esc(r.error):r.newer?
  '发现新版本 '+esc(r.tag)+(r.date?'（发布于 '+esc(r.date)+'）':''):'当前已是最新版本 1.0.0'
 const action=r.newer?button('pref:openLatest','前往 GitHub 发布页','right','textBtn'):''
 return '<div class="latestNotice '+(r.error?'amber':'teal')+'" role="status"><span>'+(demo?'模拟 · ':'')+message+'</span>'+action+'</div>'
}
function settings(){
 const title=(name,symbol,extra='')=>panelHead(icon(symbol,18)+name,extra)
 const changed=pref.saved!==prefsWire()
 const [masked,background,seconds]=pref.saved.split('|')
 const explain=demo?'示例只在当前页面暂存。刷新后重置，不会创建托盘图标。':liveFull()?'关闭到托盘后，左键单击图标打开，右键可完全退出。「还原偏好」恢复默认值，点「记住当前设置」保存。':'更改立即生效。选择「记住当前设置」可在下次打开时沿用。'
 return `${pref.locked?'<div class="warning">启动偏好读取失败，本次默认开启地址遮罩。原文件已保留，无法保存新偏好。</div>':''}
 <div class="prefGrid">${switchPreferences()}
 <section class="panel content">${title('显示与窗口','overview',tag(changed?'本次已更改':demo?'页面暂存':'启动偏好',changed?'amber':'teal'))}
 ${kv('隐藏网络地址',switcher('hide',hide))}
 ${kv('关闭到托盘',switcher('tray',tray))}
 ${kv('流量图时长',seg(['15 秒','30 秒','60 秒'],'period',[15,30,60].indexOf(period)))}
 <p>${explain}</p></section>
 <section class="panel content">${title('本机配置','lock',button('edit','管理方案','edit','',!state||loading))}
 <div class="backupActions">${button('pref:backup','导出加密备份…','lock','',loading||switchBusy)}${button('pref:restore','导入加密备份…','files','',loading||switchBusy)}</div>
 ${kv('旧版网关',button('import',demo?'加载旧版样本':'导入 app.cs…','files','textBtn',!state||loading||!!problem))}
 ${kv('设备与方案',demo?'示例数据 · 页面暂存':'当前 Windows 用户加密')}
 ${kv('运维日志',canSwitch?'切换历史加密 · 其他仅本次会话':'仅本次会话 · 不上传')}
 <p>备份仅限本机当前用户恢复，不含登录凭据和恢复快照。地址遮罩仅影响控制台显示。独立窗口、配置编辑和系统对话框仍可能显示原始信息。</p></section>
 <section class="panel content">${title('版本与更新','shield',button('pref:latest',pref.latest?.busy?'检查中…':'检查新版本','reload','',!!pref.latest?.busy))}
 ${kv('当前版本','<span class="number">1.0.0</span> · '+(demo?'界面演练':'Windows x64'))}
 ${latestNotice()}
 ${kv(canSwitch?'一体化压缩包':'控制台压缩包',button('pref:check',demo?'查看校验演示':'校验本地包','files',''))}
 ${kv('上次核对',pref.release?releaseBadge(pref.release):'本次尚未核对')}
 <p>${pref.latest?.newer?'下载后，请用「校验本地包」核对 SHA-256。':demo?'仅演示版本检查，不联网。':'仅在点击检查时访问 GitHub，不自动下载。'}离线校验无法确认发布者身份。${canSwitch?'请将一体化包完整解压到新目录，保留原目录以便回退。':'安装、升级或回退请用可信包内的 Setup.ps1，详见控制台说明。'}</p></section>
 <section class="panel content">${title('关于司南','info',button('pref:about','关于与许可','right','textBtn'))}
 ${kv('运行组件',demo?'HTML · CSS · JavaScript':'WebView2 · .NET Framework 4.8')}
 ${kv('GitHub 项目','Nisaka520/Sinan')}
 ${kv('键盘操作',button('keys','快捷键','right','textBtn'))}
 <p>${demo?'本页仅使用示例网段和模拟结果。':'收起到托盘时流量曲线暂停，已开启的健康监测继续。'}${canSwitch?'静默启动不会自动切换网络。':'没有开机自启动或后台更新服务。'}</p></section>
 </div>
 <div class="prefFoot">${icon('settings',16)}<span>${pref.locked?'临时安全设置':demo?'页面偏好':'下次启动'}</span>${masked==='1'?'隐藏地址':'显示地址'}　·　${background==='1'?'关闭到托盘':'关闭即退出'}　·　流量图 ${seconds} 秒</div>`
}
function releaseBadge(r){
 if(r.error)return tag('未通过','red')
 return tag(esc(r.version)+' · '+(r.order>0?'版本较新':r.order<0?'版本较旧':'当前版本'),r.order<0?'amber':'teal')
}
function receivePreferences(m){
 if(m.kind==='latest'){
  pref.latest=m
  if(page===6)draw()
  return
 }
 if(m.kind==='settingsError'){toast(m.text);note(m.text,'警告');return}
 if(m.kind==='preferences'){
  pref.locked=m.locked;pref.saved=m.value
  if(m.initial){
   hide=m.value[0]==='1';tray=m.value[2]==='1';period=Number(m.value.slice(4));header()
  }else toast(demo?'偏好已暂存，刷新后重置':'已保存启动偏好')
  draw();return
 }
 if(m.kind==='notices'){
  if(modalKind!=='prefAbout')return
  $('gpl').textContent=m.gpl
  $('license').textContent=m.license
  $('notice').textContent=m.notice
  return
 }
 pref.release=m
 if(page===6)draw()
 if(modalKind!=='prefCheck')return
 $('releaseSummary').innerHTML=m.error?`<div class="warning">${esc(m.error)}</div>`:
  kv('SHA-256',tag(demo?'模拟一致':'与清单一致','teal'))+kv('文件名版本',releaseBadge(m))
}
function prefAction(action){
 switch(action){
 case 'backup':case 'restore':
  if(loading||switchBusy||modalKind)return
  if(demo)toast('离线演示 · 仅模拟'+(action==='backup'?'导出':'导入')+'，未读写本机文件')
  else send(action==='backup'?'configBackup':'configRestore')
  break
 case 'latest':
  if(pref.latest?.busy)return
  if(demo)receivePreferences({kind:'latest',newer:true,tag:'v1.0.1',date:'2026-12-20'})
  else{pref.latest={busy:true};draw();send('checkLatest')}
  break
 case 'openLatest':
  if(pref.latest?.newer){
   if(demo)toast('离线演示 · 不会打开外部网页')
   else send('openLatest')
  }
  break
 case 'save':
  if(!pref.locked&&prefsWire()!==pref.saved)send('prefs|'+prefsWire())
  break
 case 'undo':{
  const value=restoreWire()
  hide=value[0]==='1';period=Number(value.slice(4))
  assetReset();header()
  if(tray!==(value[2]==='1'))send('tray'+value[2])
  draw();break
 }
 case 'about':
  dialog('prefAbout','关于与许可',`<div class="prefBrand">${$('mark').innerHTML.replace(/(id="|url\(#)/g,'$1aboutMark_')}<div><b>司南 Sinan</b><small>1.0.0　/　${demo?'浏览器演练':canSwitch?'Windows x64 切换版':'Windows x64 开发保护版'}</small></div></div>
  <p>个人网络管理中心。${canSwitch?'管理员确认后，由受校验的执行组件修改网关和 DNS。':'这个版本不包含网络写入功能。'}司南采用 GPL-3.0-only，第三方组件保留原许可。源码与版本归档见 GitHub · Nisaka520/Sinan。</p>
  ${demo?'<p>此单文件演练版仅使用本地 HTML、CSS 和 JavaScript。Windows 版附 Microsoft WebView2 SDK 的 LICENSE.txt 与 NOTICE.txt，可在桌面控制台内查看原文。</p>':
  '<details><summary>司南 · GPL-3.0-only</summary><pre tabindex="0" id="gpl"></pre></details><details><summary>WebView2 SDK · LICENSE.txt</summary><pre tabindex="0" id="license"></pre></details><details><summary>第三方声明 · NOTICE.txt</summary><pre tabindex="0" id="notice"></pre></details>'}`)
  if(!demo)send('notices')
  break
 case 'check':
  dialog('prefCheck',demo?'本地校验演示':'校验本地更新包',`<p>${demo?'仅演示校验结果，不会读取文件。':canSwitch?'选择 Sinan-Switch-版本号-x64.zip，请将 SHA256SUMS.txt 放在同一目录。':'选择 Sinan-Console-版本号-x64.zip，也支持旧版 RouteDeck 包。请将 SHA256SUMS.txt 放在同一目录。'}</p>
  <div id="releaseSummary" aria-live="polite"></div>
  <p>校验用于发现文件损坏。版本号取自文件名，清单应从可信渠道取得。即使两者一致，仍无法验证发布者身份。不会解压或安装。</p>`,
  demo?button('pref:bad','模拟不匹配','alert')+button('pref:good','模拟匹配','check','primary'):button('pref:pick','选择 ZIP','files','primary'))
  break
 case 'pick':if(!demo&&modalKind==='prefCheck')send('release');break
 case 'bad':if(demo&&modalKind==='prefCheck')receivePreferences({kind:'archiveResult',error:'模拟校验失败。SHA-256 不匹配，请勿使用此包。'});break
 case 'good':if(demo&&modalKind==='prefCheck')receivePreferences({kind:'archiveResult',version:'1.0.0',order:0});break
 }
}
