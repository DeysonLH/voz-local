"""Control externo VCSL y FLEURS. Se conservan colas acústicas completas y se normalizan picos."""
import numpy as np, soundfile as sf, os,pathlib,json,hashlib
from scipy.signal import resample_poly
base=pathlib.Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'
out=base/'qa'/'external'
out.mkdir(parents=True,exist_ok=True)
def write(name,x): (out/(name+'.pcm')).write_bytes(np.asarray(x,dtype='<f4').tobytes())
def load(group,name,digest):
 f=base/'cache'/group/name
 assert hashlib.sha256(f.read_bytes()).hexdigest()==digest
 x,r=sf.read(f,dtype='float32')
 if x.ndim>1:x=x.mean(axis=1)
 if r!=16000:x=resample_poly(x,16000,r)
 return x/np.max(np.abs(x))
rng=np.random.default_rng(915724)
for name,digest in json.loads(pathlib.Path(__file__).with_name('fleurs.json').read_text()).items():
 write('habla-'+name[:-4],load('fleurs',name,digest)*.53)
pairs=0
for code in ['Clap_rr','SoloClap_vl']:
 collection=[load('vcsl',n,d) for n,d in json.loads(pathlib.Path(__file__).with_name('vcsl.json').read_text()).items() if n.startswith(code)]
 for i,m in enumerate(collection):
  write('simple-'+code+str(i),np.pad(.57*m,(8000,8000)))
  for j,n in enumerate(collection):
   if i==j:continue
   for dt in (205,315,470,625,805):
    # Intervalo definido entre los máximos. Se mezclan grabaciones enteras.
    k=10000-int(np.argmax(np.abs(m)))
    l=10000+dt*16-int(np.argmax(np.abs(n)))
    signal=np.zeros(l+len(n)+9500)
    signal[k:k+len(m)]+=rng.uniform(.28,.70)*m
    signal[l:l+len(n)]+=rng.uniform(.28,.70)*n
    noise=rng.uniform(.0006,.0045)
    signal+=rng.normal(0,noise,len(signal))
    write('pareja_'+code+'-'+str(i)+'-'+str(j)+'-'+str(dt),signal)
    pairs+=1
print('Pares',pairs,'de diez grabaciones, sin repetir el mismo archivo dentro de una pareja.')
