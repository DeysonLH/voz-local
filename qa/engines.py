"""Evaluación offline de los binarios compilados. No abre el micrófono ni usa la red."""
import pathlib,subprocess,json,sys,os,time,base64,threading
import numpy as np, soundfile as sf, psutil
from scipy.signal import resample_poly
from unicodedata import normalize
import re
root=pathlib.Path(__file__).resolve().parents[1]
base=pathlib.Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'
exe=pathlib.Path(os.getenv("JARVIS_ENGINE",str(root/'src/Engine/bin/Release/net10.0-windows/win-x64/Jarvis.Engine.exe')))
models=pathlib.Path(os.getenv("JARVIS_MODELS",str(base/'models')))
qa=base/'qa'/'engine'
qa.mkdir(exist_ok=True,parents=True)
voices=['Profesional','Amigo','Ejecutivo','Alex','Santa','Ald','Dave']
samples=['Buenas noches, Déison. ¿En qué trabajaremos hoy?', 'Abre la calculadora.', 'Abre Gúgol Cróm.', '¿Qué hora es?', 'Busca el archivo Academi Go.', 'Baja el volumen al treinta por ciento.', 'Abre Víshual Estudio Cód.', 'Muéstrame los archivos de descargas.', 'Crea una carpeta llamada Proyecto Visión.', 'Recuerda que prefiero trabajar por la mañana.', 'Tengo una reunión el lunes a las nueve y media.', 'Explícame cómo funciona la energía solar.', 'Detente.', 'Cancela.']
def norm(s):return ' '.join(re.sub('[^a-z0-9 ]','',normalize('NFKD',s.lower())).split())
class Worker:
 def __init__(self,role,model,threads=3):
  self.t0=time.perf_counter()
  self.log=open(qa/(role+'-'+model+'.log'),'w',encoding='utf8')
  self.p=subprocess.Popen([str(exe),role,str(models/model),str(threads)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=self.log,encoding='utf8',creationflags=subprocess.CREATE_NO_WINDOW)
  self.peak=0
  self.w=threading.Thread(target=self.monitor,daemon=True);self.w.start()
 def monitor(self):
  p=psutil.Process(self.p.pid)
  while self.p.poll() is None:
   try:self.peak=max(self.peak,p.memory_info().rss/1048576)
   except psutil.Error:break
   time.sleep(.04)
 def request(self,**kw):
  t0=self.t0 if self.t0 else time.perf_counter()
  self.t0=None;self.p.stdin.write(json.dumps(kw,ensure_ascii=False)+'\n');self.p.stdin.flush()
  answer='';first=None
  while True:
   line=self.p.stdout.readline()
   if not line:raise RuntimeError('Proceso terminado. Ver '+self.log.name)
   if not line.startswith('{'):print('stdout del motor',line[:100]);continue
   obj=json.loads(line)
   if obj.get('error'):raise ValueError(obj['error']+' en '+self.log.name)
   if obj.get('text'):
    answer+=obj['text']
    if first is None:first=time.perf_counter()-t0
   if obj.get('done'):break
  return answer,obj,round(time.perf_counter()-t0,3),round(self.peak,2),round(first or 0,3)
 def close(self):
  self.p.stdin.close()
  try:self.p.wait(timeout=8)
  except subprocess.TimeoutExpired:self.p.kill();self.p.wait()
  self.log.close()
 def __enter__(self):return self
 def __exit__(self,*args):self.close()
def synth(full=False):
 records=[]
 for i,v in enumerate(voices):
  model=['model_quantized.onnx']*5+['es_MX-ald-medium.onnx','es_ES-davefx-medium.onnx']
  with Worker('Tts',model[i],2) as w:
   for j,s in enumerate(samples if full else samples[:2]):
    _,o,d,p,_=w.request(text=s,voice=i)
    wave=np.frombuffer(base64.b64decode(o['pcm']),np.float32)
    sec=len(wave)/o['rate']
    sf.write(qa/f'{v}-{j}.wav',wave,o['rate'],subtype='PCM_16')
    row=dict(voice=v,index=j,text=s,latency=d,peakMiB=p,seconds=round(sec,3),rtf=round(d/sec,3))
    records.append(row);print(row,flush=True)
 (qa/('tts-full.json' if full else 'tts.json')).write_text(json.dumps(records,indent=1),encoding='utf8')
def asr(full=False):
 rows=[]
 for model in ['tiny','base','small']:
  with Worker('Asr','ggml-'+model+'-q5_1.bin') as w:
   for v in (voices if full else ['Profesional','Santa','Ald','Dave']):
    for j,s in enumerate(samples if full else samples[:2]):
     path=qa/f'{v}-{j}.wav'
     if not path.exists():continue
     x,rate=sf.read(path,dtype='float32')
     x=np.pad(resample_poly(x,16000,rate),(3600,8500))
     text,_,d,p,_=w.request(pcm=base64.b64encode(x.astype('<f4').tobytes()).decode('ascii'))
     row=dict(model=model,voice=v,index=j,expected=s,actual=text,exact=norm(s)==norm(text),latency=d,peakMiB=p)
     print(row,flush=True);rows.append(row)
 (qa/('asr-full.json' if full else 'asr.json')).write_text(json.dumps(rows,indent=1),encoding='utf8')
def llm():
 rows=[]
 for size in ('0.5b','1.5b'):
  with Worker('Llm','qwen2.5-'+size+'-instruct-q4_k_m.gguf') as w:
   for prompt in ['¿Qué es la energía solar?','Traduce al inglés: Necesito terminar mi proyecto hoy.', 'Resume en una frase: El martes visité Lima por trabajo. El miércoles viajé a Piura para visitar a mis amigos.']:
    print('RAM disponible',round(psutil.virtual_memory().available/1048576,1),'MiB')
    text,_,d,p,first=w.request(text='<|im_start|>system\nEres Jarvis, un asistente local. Responde en español en una sola frase. Si no sabes algo, dilo.<|im_end|>\n<|im_start|>user\n'+prompt+'<|im_end|>\n<|im_start|>assistant\n',tokens=72)
    row=dict(model=size,prompt=prompt,answer=text,latency=d,peakMiB=p,firstToken=first)
    print(row,flush=True);rows.append(row)
 (qa/'llm.json').write_text(json.dumps(rows,indent=1),encoding='utf8')
if __name__=='__main__':
 if 'tts' in sys.argv:synth('full' in sys.argv)
 if 'asr' in sys.argv:asr('full' in sys.argv)
 if 'llm' in sys.argv:llm()
