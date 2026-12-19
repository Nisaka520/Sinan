"""Exercise the shipped Windows process, including a real 20 second deadline."""
from pathlib import Path
import subprocess as sp
import time,sys
app=str(Path('dist/Windows/RouteDeck.exe').resolve())
def launch(code='S:D'):
    proc=sp.Popen([app,'--guard-worker'],text=True,stdin=sp.PIPE,stdout=sp.PIPE,
                  creationflags=sp.CREATE_NO_WINDOW)
    proc.stdin.write(code+'\n')
    proc.stdin.flush()
    return proc
def test_worker(code,decision,expected):
    p=launch(code)
    ready=p.stdout.readline().strip()
    assert ready.startswith('ready:'+code[-1]+':'),(ready,p.poll())
    start=time.monotonic()
    if decision=='disconnect':p.stdin.close()
    elif decision!='wait':
        p.stdin.write(decision+'\n')
        p.stdin.flush()
    assert p.wait(timeout=24)==0
    output=p.stdout.read().strip()
    assert output==expected,(output,expected)
    if decision=='wait':assert 19.5<time.monotonic()-start<23
    print(code,decision,output,round(time.monotonic()-start,2),flush=True)
test_worker('S:D','keep','kept:D')
test_worker('D:S','undo','undo:D')
test_worker('Q:S','disconnect','disconnect:Q')
test_worker('P:Q','invalid','undo:P')
assert launch('bogus').wait(timeout=4)==3
assert sp.run([app,'--self-test'],timeout=22,creationflags=sp.CREATE_NO_WINDOW).returncode==0
print('Desktop integration OK',flush=True)
if '--real' in sys.argv:test_worker('S:D','wait','expired:S')
