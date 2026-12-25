# Voz Local

Asistente de voz en español para Windows 11 que funciona sin la nube. El reconocimiento de voz, el modelo de lenguaje y la voz se ejecutan en una laptop común con 8 GB de RAM y sin tarjeta gráfica dedicada.

[English version](README.md)

![Ajustes de micrófono con detección de palmadas](docs/screenshots/microphone.png)

## Qué hace

- Se activa con **dos palmadas** o un atajo de teclado y escucha la orden.
- Abre y controla aplicaciones de Windows, busca archivos, crea recordatorios y ejecuta rutinas.
- Resuelve las órdenes directas con reglas y usa un modelo local para las preguntas abiertas.
- Pide permiso por área. El micrófono permanece cerrado hasta que el usuario lo habilita.
- Guarda el historial en una base SQLite local que se puede exportar o borrar.

## Cómo está hecho

C#, .NET 10 y WPF para la interfaz; whisper.cpp para la transcripción; Qwen 2.5 1.5B sobre llama.cpp para el lenguaje; Kokoro y Piper sobre ONNX Runtime para la voz; WASAPI para el audio.

Lee la [guía de uso y compilación](docs/GUIA.md), el [informe de calidad](docs/Informe_QA.md), el [informe de rendimiento](docs/Informe_Rendimiento.md) y las [decisiones técnicas](docs/DECISIONES.md).

## Estado

Proyecto personal, versión 1.0. Los programas no tienen firma digital. Un nombre de trabajo anterior sigue apareciendo en el manual PDF, los identificadores internos y los nombres de archivo.

---
© 2026 Deyson Loroña. Publicado como portafolio. Todos los derechos reservados: no se autoriza copiar, vender ni redistribuir este trabajo. Se aplica a mi código; los componentes de terceros conservan sus licencias.
