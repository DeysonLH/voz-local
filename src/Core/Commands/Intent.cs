using System.Globalization;
using System.Text.RegularExpressions;

namespace Jarvis.Commands;
public enum Tool
{
    Chat, Clarify, Stop, Greet, Help, Time, Date, Memory, Disk, Battery, Machine, Processes, Windows,
    Launch, Focus, Minimize, Maximize, Restore, Previous, Close, Web, SearchWeb, Volume, RelativeVolume, Mute, Unmute,
    PlayPause, Next, Back, Lock, Shutdown, Restart, Find, FindType, OpenItem, Read, Summarize, NewFolder, NewNote,
    Rename, Organize, Delete, Notes, Remind, Reminders, Routine, MicrophoneOff, Recall, Remember
}
public sealed record Intent(Tool Tool,string Value="",string Extra="",int Amount=0)
{
    public Permission? Access=>Tool switch
    {
        Tool.Launch=>Permission.Applications,
        Tool.Focus or Tool.Minimize or Tool.Maximize or Tool.Restore or Tool.Previous or Tool.Close=>Permission.Windows,
        Tool.Web or Tool.SearchWeb=>Permission.Internet,
        Tool.Volume or Tool.RelativeVolume or Tool.Mute or Tool.Unmute or Tool.PlayPause or Tool.Next or Tool.Back=>Permission.Media,
        Tool.Lock=>Permission.Session,
        Tool.Shutdown or Tool.Restart=>Permission.Power,
        Tool.Read or Tool.Summarize or Tool.Find or Tool.FindType or Tool.OpenItem=>Permission.ReadFiles,
        Tool.NewFolder or Tool.Rename or Tool.Organize=>Permission.WriteFiles,
        Tool.Delete=>Permission.Removal,
        Tool.NewNote or Tool.Notes or Tool.Remind or Tool.Reminders or Tool.Recall or Tool.Remember=>Permission.Memory,
        _=>null
    };
    public bool Confirm=>Tool is Tool.Lock or Tool.Shutdown or Tool.Restart or Tool.Close or Tool.Rename or Tool.Delete or Tool.Organize;
}
public static class IntentParser
{
    static readonly RegexOptions Rx=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex Split=new(@"(?:\s*[,;]\s*(?:(?:y|después|luego)\s+)?|\s+(?:y(?:\s+luego)?|después|luego)\s+)(?=(?:abre|cierra|busca|mu[eé]stra(?:me)?|dime|crea|minimiza|maximiza|cambia|reproduce|pon|sube|baja|silencia|lee|programa|activa|ejecuta|guarda|anota|recuerda|recu[eé]rdame|apaga|reinicia|bloquea|ajusta|elimina|inicia|qué|que|configura)\b)",Rx,TimeSpan.FromMilliseconds(120));
    // Solo se guardan expresiones constantes de este analizador. El texto dictado no se almacena.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Regex> patterns=new();
    static Regex Fixed(string pattern)=>patterns.GetOrAdd(pattern,s=>new Regex(s,Rx,TimeSpan.FromMilliseconds(125)));
    static string Clean(string s)=>s.Trim(' ','\r','\n','\t','¿','?','¡','!','.',',','"','«','»','“','”');
    static string Strip(string s,string pattern)=>Clean(Fixed("^(?:"+pattern+@")\s*").Replace(s,""));
    static bool Is(string s,string pattern)=>Fixed(@"^(?:"+pattern+")$").IsMatch(s);
    static int ParseNumber(string s)
    {
        if(int.TryParse(s,out int n))return n;
        for(int i=0;i<=120;i++)if(Spanish.Key(Spanish.Number(i))==s)return i;
        return s is "un" or "una"?1:-1;
    }
    public static List<Intent> Plan(string text,Preferences p)
    {
        if(text.Length>12000)return [new(Tool.Clarify,"Admito hasta 12.000 caracteres por mensaje.")];
        string s=Clean(text);
        s=Strip(s,@"(?:hola[, ]+)?(?:j\.?\s*a\.?\s*r\.?\s*v\.?\s*i\.?\s*s|yarvis|jarbis|harvis)\b[\s,.:-]*");
        s=Strip(s,@"(?:por favor[,\s]+|podr[ií]as\s+|puedes\s+|me puedes\s+|quisiera que\s+|quiero que\s+){1,2}");
        s=Regex.Replace(s,@"[, ]+por favor$","",Rx).Trim();
        if(s.Length==0)return [new(Tool.Greet)];
        foreach(var r in p.Routines)
            if(Spanish.Key(Strip(s,@"(?:activa|ejecuta|inicia)(?:\s+la\s+rutina)?\s+"))==Spanish.Key(r.Name))
                return [new(Tool.Routine,r.Name)];
        // Una nota o un recordatorio conserva todo el resto del dictado, incluso
        // cuando llega después de otra acción. Una pregunta completa va al chat.
        int start=0;
        var plan=new List<Intent>();
        foreach(Match separator in Split.Matches(s))
        {
            var next=One(Clean(s[start..separator.Index]),p);
            if(next.Tool is Tool.Chat or Tool.Remember or Tool.NewNote or Tool.Remind or Tool.SearchWeb or Tool.Read or Tool.Summarize or Tool.Web or Tool.NewFolder)
                break;
            plan.Add(next);
            if(plan.Count>=8)return [new(Tool.Clarify,"Puedo encadenar hasta ocho acciones por turno.")];
            start=separator.Index+separator.Length;
        }
        plan.Add(One(Clean(s[start..]),p));
        if(plan.Count==1)return plan;
        if(plan.Any(a=>a.Tool is Tool.Chat or Tool.Routine or Tool.Clarify))return [new(Tool.Clarify,"Hay una parte del pedido que no entendí. Dime las acciones por separado.")];
        return plan;
    }
    static Intent One(string s,Preferences p)
    {
        string k=Spanish.Key(s);
        if(Jarvis.Audio.VoiceService.IsStop(s))return new(Tool.Stop);
        if(Is(k,"hola|saludame|buen(?:as|os)(?: dias| tardes| noches)?|hola jarvis|buen dia|que tal|hola que tal"))return new(Tool.Greet);
        if(Is(k,"ayuda|comandos|que (?:puedes|sabes) hacer|muestra(?:me)? (?:tus )?comandos"))return new(Tool.Help);
        if(Is(k,@"(?:dime |me dices |me puedes decir )?(?:la hora(?: actual)?|que h?oras?(?: (?:es|tenemos|son)(?: ahora)?)?|tienes hora|hora)"))return new(Tool.Time);
        if(Is(k,"(?:dime )?(?:fecha|fecha de hoy|la fecha(?: de hoy)?|que (?:fecha|dia) es(?: hoy)?|en que fecha estamos|que dia estamos|hoy que dia es)"))return new(Tool.Date);
        if(Is(k,"(?:dime |consulta |muestra(?:me)? )?(?:cuanta )?(?:memoria(?: ram)?|ram)(?: esta| tengo| hay| me queda| queda| del equipo)?(?: libre| disponible| en uso)?"))return new(Tool.Memory);
        if(Is(k,"(?:muestra(?:me)? |dime )?(?:cuanto )?(?:espacio|almacenamiento|disco)(?: libre| disponible)?(?: tengo| me queda| queda)?(?: en (?:el )?disco(?: c)?)?"))return new(Tool.Disk);
        if(Is(k,"(?:cuanta |como (?:va|esta) (?:la )?|estado de (?:la )?|nivel de (?:la )?)?bateria(?: tengo| queda| me queda)?"))return new(Tool.Battery);
        if(Is(k,"(?:muestra(?:me)? |dime )?(?:informacion|caracteristicas|datos) (?:de mi |del |de la )(?:equipo|computadora|pc|sistema)|estado del equipo"))return new(Tool.Machine);
        if(Is(k,"(?:lista |muestra(?:me)? |dime )?(?:los )?procesos(?: activos| abiertos| en ejecucion)?"))return new(Tool.Processes);
        if(Is(k,"(?:lista |muestra(?:me)? |que |dime que )?(?:las )?(?:ventanas|aplicaciones|programas)(?: tengo| hay)?(?: abiertos| abiertas| en ejecucion)?"))return new(Tool.Windows);
        if(Is(k,"(?:apaga|desactiva|silencia) (?:el |mi )?microfono"))return new(Tool.MicrophoneOff);
        if(Is(k,"(?:apaga|apagar|reinicia|reiniciar|bloquea|bloquear) (?:el |la |mi )?(?:pc|computadora|equipo|sesion|windows|ordenador|laptop)"))
            return new(k.StartsWith("apaga")?Tool.Shutdown:k.StartsWith("reinicia")?Tool.Restart:Tool.Lock);
        if(Is(k,"(?:cambia|cambiar|vuelve|regresa)(?: a)?(?: la)? (?:ventana|aplicacion)(?: anterior)?|ventana anterior|alterna ventanas|alt tab"))return new(Tool.Previous);
        var wm=Regex.Match(s,@"^(minimiza|maximiza|restaura|cierra|cambia a|ve a|enfoca|activa la ventana)(?:\s+(.*))?$",Rx);
        if(wm.Success && !k.Contains("sonido") && !k.Contains("volumen"))
        {
            string name=Strip(wm.Groups[2].Value,@"(?:(?:el|la|mi)\s+)?(?:ventana de\s+)?");
            if(Is(Spanish.Key(name),"esta ventana|esta aplicacion|ventana|actual|ventana actual|esta|todo"))name="";
            Tool tool=Spanish.Key(wm.Groups[1].Value) switch{"minimiza"=>Tool.Minimize,"maximiza"=>Tool.Maximize,"restaura"=>Tool.Restore,"cierra"=>Tool.Close,_=>Tool.Focus};
            if(k.EndsWith(" todo") || tool==Tool.Focus && name=="")return new(Tool.Clarify,"¿Qué ventana quieres seleccionar?");
            return new(tool,name);
        }
        if(Is(k,"silencia(?: (?:el )?(?:sonido|volumen|equipo|audio|sistema))?|quita el sonido|mute"))return new(Tool.Mute);
        if(Is(k,"(?:restaura|activa|habilita|devuelve) (?:el )?(?:sonido|volumen|audio)|quita el silencio|desactiva el silencio|desmutea"))return new(Tool.Unmute);
        if(Is(k,"pausa(?: la musica| el video| la reproduccion)?|reproduce(?: musica| la musica)?|continua la reproduccion|play"))return new(Tool.PlayPause);
        if(Is(k,"siguiente(?: cancion| pista)?|pasa de cancion"))return new(Tool.Next);
        if(Is(k,"(?:cancion|pista) anterior|anterior cancion"))return new(Tool.Back);
        var vol=Regex.Match(k,@"^(?:(?:ajusta|pon|coloca|cambia|sube|baja|reduce|aumenta) )?(?:el )?volumen(?: (?:al|a|en|un|hasta|hasta el))?(?: (.+?))?(?: por ciento)?$");
        if(vol.Success)
        {
            string str=vol.Groups[1].Value;
            bool relative=Regex.IsMatch(k,"^(sube|baja|reduce|aumenta)") && !k.Contains(" al ") && !k.Contains(" a ") && !k.Contains(" hasta ");
            int val=str.Length==0 && relative?10:ParseNumber(str);
            if(val is <0 or >100)return new(Tool.Clarify,"¿Qué volumen prefieres, del cero al cien?");
            if(relative && (k.StartsWith("baja")||k.StartsWith("reduce")))val=-val;
            return new(relative?Tool.RelativeVolume:Tool.Volume,Amount:val);
        }
        if(Is(k,"(?:lee|dime|muestra(?:me)?|abre|ver|lista)? ?(?:mis |las )?(?:notas|tareas)(?: pendientes)?"))return new(Tool.Notes);
        if(Is(k,"(?:lee|dime|muestra(?:me)?|abre|ver|lista|que)? ?(?:mis |los )?(?:recordatorios|temporizadores)(?: pendientes| tengo)?"))return new(Tool.Reminders);
        if(Is(k,"(?:que )?(?:recuerdas|sabes) (?:sobre|de) mi|mis preferencias"))return new(Tool.Recall);
        if(Regex.IsMatch(k,@"^(recuerdame|avisame|pon (?:un |el )?temporizador|temporizador|crea (?:un )?recordatorio|programa (?:un |el )?(?:temporizador|recordatorio)|configura (?:un |el )?temporizador)\b"))
            return Reminder(s);
        if(Regex.IsMatch(k,@"^recuerda que\b"))return new(Tool.Remember,Strip(s,@"recuerda\s+que\s+"));
        if(Regex.IsMatch(k,@"^(guarda|anota|escribe (?:una )?nota|crea (?:una )?nota|toma (?:una )?nota|nota)\b"))
        {
            var value=Strip(s,@"(?:guarda|anota|escribe|crea|toma)?\s*(?:esta idea en mis notas|(?:una |esta )?nota(?: de texto)?|en mis notas)?\s*[:,-]?\s*");
            return value.Length==0?new(Tool.Clarify,"¿Qué quieres guardar? Di «anota» y el texto."):new(Tool.NewNote,value,k.Contains("nota de texto")?"txt":"");
        }
        if(Regex.IsMatch(k,@"^(crea|crear|haz) (?:una |la )?carpeta\b"))
            return new(Tool.NewFolder,Strip(s,@"(?:crea|crear|haz) (?:una |la )?carpeta(?: llamada| con nombre)?\s*"));
        if(k.StartsWith("renombra "))
        {
            var names=Regex.Split(Strip(s,@"renombra\s+(?:el archivo\s+)?"),@"\s+(?:a|como|por)\s+",Rx);
            return names.Length==2?new(Tool.Rename,names[0],names[1]):new(Tool.Clarify,"Usa «renombra informe.txt a resumen.txt».");
        }
        if(Regex.IsMatch(k,@"^(elimina|borra) (?:el )?(?:archivo|documento)\b"))
            return new(Tool.Delete,Strip(s,@"(?:elimina|borra) (?:el )?(?:archivo|documento)\s+"));
        if(k.StartsWith("organiza "))return new(Tool.Organize,Strip(s,@"organiza (?:los archivos de |la carpeta |mi carpeta de )?"));
        if(Regex.IsMatch(k,@"^(lee|resume|resumir) (?:el |mi )?(?:archivo|documento)\b"))
            return new(k.StartsWith("lee")?Tool.Read:Tool.Summarize,Strip(s,@"(?:lee|resume|resumir) (?:el |mi )?(?:archivo|documento)\s*"));
        if(Regex.IsMatch(k,@"^(busca|buscar|investiga) en (?:internet|google|la web)\b"))
            return new(Tool.SearchWeb,Strip(s,@"(?:busca|buscar|investiga) en (?:internet|google|la web)[:\s]*"));
        if(Is(k,"(?:necesito|quiero) buscar (?:algo )?en internet|ponme el navegador|abrir navegador|abre internet"))return new(Tool.Launch,"navegador");
        var ext=Regex.Match(k,@"^(?:muestrame|muestra|busca|lista|encuentra|ver) (?:todos )?(?:los |mis )?(?:archivos |documentos )?(?:con extension |de tipo )?(pdf|docx?|xlsx?|pptx?|txt|zip|mp3|mp4|png|jpg|csv|md)s?(?: (?:en|de) (?:mi carpeta de |la carpeta )?(.+))?$");
        if(ext.Success)return new(Tool.FindType,ext.Groups[1].Value,ext.Groups[2].Value);
        var listing=Regex.Match(k,@"^(?:muestrame|muestra|lista|ver) (?:los |mis )?(?:archivos|documentos) (?:de|en) (.+)$");
        if(listing.Success)return new(Tool.FindType,"*",listing.Groups[1].Value);
        if(Regex.IsMatch(k,@"^(busca|buscar|encuentra|localiza)\b"))
            return new(Tool.Find,Strip(s,@"(?:busca|buscar|encuentra|localiza)\s*(?:(?:mi|el|la|un|una) )?(?:(?:archivo|carpeta|documento|proyecto)(?: llamado| llamada)?\s+)?"));
        if(Regex.IsMatch(k,@"^(abre|abrir|muestrame) (?:el |la |mi |mis )?(?:documento|archivo|carpeta|proyecto|descargas|documentos|escritorio|proyectos)\b"))
            return new(Tool.OpenItem,Strip(s,@"(?:abre|abrir|mu[eé]strame)\s+(?:(?:el|la|mi|mis)\s+)?(?:(?:documento|archivo|carpeta|proyecto)(?: de)?\s+)?"));
        if(Regex.IsMatch(k,@"^(abre|abrir|inicia|lanza|ejecuta|ponme|abreme|quiero abrir|(?:quiero|necesito|deseo) entrar a|entra a|necesito abrir|accede a)\b"))
        {
            var target=Strip(s,@"(?:abre|abrir|inicia|lanza|ejecuta|ponme|[aá]breme|quiero abrir|(?:quiero|necesito|deseo) entrar a|entra a|necesito abrir|accede a)\s+(?:(?:el|la|mi)\s+)?(?:aplicaci[oó]n\s+)?");
            if(k is "abre" or "inicia" or "ejecuta" || target=="")return new(Tool.Clarify,"¿Qué aplicación, carpeta o documento quieres abrir?");
            if(Regex.IsMatch(target,@"^(?:https?://|www\.)",Rx) || Regex.IsMatch(target,@"^[\w-]+(?:\.[\w-]+)*\.(com|org|es|pe|net|io|dev)(?:/.*)?$",Rx))
                return new(Tool.Web,target);
            if(p.Roots.Any(x=>Spanish.Key(x.Alias)==Spanish.Key(target)) || Files.SafeDocuments.Contains(Path.GetExtension(target)))
                return new(Tool.OpenItem,target);
            return new(Tool.Launch,target);
        }
        if(k.StartsWith("activa modo "))return new(Tool.Clarify,"No encuentro ese modo. Puedes crearlo en Ajustes · Rutinas.");
        return new(Tool.Chat,s);
    }
    static Intent Reminder(string s)
    {
        var m=Regex.Match(s,@"\b(?:en |de |por |durante )?(\d+|[a-záéíóú]+(?: y [a-záéíóú]+)?) (segundos?|minutos?|horas?|d[ií]as?)\b",Rx);
        if(m.Success)
        {
            int n=ParseNumber(Spanish.Key(m.Groups[1].Value));
            long seconds=n*(Spanish.Key(m.Groups[2].Value)[0] switch{'s'=>1L,'m'=>60L,'h'=>3600L,_=>86400L});
            string name=Strip(s.Remove(m.Index,m.Length).Trim(),@"(?:recu[eé]rdame|av[ií]same|programa|pon|configura|crea)?\s*(?:(?:un |el )?(?:temporizador|recordatorio))?\s*(?:para |que )?");
            if(seconds is >0 and <=31536000)return new(Tool.Remind,name.Length>0?name:"Terminó el temporizador.",Amount:(int)seconds);
        }
        m=Regex.Match(s,@"\b(?:(hoy|mañana)\s+)?a las?\s+(\d{1,2})(?::(\d{2}))?(?:\s*(am|pm))?\b",Rx);
        if(m.Success && int.TryParse(m.Groups[2].Value,out var h) && h<=23)
        {
            int min=m.Groups[3].Success?int.Parse(m.Groups[3].Value):0;
            if(min<60)
            {
                if(m.Groups[4].Success)h=h%12+(m.Groups[4].Value.ToLowerInvariant()=="pm"?12:0);
                var date=DateTime.Today.AddHours(h).AddMinutes(min);
                if(date<=DateTime.Now || Spanish.Key(m.Groups[1].Value)=="manana")date=date.AddDays(1);
                var name=Strip(s.Remove(m.Index,m.Length).Trim(),@"(?:recu[eé]rdame|av[ií]same|programa|crea)\s*(?:un recordatorio )?(?:que |para )?");
                return new(Tool.Remind,name.Length==0?"Recordatorio":name,Amount:Math.Max(1,(int)Math.Ceiling((date-DateTime.Now).TotalSeconds)));
            }
        }
        return new(Tool.Clarify,"Indica la hora o la duración. Por ejemplo, «recuérdame en 15 minutos hacer una pausa».");
    }
}
