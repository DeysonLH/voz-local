# Voz Local · Bitácora de ingeniería

## 20 de diciembre de 2026 · Lima

* 12:53. Espacio inicial vacío. Windows 11 Home x64 10.0.26300, AMD Ryzen 3 4300U, cuatro núcleos lógicos, 7.36 GiB visibles y 817 MiB libres al sondear. SSD con 49.6 GiB libres. El SDK no estaba instalado. Se extrajo .NET 10.0.405 en una carpeta de compilación local tras comparar SHA-512 con los metadatos oficiales.
* 12:55. Revisión inicial de los once proyectos solicitados y de sus licencias por separado del código y los pesos. CPU x64. Precaución con las licencias de voces, el cambio de fonetizador de Sherpa y los modelos preentrenados en inglés de openWakeWord.
* 12:58. Estructura de solución .NET 10. Escritorio WPF, biblioteca de dominio y audio, contratos comunes, proceso auxiliar local de inferencia y pruebas. Las entradas del LLM se limitan a texto. Los comandos del usuario se analizan antes de recurrir al modelo. La interfaz será vectorial, con la composición de la imagen proporcionada como referencia.
* 13:04. Primera compilación del ejecutor x64 real de Kokoro, Piper, Whisper y Qwen. Validación de SHA-256 de los pesos y creación de una caché offline con saludos.
* 13:12. Prueba de desarrollo con señales grabadas por Aalto University. El detector inicial activaba con teclado. Se añadió rechazo por cola de energía, actividad previa y tiempo mínimo de quietud.
* 13:16. Dos ciclos correctos de apertura y cierre WASAPI, lectura del reloj de reproducción y retorno a cero.
* 13:24. Se conservó la primera serie reservada del 94,12 %. El detector revisado obtuvo 486/493 en parejas de un solo canal. Falsos positivos en dos muestras de ratón.
* 13:29. Índice en la máquina real, corrección de ventanas alojadas por ApplicationFrameHost y prueba de Calculadora con cierre normal.
* 13:34. Pasan 102 pruebas del núcleo tras corregir el formato de mes. Primeras 112 transcripciones de voces sintéticas en español con y sin ruido.
* 13:44. Integración de fachada de escritorio WPF, máquina de estados, bandeja, reloj de audio y diez capas de visualización. Trabajo en curso sobre panel, primera ejecución, pruebas de extremo a extremo y distribución.

## 21 de diciembre de 2026 · Lima

* 14:33. Retoma del proyecto tras la pausa. Se conservaron pesos, dependencias, evidencia y fuentes. Compilación WPF x64 correcta.
* 14:34. Inicio del ensayo continuo de una hora. Proceso WPF oculto, micrófono WASAPI activo, detección de parejas, base SQLite de prueba y consulta local cada cinco minutos. La ruta a reconocimiento de voz está desactivada en este ensayo.
* 14:38. Revisión de diez vistas de configuración, del asistente de primera ejecución y del HUD. Corrección del estilo de ventana, barras deslizantes, contraste y captura de pantallas. Separación de bloqueo de sesión y suspensión. La aplicación comprueba el valor real de inicio automático.
* 14:40. Verificación del temporizador del HUD activo en WPF y cierre limpio de los paneles. El reparador de modelos mantiene los archivos complementarios de cada voz en una misma carpeta y puede aprovechar archivos válidos de la instalación.
* 14:42. Primera integración mediante PCM de entrada repetible. Detector, saludo precalculado, VAD, Whisper, orden de hora y síntesis. El proceso de QA deniega los permisos que controlan el escritorio. La respuesta se reproduce a un 1 % de ganancia de la aplicación.
