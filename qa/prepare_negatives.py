"""Construye un conjunto adverso de teclado, impactos, música y voz. No redistribuye ESC-50."""
import pathlib,os
import soundfile as sf, numpy as np
from scipy.signal import resample_poly
base=pathlib.Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'/'qa'
out=base/'negatives'
out.mkdir(exist_ok=True)
def put(name,wave,gain=.48):
 path=out/(name+'.pcm')
 data=wave.astype('<f4')
 data*=gain/max(.0001,np.max(np.abs(data)))
 path.write_bytes(data.tobytes())
for file in (base/'background').glob('*.wav'):
 x,rate=sf.read(file,dtype='float32')
 code=file.stem.rsplit('_',1)
 if code[0]=='clapping':code[0]='aplausos'
 put(code[0]+'-'+code[1],resample_poly(x,16000,rate))
for file in (base/'engine').glob('*.wav'):
 if file.stem.startswith('voice'):continue
 x,rate=sf.read(file,dtype='float32')
 put('sintesis-'+file.stem,resample_poly(x,16000,rate))
rng=np.random.default_rng(4538)
for i in range(32):
 # Impactos resonantes de mesa con componente de ataque rugosa y cola amortiguada.
 t=np.arange(4000)/16000
 x=np.zeros(32000)
 for j in [4800,4800+int(rng.uniform(.2,.8)*16000)]:
  freq=rng.uniform(88,360)
  click=np.sin(2*np.pi*freq*t)*np.exp(-t*rng.uniform(28,80))
  click+=rng.uniform(.05,.38)*rng.normal(size=len(t))*np.exp(-t*300)
  x[j:j+len(t)]+=click
 put('mesa-'+str(i),x)
 # Frases musicales originales de doce notas, con acordes y percusión.
 x=np.zeros(160000)
 for j in range(12):
  t=np.arange(19000)/16000
  f=rng.choice([196,262,294,330,392,440,494])
  note=(np.sin(2*np.pi*f*t)+.5*np.sin(3*np.pi*f*t)+.3*np.sin(4*np.pi*f*t))*np.exp(-3*t)
  note+=rng.normal(size=len(t))*.35*np.exp(-90*t)
  note+=.75*np.sin(2*np.pi*92*t)*np.exp(-30*t)
  x[j*12000:j*12000+len(t)]+=note
 put('musica-'+str(i),x)
print(len(list(out.glob('*.pcm'))),'archivos de contraste')
