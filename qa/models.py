"""Verifica los modelos de QA. Solo --download obtiene los que falten."""
from pathlib import Path
from urllib.parse import urlsplit
import argparse
import hashlib
import json
import os
import subprocess
import tempfile


def verify(file, entry):
    if file.is_symlink() or not file.is_file() or file.stat().st_size != entry['bytes']:
        raise ValueError(f"Tamaño o archivo incorrecto · {file.name}")
    with file.open('rb') as stream:
        actual = hashlib.file_digest(stream, 'sha256').hexdigest()
    if actual != entry['sha256']:
        raise ValueError(f"Huella incorrecta · {file.name}")


def download(entry, file):
    url = urlsplit(entry['url'])
    expected = f"/{entry['repo']}/resolve/{entry['revision']}/{entry['file']}"
    if url.scheme != 'https' or url.netloc != 'huggingface.co' or url.path != expected:
        raise ValueError(f"URL sin fijar · {entry['name']}")
    curl = Path(os.environ['SystemRoot'])/'System32'/'curl.exe'
    with tempfile.TemporaryDirectory(dir=file.parent) as scratch:
        part = Path(scratch)/'modelo.part'
        subprocess.run(
            [str(curl), '-q', '--proto', '=https', '--proto-redir', '=https',
             '--fail', '--location', '--retry', '3', '--show-error',
             '--max-filesize', str(entry['bytes']), '--output', str(part), entry['url']],
            check=True, creationflags=subprocess.CREATE_NO_WINDOW)
        verify(part, entry)
        part.rename(file)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--download', action='store_true',
                        help="Obtiene pesos de prueba que falten, incluidos los opcionales.")
    parser.add_argument('--bundled', action='store_true',
                        help="Comprueba solo los pesos de la distribución.")
    opts = parser.parse_args()
    directory = Path(os.environ.get('JARVIS_MODELS', Path(os.environ['LOCALAPPDATA'])/'JarvisBuild'/'models'))
    if opts.download:
        directory.mkdir(parents=True, exist_ok=True)
    manifest = Path(__file__).resolve().parents[1]/'assets'/'models.json'
    for entry in json.loads(manifest.read_text(encoding='utf-8')):
        if opts.bundled and not entry['bundled']:
            continue
        if Path(entry['name']).name != entry['name']:
            raise ValueError("Nombre de modelo no válido.")
        file = directory/entry['name']
        if not file.exists() and opts.download:
            download(entry, file)
        verify(file, entry)
        print("OK", file.name, entry['bytes'], flush=True)


if __name__ == "__main__":
    main()
