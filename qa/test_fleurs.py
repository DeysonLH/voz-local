"""Transcripción offline de habla leída de FLEURS. Incluye la señal limpia y una condición con ruido."""
from engines import *
from scipy.signal import butter,sosfilt
import csv,statistics,hashlib
cache=base/'cache'
lines={r[1]:r for r in csv.reader((cache/'fleurs.tsv').read_text(encoding='utf8').splitlines(),delimiter='\t',quoting=csv.QUOTE_NONE)}
files=json.loads((pathlib.Path(__file__).parent/'fleurs.json').read_text())
def distance(a,b):
 prev=list(range(len(b)+1))
 for i,v in enumerate(a):
  cur=[i+1]
  for j,w in enumerate(b):cur.append(min(cur[j]+1,prev[j+1]+1,prev[j]+(v!=w)))
  prev=cur
 return prev[-1]
def words(s):
 return re.findall(r'[a-z0-9]+',normalize('NFD',s.lower()).encode('ascii','ignore').decode('ascii'))
result=qa/'human.json'
history=json.loads(result.read_text()) if result.exists() else []
for size in (sys.argv[1:] or ['base','small','tiny']):
 with Worker('Asr','ggml-'+size+'-q5_1.bin',3) as worker:
  for snr in [0,17]:
   rng=np.random.default_rng(86297)
   for name,digest in files.items():
    f=cache/'fleurs'/name
    assert hashlib.sha256(f.read_bytes()).hexdigest()==digest
    x,hz=sf.read(f,dtype='float32')
    assert hz==16000 and x.ndim==1 and len(x)<16000*32
    x=x*.84/np.max(np.abs(x))
    if snr:
     n=sosfilt(butter(2,3500,fs=16000,output='sos'),rng.normal(size=len(x)))
     x+=n*(np.std(x)/np.std(n)*10**(-snr/20))
    if any(r['id']==name and r['size']==size and r['snr']==snr for r in history):continue
    expected=words(lines[name][2])
    heard,r,sec,peak,_=worker.request(pcm=base64.b64encode(x.astype('<f4').tobytes()).decode(),text='Deyson, Jarvis, Google Chrome, Excel, Visual Studio Code, NetBeans, Bloc de notas.')
    mistakes=distance(expected,words(heard))
    row=dict(id=name,size=size,snr=snr,speaker=lines[name][6],seconds=round(len(x)/hz,3),words=len(expected),errors=mistakes,time=sec,peak=peak)
    history.append(row)
    result.write_text(json.dumps(history,indent=1))
   current=[r for r in history if r['size']==size and r['snr']==snr]
   print(size,snr,len(current),sum(r['errors'] for r in current)/sum(r['words'] for r in current),statistics.median(r['time'] for r in current),flush=True)
