# Voz Local Desktop 1.0 · Informe de calidad

**Windows 11 Home x64, compilación 26300 · AMD Ryzen 3 4300U · 20 a 23 de diciembre de 2026**

Se construyeron un instalador por usuario, una versión portátil autocontenida y un paquete de fuentes. Los binarios se ejecutaron en Windows. Las pruebas cubren la ruta local con modelos reales. La aceptación acústica por Deyson en su ubicación habitual sigue abierta. La palabra de activación permanente no está incluida.

## Qué se comprobó

| Área | Resultado y alcance | Evidencia |
|---|---|---|
| Compilación | .NET 10.0.405, paquetes bloqueados, Release win-x64. Las 118 comprobaciones pasaron. Incluyen análisis de frases, memoria, permisos, archivos, DSP y VAD. | [Núcleo](evidencia/nucleo.txt) |
| Integración | 32 comprobaciones con entrada PCM reproducible, salida WASAPI, Whisper, Kokoro, Dave, Qwen y SQLite. Se canceló una inferencia y se verificó la terminación de los auxiliares. | [Recorrido](evidencia/integration.json) |
| Escritorio | 35 comprobaciones de interacción WPF. Se recorrieron siete pasos de bienvenida, se guardaron las tres rutinas de ejemplo, se editó una y se ejecutó la de hora y fecha. Se comprobaron el modo compacto, la privacidad y la parada durante la generación. | [Interacciones](evidencia/flujo.json) |
| Vistas | Se renderizaron el HUD con diez capas, su versión compacta y diez secciones de ajustes. La prueba de vistas fuerza algunos estados gráficos para inspeccionarlos. La reacción al sonido se comprobó por separado. | [Paneles](evidencia/paneles.txt) |
| Captura física | Dos aperturas y dos cierres, con datos en ambas aperturas. Una entrada y una salida activas. La reproducción breve produjo 16 niveles crecientes en tiempo y distintos de cero. El nivel final fue cero. | [Dispositivos](evidencia/dispositivos.txt) |
| Estabilidad | Tres ensayos completos de una hora y uno parcial. La revisión entregada tuvo 241 observaciones, entrada activa en todas, ningún auxiliar de IA en espera y cierre limpio. | [Serie de la revisión](evidencia/estabilidad-revision.csv), [cierre](evidencia/estabilidad-revision.txt) |
| Windows | Índice de 145 programas. Se abrió una Calculadora real, se verificó la ventana, se minimizó y restauró. Se solicitó el cierre normal y se confirmó después que ya no quedaba el proceso. | [Catálogo](evidencia/catalogo.txt), [Calculadora](evidencia/calculadora.txt) |
| Instalación | Escritura de los 665 archivos, comprobación de huellas, dos accesos resueltos, opción de inicio y registro de desinstalación en ubicaciones de prueba. Arranque y diagnóstico WPF desde el directorio instalado. | [Registro](evidencia/instalador.txt) |
| Reversión | Un modelo alterado con igual longitud se rechazó por su huella. Una instalación interrumpida deshizo lo escrito. Se protegió una carpeta no vacía. Al desinstalar se conservaron un documento ajeno y un WAV modificado. | [Registro](evidencia/instalador.txt) |
| Portátil | Se extrajo el ZIP en una ruta temporal con espacios y acentos. El ejecutable devolvió 0 en su diagnóstico y conservó el inventario de archivos. Se retiró la copia temporal. | [Extracción](evidencia/portatil.json) |
| Formato de distribución | Cabeceras MZ y PE32+ AMD64, subsistema de Windows para aplicación e instalador. El ZIP incrustado coincide con el portátil mediante SHA-256. Se revisaron el inventario, los ocho componentes de modelos y los 144 WAV. Los tres ejecutables propios carecen de firma. | [Paquete](evidencia/paquete.json), [Authenticode](evidencia/firmas.txt) |

Las pruebas de instalación usaron directorios de escritorio e Inicio aislados y subclaves temporales bajo HKCU. No hay instalación permanente en la cuenta como efecto de QA. El instalador normal usa las carpetas reales del usuario. El desinstalador conserva la memoria personal y puede dejar una copia temporal pequeña de su propio ejecutable en la carpeta temporal de Windows.

## Recorrido de voz de extremo a extremo

1. Se creó una base local temporal, sin permisos de lanzamiento, Internet ni control del sistema. La fuente de pruebas entrega los mismos eventos de entrada que la captura. Para este ensayo, las muestras proceden de archivos con licencia y síntesis local.
2. Se enviaron tres palmadas individuales a un segundo de distancia y dos parejas. Los siete impulsos completaron la calibración. Durante el desarrollo se corrigió el bloqueo de tres segundos que interfería con este ejercicio.
3. Se reprodujo una pareja con 420 ms de separación en paquetes de 20 ms a tiempo real. El núcleo solicitó mostrar la ventana, reprodujo el aviso y saludó con un WAV neuronal. Se inyectaron más palmadas y habla durante la reproducción. En semidúplex no hubo un segundo despertar.
4. Tras el saludo se introdujo «Dime la hora, por favor» sintetizado con Dave y remuestreado a 16 kHz. El detector delimitó la intervención y Whisper Base produjo una frase que el intérprete clasificó como consulta de hora. El reloj de Windows dio la respuesta. La respuesta hablada pasó por WASAPI.
5. Se desactivó la captura, se consultó la RAM sin iniciar IA, se rechazó una apertura sin permiso, se tradujo una frase con Qwen y se interrumpió otra generación. Se verificó la recuperación de una voz con una copia local válida y la persistencia del micrófono desactivado.

