"""Ensaya la versión portátil en una carpeta temporal con espacios y acentos."""
import hashlib,json,os,subprocess,sys,tempfile,time,zipfile
from pathlib import Path

def main():
    if os.name!='nt':
        raise SystemExit("Este ensayo necesita Windows.")
    release=Path(sys.argv[1]).resolve()
    output=Path(__file__).resolve().parents[1]/'docs'/'evidencia'
    cache=Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'/'qa'
    cache.mkdir(parents=True,exist_ok=True)
    assert not cache.is_symlink() and not cache.is_junction()
    digests={}
    for row in (release/'ARCHIVOS_SHA256.tsv').read_text('utf-8').splitlines():
        sha,size,rel=row.split('\t')
        digests['JARVIS/'+rel]=(sha,int(size))
    result={}
    with tempfile.TemporaryDirectory(prefix='Portátil de prueba ',dir=cache) as destination:
        folder=Path(destination).resolve()
        assert folder.parent==cache.resolve()
        started=time.monotonic()
        with zipfile.ZipFile(release/'JARVIS_Portable.zip') as z:
            assert len(z.infolist())==len(digests) and set(z.namelist())==set(digests)
            for name in z.namelist():
                path=folder/name
                assert ':' not in name and '\\' not in name and path.resolve().is_relative_to(folder/'JARVIS')
                assert not path.exists() and z.getinfo(name).file_size==digests[name][1]
                path.parent.mkdir(parents=True,exist_ok=True)
                content=hashlib.sha256()
                with z.open(name) as f,path.open('xb') as d:
                    while block:=f.read(262144):
                        content.update(block)
                        d.write(block)
                assert content.hexdigest()==digests[name][0]
        result.update(files=len(digests),extraction_s=round(time.monotonic()-started,3))
        started=time.monotonic()
        binary=folder/'JARVIS'/'JARVIS.exe'
        proc=subprocess.run([str(binary),'--verificar-paquete'],cwd=folder,timeout=180,
                            creationflags=subprocess.CREATE_NO_WINDOW,check=True)
        result.update(exitCode=proc.returncode,validation_s=round(time.monotonic()-started,3))
        assert {'JARVIS/'+p.relative_to(binary.parent).as_posix() for p in binary.parent.rglob('*') if p.is_file()}==set(digests)
    result.update(cleaned=not folder.exists())
    output.mkdir(parents=True,exist_ok=True)
    (output/'portatil.json').write_text(json.dumps(result,indent=2),'utf-8')
    print(json.dumps(result))
if __name__=='__main__':main()
