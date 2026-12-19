from pathlib import Path
import subprocess as sp
import sys

work=Path('work')
readonly='--read-only' in sys.argv
exe=work/'Console-Test'/('ReadChecks.exe' if readonly else 'ConsoleChecks.exe')
result=sp.run([str(exe.resolve())],creationflags=sp.CREATE_NO_WINDOW,timeout=46)
if result.returncode!=0:
    raise RuntimeError('console host check failed '+str(result.returncode))
print((work/('console-read.log' if readonly else 'console-test.log')).read_text(encoding='utf8'))
