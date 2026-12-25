"""Comprueba la entrega completa y la correspondencia del ZIP de fuentes con el proyecto."""
from pathlib import Path, PurePosixPath
import argparse
import hashlib
import json
import zipfile


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def relative(file):
    name = PurePosixPath(file)
    require(not name.is_absolute() and ".." not in name.parts and "\\" not in file
            and ":" not in file and name.as_posix() == file, f"Ruta incorrecta · {file}")
    return name


def files(folder):
    items = set()
    for path in folder.rglob("*"):
        require(not path.is_symlink() and not path.is_junction(), f"Enlace · {path.name}")
        if path.is_file():
            items.add(path.relative_to(folder).as_posix())
    return items


def check(folder, source):
    catalog = {}
    for row in (folder/"ARCHIVOS_SHA256.tsv").read_text(encoding="utf-8-sig").splitlines():
        sha, size, name = row.split("\t")
        path = folder/"JARVIS"/relative(name)
        require(name not in catalog, f"Entrada duplicada · {name}")
        require(path.stat().st_size == int(size) and digest(path) == sha, f"Binario modificado · {name}")
        catalog[name] = sha
    require(set(catalog) == files(folder/"JARVIS"), "No coincide el contenido de JARVIS")
    sums = {}
    for line in (folder/"SHA256SUMS.txt").read_text(encoding="ascii").splitlines():
        sha, name = line.split("  ", 1)
        require(name not in sums and digest(folder/relative(name)) == sha, f"Huella de entrega · {name}")
        sums[name] = sha
    expected = {f.name for f in folder.iterdir() if f.is_file() and f.name != "SHA256SUMS.txt"}
    expected.update("evidencia/" + f for f in files(folder/"evidencia"))
    require(set(sums) == expected, "La lista de huellas no cubre toda la entrega")
    needed = {"JARVIS_Setup_x64.exe", "JARVIS_Portable.zip", "JARVIS_Source.zip", "Manual_Usuario.pdf",
              "Informe_QA.md", "Informe_Rendimiento.md", "THIRD_PARTY_LICENSES.txt", "manifest.json",
              "DECISIONES.md", "ARCHIVOS_SHA256.tsv"}
    require(needed.issubset(sums), "Faltan entregables")
    with zipfile.ZipFile(folder/"JARVIS_Source.zip") as archive:
        names = set()
        for entry in archive.infolist():
            path = relative(entry.filename)
            require(path.parts[0] == "JARVIS_Source" and len(path.parts) >= 2, "Carpeta de fuentes incorrecta")
            rel = PurePosixPath(*path.parts[1:])
            require(str(rel) not in names, f"Fuente duplicada · {rel}")
            names.add(str(rel))
            require(not set(rel.parts).intersection({"bin", "obj", ".git", ".vs", "__pycache__"}), f"Directorio ajeno · {rel}")
            require(rel.suffix.lower() not in {".exe", ".dll", ".bin", ".onnx", ".gguf", ".pdb",
                ".zip", ".sqlite", ".db", ".env", ".pyc", ".partial", ".log"}, f"Archivo no previsto · {rel}")
            data = archive.read(entry)
            if source:
                require(data == (source/rel).read_bytes(), f"Fuente diferente · {rel}")
            if rel.parts[0] == "docs" and len(rel.parts) > 1:
                key = PurePosixPath(*rel.parts[1:]).as_posix()
                if key in sums:
                    require(hashlib.sha256(data).hexdigest() == sums[key], f"Documento diferente · {rel}")
            if rel.suffix.lower() in {".cs", ".txt", ".json", ".md", ".csv", ".xaml", ".cmd", ".csproj", ".py"}:
                require(b"c:" + b"/users/" not in data.lower().replace(b"\\", b"/"),
                        f"Ruta personal absoluta · {rel}")
        for name in ["README.md", "global.json", "Directory.Build.props", "Jarvis.slnx",
                     "NuGet.Config", "build/Build.cmd", "build/Builder.cs", "src/Desktop/MainWindow.xaml",
                     "src/Core/Assistant.cs", "src/Engine/Program.cs", "src/Setup/Program.cs",
                     "tests/CoreTests.cs", "assets/models.json", "qa/metrics.py", "docs/Informe_QA.md"]:
            require(name in names, f"Falta una fuente · {name}")
        for project in ["src/Core", "src/Desktop", "src/Engine", "src/Shared", "tests"]:
            require(project + "/packages.lock.json" in names, f"Falta el bloqueo de {project}")
        require(sum(n.lower().endswith(".wav") for n in names) == 144, "Banco de frases incompleto")
        if source:
            included = {"README.md", ".gitignore", "global.json", "Directory.Build.props", "Jarvis.slnx", "NuGet.Config"}
            for top in ["build", "src", "qa", "docs", "assets", "tests"]:
                for path in (source/top).rglob("*"):
                    rel = path.relative_to(source)
                    if set(rel.parts).intersection({"bin", "obj", ".vs", ".git", "__pycache__", ".pytest_cache", "win-x86", "win-arm64"}):
                        continue
                    if path.is_file() and rel.suffix.lower() not in {".user", ".pdb", ".lib", ".exp", ".pyc", ".sqlite", ".partial"}:
                        included.add(rel.as_posix())
            require(included == names, f"Diferencias en inventario de fuentes · {sorted(included ^ names)[:8]}")
    return {"verified": True, "files": len(catalog), "checksums": len(sums),
            "sourceFiles": len(names), "comparedSource": bool(source),
            "setupSHA256": sums["JARVIS_Setup_x64.exe"], "portableSHA256": sums["JARVIS_Portable.zip"],
            "sourceSHA256": sums["JARVIS_Source.zip"], "desktopSHA256": catalog["JARVIS.exe"]}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--source", type=Path)
    args = parser.parse_args()
    print(json.dumps(check(args.folder.resolve(), args.source.resolve() if args.source else None), indent=2))
