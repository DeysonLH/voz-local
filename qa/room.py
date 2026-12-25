"""Pares de Aalto con reverberación medida en la sala IoSR de Surrey.
Jon Francombe (2017), DOI 10.15126/surreydata.00813511, licencia CC BY 4.0.
Modificación: remuestreo a 16 kHz y convolución, alternando oído. No se redistribuye audio.
"""
from fetch_audio import get,cache,qa
from scipy.io import loadmat
from scipy.signal import fftconvolve,resample_poly
from itertools import groupby
import numpy as np,json,sys
mat=cache/'angles-0.mat'
url=('https://raw.githubusercontent.com/IoSR-Surrey/IoSR_ListeningRoom_BRIRs/'
     'd36af1bbd0f4083a9f9ee678ff8f499044e851a7/IoSR_ListeningRoom_BRIRs_MATLAB/angle_0.0.mat')
get(url,mat,'d944089e3c872b27dc9dcbf9112978b7fa170c483c3b240a8a3d62a3293c994a')
rir=resample_poly(loadmat(mat)['brir'],1,3,axis=0)
assert rir.shape==(21846,2,24)
hold='hold' in sys.argv
dest=qa/('room-hold' if hold else 'room')
dest.mkdir(exist_ok=True)
rng=np.random.default_rng(23012026)
samples=sorted((qa/'same-channel').glob('*.pcm'))
assert len(samples)==2540
pairs=[]
for group,series in groupby(samples,lambda p:p.name.split('_clap')[0]):
    files=list(series)
    pairs.extend(zip(files[::2],files[1::2]))
assert len(pairs)==1197
rng.shuffle(pairs)
if hold:
    # Reservamos otros 440 pares, sin reutilizar ninguna palmada de la primera ronda.
    del pairs[-440:]
    rng=np.random.default_rng(408811)
trials=[]
for ch in range(1,25):
    if ch in (4,10):continue  # Solo altavoces de banda completa. Se excluyen los subwoofers.
    with (dest/f'canal-{ch:02d}.pcm').open('wb') as f:
        for j in range(20):
            a,b=pairs.pop()
            h=rir[:8000,(j+int(hold))%2,ch-1]
            def echo(file):
                result=fftconvolve(np.fromfile(file,'<f4'),h)
                return result/np.max(abs(result))
            x,y=echo(a),echo(b)
            gap=int(rng.integers(190,841))
            starts=[4800,4800+16*gap]
            level=rng.uniform(.095,.55)
            volume=rng.uniform(.8,1.2)
            wave=np.zeros(32000)
            wave[starts[0]:starts[0]+len(x)]+=level*x
            wave[starts[1]:starts[1]+len(y)]+=level*volume*y
            snr=int(rng.integers(12,31))
            rms=np.mean([np.mean(wave[n:n+960]**2)**.5 for n in starts])
            wave+=rng.normal(0,rms*10**(-snr/20),len(wave))
            wave=np.rint(32767*np.clip(wave,-1,1))/32768
            f.write(wave.astype('<f4').tobytes())
            trials.append(dict(channel=ch,index=j,gap=gap,snr=snr,a=a.name,b=b.name))
(qa/(dest.name+'-source.json')).write_text(json.dumps(trials,indent=1))
print(len(trials),'mezclas de sala de dos segundos')
