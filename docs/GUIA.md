# Voz Local · Guía de uso y compilación

Aplicación local en español para Windows 11 x64. El acceso recomendado para uso diario es `JARVIS_Setup_x64.exe`. Los documentos y capturas se encuentran en [docs](.). La primera ejecución deja cerrado el micrófono hasta que se habilita expresamente.

## Uso

* Ejecuta el instalador, elige una carpeta vacía y abre la aplicación. Para probarla sin instalar, extrae la carpeta JARVIS del ZIP portátil y ejecuta su archivo JARVIS.exe. Conserva Engine, Models, Voices y las bibliotecas junto al ejecutable.
* El perfil Equilibrado usa Whisper Base Q5_1, Qwen 2.5 1.5B Instruct Q4_K_M y Kokoro cuantizado. Dave también está incluido. La opción Lite utiliza Dave y aprovecha los pesos pequeños si se han descargado. Calidad utiliza Whisper Small si está disponible y hay recursos.
* Elige una salida, calibra el micrófono y da dos palmadas. También puedes usar Ctrl + Alt + J y escribir. Para parar usa Esc o Ctrl + Alt + S. La X oculta la ventana. El menú de la bandeja permite salir.
* La memoria se conserva en %LOCALAPPDATA%\JarvisDesktop, también para la versión portátil. La descarga de pesos opcionales requiere acción explícita. Las funciones locales no necesitan una conexión a Internet ni credenciales.
* Los binarios propios no están firmados. Verifica su procedencia y conserva las protecciones de Windows. No se incluye un modelo de palabra de activación. La sensibilidad a las palmadas depende del recinto y del micrófono.

## Compilación para desarrolladores

La compilación se probó en Windows 11 x64 con .NET Framework del sistema. No necesitas instalar herramientas de desarrollo para usar el programa publicado.

1. Extrae JARVIS_Source.zip en una ruta local corta. Abre la carpeta con Jarvis.slnx.
2. Ejecuta `build\Build.cmd`. También admite una ruta de destino vacía como primer argumento. Por ejemplo, desde una terminal situada en el proyecto, `build\Build.cmd "C:\Mis compilaciones\JARVIS-1"`.
3. El constructor usa el compilador de arranque de .NET Framework y descarga el SDK de .NET fijado si falta en su caché de %LOCALAPPDATA%\JarvisBuild. Restaura NuGet con los archivos packages.lock.json y valida el contenido de los modelos. La primera compilación necesita Internet. El constructor no instala el SDK globalmente ni cambia la política de PowerShell.
4. Se ejecutan pruebas, se publican los procesos autocontenidos y se crea el instalador. La prueba del instalador usa claves aisladas en HKCU y accesos directos de prueba. Sin argumentos, la salida está en dist con una fecha en el nombre. Las compilaciones de desarrollo quedan en la caché local.
5. El segundo argumento permite dividir la compilación en `stage`, `bundle` y `source`, en ese orden, con el mismo destino. Las fuentes incluyen la documentación y las frases WAV preconstruidas para no depender de Python al compilar.

El usuario final no necesita Python. Para repetir las evaluaciones de audio y el PDF se usó Python 3.14 con las versiones de [qa/requirements.txt](../qa/requirements.txt). Consulta [QA](Informe_QA.md), [Rendimiento](Informe_Rendimiento.md), [decisiones](DECISIONES.md), [pruebas reproducibles](REPRODUCIR_QA.md), [bitácora](PROGRESO.md) y [licencias](THIRD_PARTY_LICENSES.txt).

## Estructura

| Carpeta | Contenido |
|---|---|
| src/Desktop | Ventanas WPF, HUD, bandeja, primera configuración y diagnóstico |
| src/Core | Estado, audio WASAPI, herramientas tipadas, permisos, SQLite e inferencia |
| src/Engine | Procesos locales de ONNX Runtime, whisper.cpp y llama.cpp |
| src/Shared | Contratos, pronunciación y normalización del español |
| src/Setup | Instalación por usuario y desinstalación sin elevación |
| tests | Pruebas .NET de comandos, permisos, audio e integración |
| assets | Catálogo de modelos, banco de frases y textos originales de licencia |
| qa | Evaluaciones reproducibles y metadatos de las muestras |
| build | Constructor, empaquetador, icono y manual |
| docs/evidencia | Resultados locales sin grabaciones ambientales ni bases de usuario |
