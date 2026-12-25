# Cómo repetir las pruebas en Windows 11 x64

Esta guía es para quien quiera verificar o modificar las fuentes. Para usar el asistente basta con el instalador o con extraer la versión portátil. La aplicación publicada no ejecuta Python.

## Entorno de desarrollo

Abre PowerShell en la raíz de las fuentes extraídas, donde se encuentra `Jarvis.slnx`. Usa una ruta local corta con espacio para el SDK, los paquetes, las muestras y varias copias de los binarios. La primera compilación descarga sus entradas verificadas. Usa un destino vacío. El constructor de Windows está en `build\Builder.cs` y el script de entrada en `build\Build.cmd`.

```powershell
$work = Join-Path $env:LOCALAPPDATA 'JarvisBuild'
$release = Join-Path $work ('comprobacion-' + (Get-Date -Format yyyyMMdd-HHmmss))
& .\build\Build.cmd $release
if ($LASTEXITCODE) { throw 'No se completó la compilación' }
$env:DOTNET_ROOT = Join-Path $work 'sdk'
$env:DOTNET_CLI_HOME = Join-Path $work 'home'
$env:NUGET_PACKAGES = Join-Path $work 'packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$dotnet = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
$qaRoot = Join-Path $work 'qa'
$env:JARVIS_QA_HOME = Join-Path $release 'JARVIS'
$env:JARVIS_ENGINE = Join-Path $env:JARVIS_QA_HOME 'Engine\Jarvis.Engine.exe'
$env:JARVIS_MODELS = Join-Path $work 'models'
$testDir = Join-Path $work 'tests-repro'
$tests = Join-Path $testDir 'Jarvis.Tests.exe'
& $dotnet build tests\Tests.csproj -c Release --no-restore -p:SelfContained=true -m:1 -o $testDir
if ($LASTEXITCODE) { throw 'No se compilaron las pruebas' }
& $tests
```

El modo sin argumentos usa ubicaciones temporales. No confirma órdenes de apagado, reinicio ni borrado de datos personales. Las comprobaciones de integración y las muestras de sonido se ejecutan por separado.

## Cálculo de los informes y paquetes

En la máquina de evaluación se usó Python 3.14 x64 para los análisis opcionales. Elige un intérprete local de desarrollo con las bibliotecas de `qa\requirements.txt`. El cálculo de los indicadores ya incluidos usa solo la biblioteca estándar. Ejecuta los scripts desde la raíz del proyecto y sin la opción de optimización de Python, porque las pruebas de integridad incluyen aserciones.

```powershell
$env:PYTHONUTF8 = '1'
$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '2'
python qa\metrics.py
python qa\validate_release.py $release
python qa\portable.py $release
```

La última pareja de scripts comprueba el paquete creado y actualiza `docs\evidencia\paquete.json` y `portatil.json` en la copia de trabajo. El instalador ya ejecutó su prueba aislada en la compilación. Para repetirla sin instalar en la cuenta utiliza el siguiente modo.

```powershell
$p = Start-Process -FilePath (Join-Path $release 'JARVIS_Setup_x64.exe') -ArgumentList '--verificar-instalador' -WindowStyle Hidden -PassThru -Wait
$p.ExitCode
```

El resultado esperado es cero. Consulta el último `install.log` de las carpetas `install-*` en `$qaRoot`. El modo de prueba utiliza ramas temporales de HKCU, destinos de prueba para los accesos directos y un directorio aislado. No modifica las opciones de seguridad de Windows.

## Muestras y modelos para comparación

La caché de desarrollo está en `%LOCALAPPDATA%\JarvisBuild`. Las pruebas escriben informes en `qa` dentro de esa caché y los sucesivos ensayos pueden sustituir los informes anteriores. Conserva una copia de los resultados que necesites comparar. Para repetir todo el conjunto se necesitan los pesos opcionales de Lite, Calidad y Ald. El primer comando solo verifica los pesos incluidos. El segundo permite descargar los que falten del manifiesto para los ensayos. No cambia los modelos instalados en el perfil personal. Los programas que preparan datos descargan las muestras de las fuentes que se citan en el [informe de QA](Informe_QA.md).

