"""Muestreo de árboles de procesos propios de QA. Sin registrar direcciones, puertos ni datos de terceros."""
import json,os,time,subprocess,psutil,sys,pathlib
from pathlib import Path
if len(sys.argv)<4:raise SystemExit('observe.py nombre ejecutable argumentos ...')
q=Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'/'qa'
name=sys.argv[1]
if not name.replace('-','').isalnum():raise SystemExit('nombre incorrecto')
samples=[]
connections=0
errors=0
start=time.monotonic()
with (q/(name+'.log')).open('wb') as log:
 child=subprocess.Popen(sys.argv[2:],stdout=log,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW)
 proc=psutil.Process(child.pid)
 last=-1
 while child.poll() is None:
  m=0
  t=time.monotonic()-start
  try:
   subset=[proc]+proc.children(recursive=True)
   for p in subset:
    try:
     m+=p.memory_info().rss
     if t-last>=.5:connections+=len(p.net_connections(kind='inet'))
    except psutil.AccessDenied:errors+=1
    except psutil.NoSuchProcess:pass
   if t-last>=.5:last=t
   samples.append([round(t,3),len(subset),round(m/1048576,2)])
  except psutil.NoSuchProcess:pass
  time.sleep(.12)
result={'exit':child.returncode,'seconds':round(time.monotonic()-start,3),'maxWorkingMiB':max(row[2] for row in samples),'maxProcesses':max(row[1] for row in samples),'inetObservations':connections,'accessDenied':errors,'observations':len(samples)}
print(result)
(q/(name+'.json')).write_text(json.dumps(dict(**result,series=samples)))
print((q/(name+'.log')).read_text(encoding='utf8',errors='replace')[-920:])
sys.exit(child.returncode)
