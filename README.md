# Voz Local

A Spanish voice assistant for Windows 11 that works without the cloud. Speech recognition, the language model and the voice all run on an ordinary laptop with 8 GB of RAM and no dedicated graphics card.

[Versión en español](README.es.md)

![Microphone settings with clap detection](docs/screenshots/microphone.png)

## The problem

Most voice assistants send your audio to a server and struggle offline. I wanted one that keeps everything on the computer and still answers on modest hardware: an AMD Ryzen 3 4300U.

## What it does

- Wakes up with **two claps** or a keyboard shortcut, then listens for a request in Spanish.
- Opens and controls Windows apps, finds files, sets reminders and runs routines.
- Understands direct commands with rules first and uses a local language model for open questions.
- Asks for permission by area. The microphone stays closed until the user turns it on.
- Keeps its history in a local SQLite database that the user can export or delete.

## How it is built

| Part | Technology |
|---|---|
| Interface | C#, .NET 10, WPF |
| Speech to text | whisper.cpp through Whisper.net |
| Language model | Qwen 2.5 1.5B on llama.cpp through LLamaSharp |
| Voice | Kokoro and Piper voices on ONNX Runtime |
| Audio | WASAPI through NAudio, with custom clap and speech detection |

Heavy models run in separate helper processes that close when idle, so memory goes back to Windows.

## Results

My own test report from December 2026 records 118 core checks, 32 integration checks and 35 desktop checks, plus three one-hour stability runs. See the [quality report](docs/Informe_QA.md), [performance report](docs/Informe_Rendimiento.md) and [design decisions](docs/DECISIONES.md), all in Spanish.

## Build

On Windows 11 x64, run `build\Build.cmd`. The first build downloads the pinned .NET SDK and the models. The [guide](docs/GUIA.md) covers use and build options.

## Status

Personal project, version 1.0. The programs are not code-signed. An earlier working name still appears in the PDF manual, internal identifiers and file names.

Third-party licenses are in [THIRD_PARTY_LICENSES.txt](docs/THIRD_PARTY_LICENSES.txt).

---
© 2026 Deyson Loroña. Published for portfolio review. All rights reserved: no permission is granted to copy, sell or redistribute this work. This applies to my own code; third-party components keep their licenses.
