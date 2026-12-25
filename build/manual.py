"""Maquetación del manual desde las capturas de ventanas WPF reales. Solo para los autores."""
from pathlib import Path
import reportlab
from reportlab.pdfgen import canvas
from reportlab.lib.pagesizes import A4
from reportlab.lib.colors import HexColor
from reportlab.lib.utils import ImageReader
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import Paragraph
from reportlab.lib.styles import ParagraphStyle
from pypdf import PdfReader
from xml.sax.saxutils import escape
D=Path(__file__).resolve().parents[1]/'docs'
pdf=D/'Manual_Usuario.pdf'
for code,file in [('V','Vera.ttf'),('B','VeraBd.ttf')]:
 pdfmetrics.registerFont(TTFont(code,str(Path(reportlab.__file__).parent/'fonts'/file)))
pdfmetrics.registerFontFamily('V',normal='V',bold='B')
W,H=A4
c=canvas.Canvas(str(pdf),pagesize=A4,invariant=True,pageCompression=1,lang='es-PE')
c.setTitle('Voz Local 1.0 | Manual de usuario')
c.setAuthor('Voz Local Desktop')
c.setSubject('Instalación, voz, doble palmada y privacidad en Windows 11')
navy='#091B29';ink='#102E40';text='#28495B';muted='#47697A';aqua='#68E8E5';teal='#006E73';line='#C9DDE2'
def col(value):return HexColor(value)
def rect(x,y,w,h,fill):
 c.setFillColor(col(fill));c.rect(x,H-y-h,w,h,fill=1,stroke=0)
def rule(x,y,w,color=line):
 c.setLineWidth(.8);c.setStrokeColor(col(color));c.line(x,H-y,x+w,H-y)
def label(x,y,s,size=10,color=ink,font='V',align='left'):
 c.setFont(font,size);c.setFillColor(col(color));getattr(c,'drawRightString' if align=='right' else 'drawString')(x,H-y,s)
def para(x,y,s,w=502,pt=10.4,color=text,lead=15.6,bold=False):
 p=Paragraph(s,ParagraphStyle('base',fontName='B' if bold else 'V',fontSize=pt,leading=lead,textColor=col(color),spaceAfter=0,splitLongWords=1))
 width,h=p.wrap(w,H)
 p.drawOn(c,x,H-y-h)
 if y+h>788:raise ValueError((s[:30],y+h))
 return y+h
def screenshot(name,x,y,width):
 source=ImageReader(str(D/'figuras'/(name+'.png')))
 a,b=source.getSize()
 height=b*width/a
 c.drawImage(source,x,H-y-height,width,height,mask='auto')
 return y+height
def rings(x,y,r,dark=False):
 c.saveState()
 c.translate(x,H-y)
 c.setLineCap(1)
 for frac,start,arc,weight,color in [(1,12,260,1,teal),(.81,173,195,1.2,aqua if dark else teal),(.6,0,360,1,teal)]:
  a=r*frac;c.setStrokeColor(col(color));c.setLineWidth(weight);c.arc(-a,-a,a,a,start,arc)
 c.restoreState()
def top(n,section,title,desc):
 global number
 number=n
 c.bookmarkPage('page'+str(n));c.addOutlineEntry(title,'page'+str(n))
 rect(0,0,W,H,'#F9FCFC')
 rings(53,42,10)
 label(73,45,'Voz Local',10,ink,'B')
 label(W-45,45,section.upper(),9,teal,'B','right')
 rule(45,64,W-90)
 assert pdfmetrics.stringWidth(title,'B',24)<W-88,title
 label(44,108,title,24,ink,'B')
 return para(46,127,desc,502,11.3,muted,17.0)
def finish():
 rule(45,795,W-90);label(45,816,'MANUAL DE USUARIO    /    1.0     ·     WINDOWS 11',8,muted,'B')
 label(W-45,816,f'{number:02d}    /    09',9,teal,'B','right')
 c.showPage()
def item(y,idx,title,body,x=46,w=502):
 c.setFillColor(col('#D9F2F0'));c.circle(x+13,H-y-12,13,stroke=0,fill=1)
 label(x+9,y+16,str(idx),10,teal,'B')
 label(x+38,y+14,title,12,ink,'B')
 return para(x+38,y+23,body,w-38)+15
def band(y,title,body,h=75):
 rect(45,y,505,h,'#E3F3F2');rect(45,y,3,h,teal)
 label(61,y+21,title,10.2,teal,'B')
 bottom=para(61,y+29,body,477,9.7,text,14)
 if bottom>y+h-4:raise ValueError(('band',title,bottom-y))
 return y+h
def block(y,title,body,x=46,w=502):
 label(x,y+13,title,12.4,teal,'B')
 return para(x,y+23,body,w)+17
