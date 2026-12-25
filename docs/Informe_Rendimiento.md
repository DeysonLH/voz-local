# Voz Local Desktop 1.0 · Rendimiento en el Ryzen 3

**Recomendación para Deyson**. Usa Equilibrado con Whisper Base y el perfil vocal Profesional. Conserva la velocidad 1,0 para aprovechar los saludos ya sintetizados. Si las respuestas nuevas tardan demasiado, prueba la voz Dave. Para conversar cuando haya muchas aplicaciones abiertas, Lite puede utilizar el Qwen de 0,5B opcional. Esa reducción de tamaño afecta a la calidad de las respuestas.

## Condiciones de medida

Se ensayó en Windows 11 Home x64, compilación 26300, AMD Ryzen 3 4300U con AVX2, cuatro hilos lógicos y 7,36 GiB de memoria utilizable por el sistema. La inferencia fue por CPU. Las pruebas se realizaron en el equipo de uso habitual con carga y alimentación variables. Se observaron periodos de ocupación total de CPU y menos de 600 MiB disponibles en Windows. No se cerraron otras aplicaciones para mejorar las cifras.

La RAM se expresa en MiB de conjunto residente. En los árboles de procesos se suman los conjuntos residentes del programa observado y de sus descendientes. Esto puede contar páginas compartidas más de una vez y omitir máximos entre observaciones. Los bytes privados son una medida distinta. El porcentaje de CPU es el tiempo de procesador acumulado por el proceso dividido entre el tiempo transcurrido y cuatro hilos, multiplicado por cien. Las medianas y percentiles se calculan desde [las series incluidas](evidencia/indicadores.json) con `qa/metrics.py`. El percentil 95 usa el rango superior más cercano.

## Espera en segundo plano

El programa de escritorio se inició oculto con una base de prueba. Abrió una captura WASAPI real y mantuvo el detector de palmadas. Se desconectó la ruta que convertiría una detección ambiental en una solicitud. No hubo transcripción del ambiente ni grabación de audio. Cada cinco minutos se alternó una pregunta de hora o memoria sin síntesis. Se tomaron observaciones cada 15 segundos. El primer intervalo comienza una vez abierta la captura. La preparación inicial del programa tiene costes adicionales.

| Serie de una hora | Observaciones con entrada | RAM media / máxima / final en MiB | CPU media del equipo atribuida al proceso | Mediana / máximo de 12 consultas | Parejas sin identificar |
|---|---:|---:|---:|---:|---:|
| [21 de diciembre, 20:46](evidencia/estabilidad-inicial.csv) | 241/241 | 110,12 / 138,59 / 109,15 | 0,146 % | 125 / 328 ms | 0 |
| [23 de diciembre, 11:20](evidencia/estabilidad-intermedia.csv) | 241/241 | 109,24 / 140,18 / 108,49 | 0,208 % | 141 / 2.138 ms | 4 |
| [23 de diciembre, 11:46](evidencia/estabilidad-revision.csv) | 241/241 | 110,92 / 151,21 / 109,25 | 0,188 % | 141 / 226 ms | 2 |

La serie de las 11:46 cubrió 3.600,16 s, con 27,125 s de procesador y 15,23 s de máxima separación entre observaciones. La memoria privada media fue 63,82 MiB, con máximo 78,47 y final 65. Se contaron entre 19 y 30 hilos y entre 879 y 913 identificadores de recursos de Windows. No se detectaron auxiliares de IA residentes en ninguna de las tres series. La memoria residente bajó tras los máximos. Una hora no permite descartar fugas a muy largo plazo.

Las dos series del día 23 se solapan. Las parejas ambientales de la segunda también cayeron dentro de la primera. Se conserva [otro ensayo de 49,75 minutos](evidencia/estabilidad-parcial.csv) con 200 muestras, separado de las horas completas. Los tiempos se indican en hora de Lima y los CSV registran UTC.

## Doble palmada y tiempo de presentación

Se reprodujeron a velocidad real veinte parejas del canal 03 de la segunda selección de sala. Los paquetes eran de 20 ms. El origen es el máximo de la segunda palmada corregido por su posición dentro del paquete. La espera de aproximadamente 330 ms del detector permite rechazar una tercera palmada cercana. La ventana se encontraba oculta al empezar cada ensayo.

| Hito | Mínimo | Mediana | Máximo | Menos de 500 ms |
|---|---:|---:|---:|---:|
| Evento interno de activación | 331,41 ms | 343,37 ms | 358,76 ms | 20/20 |
| Ventana visible en WPF y texto «ACTIVANDO» | 341,11 ms | 359,69 ms | 499,02 ms | 20/20 |
| Imagen completa fuera de pantalla | 441,24 ms | 469,58 ms | 733,71 ms | 17/20 |

