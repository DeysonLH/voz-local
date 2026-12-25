"""Descarga explícita para QA. Ninguna de estas rutas se usa en el programa instalado."""
import pathlib,sys,os,json,hashlib,tarfile,urllib.request,concurrent.futures,csv
from urllib.parse import quote
base=pathlib.Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'
qa=base/'qa'
cache=base/'cache'
here=pathlib.Path(__file__).resolve().parent
for directory in (qa,cache): directory.mkdir(exist_ok=True,parents=True)
def sha(file):
 with open(file,'rb') as s: return hashlib.file_digest(s,'sha256').hexdigest()
def get(url,path,digest):
 path.parent.mkdir(parents=True,exist_ok=True)
 if not path.exists():
  part=path.with_suffix(path.suffix+'.part')
  try:
   with urllib.request.urlopen(url,timeout=90) as s,part.open('wb') as out:
    for chunk in iter(lambda:s.read(262144),b''):out.write(chunk)
   if sha(part)!=digest:raise ValueError('SHA-256 incorrecto para '+path.name)
   part.replace(path)
  finally:part.unlink(missing_ok=True)
 if sha(path)!=digest:raise ValueError('Copia incorrecta '+path.name)
def handclaps():
 get('https://zenodo.org/api/records/22892926/files/handclaps.zip/content',cache/'handclaps.zip','96752e289ce3787567839f3c03513bfd96db02cdf59ecd83116d8b559125d4d5')
def negatives():
 files=json.loads((here/'background.json').read_text())
 def one(d):get(d['source'],qa/'background'/(d['category']+'_'+d['file']),d['sha256'])
 with concurrent.futures.ThreadPoolExecutor(3) as pool:list(pool.map(one,files))
def vcsl():
 folder=cache/'vcsl'
 repo='https://raw.githubusercontent.com/sgossner/VCSL/c1ea7bcc3c7309650ab0da9d15c9cd1fbc4a4c7e/Idiophones/Struck%20Idiophones/Claps/'
 for name,digest in json.loads((here/'vcsl.json').read_text()).items():get(repo+quote(name),folder/name,digest)
def fleurs():
 # Primeras treinta y dos grabaciones del fichero publicado. Se cierra la lectura al obtenerlas.
 repo='https://huggingface.co/datasets/google/fleurs/resolve/70bb2e84b976b7e960aa89f1c648e09c59f894dd/data/es_419/'
 get(repo+'test.tsv',cache/'fleurs.tsv','d107a93a4f54a18ac25cd470bb4cdadce14fb075b0c1d1542258e274d209ec09')
 rows={r[1]:r for r in csv.reader((cache/'fleurs.tsv').read_text(encoding='utf8').splitlines(),delimiter='\t',quoting=csv.QUOTE_NONE)}
 dest=cache/'fleurs'
 dest.mkdir(exist_ok=True)
 data={}
 known=here/'fleurs.json'
 reference=json.loads(known.read_text()) if known.exists() else None
 if reference and all((dest/n).exists() and sha(dest/n)==digest for n,digest in reference.items()):return
 with urllib.request.urlopen(repo+'audio/test.tar.gz',timeout=120) as stream,tarfile.open(fileobj=stream,mode='r|gz') as tar:
  for f in tar:
   name=pathlib.PurePosixPath(f.name).name
   if not f.isfile() or name not in rows or f.size>6000000:continue
   clip=tar.extractfile(f).read()
   digest=hashlib.sha256(clip).hexdigest()
   if reference and reference.get(name)!=digest:raise ValueError('Archivo inesperado de FLEURS.')
   (dest/name).write_bytes(clip)
   data[name]=digest
   if len(data)==32:break
 if len(data)!=32:raise ValueError('No se encontraron todas las muestras en el archivo.')
 if not reference:known.write_text(json.dumps(data,indent=1))
 print('FLEURS ·',len(data),'audios de prueba guardados.')
if __name__=='__main__':
 tasks={'claps':handclaps,'negatives':negatives,'vcsl':vcsl,'fleurs':fleurs}
 for name in (sys.argv[1:] or list(tasks)):tasks[name]()