def row(y,first,body,split=170):
 rule(45,y,505)
 a=para(46,y+10,first,split-14,10.2,teal,15,True)
 b=para(46+split,y+10,body,502-split,10.2,ink,15)
 return max(a,b)+11
# 1
c.bookmarkPage('page1');c.addOutlineEntry('Portada','page1')
rect(0,0,W,H,'#061421');rect(45,51,49,3,aqua)
label(45,85,'MANUAL DE USUARIO    /    VERSIÓN 1.0',10,aqua,'B')
label(43,153,'Voz Local',46,'#EAF9FB','B')
label(46,187,'Tu asistente local para Windows 11',16.7,'#B3D2DF')
screenshot('principal',45,222,505)
rule(45,664,505,'#22404E')
label(45,694,'Para empezar',12.3,aqua,'B')
para(45,710,'Instala la aplicación, elige una voz y activa el micrófono cuando quieras probar las palmadas. También puedes escribir desde el primer momento.',497,11.2,'#CDE5ED',17.2)
label(45,806,'DEYSON    /    ESPAÑOL',9,'#79B8C8','B')
label(550,806,'CPU    ·    x64    ·    SIN SUSCRIPCIÓN',9,'#79B8C8','B','right')
c.showPage()
# 2
y=top(2,'Instalación','Primera apertura','El paquete incluye los motores y los modelos básicos. La configuración inicial funciona sin conexión a Internet.')+17
y=item(y,1,'Instala en tu cuenta de Windows','Abre <b>JARVIS_Setup_x64.exe</b>. Acepta la carpeta propuesta o elige una carpeta local vacía. Reserva 2 GiB libres además del instalador. El inicio con Windows es opcional.')
y=item(y,2,'Abre Voz Local','Pulsa <b>Abrir Voz Local</b> o utiliza el acceso del escritorio o Inicio. En una laptop de 8 GB elige <b>Equilibrado</b>. Espera a que Modelos compruebe la integridad de los archivos.')
y=screenshot('bienvenida',121,y+2,353)+17
y=item(y,3,'Completa los siete pasos','Configura voz, micrófono, nombre y carpetas. En Prueba, usa «Dime la hora» y pulsa <b>Comenzar</b>. Puedes dejar el micrófono cerrado y las carpetas vacías.')
band(y+2,'Si prefieres la versión portátil','Extrae JARVIS_Portable.zip completo y abre JARVIS.exe dentro de JARVIS. Conserva las subcarpetas junto al ejecutable. Tus datos se guardan en el perfil de Windows.',77)
finish()
# 3
y=top(3,'Controles','Hablar, escribir y detener','El texto bajo el núcleo indica el estado actual. Espera a ver Escuchando antes de dar una orden por voz.')+19
screenshot('compacto',45,y,222)
a=block(y,'Hablar','Pulsa el micrófono a la derecha del cuadro. Si estaba cerrado, lo activas para hablar. El icono de la izquierda controla la privacidad.',289,260)
a=block(a,'Escribir','Escribe una instrucción y pulsa <b>Entrar</b> o la flecha. El chat por texto funciona sin micrófono.',289,260)
a=block(a,'Mantener visible','Usa la chincheta para fijar la ventana, el cuadro con flecha para cambiar su tamaño y el engranaje para abrir Ajustes.',289,260)
y=max(a,y+281)+10
y=row(y,'Ctrl + Alt + J','Muestra el asistente y comienza un turno. Puedes cambiar este atajo en Ajustes, General.')
y=row(y,'Ctrl + Alt + S','Detiene la tarea actual desde otra ventana si el atajo está disponible. En Voz Local también sirven Esc y el botón cuadrado.')
y=row(y,'Cerrar con la X','Oculta la ventana. El icono sigue en la bandeja, a veces bajo la flecha de iconos ocultos. Un clic izquierdo activa el asistente.')
y=row(y,'Salir','Haz clic derecho en el icono de la bandeja y elige <b>Salir</b>. Cierra captura, reproducción y procesos auxiliares.')
band(y+16,'Privacidad inmediata','Pulsa el icono de privacidad o di «desactiva el micrófono». Al cerrarse el dispositivo, las palmadas también se desactivan.',68)
finish()
# 4
y=top(4,'Micrófono','Ajustar la doble palmada','Haz la calibración en el lugar desde el que sueles trabajar. Mantén el micrófono a tu distancia habitual.')+18
y=screenshot('ajustes-2',118,y,359)+15
y=item(y,1,'Comprueba la entrada','En Ajustes, Micrófono, activa <b>Permitir el uso del micrófono</b>. Elige el dispositivo y pulsa <b>Medir entrada</b>. La barra debe reaccionar al hablar.')
y=item(y,2,'Sigue la guía','Pulsa <b>Calibrar palmadas</b>. Guarda silencio tres segundos. Da tres palmadas individuales, separadas por un segundo. Luego da dos parejas y espera dos segundos entre ellas.')
y=item(y,3,'Guarda y prueba','Comprueba que <b>Activar con dos palmadas</b> está encendido. Guarda los cambios. Cierra con la X y da dos palmadas. El intervalo inicial es de 180 a 850 ms. Escucha el saludo y espera el indicador.')
band(y,'Si se activa con otros sonidos','Reduce la sensibilidad y calibra de nuevo. Si no responde, prueba con dos palmadas similares, separadas unos 400 ms. La captura requiere una sesión activa y la aplicación abierta.',78)
finish()
# 5
y=top(5,'Audio','Elegir una voz','Abre Ajustes, Voz. Escoge la salida y pulsa Probar altavoz. La velocidad y el volumen se aplican a la voz del asistente.')+15
y=screenshot('ajustes-1',119,y,356)+15
y=row(y,'Profesional','Kokoro con estilos de Alex y Santa. Ritmo pausado, con velocidad de partida de 0,96 veces.')
y=row(y,'Amigo','Estilo Alex, con un ritmo algo más ágil de 1,04 veces.')
y=row(y,'Ejecutivo','Predomina el estilo Santa. El ritmo de partida es de 1,01 veces y las confirmaciones pueden ser más breves.')
y=row(y,'Otras voces','También puedes comparar Alex, Santa y Dave. Dave usa pronunciación de España. La voz Ald de México se descarga por separado.')
y=para(46,y+9,'Escribe una misma frase para comparar perfiles. Los botones de comparación no cambian la selección. Elige el perfil en la lista y pulsa <b>Guardar cambios</b>.')+12
band(y,'Interrumpir la voz','Con altavoces, usa Esc o Ctrl + Alt + S. Con auriculares puedes habilitar «detente» y «cancela» en Micrófono. El reconocimiento de estas palabras cortas puede fallar.',76)
finish()
# 6
y=top(6,'Comandos','Órdenes para el día a día','Usa una frase breve y espera la respuesta. «Jarvis» al principio de una frase ya escuchada es opcional. La palabra sola no activa el micrófono.')+19
for head,content in [
 ('Equipo','«¿Cuánta RAM tengo?»<br/>«Dime la fecha de hoy».<br/>«¿Cómo está la batería?»'),
 ('Programas','«Abre Visual Studio Code».<br/>«Ponme el navegador».<br/>«Abre la calculadora y dime la hora».'),
 ('Ventanas','«Maximiza Excel».<br/>«Minimiza esta ventana».<br/>«Cambia a la ventana anterior».'),
 ('Audio','«Pon el volumen al treinta por ciento».<br/>«Silencia el sonido».<br/>«Restaura el sonido».'),
 ('Tareas','«Recuérdame en quince minutos tomar agua».<br/>«Pon un temporizador de cinco minutos».<br/>«Lee mis recordatorios».'),
 ('Conversación','«Explícame cómo funciona la energía solar».<br/>«Traduce al inglés la frase buenos días».<br/>«Resume este texto» seguido del contenido.'),
 ('Web','«Abre https://example.org».<br/>«Busca en internet bibliotecas de sonido».<br/>El navegador recibe la dirección o búsqueda solicitada.')]:
 y=row(y,head,content,146)
