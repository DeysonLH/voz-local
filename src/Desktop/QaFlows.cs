#if QA
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Jarvis.Commands;

namespace Jarvis.Desktop;

// Solo en la publicación especial de QA. Ventanas fuera de pantalla, base aislada.
// No se envían teclas, no se cambian preferencias del usuario ni se abre el micrófono.
static class QaFlows
{
    [DllImport("user32.dll")]static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(nint h,int id);

    static IEnumerable<DependencyObject> All(DependencyObject control)
    {
        yield return control;
        foreach(var child in LogicalTreeHelper.GetChildren(control).OfType<DependencyObject>())
            foreach(var x in All(child))yield return x;
    }
    static T Field<T>(SettingsWindow panel,string name) where T:DependencyObject
        =>All(panel.Page).OfType<T>().Single(x=>AutomationProperties.GetName(x)==name);
    static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
    static void Press(SettingsWindow panel,string name)
        =>Click(All(panel.Page).OfType<Button>().Single(x=>x.Content?.ToString()==name));
    static bool TryKey(MainWindow w,uint mods,uint key)
    {
        var handle=new WindowInteropHelper(w).Handle;
        int code=0x541f;
        if(!RegisterHotKey(handle,code,mods,key))return false;
        return UnregisterHotKey(handle,code);
    }
    public static async Task Run(MainWindow w,string run,Action<string> log,bool lite)
    {
        var events=new List<object>();
        var core=w.Core;
        var wall=Stopwatch.StartNew();
        var results=Path.Combine(run,"flujo.json");
        int failed=0;
        void Inspect(string name,bool ok,string detail="")
        {
            events.Add(new{name,ok,detail,elapsedMs=wall.ElapsedMilliseconds});
            log((ok?"OK ":"ERROR ")+name+" "+detail);
            if(!ok)failed++;
            File.WriteAllText(results,JsonSerializer.Serialize(events,new JsonSerializerOptions{WriteIndented=true}));
        }
        SettingsWindow Panel(bool onboarding)=>new(core,onboarding){
            Owner=w,WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,
            ShowActivated=false,ShowInTaskbar=false,NonModalTest=true
        };
        w.Show();
        await Task.Delay(450);
        Inspect("Inicio sin captura y sin motores",!core.Mic.Open&&core.Engines.ProcessIds.Length==0);
        Inspect("Capas vectoriales y reloj visible",w.Dial.Layers>=8&&w.Dial.ClockActive,w.Dial.Layers.ToString());
        Inspect("Atajo reservable y liberado en Windows",
            MainWindow.KeyBinding("Ctrl + Alt + J",out uint modifiers,out uint key)&&TryKey(w,modifiers,key));
        Inspect("Atajo de parada reservable y liberado en Windows",TryKey(w,0x4003,'S'));
        Inspect("Conflicto de atajos rechazado",!MainWindow.KeyBinding("Ctrl+Alt+S",out _,out _)&&!MainWindow.KeyBinding("J",out _,out _));
        await core.SetPaused(true);
        var wizard=Panel(true);
        wizard.Show();
        wizard.Value.Configured=false;
        for(int i=0;i<7;i++)
        {
            await Task.Delay(120);
            Inspect("Paso de bienvenida "+(i+1),wizard.PageIndex==i&&wizard.Page.Children.Count>0&&!wizard.Status.Text.StartsWith("No pude"),wizard.TitleText.Text);
            switch(i)
            {
                case 0:
                    var perf=Field<ComboBox>(wizard,"Rendimiento");
                    perf.SelectedIndex=0;
                    Inspect("Lite aplica voz, hilos y límite",wizard.Value.Voice==Voice.Dave&&wizard.Value.BudgetMb==1720&&Hardware.Parallelism(wizard.Value.Performance,Role.Llm)<=2);
                    perf.SelectedIndex=1;
                    break;
                case 2:
                    Field<ComboBox>(wizard,"Perfil vocal").SelectedIndex=2;
                    Field<Slider>(wizard,"Volumen del asistente").Value=1;
                    Inspect("Elección de voz sin encender el micrófono",wizard.Value.Voice==Voice.Ejecutivo&&wizard.Value.Volume==1&&!core.Mic.Open);
                    break;
                case 3:
                    Field<Slider>(wizard,"Sensibilidad").Value=61;
                    Inspect("Sensibilidad personalizable",wizard.Value.Tuning.Sensitivity==61);
                    break;
                case 4:
                    Press(wizard,"Dey");
                    Field<TextBox>(wizard,"Atajo").Text="Ctrl + Alt + K";
                    break;
                case 6:
                    Press(wizard,"Probar por texto");
                    await Task.Delay(300);
                    Inspect("Consulta real de hora en bienvenida",All(wizard.Page).OfType<TextBlock>().Any(x=>x.Text.Contains("Voz Local")&&x.Text.Contains(':')));
                    wizard.Value.Hotkey="Ctrl+Alt+S";Click(wizard.SaveButton);
                    Inspect("El formulario bloquea el atajo reservado",wizard.IsVisible&&wizard.Status.Text.Contains("reserva"));
                    Click(wizard.BackButton);
                    Inspect("Navegación atrás",wizard.PageIndex==5);
                    Click(wizard.SaveButton);
                    wizard.Value.Hotkey="Ctrl + Alt + K";
                    break;
            }
            Click(wizard.SaveButton);
        }
        Inspect("Fin de configuración",wizard.Value.Configured&&!wizard.IsVisible&&!wizard.Value.AutoStart);
        await core.Apply(wizard.Value);
        var saved=core.Memory.Load();
        Inspect("Preferencias leídas desde SQLite",saved.Name=="Dey"&&saved.Voice==Voice.Ejecutivo&&saved.Hotkey.EndsWith("K")&&saved.Tuning.Sensitivity==61&&!saved.Microphone);
        var panel=Panel(false);panel.Show();
        panel.PageIndex=7;await Task.Delay(120);
        foreach(var template in new[]{"Programación","Estudio","Buenos días"})
        {
            Press(panel,template);Press(panel,"Guardar rutina");
            Inspect("Guardar ejemplo "+template,panel.Status.Text.StartsWith("Rutina preparada"),panel.Status.Text);
        }
        var list=All(panel.Page).OfType<ListBox>().First();
        list.SelectedIndex=1;
        Field<TextBox>(panel,"Nombre de rutina").Text="mi consulta";
        Field<TextBox>(panel,"Acciones de rutina").Text="dime la hora\ndime la fecha";
        Press(panel,"Guardar rutina");
        Inspect("Editar rutina y expandir en dos pasos",panel.Value.Routines.Count==3&&Commander.Expand("activa mi consulta",panel.Value).Select(i=>i.Tool).SequenceEqual([Tool.Time,Tool.Date]));
        panel.Value.Permissions=[Permission.Memory];
        Click(panel.SaveButton);await core.Apply(panel.Value);await core.SetPaused(false);
        Inspect("Rutinas persistentes",core.Memory.Load().Routines.Count==3);
        w.Input.Text="Activa mi consulta";Click(w.SendButton);
        while(core.Busy&&wall.Elapsed.TotalSeconds<90)await Task.Delay(30);
        await Task.Delay(80);
        Inspect("Rutina ejecutada desde el campo de texto",w.Response.Text.Contains(':')&&w.Response.Text.Contains("Hoy es")&&core.Engines.ProcessIds.Length==0);
        Click(w.CompactButton);await Task.Delay(150);
        Inspect("Modo compacto",w.Width<=425&&core.Memory.Load().Compact);
        Click(w.CompactButton);
        var p=core.Settings.Copy();p.MotionOff=true;await core.Apply(p);
        await Task.Delay(150);
        Inspect("Sin temporizador al reducir animaciones en espera",!w.Dial.ClockActive);
        p.MotionOff=false;p.Spoken=true;p.Voice=Voice.Profesional;p.Volume=1;p.Name="Deyson";await core.Apply(p);
        await Task.Delay(150);
        int positions=0,nonzero=0;
        double maximum=1;
        var sample=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(20)};
        sample.Tick+=(_,_)=>{positions++;maximum=Math.Max(maximum,w.Dial.CoreScale);if(w.Dial.CoreScale>1.00001)nonzero++;};
        sample.Start();
        var turn=core.Activate();
        await turn;await Task.Delay(180);
        sample.Stop();
        Inspect("Escala del HUD durante sonido y saludo reales",nonzero>2&&maximum>1.00001&&w.Dial.CoreScale==1&&core.Voice.Speaker.Level==0,
            $"{nonzero} de {positions} lecturas con expansión, escala máxima {maximum:F6}");
        Inspect("Saludo servido sin motor",core.Engines.ProcessIds.Length==0);
        w.Hide();await Task.Delay(90);
        Inspect("Reloj de HUD cerrado en segundo plano",!w.Dial.ClockActive);
        await core.Voice.SpeakAsync("Buenas noches, Deyson. ¿En qué trabajaremos hoy?",p,default);
        Inspect("Muestra vocal completa desde el banco",core.Engines.ProcessIds.Length==0&&core.Voice.Speaker.Level==0);
        p.Spoken=false;p.HistoryDays=0;
        var limited=p.Copy();limited.BudgetMb=750;limited.Performance=Profile.Equilibrado;
        await core.Apply(limited);
        await core.Submit("Describe el Sol en una frase.");
        await Dispatcher.Yield(DispatcherPriority.Background);
        Inspect("Rechazar un motor que excede el presupuesto",core.States.State==Phase.SinMicrofono&&!core.Busy&&core.Engines.ProcessIds.Length==0&&w.Response.Text.Contains("límite de memoria"),w.Response.Text);
        await core.Submit("Dime la hora");
        await Dispatcher.Yield(DispatcherPriority.Background);
        Inspect("Consulta directa después del rechazo por memoria",w.Response.Text.Contains(':')&&core.Engines.ProcessIds.Length==0&&core.States.State==Phase.SinMicrofono,w.Response.Text);
        p.Performance=lite?Profile.Lite:Profile.Equilibrado;
        await core.Apply(p);
        var target=core.Models.Choose(Role.Llm,p);
        Inspect("Modelo solicitado para conversación",target==(lite?Models.SmallQwen:Models.Qwen),target);
        w.Show();await Task.Delay(250);
        int ticks=0;long longest=0;
        var elapsed=Stopwatch.StartNew();
        var heartbeat=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
        heartbeat.Tick+=(_,_)=>{ticks++;longest=Math.Max(longest,elapsed.ElapsedMilliseconds);elapsed.Restart();};
        heartbeat.Start();
        const string question="Explica las diferencias entre la energía solar y la energía hidráulica en cinco oraciones.";
        var generation=core.Submit(question);
        var start=Stopwatch.StartNew();
        // Vigilar los controles sin pedir el bloqueo de creación del proceso al despachador.
        // Una vez visible el texto, comprobar que el motor sigue vivo de forma independiente.
        while((w.Request.Text!=question||w.Response.Text.Length<8) &&
              !generation.IsCompleted && start.Elapsed.TotalSeconds<150)await Task.Delay(40);
        bool hasEngine=await Task.Run(()=>core.Engines.ProcessIds.Length>0);
        bool running=!generation.IsCompleted&&hasEngine&&w.Request.Text==question&&w.Response.Text.Length>=8;
        Inspect("Texto visible antes del fin de la respuesta",running,$"{w.Response.Text.Length} caracteres tras {start.ElapsedMilliseconds} ms"+(running?"":" · "+w.Response.Text));
        if(running)
        {
            Click(w.Privacy);
            Inspect("Activación del micrófono bloqueada durante el turno",!core.Mic.Open&&w.Activity.Text.Contains("antes de activar"));
        }
        start.Restart();Click(w.StopButton);await generation;await Task.Delay(60);heartbeat.Stop();
        Inspect("Respuesta del despachador WPF con Qwen activo",ticks>8&&running,$"{ticks} lecturas, intervalo máximo {longest} ms");
        Inspect("Parada desde el botón durante inferencia",!core.Busy&&core.Engines.ProcessIds.Length==0&&w.Response.Text.Contains("detenida"),start.ElapsedMilliseconds+" ms incluida espera de 60 ms");
        if(failed!=0)throw new Exception(failed+" comprobaciones de escritorio requieren revisión.");
    }
}
#endif