La ruta física del micrófono y la ruta completa de la orden se probaron por separado. Nadie dictó esa frase desde la posición de Deyson. El bloqueo de eco se comprobó por estado e inyección de audio. No se midió el eco de todas las combinaciones de altavoz y sala. La interrupción hablada es opcional y está pensada para auriculares. En altavoces se recomienda Esc o Ctrl + Alt + S.

## Doble palmada

Una prueba positiva exige exactamente un evento. En las negativas se cuenta cada archivo con una o más activaciones. No se suman las repeticiones de un mismo conjunto de negativos. El detector predeterminado usa sensibilidad 55 y una ventana de 180 a 850 ms. Se analizan ataque, ruido, espectro, relación entre picos, cresta, energía residual y repetición mecánica. Se espera aproximadamente 330 ms desde el segundo máximo para rechazar una tercera palmada rápida.

| Prueba | Aciertos | Porcentaje | Interpretación |
|---|---:|---:|---|
| Primera evaluación de las personas 11 a 17 | 464/493 | 94,12 % | Se inspeccionó durante el desarrollo. [Resultado original](evidencia/previas/original-holdout.json) |
| Mezclas principales, personas 1 a 10 | 698/704 | 99,15 % | [Desarrollo](evidencia/clap-same-development.json) |
| Mezclas principales, personas 11 a 17 | 485/493 | 98,38 % | [Segundo grupo](evidencia/clap-same-holdout.json) |
| Mismos eventos con otro micrófono, cuantización y mezcla | 1.181/1.197 | 98,66 % | [Prueba de canal](evidencia/clap-challenge.json) |
| Muestras VCSL de ataques breves y extendidos | 210/210 | 100 % | Diez grabaciones reutilizadas a cinco intervalos. Se ajustó el detector tras obtener [60/210](evidencia/previas/external-first.json). [Repetición](evidencia/external.json) |
| Reverberación medida, antes de la corrección | 256/440 | 58,18 % | Las colas acústicas largas producían rechazos. [Resultado inicial](evidencia/previas/room-first.json) |
| Misma sala, tras modelar la caída de energía | 422/440 | 95,91 % | [Ajuste](evidencia/room.json) |
| Segunda selección de la misma sala | 419/440 | **95,23 %** | 21 omisiones. El peor canal dio 16/20. [Resultados](evidencia/room-hold.json) |

La última selección usa 880 palmadas distintas de las 880 de la primera selección de sala, con otra semilla y el canal auditivo opuesto. [Comprobación de separación](evidencia/separacion-sala.json). Comparte participantes, sala y material de origen con otras pruebas. La reverberación procede de una medición real y se aplicó digitalmente. Las parejas se reconstruyeron. El 95 % se superó en ese conjunto concreto por una sola detección sobre las 418 necesarias. Falta verificar la tasa con el micrófono y la habitación de uso cotidiano.

### Falsas activaciones y fallos conocidos

* No se activó en 169 palmadas simples ni en 169 triples a 270 ms. Una tercera palmada tardía puede llegar después de la decisión.
* Se probaron 192 archivos de contraste, unos 987 segundos. Hubo cero activaciones en la última ejecución. Se incluyeron 19 de teclado, 24 de ratón, 15 de aplausos, 23 de golpes en madera, 19 de tos, 14 de risas, 32 de golpes de mesa sintetizados, 32 de música generada y 14 de las voces evaluadas. [Desglose](evidencia/clap-challenge.json). Versiones anteriores reaccionaron a [clics](evidencia/previas/hpDsp/clap-same-development.json) y a [teclado y aplausos](evidencia/previas/dspRoom/clap-same-development.json).
* En la serie adicional se registraron cero activaciones sobre 32 lecturas humanas y diez palmadas individuales de VCSL. No hay un ensayo de conversaciones espontáneas simultáneas con varias personas ni una biblioteca de música comercial.
* En la hora con micrófono físico, la revisión detectó **dos parejas sin etiqueta**. Las dos también aparecen en la ventana de observación de la versión intermedia. La aplicación de prueba contó eventos sin conservar el audio, transcribirlo o ejecutar órdenes. Se desconoce cuántos fueron palmadas intencionales. Es posible que haya despertares por otros sonidos incluso después de calibrar.

### Origen y reproducción de datos