band(y+19,'Cómo responde','Las consultas del sistema se resuelven directamente. Las preguntas abiertas usan Qwen en el equipo. El modelo puede equivocarse y carece de información en tiempo real. Comprueba los datos importantes.',84)
finish()
# 7
y=top(7,'Permisos','Aplicaciones y archivos','Puedes limitar tanto los programas que se abren como los lugares donde se buscan documentos.')+22
y=block(y,'Elegir programas','En <b>Ajustes, Aplicaciones</b>, busca el nombre que aparece en Inicio. Para restringir las aperturas, habilita la lista de permitidos y marca tus programas. Añade un alias como «navegador» o «editor». Actualiza el índice después de instalar una aplicación.')
y=block(y,'Dar acceso a una carpeta','En <b>Carpetas</b>, pulsa <b>Autorizar carpeta</b>. Elige un directorio de trabajo, por ejemplo Proyectos, y asígnale un nombre corto. La primera ruta es el destino para carpetas y notas nuevas. Quitar el permiso conserva los documentos.')
for title,example in [
 ('Buscar','«Busca el archivo AcademiGO».<br/>«Muéstrame los archivos PDF de Descargas».'),
 ('Crear','«Crea una carpeta llamada Proyecto VIZIUM».<br/>«Crea una nota de texto: revisar el presupuesto».'),
 ('Leer y resumir','«Lee el archivo informe.txt».<br/>«Resume mi documento informe.pdf».'),
 ('Organizar','«Organiza los archivos de Descargas». Revisa el plan antes de aceptar. Se agrupan por extensión hasta 100 archivos de la carpeta elegida.')]:
 y=row(y,title,example,148)
