"""All guard actions run against an in-memory Linux stand-in. No service manager, config files or SSH."""
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch
sys.dont_write_bytecode=True
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'linux'))
import routedeck_guard as mod

class MemoryHost:
    def __init__(self):
        self.now=100
        self.os_id='one'
        self.saved=None
        self.running=True
        self.timer=True
        self.data=b'original'
        self.meta=[0o600,0]
        self.failures=0
        self.actions=[]
        self.cut=False
        self.elapsed=0
        self.forget=False
    def boot(self):return self.os_id
    def clock(self):return self.now
    def heartbeat(self):pass
    def ready(self):return self.timer
    def load(self):return None if self.saved is None else json.loads(self.saved)
    def save(self,r):
        if not self.forget:self.saved=json.dumps(r)
    def clear(self):self.saved=None
    def read(self,u):return self.data,self.meta
    def candidate(self,u):return b'candidate'
    def write(self,u,data,attrs):
        assert attrs==self.meta
        self.data=data
        self.actions.append(('write',u))
        if self.cut:
            self.cut=False
            raise KeyboardInterrupt('simulated kill')
    def active(self,u):return self.running
    def restart(self,u):
        self.actions.append(('restart',u))
        self.now+=self.elapsed
        if self.failures:
            self.failures-=1
            return False
        return True

class GuardCases(unittest.TestCase):
    def setUp(self):
        self.host=MemoryHost()
        self.g=mod.Guard(self.host)
    def prepare(self,update=True):
        key=self.g.arm('mihomo',update)
        self.g.apply(key)
        return key
    def test_cannot_arm_without_live_timer(self):
        self.host.timer=False
        with self.assertRaises(mod.Refuse):self.g.arm('sing-box')
        self.assertFalse(self.host.actions)
    def test_non_target_and_inactive(self):
        with self.assertRaises(mod.Refuse):self.g.arm('other')
        self.host.running=False
        with self.assertRaises(mod.Refuse):self.g.arm('mihomo')
    def test_snapshot_write_failure(self):
        self.host.forget=True
        with self.assertRaises(mod.Refuse):self.g.arm('mihomo')
        self.assertFalse(self.host.actions)
    def test_expired_without_apply(self):
        key=self.g.arm('mihomo')
        self.host.now+=91
        with self.assertRaises(mod.Refuse):self.g.apply(key)
        self.g.tick()
        self.assertFalse(self.host.actions)
        self.assertIsNone(self.host.saved)
    def test_deadline_disconnect_reopens_journal(self):
        key=self.prepare()
        self.assertEqual(self.host.data,b'candidate')
        self.host.now+=89
        self.assertEqual(mod.Guard(self.host).tick(),'waiting')
        self.host.now+=1
        with self.assertRaises(mod.Refuse):self.g.confirm(key)
        self.assertEqual(mod.Guard(self.host).tick(),'restored')
        self.assertEqual(self.host.data,b'original')
        self.assertEqual(self.g.tick(),'idle')
    def test_confirm_and_stale_id(self):
        key=self.prepare()
        with self.assertRaises(mod.Refuse):self.g.confirm('wrong')
        self.assertEqual(self.g.confirm(key),'kept')
        self.host.now+=600
        self.assertEqual(self.g.tick(),'idle')
        self.assertEqual(self.host.data,b'candidate')
        self.g.arm('sing-box')
        with self.assertRaises(mod.Refuse):self.g.confirm(key)
    def test_reboot(self):
        self.prepare()
        self.host.os_id='two'
        self.host.now=2
        self.assertEqual(self.g.tick(),'restored')
    def test_competing_or_duplicate_change(self):
        key=self.prepare()
        with self.assertRaises(mod.Refuse):self.g.arm('sing-box')
        with self.assertRaises(mod.Refuse):self.g.apply(key)
    def test_partial_write_then_process_death(self):
        self.host.cut=True
        with self.assertRaises(KeyboardInterrupt):self.prepare()
        self.assertEqual(mod.Guard(self.host).tick(),'restored')
        self.assertEqual(self.host.data,b'original')
    def test_busy_service_restart_falls_back(self):
        self.host.failures=1
        with self.assertRaises(mod.Refuse):self.prepare()
        self.assertEqual(self.host.data,b'original')
        self.assertIsNone(self.host.saved)
    def test_timeout_during_apply(self):
        self.host.elapsed=91
        with self.assertRaises(mod.Refuse):self.prepare()
        self.assertEqual(self.host.data,b'original')
    def test_foreign_content_not_overwritten(self):
        key=self.prepare()
        self.host.data=b'external'
        self.host.now+=90
        with self.assertRaises(mod.Refuse):self.g.tick()
        with self.assertRaises(mod.Refuse):self.g.confirm(key)
        self.assertEqual(self.host.data,b'external')
        self.assertTrue(self.host.saved)
    def test_lock_after_bounded_retries(self):
        key=self.prepare()
        self.host.failures=3
        self.host.now+=90
        for _ in range(3):
            with self.assertRaises(mod.Refuse):self.g.tick()
        self.assertEqual(self.g.tick(),'blocked')
        self.assertEqual(self.g.rollback(self.g.get(key)),'restored')
    def test_service_only(self):
        key=self.g.arm('sing-box')
        self.g.apply(key)
        self.g.rollback(self.g.get(key))
        self.assertEqual(self.host.actions,[('restart','sing-box')]*2)
    def test_corruption(self):
        self.prepare()
        r=self.host.load()
        r['original_hash']='0'*64
        self.host.save(r)
        with self.assertRaises(mod.Refuse):self.g.tick()
    def test_unusable_journal_metadata_cannot_trigger_writes_or_expiry(self):
        self.prepare()
        good = self.host.load()
        actions = list(self.host.actions)
        for bad in (dict(attrs=[0o777, 0]), dict(attrs=[0o600, -1]),
                    dict(until=float('nan')), dict(until=float('inf')),
                    dict(attempts=True), dict(boot=''), dict(unexpected=True)):
            with self.subTest(bad=bad):
                self.host.save({**good, **bad})
                with self.assertRaises(mod.Refuse):
                    self.g.tick()
                self.assertEqual(self.host.actions, actions)
                self.assertEqual(self.host.data, b'candidate')
    def test_timer_stale_after_arm(self):
        key=self.g.arm('mihomo')
        self.host.timer=False
        with self.assertRaises(mod.Refuse):self.g.apply(key)
        self.assertFalse(self.host.actions)
    def test_confirmation_needs_active_service(self):
        key=self.prepare()
        self.host.running=False
        with self.assertRaises(mod.Refuse):self.g.confirm(key)
        self.assertTrue(self.host.saved)
    def test_systemd_descriptor(self):
        folder=Path(mod.__file__).parent
        unit=(folder/'routedeck-rollback.service').read_text()
        timer=(folder/'routedeck-rollback.timer').read_text()
        self.assertIn('ExecStart=/usr/bin/python3 -I '+str(mod.PROGRAM).replace('\\','/')+' tick',unit)
        self.assertIn('OnUnitInactiveSec=5s',timer)
        self.assertIn('OnBootSec=10s',timer)

if __name__=='__main__':
    with patch.object(mod.subprocess,'run',side_effect=AssertionError('unexpected process')), \
         patch.object(mod,'Local',side_effect=AssertionError('real host not allowed')):
        unittest.main()
