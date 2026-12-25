"""Evalúa frases españolas limpias y con ruido determinista. Los audios proceden del propio sintetizador."""
from engines import *
from scipy.signal import butter,sosfilt
results=[]
rows=[]
voices_to_test=[0,6]
for voice in voices_to_test:
 model='model_quantized.onnx' if voice==0 else 'es_ES-davefx-medium.onnx'
 with Worker('Tts',model,2) as tts:
  for j,s in enumerate(samples):
   path=qa/f'voice{voice}_{j}.wav'
   if path.exists():continue
   _,r,t,m,_=tts.request(text=s,voice=voice)
   wav=np.frombuffer(base64.b64decode(r['pcm']),np.float32)
   sf.write(path,wav,r['rate'])
   rows.append(dict(voice=voices[voice],words=s,latency=t,peak=m,seconds=round(len(wav)/r['rate'],2)))
   print(rows[-1],flush=True)
if rows:(qa/'voice-samples.json').write_text(json.dumps(rows,indent=1))
rng=np.random.default_rng(2178)
for cue in ["Deyson, Jarvis, Google Chrome, Excel, Visual Studio Code, NetBeans, Bloc de notas.",""]:
 with Worker('Asr','ggml-base-q5_1.bin',3) as asr:
  for level in [0,17]:
   for v in voices_to_test:
    for j,s in enumerate(samples):
     wav,hz=sf.read(qa/f'voice{v}_{j}.wav',dtype='float32')
     x=resample_poly(wav,16000,hz)
     x=x*.84/max(abs(x))
     noise_rms=np.sqrt(np.mean(x*x))*(10**(-level/20))
     x=np.pad(x,(3000,4400))
     if level:
      noise=sosfilt(butter(2,3600,fs=16000,output='sos'),rng.normal(size=len(x)))
      x+=noise*noise_rms/np.std(noise)
     text,_,secs,peak,_=asr.request(text=cue,pcm=base64.b64encode(x.astype('<f4').tobytes()).decode())
     row=dict(voice=voices[v],expected=s,heard=text,latency=secs,peak=peak,cue=bool(cue),snr=level,index=j)
     results.append(row)
     print(row,flush=True)
 (qa/'spanish.json').write_text(json.dumps(results,indent=1))