* [Anechoic Handclaps](https://doi.org/10.5281/zenodo.22892926), CC BY 4.0, Aalto University. Los metadatos acreditan a Kyung, Lee · Shih-Yu, Lai · Eloi, Moliner · Nils, Meyer-Kahlen. Se extrajeron 2.540 eventos de 60 ms con ocho canales y 17 participantes. Se remuestrearon a 16 kHz y emparejaron por persona y tipo, con separación de 190 a 840 ms, ruido de 12 a 30 dB y ecos de prueba.
* [Jon Francombe, IoSR Listening Room Multichannel BRIR dataset, 2017](https://doi.org/10.15126/surreydata.00813511), University of Surrey, [CC BY 4.0](https://github.com/IoSR-Surrey/IoSR_ListeningRoom_BRIRs). Se usó la posición de cabeza de cero grados, 22 canales de banda completa, respuesta remuestreada de 48 a 16 kHz y convolución de cada palmada.
* [Versilian Community Sample Library](https://github.com/sgossner/VCSL), CC0. Se mezclaron cortes completos de dos grupos de palmadas sin repetir un archivo dentro de una pareja. [FLEURS](https://huggingface.co/datasets/google/fleurs), Google, CC BY 4.0, subconjunto de prueba de español latinoamericano.
* [ESC-50](https://github.com/karolpiczak/ESC-50), Karol J. Piczak. Se consultó la colección CC BY-NC y se eligieron solo clips cuya atribución individual indica CC0. Las fuentes y créditos por archivo se conservan en qa/background.json. Los audios externos de evaluación no forman parte de la aplicación ni de las fuentes distribuidas. Las pruebas de mesa y música son señales creadas por el script.
* El código fuente contiene las semillas, revisiones, huellas y pasos de preparación. Los datos numéricos se encuentran en la carpeta evidencia. No se incluyen grabaciones del ambiente del usuario ni su base de memoria.

## Seguridad y límites de la verificación

| Función | Comprobación | Límite |
|---|---|---|
| Aplicaciones | Se localizaron Code, NetBeans, Edge, Word, Excel, PowerPoint, SSMS, MySQL Workbench, Calculadora, Bloc, Explorador, Configuración y Terminal. Chrome no apareció. | La apertura real probada fue Calculadora. Las aplicaciones propietarias no se distribuyen. |
| Permisos | Rechazo de rutas relativas, volúmenes enteros, nombres reservados, cambios de extensión, conflictos y ubicaciones del sistema. Protección de credenciales obvias, consultas enlazadas de SQLite y cancelación de un cambio de nombre. | Las reglas de datos sensibles son heurísticas. La base y el JSON exportado son legibles para la cuenta. |
| Archivos | Se crearon y organizaron documentos temporales, se extrajo texto de PDF de dos páginas, DOCX y Markdown y se comprobó la lectura parcial. Un texto con una instrucción de reinicio se trató como contenido. | Sin OCR. Lectura máxima de 8 MiB, 20 páginas de PDF y 10.000 caracteres. La organización aplica grupos por tipo en el primer nivel. |
| Acciones de riesgo | Se verificaron los indicadores de confirmación y la negativa por falta de permiso. Los textos de notas, traducciones, recordatorios y documentos no pasan a ejecución. | No se apagó, reinició ni bloqueó la sesión. No se eliminaron archivos personales ni se alteraron volumen maestro, reproductor o inicio real. |
| Privacidad y red | Entrada y salida locales, control de captura, modelos verificados, auxiliares por tuberías. Se muestrearon conexiones de los procesos de prueba sin observar extremos TCP/UDP. | Windows tenía red. Un muestreo puede omitir conexiones fugaces. No se hizo una prueba con el adaptador desconectado. |
| Atajos y bandeja | Windows aceptó y liberó ambas combinaciones en QA. Se comprobó la detención gráfica durante generación y la suspensión del reloj oculto. | Falta la prueba manual con el foco en distintas aplicaciones, la bandeja real, bloqueo y reanudación. |
| Conversación y voz | Se ejecutaron Qwen 0,5B y 1,5B, Whisper Tiny, Base y Small, Kokoro y dos voces Piper. Hubo errores de reconocimiento y respuestas incorrectas del modelo pequeño. | No hay garantía de veracidad, reconocimiento del acento personal ni control emocional por fonema. No hay escucha permanente de la palabra Jarvis. |

## Comprobación inicial recomendada

Instala el programa en una carpeta vacía, elige Equilibrado y compara las voces. Habilita la entrada y calibra desde la posición habitual. Prueba «Dime la hora, por favor» y «Abre la calculadora». Oculta la ventana con la X y prueba las palmadas. Si se activa por error, reduce la sensibilidad o usa solo el atajo. Con la captura cerrada, verifica que la interfaz indica micrófono desactivado. Para salir por completo utiliza el icono de la bandeja.

El [informe de rendimiento](Informe_Rendimiento.md) distingue el tiempo de mostrar el resultado del necesario para hablar. Las [decisiones técnicas](DECISIONES.md) documentan las licencias y los criterios de selección.
