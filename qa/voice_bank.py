"""Expresiones breves offline de arranque rápido. Produce únicamente audio sintetizado."""
from engines import Worker, voices, base, sf, np, pathlib, base64, json
import hashlib,time
dest=base/'phrases'
dest.mkdir(exist_ok=True)
sentences=[a+b+'.' for a in ['Buenos días','Buenas tardes','Buenas noches'] for b in [', Déison',', Déi',', señor',', te escucho']]
sentences+=['Listo.','Te escucho.','De acuerdo.', 'Todo preparado.', 'No escuché tu respuesta.', 'No pude reconocer la frase.', 'Hecho.', '¿En qué te ayudo?', 'Hola, Déison. ¿En qué trabajaremos hoy?', 'La calculadora está abierta.', 'Abriendo la calculadora.', 'Buenas noches, Déison. ¿En qué trabajaremos hoy?']
records=[]
for i in [0,1,2,3,4,6]:
 model='es_ES-davefx-medium.onnx' if i==6 else 'model_quantized.onnx'
 with Worker('Tts',model,2) as w:
  for j,s in enumerate(sentences):
   name=str(i)+'-'+str(j)+'.wav'
   p=dest/name
   if not p.exists():
    _,o,d,mem,_=w.request(text=s,voice=i)
    x=np.frombuffer(base64.b64decode(o['pcm']),np.float32)
    sf.write(p,x,o['rate'],subtype='PCM_16')
    print(voices[i],s,d,mem,flush=True)
   records.append(dict(voice=i,phrase=s,name=name,sha256=hashlib.sha256(p.read_bytes()).hexdigest()))
(dest/'phrases.json').write_text(json.dumps(records,ensure_ascii=False,indent=1),encoding='utf8')
