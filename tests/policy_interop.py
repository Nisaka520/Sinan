"""Generate deterministic synthetic pairs, verify JS and Python, emit cases for policy_interop.ps1."""
import sys,subprocess,json,random
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent.parent))
from lab import replay
rng=random.Random(1818)
names=['ChatGPT.exe','Codex.exe','codex-app-server.exe']+[f'synth{i}.exe' for i in range(75)]
def model():
    items=rng.sample(names,rng.randint(0,32))
    return {'fallback':rng.choice(replay.FALLBACKS),'rules':[{'name':s.upper() if rng.randrange(2) else s,'target':rng.choice(replay.TARGETS),'enabled':rng.choice([True,True,False])} for s in items]}
def target(d,name):
    return next((x['target'] for x in d['rules'] if x['name'].lower()==name.lower() and x['enabled']),d['fallback'])
source=[]
for i in range(512):
    a,b=model(),model()
    extra=[(s,rng.choice(replay.TARGETS)) for s in rng.sample(names[3:],rng.randrange(14))]
    source.append([a,b,'\n'.join(','.join(e) for e in extra)])
js="""
const vm=require('node:vm'),fs=require('node:fs')
const policy=vm.runInNewContext(['rules','profiles','policy-trial'].map(n=>fs.readFileSync('console/'+n+'.js','utf8')).join('\\n')+'\\n;policyTrial')
const data=JSON.parse(fs.readFileSync(0,'utf8'))
for(const [a,b,e] of data){
 const r=policy(a,b,e,'desktop')
 process.stdout.write(JSON.stringify([r.wire,r.sample,r.rows.map(d=>d.name)])+'\\n')
}
"""
p=subprocess.run(['node','-e',js],input=json.dumps(source).encode(),capture_output=True,check=True)
rows=p.stdout.splitlines()
assert len(rows)==len(source)
for i,(data,row) in enumerate(zip(source,rows)):
    a,b,extra=data
    wire,sample,refs=json.loads(row)
    text=json.dumps(sample,separators=(',',':'))
    assert '.exe' not in text.lower() and len(wire)<=813
    trial=replay.parse(text.encode())
    for m,d in [(a,trial.before),(b,trial.after)]:
        replay.round_trip(d)
        assert all(target(m,name)==dict(d.rules).get(n,d.fallback) for n,name in enumerate(refs,1))
    expected=[(s.lower(),'PROXY') for s in names[:3]]+[tuple(x.split(',')) for x in extra.splitlines()]
    assert [(refs[n-1].lower(),v) for n,v in trial.expected]==expected
    print(wire+'\t'+text)