El primer ensayo anterior a preparar las plantillas dio 1.278,88 ms hasta la ventana visible. En esa serie hubo una interrupción de más de cuatro minutos entre dos secuencias y una observación sin activación. Se guardó la [serie inicial](evidencia/previas/activacion-sin-preparar.json). Tras preparar las plantillas ocultas el primer valor fue 499,02 ms. Entre sesiones varió la carga externa. No se puede atribuir toda la diferencia al cambio de código.

El primer turno de la [serie completa](evidencia/activacion.json) llegó a escucha tras una reproducción real al 1 % de volumen. Las siguientes 19 activaciones comprobaron la interfaz con salida silenciada. [Captura del HUD durante la activación](evidencia/activacion.png). El ensayo añade el coste de crear un mapa de bits en software y omite la composición final de escritorio, el monitor y el retardo físico del micrófono. El objetivo de 500 ms no queda garantizado para todos los despertares físicos.

### Movimiento y reproducción

El HUD usa diez capas vectoriales y consulta la envolvente de bloques PCM de 10 ms según el reloj de reproducción. Una medida del reloj gráfico activo dio [31,76 actualizaciones por segundo](evidencia/paneles.txt). El objetivo configurado es 45 por segundo en actividad y 12 en reposo visible, o 30 y 6 en Lite. Reducir el movimiento desactiva el reloj en reposo. Al ocultar la ventana el temporizador se detiene. Las actualizaciones de WPF no equivalen a fotogramas físicos entregados al monitor.

La [prueba de dispositivos](evidencia/dispositivos.txt) y el [recorrido de integración](evidencia/integration.json) midieron el reloj y el retorno de nivel a cero. Hubo 275 lecturas en el recorrido. La sincronización aproxima la fuerza acústica de las palabras. El motor no suministra límites temporales de fonemas. No se midió el desfase físico entre el altavoz y el monitor con instrumental externo.

## Reconocimiento del español

Se compararon pesos multilingües de whisper.cpp en Q5_1 sobre 32 grabaciones de FLEURS en español de Latinoamérica. Son 369,54 s de lectura y 793 palabras de referencia normalizadas por condición. Cada grabación se evaluó limpia y con ruido filtrado reproducible a 17 dB de relación señal a ruido. La tasa de errores de palabra, WER, suma sustituciones, omisiones e inserciones y divide por las palabras de referencia. Menor es mejor. El tiempo es de procesamiento completo del archivo entregado al motor. Excluye esperar a que termine de hablar la persona.

| Modelo | Errores con audio limpio / ruido | WER limpio / ruido | Tiempo mediano limpio / ruido | Pico del proceso |
|---|---:|---:|---:|---:|
| Tiny | 168 / 376 | 21,19 % / 47,41 % | 0,79 / 0,99 s | 258,88 MiB |
| Base | 75 / 108 | 9,46 % / 13,62 % | 1,31 / 1,30 s | 300,20 MiB |
| Small | 57 / 62 | 7,19 % / 7,82 % | 4,32 / 4,87 s | 520,20 MiB |

[Resultados de habla humana](evidencia/engine/human.json). Base reduce los errores de Tiny con una demora asumible en este equipo. Small ofrece la mejor transcripción de este conjunto con un coste de varios segundos. La prueba representa habla leída. Faltan el acento individual de Deyson, conversaciones superpuestas y más tipos de micrófono. Los resultados no representan un porcentaje de comandos ejecutados correctamente.

Se conservaron [112 transcripciones sintéticas](evidencia/engine/spanish.json) y [pruebas de contexto](evidencia/engine/prompts.json). Las preguntas muy breves, los programas en inglés y los nombres creados por el usuario siguen siendo difíciles. En algunas pruebas «AcademiGO» se convirtió en «académico». Ante un error, prueba una frase más completa, un alias sencillo o la entrada por teclado.

## Síntesis neuronal

Los tres estilos de Kokoro usan vectores reales de Alex y Santa. Profesional combina 68 % de Alex y 32 % de Santa con un factor de velocidad de 0,96. Amigo usa Alex a 1,04. Ejecutivo combina 13 % de Alex y 87 % de Santa a 1,01. La velocidad del panel multiplica esos valores. Las pausas se ajustan por puntuación. El usuario puede escuchar cada perfil antes de guardar.

En la [serie comparativa](evidencia/engine/tts.json), el primer texto fue el saludo «Buenas noches, Déison. ¿En qué trabajaremos hoy?» y el segundo «Abre la calculadora». Se abrió un proceso por voz con dos hilos. La primera petición incluye arrancar el proceso y cargar el modelo. Los textos de las dos columnas tienen distinta duración.

