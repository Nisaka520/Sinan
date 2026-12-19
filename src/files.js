'use strict'
const workspaceFile=workspaceCodec(inventory,policy,validateInventory,requireRule)
let queuedFile=null
function fileSection(){
 return `<section class="panel"><h2>${icon('storage')}本地方案文件</h2>
 <p>按需保存设备、共享策略与应用规则。仅限示例，未包含网络快照、回退记录或日志。退出不会自动保存。</p>
 <div class="actions">${button('file-export','导出方案')+button('file-load','导入方案','',lockedLab())+button('file-revert',icon('roll')+'撤销导入','',!workspaceFile.canUndo()||lockedLab())}</div></section>`
}
function exportWorkspace(){
 openBox('fileExport','导出本地方案',`<p>文件默认将自定义设备名称替换为编号。进程规则中的示例程序名会原样保存。文件由你本地保管。</p>
 <label class="toggle"><input type="checkbox" id="keepNames">保留自定义设备名称</label>
 <textarea id="profileJSON" readonly spellcheck="false" aria-label="导出内容预览"></textarea>
 <div id="copyResult" role="status"></div><footer>${button('copy-profileJSON',icon('copy')+'复制 JSON')+button('file-save','保存 JSON 文件','primary')}</footer>`)
 refreshFileText()
}
function refreshFileText(){
 $('#profileJSON').value=JSON.stringify(workspaceFile.build($('#keepNames').checked),null,2)
 $('#copyResult').textContent=''
}
function loadWorkspace(){
 openBox('fileImport','导入本地方案',`<p>选择本工具生成的示例方案，或粘贴 JSON 文本。文件只在本地解析。不会执行文件中的内容。</p>
 <input id="pickFile" type="file" accept=".json,application/json" aria-label="选择 JSON 文件">
 <textarea id="importJSON" maxlength="65536" spellcheck="false" aria-label="方案 JSON" placeholder="粘贴 RouteDeck/Workspace/1 文本"></textarea>
 <div id="errorHint" role="alert"></div>
 <footer>${button('cancel','取消')+button('file-preview','检查并预览','primary')}</footer>`)
}
function exportBlob(){
 if(dialogType!=='fileExport')return
 const text=$('#profileJSON').value
 workspaceFile.parse(text)
 const objectURL=URL.createObjectURL(new Blob([text],{type:'application/json;charset=utf-8'}))
 const a=document.createElement('a')
 a.href=objectURL
 a.download='RouteDeck-Workspace.json'
 document.body.appendChild(a)
 a.click();a.remove()
 setTimeout(()=>URL.revokeObjectURL(objectURL),30000)
 $('#copyResult').textContent='已发起本地保存。如未弹出下载，可使用复制 JSON。'
}
function previewWorkspace(){
 if(dialogType!=='fileImport'||lockedLab())return
 queuedFile=workspaceFile.parse($('#importJSON').value)
 const info=(n,c)=>`<tr><th>${n}</th><td>${c[0]}</td><td class="delta">${c[1]}</td></tr>`
 const versions=[workspaceFile.build(true),queuedFile]
 openBox('fileConfirm','替换当前演练方案？',`<p class="scope">本机网卡路径、回退快照和托盘偏好不变。服务状态和应用规则将同步替换。</p>
 <table><thead><tr><th>项目</th><th>当前</th><th>导入后</th></tr></thead><tbody>
 ${info('设备总数',versions.map(v=>v.devices.length))}
 ${info('启用规则',versions.map(v=>v.client.rules.filter(r=>r.enabled).length))}
 ${info('共享策略',versions.map(v=>v.policy.group))}
 ${info('模拟服务',versions.map(v=>Object.values(v.policy.services).filter(Boolean).length+' / 3'))}
 ${info('客户端',versions.map(v=>v.client.enabled?'运行':'停止'))}</tbody></table>
 <p>导入将替换各模块的撤销历史。继续编辑前，可在设置中撤销本次导入。</p>
 <footer>${button('cancel','取消')+button('file-apply','确认替换','primary')}</footer>`,'[data-do="cancel"]')
}
function fileAction(k){
 if(k==='file-export')return exportWorkspace()
 if(k==='file-save')return exportBlob()
 if(lockedLab())return
 if(k==='file-load')return loadWorkspace()
 if(k==='file-preview')return previewWorkspace()
 if(k==='file-apply'&&dialogType==='fileConfirm'){
  workspaceFile.replace(queuedFile)
  queuedFile=null
 }else if(k==='file-revert')workspaceFile.undo()
 else return
 deviceView.search='';deviceView.filter='all';deviceView.zoom=1
 cancelProbe();d.exit='unknown'
 changed(k==='file-apply'?'本地演练方案已载入':'已恢复导入前的方案')
}
document.addEventListener('change',async e=>{
 if(e.target.id==='keepNames')refreshFileText()
 if(e.target.id!=='pickFile')return
 const source=e.target
 const file=source.files[0]
 if(!file)return
 const box=$('#importJSON')
 box.value=''
 try{
  if(file.size>65536||!file.name.toLowerCase().endsWith('.json'))throw Error('请选择 64 KiB 以内的 JSON 文件')
  const data=await file.text()
  if(!source.isConnected||source.files[0]!==file)return
  workspaceFile.parse(data)
  box.value=data
  $('#errorHint').textContent=''
 }catch(err){if(source.isConnected)errorHint(err)}
})
