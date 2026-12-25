"""Extrae señales mono a 16 kHz para el detector. Requiere el ZIP con licencia CC BY 4.0."""
import pathlib,hashlib,io,zipfile,os,struct,json,re,sys
import numpy as np,soundfile as sf
from scipy.signal import resample_poly
base=pathlib.Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'
cache=base/'cache'
challenge='challenge' in sys.argv
coherent='coherent' in sys.argv or challenge
out=base/'qa'/('challenge' if challenge else 'same-channel' if coherent else 'claps')
out.mkdir(parents=True,exist_ok=True)
path=cache/'handclaps.zip'
with path.open('rb') as f:
 if hashlib.file_digest(f,'sha256').hexdigest()!='96752e289ce3787567839f3c03513bfd96db02cdf59ecd83116d8b559125d4d5':
  raise ValueError("SHA-256 incorrecto")
with zipfile.ZipFile(path) as z:
 files=sorted(n for n in z.namelist() if n.startswith('participant') and n.lower().endswith('.wav'))
 assert len(files)==2540
 previous=None
 for i,n in enumerate(files):
  data,hz=sf.read(io.BytesIO(z.read(n)),dtype='float32')
  group=n.rsplit('/',1)[0]
  if previous!=group: offset=i
  previous=group
  # La primera serie alternaba globalmente y podía cambiar de canal dentro de una pareja.
  channel=(((i-offset)//2+int(n[11:13])) if coherent else i//2)%data.shape[1]
  if challenge:
   # Otro micrófono del mismo evento. No se considera una persona independiente.
   channel=(channel+3)%data.shape[1]
  x=resample_poly(data[:,channel],160,441)
  assert hz==44100 and len(x)==960
  name=n.replace('/','_')[:-4]
  (out/(name+'.pcm')).write_bytes(x.astype('<f4').tobytes())
print(len(files),'impulsos de 60 ms',len(list(out.glob('*.pcm'))),'en disco')
