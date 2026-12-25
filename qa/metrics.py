"""Reconstruye los indicadores publicados sin depender de la caché de compilación."""
from pathlib import Path
import json, csv, statistics as st, sys, math
folder=Path(sys.argv[1]) if len(sys.argv)>1 else Path(__file__).resolve().parents[1]/'docs/evidencia'
def load(name):
    return json.loads((folder/name).read_text('utf-8-sig'))
def stats(values):
    n=len(values)
    return dict(n=n,min=min(values),median=st.median(values),mean=round(st.mean(values),4),
                p95=sorted(values)[math.ceil(.95*n)-1],max=max(values),last=values[-1])
def soak(path):
    with path.open(encoding='utf-8-sig') as f: rows=list(csv.DictReader(f))
    first,last=rows[0],rows[-1]
    elapsed=float(last['elapsed_s'])-float(first['elapsed_s'])
    cpu=float(last['cpu_s'])-float(first['cpu_s'])
    return dict(start=first['utc'],end=last['utc'],duration_s=round(elapsed,4),
                cpuSeconds=cpu,computerCPU_pct=round(cpu*100/(4*elapsed),5),
                samples=len(rows),maxSampleGap_s=round(max(float(r['elapsed_s'])-float(p['elapsed_s']) for p,r in zip(rows,rows[1:])),3),
                captureChecks=sum(r['mic']=='True' and r['frames']=='True' for r in rows),
                maxWorkers=max(int(r['workers']) for r in rows),
                unlabelledPairs=int(last['claps']),
                queries_ms=stats([int(r['turn_ms']) for r in rows if int(r['turn_ms'])>0]),
                **{k:stats([float(r[k]) for r in rows]) for k in ['working_MiB','private_MiB','handles','threads']})
def pair_stats(name,row):
    return dict(test=name,hits=row['hits'],total=row['total'],percent=round(100*row['hits']/row['total'],3))
def results():
    tests={}
    for f in sorted(folder.glob('estabilidad*.csv')):
        tests[f.stem]=soak(f)
    comparison=[]
    for f in ['clap-same-development','clap-same-holdout','clap-challenge']:
        values=load(f+'.json')
        comparison.append(pair_stats(f,next(r for r in values if r['group']=='Dos palmadas')))
    negatives=[r for r in values if r['seconds']>0]
    tests['negatives']=dict(trials=sum(r['total'] for r in negatives),
                            triggered=sum(r['hits'] for r in negatives),
                            seconds=round(sum(r['seconds'] for r in negatives),3))
    for f in ['external','room','room-hold']:
        comparison.append(pair_stats(f,load(f+'.json')['Results'][-1]))
    tests['pairs']=comparison
    asr=load('engine/human.json')
    tests['fleurs']=[]
    for size in ['tiny','base','small']:
        for snr in (0,17):
            selected=[r for r in asr if r['size']==size and r['snr']==snr]
            errors=sum(r['errors'] for r in selected)
            words=sum(r['words'] for r in selected)
            tests['fleurs'].append(dict(size=size,noise='clean' if snr==0 else '17 dB',recordings=len(selected),
                seconds=round(sum(r['seconds'] for r in selected),2),words=words,errors=errors,
                WER_pct=round(100*errors/words,3),median_s=st.median(r['time'] for r in selected),
                maxWorkingMiB=max(r['peak'] for r in selected)))
    tts=load('engine/voice-samples.json')
    tests['voice']=[]
    for profile in ['Profesional','Dave']:
        clips=[r for r in tts if r['voice']==profile]
        tests['voice'].append(dict(profile=profile,clips=len(clips),median_s=st.median(r['latency'] for r in clips),
                medianRTF=round(st.median(r['latency']/r['seconds'] for r in clips),4),maxWorkingMiB=max(r['peak'] for r in clips)))
    for name in ['integration','flujo','flujo-lite']:
        rows=load(name+'.json')
        tests[name]=dict(passed=sum(row['ok'] for row in rows),checks=len(rows))
    wake=load('activacion.json')
    delay={}
    for stage in ['dispatched','shown','rendered']:
        values=[r[stage] for r in wake if r.get(stage) is not None]
        delay[stage]=dict(**stats(values),under_500_ms=sum(v<500 for v in values),
                          missing=len(wake)-len(values))
    tests['activation_ms']=dict(trials=len(wake),**delay)
    for name in ['recorrido','flujo-tree','flujo-lite-tree','activation-tree']:
        data=load(name+'.json')
        tests[name]={k:v for k,v in data.items() if k!='series'}
    if (folder/'intenciones.json').exists():
        rows=load('intenciones.json')
        tests['spoken']=[]
        for snr in [0,17]:
            for kind,condition in [('órdenes', lambda r: not r['interrupt'] and r['expected']!='Chat'),
                                   ('interrupción', lambda r: r['interrupt']),
                                   ('conversación', lambda r: r['expected']=='Chat')]:
                subset=[r for r in rows if r['snr']==snr and condition(r)]
                if not subset:continue
                tests['spoken'].append(dict(task=kind,snr=snr,trials=len(subset),
                    ended=sum(r['ended'] for r in subset),correctTool=sum(r['tool'] for r in subset),
                    correctWithParameters=sum(r['match'] for r in subset),
                    medianRecognition_ms=st.median(r['asrMs'] for r in subset)))
    return tests
if __name__=='__main__':
    print(json.dumps(results(),indent=2,ensure_ascii=False))
