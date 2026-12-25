using Jarvis.Audio;
using System.Diagnostics;

namespace Jarvis.Commands;

public interface IInteraction
{
    Task<bool> Confirm(string title,string details,CancellationToken ct);
    Task<int> Choose(string title,string[] choices,CancellationToken ct);
    void Display(Phase phase,string caption);
    void MicrophoneOff();
}
public sealed record Answer(string Text,string? Audio=null,bool Private=false,bool Model=false)
{
    public string ToSpeak=>Audio??Text;
}
public sealed class Commander(LocalMemory memory,ApplicationIndex apps,Conversation conversation,IInteraction ui)
{
    static string TimeOfDay=>DateTime.Now.Hour switch{>=5 and <12=>"Buenos días",>=12 and <19=>"Buenas tardes",_=>"Buenas noches"};
    static int greetings;
    public static string Welcome(Preferences p)
    {
        int turn=Interlocked.Increment(ref greetings);
        return turn%3==0?$"{TimeOfDay}, te escucho.":$"{TimeOfDay}, {p.Name}.";
    }
    public static string Greeting(Preferences p)
    {
        var start=Welcome(p);
        return p.Voice switch
        {
            Voice.Amigo=>start+" ¿Qué hacemos hoy?",Voice.Ejecutivo=>start+" Todo preparado.",
            _=>start+(greetings%2==0?" ¿En qué te ayudo?":" ¿En qué trabajaremos hoy?")
        };
    }
    static string PermissionName(Permission a)=>a switch
    {
        Permission.Applications=>"abrir aplicaciones",Permission.Windows=>"controlar ventanas",Permission.Media=>"control multimedia",
        Permission.Internet=>"abrir sitios web",Permission.Session=>"bloqueo de sesión",Permission.ReadFiles=>"lectura de archivos",
        Permission.WriteFiles=>"escritura de archivos",Permission.Removal=>"enviar a la papelera",Permission.Power=>"apagado y reinicio",
        _=>"memoria personal"
    };
    public static string PermissionLabel(Permission a)=>char.ToUpperInvariant(PermissionName(a)[0])+PermissionName(a)[1..];
    static bool IsRestricted(Intent i)=>i.Tool is Tool.Read or Tool.Summarize or Tool.OpenItem or Tool.Find or Tool.FindType or Tool.Windows or Tool.Processes or Tool.Notes or Tool.Reminders or Tool.Remember or Tool.Remind or Tool.NewNote or Tool.Recall or Tool.Web or Tool.SearchWeb;
    public static List<Intent> Expand(string text,Preferences p)
    {
        var plan=IntentParser.Plan(text,p);
        if(plan.Count!=1 || plan[0].Tool!=Tool.Routine)return plan;
        var routine=p.Routines.FirstOrDefault(x=>Spanish.Key(x.Name)==Spanish.Key(plan[0].Value));
        if(routine==null || routine.Actions.Length is <1 or >12)return [new(Tool.Clarify,"La rutina no está disponible. Revisa tus ajustes.")];
        var result=routine.Actions.SelectMany(s=>IntentParser.Plan(s,p)).ToList();
        if(result.Count>12 || result.Any(a=>a.Tool is Tool.Routine or Tool.Chat or Tool.Clarify or Tool.Stop))
            return [new(Tool.Clarify,"La rutina contiene un paso ambiguo o una llamada a otra rutina. Revísala en Ajustes.")];
        return result;
    }
    public async Task<Answer> Execute(string user,Preferences p,nint previous,Action<string> token,CancellationToken ct)
    {
        var plan=Expand(user,p);
        var responses=new List<Answer>();
        bool kept=p.Permissions.Contains(Permission.Memory)&&p.HistoryDays>0&&!LocalMemory.Sensitive(user);
        int index=0;
        foreach(var i in plan)
        {
            ct.ThrowIfCancellationRequested();
            index++;
            var watch=Stopwatch.StartNew();
            ui.Display(i.Tool is Tool.Chat or Tool.Summarize?Phase.Procesando:Phase.Ejecutando,
                plan.Count>1?$"Paso {index} de {plan.Count}":i.Tool==Tool.Chat?"Consultando el modelo local…":"Un momento…");
            string status="Procesada";
            try
            {
                if(i.Access is { } access && !p.Permissions.Contains(access))
                    throw new UnauthorizedAccessException($"Para continuar habilita «{PermissionName(access)}» en Ajustes · Permisos.");
                var answer=await Perform(i,p,previous,token,ct).ConfigureAwait(false);
                responses.Add(answer);
                if(answer.Text=="Acción cancelada.")status="Cancelada";
                if(answer.Text.Contains("no confirmó",StringComparison.OrdinalIgnoreCase))status="Sin confirmar";
            }
            catch(OperationCanceledException){status="Cancelada";throw;}
            catch(Exception e)when(e is UnauthorizedAccessException or FileNotFoundException or InvalidOperationException or DirectoryNotFoundException)
            {
                status=e is UnauthorizedAccessException?"Sin permiso":"No disponible";
                responses.Add(new(e.Message,Private:true));
            }
            catch(Exception e)when(e is IOException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or InvalidDataException)
            {
                status="Error";
                responses.Add(new(e is IOException && !e.Message.Contains('\\')?e.Message:"Windows no pudo completar la operación. Revisa los permisos, el archivo y los dispositivos.",Private:true));
            }
            finally
            {
                if(p.HistoryDays>0)memory.Add(RecordType.Action,$"{i.Tool} · {status} · {watch.ElapsedMilliseconds} ms");
            }
            if(status is "Cancelada" or "Error" or "Sin permiso")break;
        }
        string text=string.Join("\n",responses.Select(r=>r.Text));
        string spoken=string.Join(" ",responses.Select(r=>r.ToSpeak).Where(s=>s.Length>0));
        bool restricted=responses.Any(x=>x.Private)||plan.Any(IsRestricted);
        if(kept&&!restricted)
        {
            memory.Add(RecordType.User,user);
            memory.Add(RecordType.Assistant,text);
        }
        return new(text,spoken,restricted,responses.Any(r=>r.Model));
    }
    async Task<Answer> Perform(Intent i,Preferences p,nint previous,Action<string> token,CancellationToken ct)
    {
        var files=new Files(p);
        var now=DateTime.Now;
        var cancel=new Answer("Acción cancelada.");
        switch(i.Tool)
        {
            case Tool.Chat:
                return new(await conversation.ReplyAsync(i.Value,p,token,ct).ConfigureAwait(false),Model:true);
            case Tool.Stop:return cancel;
            case Tool.Clarify:return new(i.Value);
            case Tool.Greet:return new(Greeting(p));
            case Tool.Help:return new("Prueba con «abre el explorador», «pon un temporizador de cinco minutos», «busca AcademiGO» o «¿cuánta RAM tengo?». Consulta Ajustes para personalizar rutinas y permisos.");
            case Tool.Time:return new((now.Hour==1?"Es la ":"Son las ")+now.ToString("H:mm")+".",Spanish.Clock(now));
            case Tool.Date:return new("Hoy es "+now.ToString("dddd d 'de' MMMM 'de' yyyy",Spanish.Culture).ToLower(Spanish.Culture)+".");
            case Tool.Memory or Tool.Disk or Tool.Battery or Tool.Machine or Tool.Processes or Tool.Windows:
                string info=SystemTools.Describe(i.Tool);
                return new(info,i.Tool is Tool.Processes or Tool.Windows?info.Split('\n')[0]+(info.Contains('\n')?" Puedes ver la lista en pantalla.":""):null);
            case Tool.Launch:
            {
                var list=await apps.Match(i.Value,p,ct).ConfigureAwait(false);
                if(list.Count==0)return new($"No encontré «{i.Value}» entre las aplicaciones instaladas. Revisa el nombre o añade un alias.");
                int n=list.Count==1?0:await ui.Choose("¿Qué aplicación quieres abrir?",list.Select(a=>a.Name).ToArray(),ct);
                if(n<0||n>=list.Count)return cancel;
                var app=list[n];
                var result=await apps.Launch(app,p,ct).ConfigureAwait(false);
                if(result.Verified&&p.Permissions.Contains(Permission.Memory))memory.Used(app.Name);
                if(result.Verified)
                    return new(result.Message,app.ProcessName.Equals("CalculatorApp",StringComparison.OrdinalIgnoreCase)?"La calculadora está abierta.":p.Voice==Voice.Ejecutivo?"Listo.":result.Message);
                return new(result.Message);
            }
            case Tool.Close or Tool.Previous or Tool.Minimize or Tool.Maximize or Tool.Restore or Tool.Focus:
            {
                var list=WindowControl.Match(i,p,previous);
                if(list.Count==0)return new("No encuentro esa ventana abierta.");
                int n=list.Count==1?0:await ui.Choose("Selecciona una ventana",list.Select(w=>w.Caption).ToArray(),ct);
                if(n<0||n>=list.Count)return cancel;
                var win=list[n];
                if(i.Tool==Tool.Close && !await ui.Confirm("¿Cerrar esta ventana?",win.Caption+"\n\nSe solicitará un cierre normal. Guarda tu trabajo si la aplicación lo pide.",ct))return cancel;
                return new(await WindowControl.Apply(i.Tool,win,ct));
            }
            case Tool.Web or Tool.SearchWeb:return new(SystemTools.Web(i));
            case Tool.Volume or Tool.RelativeVolume or Tool.Mute or Tool.Unmute:return new(SystemTools.Volume(i));
            case Tool.PlayPause or Tool.Next or Tool.Back:return new(WindowControl.Media(i.Tool)?"Envié el control al reproductor activo.":"No pude enviar el control multimedia.");
            case Tool.Shutdown or Tool.Restart or Tool.Lock:
            {
                string action=i.Tool==Tool.Shutdown?"apagar el equipo":i.Tool==Tool.Restart?"reiniciar el equipo":"bloquear la sesión";
                if(!await ui.Confirm($"¿Quieres {action}?","Se aplicará inmediatamente. Asegúrate de haber guardado tu trabajo.",ct))return cancel;
                return new(await SystemTools.Session(i.Tool,ct));
            }
            case Tool.MicrophoneOff:ui.MicrophoneOff();return new("Micrófono desactivado.");
            case Tool.Find or Tool.FindType or Tool.OpenItem or Tool.Read or Tool.Summarize or Tool.Delete or Tool.Rename:
            {
                if(!p.Permissions.Contains(Permission.ReadFiles))throw new UnauthorizedAccessException("Habilita la lectura para buscar documentos.");
                var candidates=i.Tool==Tool.FindType?files.Search("",i.Value,i.Extra,ct):files.Search(i.Value,"","",ct);
                if(candidates.Count==0)return new("No encontré coincidencias en las ubicaciones autorizadas que revisé.");
                if(i.Tool is Tool.Find or Tool.FindType)
                {
                    var heading=candidates.Count==1?"Encontré una coincidencia.":$"Encontré {candidates.Count} coincidencias"+(candidates.Count==30?" o más.":".");
                    return new(heading+"\n"+string.Join("\n",candidates.Select(x=>x.Path)),heading+" Puedes ver las rutas en pantalla.",true);
                }
                int n=candidates.Count==1?0:await ui.Choose("¿Cuál de estos elementos?",candidates.Select(a=>a.Path).ToArray(),ct);
                if(n<0||n>=candidates.Count)return cancel;
                var selected=candidates[n];
                if(i.Tool==Tool.OpenItem)
                {
                    files.Open(selected);
                    return new("Pedí a Windows que abra "+selected.Name+".","Listo.",true);
                }
                if(i.Tool==Tool.Delete)
                {
                    if(!p.Permissions.Contains(Permission.ReadFiles))throw new UnauthorizedAccessException("Habilita la lectura de archivos para buscar el documento.");
                    if(!await ui.Confirm("¿Enviar este archivo a la papelera?",selected.Path+"\n\nWindows puede pedir otra confirmación si no se puede recuperar.",ct))return cancel;
                    ct.ThrowIfCancellationRequested();files.Recycle(selected.Path);
                    return new(File.Exists(selected.Path)?"Windows mantuvo el archivo.":"El archivo ya no está en la carpeta.",Private:true);
                }
                if(i.Tool==Tool.Rename)
                {
                    if(!await ui.Confirm("¿Cambiar el nombre?",selected.Path+"\n\nNuevo nombre · "+Files.Leaf(i.Extra),ct))return cancel;
                    ct.ThrowIfCancellationRequested();
                    string dest=files.Rename(selected.Path,i.Extra);
                    return new("Nombre actualizado a "+Path.GetFileName(dest)+".",Private:true);
                }
                var doc=files.Read(selected.Path,ct);
                string suffix=doc.Partial?"\nVista parcial por el límite de lectura.":"";
                if(i.Tool==Tool.Read)
                    return new(doc.Text+suffix,doc.Text.Length<=700?doc.Text:doc.Text[..700]+". El resto del texto está en pantalla.",true);
                return new(await conversation.ReplyAsync(doc.Text,p,token,ct,true)+suffix,Private:true,Model:true);
            }
            case Tool.NewFolder:
                return new("Carpeta creada en "+files.CreateDirectory(i.Value),"Carpeta creada.",true);
            case Tool.Organize:
            {
                var moves=files.Propose(i.Value);
                if(moves.Count==0)return new("No encuentro documentos para organizar sin conflictos.");
                var summary=string.Join("\n",moves.Select(m=>Path.GetFileName(m.Source)+" → "+Path.GetFileName(Path.GetDirectoryName(m.Destination))));
                if(!await ui.Confirm($"¿Mover {moves.Count} archivos por tipo?",Path.GetDirectoryName(moves[0].Source)+"\n\n"+summary,ct))return cancel;
                int count=files.Organize(moves,ct);
                return new($"Organicé {count} de {moves.Count} archivos.",Private:true);
            }
            case Tool.NewNote or Tool.Remember:
            {
                if(i.Extra=="txt")
                {
                    if(!p.Permissions.Contains(Permission.WriteFiles))throw new UnauthorizedAccessException("Habilita la escritura en las carpetas autorizadas.");
                    return new("Nota guardada en "+files.SaveNote(i.Value),"Nota guardada.",true);
                }
                var id=memory.Add(RecordType.Note,(i.Tool==Tool.Remember?"Preferencia · ":"")+i.Value);
                return new(id==0?"Por seguridad, no guardo credenciales ni datos sensibles.":i.Tool==Tool.Remember?"Lo tendré en cuenta.":"Nota guardada.");
            }
            case Tool.Notes or Tool.Reminders or Tool.Recall:
            {
                var entries=memory.Read(i.Tool==Tool.Reminders?RecordType.Reminder:RecordType.Note,30,i.Tool==Tool.Recall?"Preferencia · %":"");
                if(entries.Count==0)return new(i.Tool==Tool.Reminders?"No tienes recordatorios pendientes.":i.Tool==Tool.Recall?$"Te llamas {p.Name}.":"No hay notas guardadas.");
                string body=string.Join("\n",entries.Select(e=>i.Tool==Tool.Reminders?e.ToString():e.Text));
                return new(body,body.Length>500?body[..500]+". Continúa en pantalla.":body,true);
            }
            case Tool.Remind:
            {
                var due=LocalMemory.Now+i.Amount;
                if(memory.Add(RecordType.Reminder,i.Value,due)==0)return new("No pude guardar un recordatorio con datos sensibles.");
                var at=DateTimeOffset.FromUnixTimeSeconds(due).ToLocalTime();
                return new(i.Amount<60?$"Te avisaré en {i.Amount} segundos.":"Te avisaré "+at.ToString("dd/MM/yyyy 'a las' HH:mm",Spanish.Culture)+".");
            }
            default:throw new InvalidOperationException("Comando no disponible.");
        }
    }
}
