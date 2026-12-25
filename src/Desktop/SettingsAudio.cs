using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jarvis.Audio;
using Jarvis.Commands;
using static Jarvis.Desktop.Ui;

namespace Jarvis.Desktop;

public partial class SettingsWindow
{
    internal void CancelAudio()
    {
        if(!audioStop.IsCancellationRequested)_=audioStop.CancelAsync();
        audioStop=new();calibration=null;meter.Stop();
        assistant.Mic.SetMode(Jarvis.Audio.InputMode.Suspend);
    }
    void Device(bool capture)
    {
        try
        {
            var list=SoundDevices.All(capture);
            string label=capture?"Micrófono de entrada":"Salida de audio";
            Section(label);
            int current=list.FindIndex(d=>d.Id==(capture?Value.Input:Value.Output));
            if(current<0)
            {
                if(capture)Value.Input="";else Value.Output="";
                Note("El dispositivo anterior no está disponible. Se usará el predeterminado.");
            }
            Add(Ui.Drop(label,list.Select(x=>x.Name),Math.Max(0,current),i=>
            {
                CancelAudio();
                if(capture){Value.Input=list[i].Id;assistant.Mic.Close();}
                else Value.Output=list[i].Id;
            }));
            if(list.Count==1)Note("Windows no informa de ningún dispositivo activo.");
        }
        catch(Exception){Note("No pude enumerar los dispositivos de audio. Revisa los permisos y el servicio de sonido.");}
    }
    static string VoiceNote(Voice v)=>v switch
    {
        Voice.Profesional=>"Kokoro · Alex con un 32 % de Santa y ritmo sereno.",
        Voice.Amigo=>"Kokoro · Alex con ritmo más ágil y un trato cercano.",
        Voice.Ejecutivo=>"Kokoro · Predominio de Santa, dicción firme y respuestas breves.",
        Voice.Alex=>"Kokoro · Voz masculina clara. Velocidad original.",
        Voice.Santa=>"Kokoro · Voz masculina más grave. Velocidad original.",
        Voice.Dave=>"Piper · Voz española de baja latencia. Recomendada para respuestas rápidas.",
        _=>"Piper · Voz mexicana. Requiere descarga opcional."
    };
    async Task Preview(Voice voice,string phrase)
    {
        CancelAudio();var ct=audioStop.Token;
        var p=Value.Copy();p.Spoken=true;p.Voice=voice;
        if(!assistant.Models.Available(voice.Model())){Message("Instala la voz en Modelos para poder escucharla.",true);return;}
        if(p.Volume==0){Message("Sube el volumen del asistente para escuchar la prueba.",true);return;}
        Message("Preparando "+voice.Label()+"…");
        await Try(async()=>
        {
            await assistant.Voice.SpeakAsync(phrase,p,ct,()=>Dispatcher.BeginInvoke(()=>{if(!ct.IsCancellationRequested)Message("Reproduciendo "+voice.Label()+"…");}));
            if(!ct.IsCancellationRequested)Message("Prueba terminada. Elige la voz que prefieras y guarda los cambios.");
        });
        
    }
    void VoicePage()
    {
        Header("Voz y pronunciación","Compara las muestras sin cambiar tu voz seleccionada. Para una prueba nueva también puedes escribir una frase.");
        Add(Toggle("Responder en voz alta",Value.Spoken,v=>Value.Spoken=v));
        Device(false);
        Section("Perfil vocal");
        Voice[] list=[Voice.Profesional,Voice.Amigo,Voice.Ejecutivo,Voice.Alex,Voice.Santa,Voice.Dave,Voice.Ald];
        var help=Text(VoiceNote(Value.Voice),12.5,"#86B0C0");
        var drop=Ui.Drop("Perfil vocal",list.Select(x=>x.Label()),Array.IndexOf(list,Value.Voice),i=>{Value.Voice=list[i];help.Text=VoiceNote(list[i]);});
        Add(drop);Add(help);
        Add(Range("Velocidad",.76,1.30,Value.Speed,.01,x=>$"{x:0.00} ×",x=>Value.Speed=(float)Math.Round(x,2)));
        Add(Range("Volumen del asistente",0,100,Value.Volume,1,x=>$"{x:0} %",x=>Value.Volume=(int)x));
        var phrase=Input("Buenas noches, Deyson. ¿En qué trabajaremos hoy?",_=>{},"Texto de prueba");phrase.MaxLength=300;
        Add(phrase);
        Add(Row(Btn("Escuchar selección",async()=>await Preview(Value.Voice,phrase.Text),true),
            Btn("Detener",()=>{CancelAudio();Message("Audio detenido.");}),
            Btn("Probar altavoz",async()=>{CancelAudio();await Try(()=>assistant.Voice.Speaker.PlayAsync(AudioClip.Cue(),Value.Output,Value.Volume/100f,audioStop.Token));})));
        Section("Comparar una voz");
        Add(Row(list.Select(v=>Btn(v switch{Voice.Profesional=>"Profesional",Voice.Ejecutivo=>"Ejecutivo",_=>v.ToString()},async()=>await Preview(v,phrase.Text))).ToArray()));
        Note("Los perfiles combinan estilos y velocidad compatibles con el motor. Una frase nueva puede tardar en sintetizarse, especialmente al cargar Kokoro.");
    }
    async Task<bool> OpenForTest()
    {
        if(!Value.Microphone){Message("Primero habilita el micrófono en este panel.",true);return false;}
        await assistant.SetInput(true,Value.Input,false);
        if(!assistant.Mic.Open){Message("No se abrió el micrófono. Comprueba el permiso en Privacidad de Windows.",true);return false;}
        return true;
    }
    void InputPage()
    {
        Header("Escucha y palmadas","Comprueba primero el nivel de entrada. Utiliza tu posición de trabajo habitual para calibrar.");
        Add(Toggle("Permitir el uso del micrófono",Value.Microphone,v=>
        {
            Value.Microphone=v;if(!v){CancelAudio();assistant.Mic.Close();if(inputMeter!=null)inputMeter.Value=0;Message("El dispositivo está cerrado.");}
        }));
        Device(true);
        inputMeter=new ProgressBar{Height=8,Minimum=0,Maximum=1,Foreground=C("#5CCCD1"),Background=C("#1A3448"),BorderThickness=new(0),Margin=new(0,4,0,6)};
        Add(inputMeter);inputDetail=Text("El medidor se activa durante una prueba.",13,"#9EBCCC");Add(inputDetail);
        Add(Row(Btn("Medir entrada",async()=>await Try(()=>BeginCalibration(false))),
            Btn("Calibrar palmadas",async()=>await Try(()=>BeginCalibration(true)),true),
            Btn("Detener",()=>{CancelAudio();inputMeter.Value=0;Message("Medición detenida.");})));
        Add(Toggle("Activar con dos palmadas",Value.Claps,v=>Value.Claps=v));
        Add(Range("Sensibilidad",0,100,Value.Tuning.Sensitivity,1,v=>$"{v:0} %",v=>Value.Tuning=Value.Tuning with {Sensitivity=(int)v}));
        Add(Range("Intervalo mínimo",120,500,Value.Tuning.MinMs,10,v=>$"{v:0} ms",v=>Value.Tuning=Value.Tuning with {MinMs=(int)v}));
        Add(Range("Intervalo máximo",580,1400,Value.Tuning.MaxMs,10,v=>$"{v:0} ms",v=>Value.Tuning=Value.Tuning with {MaxMs=(int)v}));
        if(Value.Tuning.TypicalPeak>0)
            Note($"Calibrado · Pico medio {Value.Tuning.TypicalPeak:0.00} · Centro espectral {Value.Tuning.CenterHz:0} Hz.");
        Add(Row(Btn("Restablecer detector",()=>{Value.Tuning=new();DrawPage();})));
        Section("Final de frase");
        Add(Range("Esperar el inicio de voz",3,45,Value.WaitSeconds,1,v=>$"{v:0} s",v=>Value.WaitSeconds=(int)v));
        Add(Range("Silencio para terminar",300,2000,Value.SilenceMs,50,v=>$"{v:0} ms",v=>Value.SilenceMs=(int)v));
        Add(Toggle("Permitir «detente» y «cancela» mientras habla",Value.HeadphoneInterrupt,v=>Value.HeadphoneInterrupt=v));
        Note("Solo con auriculares. Usa reconocimiento adicional. Con altavoces deja la opción apagada para evitar eco y detén la voz con Esc o Ctrl + Alt + S.");
    }
    async Task BeginCalibration(bool guided)
    {
        CancelAudio();int page=generation;
        if(!await OpenForTest()||closed||page!=generation)return;
        assistant.Mic.Configure(guided?new ClapTuning(84,130,1200):Value.Tuning,true);
        calibrationTime=DateTime.UtcNow;
        calibration=guided?new ClapCalibration():null;
        assistant.Mic.SetMode(InputMode.Calibration);
        Message(calibration?.Instruction??"Medición activa. No se guarda audio.");meter.Start();
    }
    void MeterTick(object? sender,EventArgs e)
    {
        if(inputMeter==null || inputDetail==null)return;
        inputMeter.Value=assistant.Mic.Level;
        var elapsed=(DateTime.UtcNow-calibrationTime).TotalSeconds;
        if(calibration?.Step==0)
        {
            inputDetail.Text=$"Midiendo el ambiente · {Math.Min(3,(int)elapsed+1)} de 3 s";
            if(elapsed>=3)
            {
                if(!assistant.Mic.HasSignal){CancelAudio();Message("El micrófono no entrega muestras.",true);return;}
                calibration.SetAmbient(assistant.Mic.Noise);
                inputDetail.Text="Ambiente medido. Esperando tu primera palmada.";
                Message(calibration.Instruction);
            }
        }
        else if(elapsed>120){CancelAudio();Message("La medición terminó por inactividad.");}
    }
    void OnImpulse(ClapEvent e)
    {
        Dispatcher.BeginInvoke(()=>
        {
            if(!meter.IsEnabled||inputDetail==null||closed||calibration?.Step==0)return;
            inputDetail.Text=$"{(e.Accepted?"Impulso detectado":"Señal descartada")} · {e.Impulse.CenterHz:0} Hz · {e.Impulse.Snr:0} dB sobre el ruido";
            if(calibration==null)return;
            calibration.Feed(e);Message(calibration.Instruction);
            if(calibration.Step==3)
            {
                Value.Tuning=calibration.Finish();Value.Claps=true;DrawPage();
                Message($"Calibración completada. Sensibilidad {Value.Tuning.Sensitivity} %. Guarda los ajustes para aplicarla.");
            }
        });
    }
    void TestPage()
    {
        Header("Una primera conversación","Di «abre la calculadora» para probar el reconocimiento, o pregunta la hora. Esta prueba no lanza aplicaciones.");
        var prompt=Input("¿Qué hora es?",_=>{},"Pregunta para la prueba");
        var result=Text("",15,"#BCF6F4");
        Add(prompt);
        Add(Row(Btn("Probar por texto",async()=>await Try(()=>Trial(prompt.Text,false,result)),true),
            Btn("Usar micrófono",async()=>await Try(()=>Trial("",true,result))),
            Btn("Detener",CancelAudio)));
        Add(result);
        Section("Tu configuración");
        Add(Text($"{Value.Name}   ·   {Value.Performance}   ·   {Value.Voice.Label()}",14));
        Note(Value.Microphone?"Al terminar, podrás hablar con el botón de micrófono o con el atajo elegido.":"El micrófono está desactivado. Podrás escribir y activarlo cuando quieras.");
        Note("Al cerrar la ventana, Voz Local continúa en la bandeja. Para cerrar la aplicación por completo usa Salir en el menú del icono.");
    }
    async Task Trial(string text,bool listen,TextBlock result)
    {
        CancelAudio();var ct=audioStop.Token;
        if(listen)
        {
            if(!await OpenForTest())return;
            result.Text="Escuchando…";
            var samples=await assistant.Mic.ListenAsync(10,Value.SilenceMs,ct);
            if(samples.Length==0){result.Text="No detecté voz.";return;}
            result.Text="Reconociendo la frase…";
            text=await assistant.Voice.Transcribe(samples,Value,ct);
        }
        if(string.IsNullOrWhiteSpace(text)){result.Text="No reconocí una pregunta.";return;}
        var i=IntentParser.Plan(text,Value)[0];
        result.Text="Tú · "+text+"\n\nVoz Local · ";
        string answer=i.Tool switch
        {
            Tool.Time=>"Son las "+DateTime.Now.ToString("H:mm")+".",
            Tool.Greet=>Commander.Greeting(Value),
            Tool.Memory=>SystemTools.Describe(Tool.Memory),
            Tool.Chat=>await new Conversation(assistant.Engines,assistant.Memory).ReplyAsync(text,Value,_=>{},ct),
            _=>"Reconocí la instrucción. Al terminar la configuración podré ejecutarla."
        };
        result.Text+=answer;await assistant.Voice.SpeakAsync(answer,Value,ct);
    }
}
