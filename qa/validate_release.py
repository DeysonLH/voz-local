"""Valida la carpeta publicada, el ZIP autónomo y el PE con el ZIP incrustado."""
import sys,json,hashlib,zipfile,struct,pathlib
from pathlib import Path
folder=Path(sys.argv[1])
stage=folder/'JARVIS'
data={}
def verify_pe(path):
 with path.open('rb') as f:
  assert f.read(2)==b'MZ'
  f.seek(60);addr=struct.unpack('<I',f.read(4))[0]
  f.seek(addr);assert f.read(4)==b'PE\0\0' and f.read(2)==b'd\x86'
  f.seek(addr+24);assert f.read(2)==b'\x0b\x02'
  f.seek(addr+24+68)
  subsystem=struct.unpack('<H',f.read(2))[0]
  f.seek(addr+24+112+8*4);certificate=struct.unpack('<II',f.read(8))
  return {'format':'PE32+ x64','subsystem':subsystem,'certificateTableSize':certificate[1],'size':path.stat().st_size}
def checksum(f):
 with f.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
portable=folder/'JARVIS_Portable.zip'
setup=folder/'JARVIS_Setup_x64.exe'
for binary in (setup,stage/'JARVIS.exe',stage/'Engine'/'Jarvis.Engine.exe'):
 data[binary.name]=verify_pe(binary)
with setup.open('rb') as s:
 s.seek(-24,2)
 offset,size,magic=struct.unpack('<qq8s',s.read(24))
 assert offset+size+24==setup.stat().st_size and size==portable.stat().st_size and magic==b'JARVZIP1'
 s.seek(offset)
 digest=hashlib.sha256()
 while size:
  block=s.read(min(size,1048576))
  assert block
  digest.update(block);size-=len(block)
 data['embeddedPortableSHA256']=digest.hexdigest()
 assert data['embeddedPortableSHA256']==checksum(portable)
spec={}
for row in (folder/'ARCHIVOS_SHA256.tsv').read_text(encoding='utf8').splitlines():
 digest,size,entry=row.split('\t')
 assert entry not in spec
 spec[entry]=(digest,int(size))
files={f.relative_to(stage).as_posix() for f in stage.rglob('*') if f.is_file()}
assert set(spec)==files
with zipfile.ZipFile(portable) as z:
 assert len(z.infolist())==len(spec)
 for item in z.infolist():
  assert item.filename.startswith('JARVIS/')
  rel=item.filename[len('JARVIS/'):]
  assert '..' not in rel.split('/') and '\\' not in rel
  expected,size=spec[rel]
  assert item.file_size==size
  with z.open(item) as stream:assert hashlib.file_digest(stream,'sha256').hexdigest()==expected
  assert checksum(stage/rel)==expected
data['fileCount']=len(files)
data['totalBytes']=sum(row[1] for row in spec.values())
manifest=json.loads((folder/'manifest.json').read_text(encoding='utf8'))
expected={m['name']:m for m in manifest['models'] if m['bundled']}
assert set(f.name for f in (stage/'Models').iterdir())==set(expected)
for name,m in expected.items():assert spec['Models/'+name]==(m['sha256'],m['bytes'])
for doc in ['Manual_Usuario.pdf','manifest.json','THIRD_PARTY_LICENSES.txt']:assert checksum(folder/doc)==spec[doc][0]
bank=json.loads((stage/'Voices/phrases.json').read_text(encoding='utf8'))
assert len(bank)==144 and all(spec['Voices/'+r['name']][0]==r['sha256'] for r in bank)
data.update({'bundled':len(expected),'cachedAudio':len(bank),'passed':True})
path=Path(__file__).resolve().parents[1]/'docs/evidencia'
path.mkdir(parents=True,exist_ok=True)
(path/'paquete.json').write_text(json.dumps(data,indent=2),encoding='utf8')
print(json.dumps(data,indent=1))
