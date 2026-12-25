using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Jarvis.Audio;
using Jarvis.Commands;
using static Jarvis.Desktop.Ui;

namespace Jarvis.Desktop;

public partial class SettingsWindow : Window
{
    readonly Assistant assistant;
    readonly bool wizard;
    readonly string[] tabs;
    static readonly string[] regular=["General","Voz","Micrófono","Modelos","Aplicaciones","Carpetas","Permisos","Rutinas","Memoria","Diagnóstico"];
    static readonly string[] onboarding=["Equipo","Modelos","Voz","Micrófono","Personalizar","Carpetas","Prueba"];
    readonly DispatcherTimer meter=new(){Interval=TimeSpan.FromMilliseconds(90)};
    CancellationTokenSource audioStop=new(),pageStop=new(),downloadStop=new();
    bool downloading,closed,building;
    int generation;
    ProgressBar? inputMeter;
    TextBlock? inputDetail;
    ClapCalibration? calibration;
    DateTime calibrationTime;
    public Preferences Value{get;private set;}
#if QA
    internal bool NonModalTest{get;set;}
#endif
    internal int PageIndex {get=>Navigation.SelectedIndex;set=>Navigation.SelectedIndex=value;}
    public SettingsWindow(Assistant core,bool first)
    {
        assistant=core;wizard=first;Value=core.Settings.Copy();tabs=wizard?onboarding:regular;
        InitializeComponent();Dark(this);
        var area=SystemParameters.WorkArea;Width=Math.Min(Width,area.Width-16);Height=Math.Min(Height,area.Height-16);
        Title=wizard?"Voz Local  •  Inicio":"Voz Local  •  Ajustes";
        Subtitle.Text=wizard?"Configuración inicial":"Preferencias";
        meter.Tick+=MeterTick;
        assistant.Mic.Impulse+=OnImpulse;
        Closing+=(_,e)=>
        {
            if(downloading){downloadStop.Cancel();e.Cancel=true;Message("Cancelando la descarga…");}
        };
        Closed+=(_,_)=>{
            closed=true;pageStop.Cancel();meter.Stop();assistant.Mic.Impulse-=OnImpulse;
            CancelAudio();assistant.Mic.SetMode(Jarvis.Audio.InputMode.Suspend);
        };
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){CancelAudio();e.Handled=true;if(!downloading)Close();else downloadStop.Cancel();}};
        foreach(var section in tabs)
        {
            var label=Text(section,13.5);
            label.Margin=new(4,3,0,3);
            label.ClearValue(TextBlock.ForegroundProperty);
            Navigation.Items.Add(label);
        }
        Navigation.SelectedIndex=0;
    }
    void Header(string title,string description){TitleText.Text=title;Summary.Text=description;}
    void Add(UIElement control)=>Page.Children.Add(control);
    void Section(string name)
    {
        var b=Text(name,14.5,"#A5E4EC",true);b.Margin=new(0,14,0,6);Add(b);
    }
    void Note(string s)
    {
        var b=Text(s,12.5,"#91B0C3");b.Margin=new(0,3,0,7);Add(b);
    }
    void Message(string message,bool error=false)
    {
        if(closed)return;Status.Text=message;Status.Foreground=C(error?"#FFB792":"#88DEDA");
    }
    void Change(Action action)
    {
        try{action();}
        catch(Exception e){Message(e.Message,true);}
    }
    async Task Try(Func<Task> action)
    {
        try{await action();}
        catch(OperationCanceledException){if(!closed)Message("Operación detenida.");}
        catch(Exception e){if(!closed)Message(e.Message,true);}
    }
    void Navigate(object sender,SelectionChangedEventArgs e)
    {
        if(Navigation.SelectedIndex>=0&&!building)DrawPage();
    }
    void DrawPage()
    {
        if(closed)return;
        building=true;
        try
        {
            generation++;
            pageStop.Cancel();pageStop.Dispose();pageStop=new();
            CancelAudio();meter.Stop();inputMeter=null;inputDetail=null;calibration=null;
            assistant.Mic.SetMode(Jarvis.Audio.InputMode.Suspend);
            Page.Children.Clear();Scroll.ScrollToTop();Message("");
            int index=Navigation.SelectedIndex;
            Local.Text=wizard?$"Paso {index+1} de {tabs.Length}":"Datos locales";
            BackButton.Content=wizard&&index>0?"Atrás":"Cancelar";
            SaveButton.Content=wizard?(index==tabs.Length-1?"Comenzar":"Continuar"):"Guardar cambios";
            switch(tabs[index])
            {
                case "Equipo":HardwarePage();break;
                case "Personalizar":case "General":GeneralPage();break;
                case "Voz":VoicePage();break;
                case "Micrófono":InputPage();break;
                case "Modelos":ModelPage();break;
                case "Aplicaciones":AppPage();break;
                case "Carpetas":FoldersPage();break;
                case "Permisos":PermissionsPage();break;
                case "Rutinas":RoutinesPage();break;
                case "Memoria":HistoryPage();break;
                case "Diagnóstico":DiagnosticsPage();break;
                case "Prueba":TestPage();break;
            }
        }
        catch(Exception ex){Message("No pude mostrar la sección. "+ex.Message,true);}
        finally{building=false;}
    }
    void SaveClick(object sender,RoutedEventArgs e)
    {
        if(downloading)return;
        if(wizard&&PageIndex<tabs.Length-1){PageIndex++;return;}
        if(string.IsNullOrWhiteSpace(Value.Name)||!Value.Name.Any(char.IsLetter)){Message("Escribe tu nombre o cómo quieres que te llame.",true);return;}
        if(!MainWindow.KeyBinding(Value.Hotkey,out _,out _))
        {Message("Usa Ctrl o Alt y una letra o número. Ctrl + Alt + S se reserva para detener.",true);return;}
        Value.Validate();
        if(!assistant.Models.Available(Value.Voice.Model()) && !Popup.Confirm(this,"Falta una voz","Puedes descargarla desde Modelos. ¿Guardar igualmente y usar solo texto por ahora?"))return;
        if(!assistant.Models.Available(Value.Voice.Model()))Value.Spoken=false;
        try
        {
            if(Value.AutoStart!=assistant.Settings.AutoStart)Startup(Value.AutoStart);
            Value.Configured=true;CancelAudio();
#if QA
            if(NonModalTest){Close();return;}
#endif
            DialogResult=true;
        }
        catch(Exception ex){Message("No pude guardar el inicio con Windows. "+ex.Message,true);}
    }
    internal static bool StartsWithWindows()
    {
        try
        {
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            return string.Equals(key?.GetValue("JARVIS.Desktop") as string,"\""+Environment.ProcessPath+"\" --tray",StringComparison.OrdinalIgnoreCase);
        }
        catch(System.Security.SecurityException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    static void Startup(bool enabled)
    {
        using var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if(enabled)key.SetValue("JARVIS.Desktop","\""+Environment.ProcessPath+"\" --tray");
        else key.DeleteValue("JARVIS.Desktop",false);
    }
    void BackClick(object sender,RoutedEventArgs e)
    {
        if(downloading){downloadStop.Cancel();return;}
        if(wizard&&PageIndex>0)PageIndex--;
        else DialogResult=false;
    }
    void HardwarePage()
    {
        Header("Bienvenido a Voz Local","Ajustaremos la voz, la escucha y el consumo de memoria en unos minutos.");
        Section("Tu equipo");
        Add(Text(SystemTools.Describe(Tool.Machine)));Note(SystemTools.Describe(Tool.Memory));
        var hw=Hardware.Read();
        Section("Perfil recomendado · "+hw.Recommended);
        Profiles();
        Section("Dependencias locales");
        var available=File.Exists(assistant.Paths.Engine)&&File.Exists(Path.Combine(assistant.Paths.EngineFolder,"onnxruntime.dll")) &&
            File.Exists(Path.Combine(assistant.Paths.EngineFolder,@"runtimes\win-x64\whisper.dll"));
        Add(Text(available?"Motores de conversación, oído y voz presentes.":"No se encontró el conjunto de motores completo. Revisa Diagnóstico.",13.5,available?"#88E6D8":"#FFBB94"));
        Note("El micrófono solo se abre si lo activas. La IA trabaja en el equipo. Para abrir páginas o descargar modelos tienes que pedirlo expresamente.");
    }
    void Profiles()
    {
        Add(Ui.Drop("Rendimiento",["Lite  ·  Consumo mínimo","Equilibrado  ·  Para 8 GB de RAM","Calidad  ·  Contexto ampliado"],(int)Value.Performance,i=>
        {
            Value.Performance=(Profile)i;
            Value.UnloadSeconds=i switch{0=>15,1=>60,_=>90};
            Value.BudgetMb=i switch{0=>1720,1=>2200,_=>2450};
            if(i==0)Value.Voice=Voice.Dave;
            else if(Value.Voice==Voice.Dave)Value.Voice=Voice.Profesional;
            if(!wizard)Dispatcher.BeginInvoke(DrawPage);
        }));
        Note("Lite prioriza la voz rápida de Dave. Equilibrado usa Whisper Base. Calidad admite Whisper Small si lo instalas. Ningún perfil inicia descargas automáticamente.");
    }
    void GeneralPage()
    {
        Header("A tu manera","Elige el trato, los atajos y el aspecto de la ventana.");
        Section("Cómo quieres que te llame");
        var name=Input(Value.Name,s=>Value.Name=s,"Nombre");name.MaxLength=32;Add(name);
        Add(Row(Btn("Deyson",()=>name.Text="Deyson"),Btn("Dey",()=>name.Text="Dey"),Btn("Señor",()=>name.Text="señor")));
        Section("Atajo de activación");
        Add(Input(Value.Hotkey,s=>Value.Hotkey=s.Trim(),"Atajo"));
        Note("Usa Ctrl, Alt o ambos con una letra o número. Esc detiene la respuesta y Ctrl + Alt + S funciona desde otras ventanas.");
        Add(Toggle("Iniciar con Windows en la bandeja",Value.AutoStart,v=>Value.AutoStart=v));
        Add(Toggle("Permanecer encima de otras ventanas",Value.Topmost,v=>Value.Topmost=v));
        Add(Toggle("Ventana compacta",Value.Compact,v=>Value.Compact=v));
        Add(Toggle("Reducir animaciones",Value.MotionOff,v=>Value.MotionOff=v));
        if(!wizard)
        {
            Section("Rendimiento");Profiles();
            Add(Range("Límite de memoria",750,3500,Value.BudgetMb,10,x=>$"{x:0} MiB",v=>Value.BudgetMb=(int)v));
            Add(Range("Liberar motores inactivos tras",5,600,Value.UnloadSeconds,5,x=>$"{x:0} s",v=>Value.UnloadSeconds=(int)v));
        }
    }
}
