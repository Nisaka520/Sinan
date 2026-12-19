'use strict'
// Offline model. No host objects, command execution or network I/O.
const NIC = Object.freeze([
 {name:'以太网 2',kind:'静态',ip:'192.0.2.57/24',guid:'{8A4C2B10-9F11-4E2A-9B01-000000008F3A}'},
 {name:'Wi-Fi',kind:'DHCP',ip:'198.51.100.42/24',guid:'{FB9112A0-005A-4F23-B10C-000000000002}'},
 {name:'vEthernet',kind:'WSL · 虚拟网卡',ip:'198.51.100.99/20',guid:'{21A6C032-005A-4F23-B10C-000000000003}'},
 {name:'WireGuard Tunnel',kind:'VPN',ip:'203.0.113.2/32',guid:'{721F1831-005A-4F23-B10C-000000000004}'}
])
const V6='2001:db8:10::57/64', V6GW='fe80::1'
const DIRECT='192.0.2.1', SPLIT='192.0.2.50'
const PLANS={
 direct:{name:'主路由直连',gw:DIRECT,dns:[DIRECT]},
 split:{name:'小主机分流',gw:SPLIT,dns:[SPLIT,DIRECT]}
}
const SCENES={
 split:'正常分流',direct:'正常直连',offline:'断网',partial:'DNS 部分写入',
 timeout:'外部出口超时（未知）',unknown:'小主机未验证',lost:'网卡消失 / 恢复失败',
 multi:'多网卡（DHCP / VPN）',ambiguous:'多默认网关'
}
function configuration(mode,partial=false){
 const p=PLANS[mode]
 return {mode,gw:p.gw,dns:partial ? [SPLIT] : [...p.dns]}
}
function makeSnapshot(c,number){
 return Object.freeze({id:'RD-'+String(number).padStart(4,'0'),interface:NIC[0].name,
  guid:NIC[0].guid,ipv4:NIC[0].ip,mode:c.mode,gw:c.gw,dns:Object.freeze([...c.dns]),
  ipv6:V6,ipv6Gateway:V6GW,managedIPv6:false})
}
function matches(c,snapshot){
 return c.gw===snapshot.gw && c.dns.join()===snapshot.dns.join() && snapshot.guid===NIC[0].guid
}
class Deck {
 constructor(){
  this.serial=0
  this.readonly=false
  this.reset('split')
 }
 reset(scene){
  if(this.locked||this.readonly||!Object.hasOwn(SCENES,scene))return false
  this.scene=scene
  this.nic=scene==='multi'?1:0
  this.config=configuration(scene==='direct'?'direct':'split',scene==='partial')
  this.backup=this.pending=null
  this.phase='idle'
  this.exit=this.measure()
  if(scene==='lost'){
   this.begin('direct')
   this.apply(Date.now())
   this.restore()
   this.fail()
  }
  return true
 }
 get locked(){return !!this.phase && this.phase!=='idle'}
 get reason(){
  if(this.phase==='failed')return '原网卡离线，恢复成功前禁止切换'
  if(this.locked)return '配置已锁定，等待核验或恢复'
  if(this.readonly)return '只读样本，禁止写入'
  if(this.nic)return NIC[this.nic].kind+' · 仅展示，禁用写入'
  if(this.scene==='ambiguous')return '检测到多个默认网关，禁止写入'
  return ''
 }
 get dnsFailed(){return this.config.dns.join()!==PLANS[this.config.mode].dns.join()}
 measure(){
  if(this.nic||this.scene==='ambiguous')return 'unknown'
  if(this.scene==='timeout')return 'timeout'
  if(this.scene==='offline'||this.phase==='failed')return 'offline'
  return 'ok'
 }
 begin(target){
  if(this.reason||!Object.hasOwn(PLANS,target)||this.config.mode===target)return false
  this.pending=makeSnapshot(this.config,++this.serial)
  this.target=target
  this.phase='writing'
  return true
 }
 apply(now){
  if(this.phase!=='writing')return false
  this.config=configuration(this.target)
  // Inject one missing DNS write or one stale DNS entry, independent of gateway readback.
  if(this.scene==='partial')this.config.dns=this.target==='split'?[SPLIT]:[DIRECT,SPLIT]
  this.phase='guard'
  if(['direct','split'].includes(this.scene))this.scene=this.config.mode
  this.deadline=now+20000
  this.exit=this.measure()
  return true
 }
 keep(now){
  if(this.phase!=='guard'||now>=this.deadline)return false
  this.backup=this.pending
  this.pending=null
  this.phase='idle'
  return true
 }
 restore(){
  if(this.phase==='idle'){
   if(this.reason||!this.backup)return false
   this.pending=this.backup
   this.backup=null
  }else if(!['guard','failed'].includes(this.phase))return false
  this.phase='restoring'
  return true
 }
 fail(){
  if(!this.pending)return false
  this.phase='failed'
  this.exit='offline'
  return true
 }
 verifyRestore(){
  if(this.phase!=='restoring')return false
  const s=this.pending
  if(this.nic!==0||s.guid!==NIC[0].guid||s.ipv4!==NIC[0].ip||this.readonly){
   this.fail()
   return false
  }
  this.config={mode:s.mode,gw:s.gw,dns:[...s.dns]}
  if(!matches(this.config,s)){this.fail();return false}
  this.phase='idle'
  this.pending=null
  if(['lost','direct','split'].includes(this.scene))this.scene=this.config.mode
  this.exit=this.measure()
  return true
 }
}
if(typeof module!=='undefined')module.exports={Deck,PLANS,SCENES,makeSnapshot,matches}