| Voz | Primer texto | Segundo texto | Pico del motor |
|---|---:|---:|---:|
| Profesional | 16,150 s | 5,342 s | 226,51 MiB |
| Amigo | 9,116 s | 3,386 s | 225,93 MiB |
| Ejecutivo | 10,279 s | 3,034 s | 228,31 MiB |
| Alex | 7,591 s | 2,763 s | 227,70 MiB |
| Santa | 7,885 s | 2,868 s | 228,64 MiB |
| Ald | 3,315 s | 0,433 s | 181,41 MiB |
| Dave | 3,055 s | 0,339 s | 177,00 MiB |

La escucha comparativa fue cualitativa. Alex sonó más brillante y Santa más grave. Dave fue rápido, con acento de España. Ald aportó pronunciación mexicana, con menor claridad en parte de la muestra. No se realizó un panel ciego con oyentes ni se midió equivalencia con servicios comerciales.

En [14 frases por voz](evidencia/engine/voice-samples.json), la mediana de generación de Profesional fue 2,33 s, con un factor de tiempo real de 0,944 y pico de 241,05 MiB. Dave dio 0,223 s, factor 0,104 y pico de 191,94 MiB. El factor divide el tiempo de generar por la duración del audio. Un valor de uno significa que cuesta un segundo generar un segundo de sonido. Las medianas incluyen la primera petición de cada proceso.

La aplicación evita generar de nuevo 144 frases comunes si coinciden el texto, el perfil y la velocidad nominal. Lee la huella del WAV antes de usarlo. Los textos nuevos se dividen por puntuación, con dos fragmentos de audio en espera y hasta diez frases breves en la caché de RAM. Cambiar la velocidad o el texto de un saludo puede exigir síntesis desde cero.

## Conversación y memoria del modelo

Se midieron [tres peticiones por tamaño](evidencia/engine/llm.json) en Q4_K_M, tres hilos, máximo 72 unidades de generación por respuesta y un proceso distinto por tamaño. La siguiente tabla presenta el tiempo al primer fragmento y el tiempo total de generación. Las pruebas sirvieron para comparar candidatos. La aplicación final emplea instrucciones y límites adaptados a la tarea.

| Consulta | Qwen 0,5B, primero / total | Qwen 1,5B, primero / total |
|---|---:|---:|
| Energía solar, inicio en frío | 5,805 / 8,160 s | 12,599 / 20,411 s |
| Traducción | 1,551 / 2,677 s | 2,621 / 4,415 s |
| Resumen | 2,059 / 7,747 s | 3,467 / 10,234 s |
| Pico de RAM del proceso | 594,19 MiB | 1.211,94 MiB |

El modelo de 0,5B dio una explicación errónea de la energía solar y devolvió la frase de traducción en español. El de 1,5B contestó mejor ambos ejemplos. Tres preguntas no bastan para medir la veracidad general. Los resultados del modelo se muestran o pronuncian, sin convertirlos en operaciones de Windows.

## Límites y ajustes disponibles

| Perfil | Presupuesto inicial | Inactividad | Contexto / respuesta máxima | Motores en este equipo |
|---|---:|---:|---:|---|
| Lite | 1.720 MiB | 15 s | 768 / 92 tokens | Dave, hasta dos hilos. Tiny y Qwen 0,5B si se descargan |
| Equilibrado | 2.200 MiB | 60 s | 1.280 / 152 tokens | Base, Kokoro o Dave, Qwen 1,5B. Dos hilos para la voz y hasta tres en reconocimiento y conversación |
| Calidad | 2.450 MiB | 90 s | 2.048 / 224 tokens | Small si se instaló y hay recursos. Hasta tres hilos en este Ryzen |

Al elegir Lite sin pesos adicionales se conservan Base y Qwen 1,5B para esas tareas. La interfaz permite instalar y verificar los opcionales. Las descargas requieren una decisión expresa. La liberación de procesos se revisa cada tres segundos. El presupuesto es un control de admisión por estimaciones con comprobaciones del conjunto residente. Puede haber picos transitorios. No es una reserva ni una cuota rígida de Windows.

Un proceso inactivo puede salir antes del plazo si quedan menos de 500 MiB de RAM libre. Antes de crear un proceso se intenta liberar memoria de otros auxiliares inactivos. Los mínimos libres de admisión son 660 MiB para Qwen 1,5B, 380 MiB para Qwen 0,5B y 240 MiB para un motor de audio. Son mínimos de arranque y el proceso puede llegar a utilizar mucho más. Reducir el límite por debajo de lo que requiere un motor hace que se rechace la solicitud. Las órdenes directas siguen disponibles.