y=para(46,y+16,'La lectura de texto, DOCX y PDF con texto está limitada a archivos locales de hasta 8 MiB. Los documentos extensos pueden resumirse solo en parte. No se reconoce el texto de una fotografía.')+17
band(y,'Confirmaciones','El apagado, el reinicio y la papelera están deshabilitados de inicio. Si habilitas esos permisos, cada acción seguirá necesitando confirmación. También se consulta antes de bloquear, cerrar ventanas, renombrar y organizar.',87)
finish()
# 8
y=top(8,'Personalización','Rutinas, notas y avisos','Una rutina agrupa acciones conocidas. Cada paso conserva los permisos y las confirmaciones de una orden normal.')+19
y=screenshot('ajustes-7',115,y,365)+15
y=item(y,1,'Prepara tu rutina','En Ajustes, Rutinas, pulsa <b>Estudio</b> o escribe una frase como «modo estudio». Introduce hasta doce pasos, uno por línea. Elimina los pasos que no necesites.')
y=item(y,2,'Guarda en dos pasos','Pulsa <b>Guardar rutina</b> y después <b>Guardar cambios</b>. Para probarla, di «activa modo estudio». Si un paso resulta ambiguo, revisa el nombre de la carpeta o programa.')
y=block(y,'Memoria local','Di «Recuerda que prefiero trabajar por la mañana» o «Anota comprar café». En <b>Memoria</b> puedes buscar y editar registros, crear recordatorios y elegir el tiempo de retención del historial. Los avisos vencidos se recuperan al volver a abrir la aplicación.')
band(y,'Exportación y borrado','Exportar todo crea un archivo JSON legible. Guárdalo en una ubicación privada. Borrar toda la memoria requiere confirmación y conserva los documentos y las copias exportadas.',78)
finish()
# 9
y=top(9,'Diagnóstico','Si algo falla','Empieza por Ajustes, Diagnóstico. Comprueba la RAM disponible, los dispositivos de sonido y los componentes instalados.')+19
y=block(y,'No aparece el indicador de escucha','Comprueba que la ventana de Ajustes esté cerrada y que el micrófono figure activo. En Windows revisa Configuración, Privacidad y seguridad, Micrófono y el acceso para aplicaciones de escritorio. Prueba otra entrada y vuelve a calibrar.')
y=block(y,'La aplicación tarda en responder','La primera frase nueva puede tardar varios segundos. Cierra programas que ya no necesites. Selecciona <b>Lite</b> para usar Dave o pulsa <b>Liberar motores</b>. La voz puede apagarse sin perder el chat. El perfil Calidad aprovecha Whisper Small si lo instalas.')
y=block(y,'Falta un modelo o una biblioteca','Abre <b>Modelos</b> y pulsa <b>Verificar otra vez</b>. Reparar o Descargar solicita conexión con Hugging Face y comprueba la huella del archivo. Si falta una biblioteca de la aplicación, vuelve a instalar el paquete completo. Los motores nativos usan las bibliotecas C++ x64 de Windows.')
y=block(y,'No funciona el atajo','Otra aplicación puede estar usando esa combinación. En General prueba otra, por ejemplo Ctrl + Alt + K. Para abrir el asistente sin atajo, haz clic en el icono de la bandeja.')
y=block(y,'Cambiar de versión o desinstalar','Selecciona <b>Salir</b> desde la bandeja. En Windows ve a Configuración, Aplicaciones, Aplicaciones instaladas y busca Voz Local También puedes abrir Desinstalar.exe en la carpeta instalada. La versión portátil se retira quitando su carpeta después de salir.')
y=para(46,y,'Los ajustes, la memoria y los modelos opcionales quedan en <b>%LOCALAPPDATA%\\JarvisDesktop</b>. Usa el borrado de memoria antes de desinstalar si quieres retirar tus registros personales.')+16
band(y,'Seguridad de la distribución','Los ejecutables propios carecen de firma digital. Windows puede mostrar una advertencia. Comprueba el origen y las huellas de SHA256SUMS.txt. Mantén activas las protecciones del equipo.',80)
finish()
c.save()
reader=PdfReader(pdf)
assert len(reader.pages)==9
for i,page in enumerate(reader.pages):
 value=page.extract_text()
 assert len(value)>150 and '\ufffd' not in value,(i,len(value))
 print('Página',i+1,len(value),'caracteres')
print(pdf.name,pdf.stat().st_size)
