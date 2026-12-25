import sys
sys.path.insert(0,'qa')
from engines import *
rows=[]
for name,cue in [('base','¿Qué hora es? Abre la calculadora. Detente. Cancela. Deyson, Jarvis, Google Chrome, Visual Studio Code, NetBeans y AcademiGO.'),('base','Detente. Cancela. Para.'),('tiny','¿Qué hora es? Abre la calculadora. Detente. Cancela. Deyson, Jarvis, Google Chrome, Visual Studio Code, NetBeans y AcademiGO.'),('small','¿Qué hora es? Abre la calculadora. Detente. Cancela. Deyson, Jarvis, Google Chrome, Visual Studio Code, NetBeans y AcademiGO.')]:
 with Worker('Asr','ggml-'+name+'-q5_1.bin',3) as asr:
  for j in [3,12,13,1,2,4,5,6,11]:
   for v in [0,6]:
    wav,hz=sf.read(qa/f'voice{v}_{j}.wav',dtype='float32')
    x=np.pad(resample_poly(wav,16000,hz),(4000,7600))
    text,_,secs,mem,_=asr.request(pcm=base64.b64encode(x.astype('<f4').tobytes()).decode(),text=cue)
    row=dict(name=name,voice=v,index=j,cue=cue,latency=secs,actual=text,expected=samples[j])
    print(name,len(cue),v,j,secs,text,flush=True);rows.append(row)
 (qa/'prompts.json').write_text(json.dumps(rows,indent=1))