```powershell
python qa\models.py --bundled
python qa\models.py --download
python qa\fetch_audio.py
python qa\prepare_claps.py coherent
python qa\prepare_claps.py challenge
python qa\room.py
python qa\room.py hold
python qa\extra_audio.py
python qa\engines.py tts asr llm
python qa\spanish.py
python qa\prompts.py
python qa\test_fleurs.py
python qa\prepare_negatives.py
```

La primera ejecución de `spanish.py` mide las 28 síntesis. Las posteriores reutilizan los WAV disponibles. Para una medición desde cero usa una caché de pruebas limpia. No mezcles los WAV de ejecuciones con la opción `full` con los de la comparación de dos frases, porque `prepare_negatives.py` procesa los WAV del directorio del motor. Los archivos de Aalto y las respuestas de sala se remuestrean y emparejan en los scripts. El detector de la aplicación procesa las señales resultantes.

```powershell
& $tests claps coherent
& $tests claps coherent holdout
& $tests claps challenge
& $tests claps external
& $tests claps room
& $tests claps room hold
& $tests apps
python qa\observe.py recorrido $tests integration $env:JARVIS_QA_HOME
```

La integración emite por el dispositivo predeterminado una señal y voz a volumen reducido. Las órdenes proceden de muestras reproducibles. El proceso principal inicia los motores locales bajo demanda. `observe.py` agrega el conjunto residente de los procesos derivados, cuenta observaciones de extremos de red y registra el resultado de salida sin guardar direcciones ni puertos. Usa un nombre diferente al del informe interno de cada ensayo.

Dos pruebas opcionales interactúan con el equipo. `& $tests audio` abre y cierra el micrófono y reproduce una señal breve. `& $tests apps open` intenta abrir, minimizar, restaurar y cerrar una Calculadora de prueba. Omite la apertura si ya hay una ventana de CalculatorApp. No uses estas opciones mientras estés realizando una llamada o si necesitas la Calculadora.

## Escritorio y estabilidad

La compilación de pruebas de escritorio se publica en otra carpeta. El producto normal no expone estas entradas. El código de instrumentación está en `src\Desktop\Qa*.cs`. El símbolo de pruebas habilita acceso interno al origen de audio reproducible. Las pruebas utilizan una base distinta de la cuenta personal y ventanas fuera de pantalla.

```powershell
$ui = Join-Path $work 'escritorio-repro'
& $dotnet publish src\Desktop\Desktop.csproj -c Release -r win-x64 --no-restore -p:JarvisQA=true --self-contained true -m:1 -o $ui
if ($LASTEXITCODE) { throw 'No se publicó la interfaz de QA' }
$hud = Join-Path $ui 'JARVIS.exe'
python qa\observe.py vistas-tree $hud --qa render
python qa\observe.py flujo-tree $hud --qa flows
python qa\observe.py activation-tree $hud --qa wake
```

* `render` recorre las páginas y genera imágenes de referencia. `flows` interactúa con los controles, guarda rutinas, reproduce un saludo y cancela una conversación. `wake` necesita las veinte parejas del canal 03 creadas por `room.py hold`.
* La prueba de 60 minutos requiere entrada de audio disponible, batería suficiente y que Windows permanezca activo. Mantiene la captura abierta y cuenta eventos sin guardar audio ni transcribir. Ejecuta consultas directas por texto cada cinco minutos. El archivo `stability.csv` contiene las observaciones. Las parejas ambientales carecen de etiqueta.
* Ejecuta las pruebas por separado si quieres comparar latencias. La carga del sistema, la energía disponible, el controlador de audio, el estado de la caché y la presión de memoria influyen en los tiempos. Revisa los códigos de salida y los registros incluso cuando haya datos parciales.

```powershell
$soak = Start-Process -FilePath $hud -ArgumentList '--qa','soak','revision' -WindowStyle Hidden -PassThru -Wait
$soak.ExitCode
Get-Content (Join-Path $qaRoot 'soak-revision\run.txt') -Tail 4 -Encoding UTF8
```

Los datos publicados en `docs\evidencia` son una selección revisada de los resultados de la máquina de prueba. No publiques bases SQLite, audios privados, perfiles personales ni trazas de error que revelen rutas locales. Para reproducir los cálculos de otra selección, conserva el esquema y los nombres de archivo de dicha carpeta y pasa su ruta a `python qa\metrics.py`.
