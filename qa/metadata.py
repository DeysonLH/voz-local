"""Reconstruye los avisos de distribución a partir de la restauración bloqueada y los textos originales."""
from pathlib import Path
import json,os,hashlib,base64,xml.etree.ElementTree as ET
root=Path(__file__).resolve().parents[1]
pkg=Path(os.environ.get('NUGET_PACKAGES',Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'/'packages'))
static=root/'assets'/'Legal'
docs=root/'docs'
def read(f):return Path(f).read_text(encoding='utf-8-sig')
def sha(f):
 with Path(f).open('rb') as handle:return hashlib.file_digest(handle,'sha256').hexdigest()
def js(f):return json.loads(read(f))
deps={}
for lock in sorted(root.glob('src/*/packages.lock.json')):
 for group in js(lock)['dependencies'].values():
  for name,detail in group.items():
   if detail['type']=='Project':continue
   pair=(name,detail['resolved'])
   e=deps.setdefault(pair,dict(name=name,version=pair[1],projects=[],kind=detail['type'],contentHash=detail['contentHash']))
   assert e['contentHash']==detail['contentHash']
   if lock.parent.name not in e['projects']:e['projects'].append(lock.parent.name)
for name in ['Microsoft.NETCore.App.Runtime.win-x64','Microsoft.WindowsDesktop.App.Runtime.win-x64']:
 deps[name,'10.0.16']=dict(name=name,version='10.0.16',kind='runtime pack',projects=['Desktop','Engine'] if name.startswith('Microsoft.NETCore') else ['Desktop'])
blocks={}
for key,item in sorted(deps.items()):
 name,v=key
 folder=pkg/name.lower()/v
 meta=js(folder/'.nupkg.metadata')
 if 'contentHash' in item:assert item['contentHash']==meta['contentHash'],key
 item['contentHash']=meta['contentHash']
 item['nuget']='https://www.nuget.org/packages/'+name+'/'+v
 signed=next(folder.glob('*.nupkg'))
 with signed.open('rb') as f:actual=base64.b64encode(hashlib.file_digest(f,'sha512').digest()).decode()
 assert actual==read(next(folder.glob('*.sha512'))).strip()
 item['archiveSHA512']=actual
 tree=ET.parse(next(folder.glob('*.nuspec'))).getroot()
 for n in tree.iter():n.tag=n.tag.split('}')[-1]
 spec=tree.find('metadata')
 item['license']='Apache-2.0' if name=='PdfPig' else 'MIT'
 item['redistributed']=not name.endswith('Metal')
 item['attribution']=spec.findtext('copyright') or spec.findtext('authors') or name
 repo=spec.find('repository')
 if repo is not None and repo.attrib.get('commit'):item['commit']=repo.attrib['commit']
 for f in sorted(folder.iterdir()):
  if not f.is_file() or not any(x in f.name.lower() for x in ['notice','license']):continue
  value=read(f).strip()
  blocks.setdefault(value,[]).append(name+' '+v+'  /  '+f.name)
models=js(root/'assets/models.json')
bank=root/'assets/Voices'
clips=js(bank/'phrases.json')
for item in clips:assert sha(bank/item['name'])==item['sha256']
manifest={'product':'Voz Local Desktop','version':'1.0.0','target':'Windows 11 x64, CPU, AVX2','framework':'net10.0-windows','runtime':'10.0.16 (self-contained)','sdk':'10.0.405','sdkUrl':'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip','sdkSHA512':'0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282',
'windows':['.NET Framework 4.8 (installer)','WASAPI','winsqlite3.dll','Win32 / COM','Microsoft C++ Runtime x64 (vcruntime140.dll, vcruntime140_1.dll, msvcp140.dll)'],
'packages':[deps[key] for key in sorted(deps)],'nugetHashEncoding':'base64','models':models,'bundledModelBytes':sum(m['bytes'] for m in models if m['bundled']),'modelVerification':'SHA-256','voices':{'bank':'Voices/phrases.json','sha256':sha(bank/'phrases.json'),'cachedSentences':len(clips),'profiles':[{'name':k,'em_alex':a,'em_santa':b,'speed':s} for k,a,b,s in [('Profesional',.68,.32,.96),('Amigo',1,0,1.04),('Ejecutivo',.13,.87,1.01)]]},'authenticode':False}
(docs/'manifest.json').write_text(json.dumps(manifest,indent=2,ensure_ascii=False)+'\n',encoding='utf8')
parts=['''Voz Local Desktop 1.0 · Licencias y atribuciones
==================================================
Win-x64. En manifest.json se incluyen identificadores, versiones, revisiones de los modelos, enlaces y huellas.
El software de escritorio y los componentes de inteligencia artificial utilizan CPU. No se distribuye código de entrenamiento.
El instalador utiliza .NET Framework del sistema. Se usan interfaces, tipos de letra, bibliotecas de compatibilidad C++ y SQLite de Windows.
Las bibliotecas de plataforma incluidas en los paquetes de ejecución conservan los términos de sus distribuidores.

COMPONENTES DE LA APLICACIÓN
''']
for item in manifest['packages']:
 if not item['redistributed']:continue
 parts.append(f"{item['name']} {item['version']}   ·   {item['license']}\n{item['attribution']}\n{item['nuget']}")
parts.append('''
Los envoltorios LLamaSharp y Whisper.net contienen backends de llama.cpp y whisper.cpp del equipo ggml.
El paquete de Metal aparece en la restauración transitiva y no se copia a la entrega para Windows.
El runtime de Windows se incluye de forma autocontenida. Las condiciones y los avisos de sus componentes
figuran al final del archivo. Las referencias a proveedores ajenos en avisos oficiales no los activan.

MODELOS DE INFERENCIA
''')
for m in models:
 parts.append(m['name']+' · '+m['license']+' · '+('incluido' if m['bundled'] else 'opcional, sin distribuir')+'\n'+m['url'])
parts.append('''
Qwen Team / Alibaba Cloud · Qwen2.5 Instruct. GGUF Q4_K_M de los autores. Apache License 2.0.
OpenAI · Whisper. Conversión GGML multilingüe de ggerganov/whisper.cpp, Q5_1. MIT.
hexgrad · Kokoro-82M. Versión ONNX de onnx-community. Estilos em_alex y em_santa.
Modelo, estilos y vocabulario bajo Apache License 2.0. Se usan los archivos publicados sin modificar.
La combinación lineal de estilos se realiza al generar el audio. Frases locales generadas con estas voces
y con Dave, sin imitación específica de personas ni personajes.
rhasspy / piper-voices · es_ES-davefx-medium y configuración. El repositorio declara MIT.
Datos de voz davefx y base de ajuste MRD, bajo CC0 según la ficha del autor.
Se ejecuta el grafo ONNX con fonetización propia. No se empaquetan el ejecutable Piper ni eSpeak.
https://huggingface.co/rhasspy/piper-voices
https://huggingface.co/rhasspy/piper-voices/blob/main/es/es_ES/davefx/medium/MODEL_CARD
https://huggingface.co/hexgrad/Kokoro-82M
https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX

Tipografía Bitstream Vera incrustada en el manual. Copyright (c) 2003 by Bitstream, Inc.
Los clips de evaluación de terceros no se distribuyen como parte de la aplicación.
''')
def add(title,value):
 parts.append('\n'+'='*72+'\n'+title+'\n'+'='*72+'\n\n'+value)
for key,caption in [('Apache','Apache License 2.0 · Kokoro, Qwen y sus conversiones'),('pdfpig','PdfPig · LICENSE y avisos de datos asociados'),('naudio','NAudio'),('llamasharp','LLamaSharp'),('llama.cpp','llama.cpp y whisper.cpp · ggml'),('whisper-openai','Whisper · OpenAI')]:
 add(caption,read(static/(key+'.txt')))
add('Piper Voices · MIT · rhasspy y colaboradores de piper-voices', 'MIT License\n\nPermission is hereby granted' + read(static/'whisper-openai.txt').split('Permission is hereby granted',1)[-1])
add('Datos de Dave · CC0 1.0 Universal',read(static/'VCSL.txt'))
add('Bitstream Vera',read(static/'bitstream-vera-license.txt'))
for value,names in blocks.items():add('\n'.join(names),value)
(docs/'THIRD_PARTY_LICENSES.txt').write_text('\n\n'.join(parts)+'\n',encoding='utf8')
print('Paquetes',len(deps),'Pesos incluidos',manifest['bundledModelBytes'],'Frases',len(clips))
