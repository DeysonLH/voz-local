using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Jarvis.Audio;
using Jarvis.Commands;

namespace Jarvis.Tests;

// Solo en el ejecutable de QA. La señal entra por los mismos eventos PCM que WASAPI.
// Para este recorrido no se lee ninguna entrada física ni se concede permiso de control.
internal sealed class Replay : IWaveIn
{
    public event EventHandler<WaveInEventArgs>? DataAvailable;
    public event EventHandler<StoppedEventArgs>? RecordingStopped;
    public WaveFormat WaveFormat {get;set;}=new(16000,16,1);
    public bool Running {get;private set;}
    public void StartRecording()=>Running=true;
    public void StopRecording(){Running=false;RecordingStopped?.Invoke(this,new StoppedEventArgs());}
    public void Dispose()=>Running=false;
    public async Task Send(float[] data,bool timed=false)
    {
        byte[] packet=new byte[640];
        var watch=Stopwatch.StartNew();
        for(int start=0;start<data.Length && Running;start+=320)
        {
            int n=Math.Min(320,data.Length-start);
            for(int i=0;i<n;i++)
                BitConverter.TryWriteBytes(packet.AsSpan(i*2),(short)(Math.Clamp(data[start+i],-1,1)*32767));
            DataAvailable?.Invoke(this,new WaveInEventArgs(packet,n*2));
            if(timed)
            {
                int delay=(start+n)/16-(int)watch.ElapsedMilliseconds;
                if(delay>0)await Task.Delay(delay);
            }
        }
    }
}

static class Integration
{
    static readonly ConcurrentQueue<object> evidence=new();
    static int failures;
    static readonly Stopwatch wall=Stopwatch.StartNew();
    static void Check(string topic,bool ok,string info="",long? ms=null)
    {
        if(!ok)failures++;
        evidence.Enqueue(new {topic,ok,info,ms,elapsed=wall.ElapsedMilliseconds});
        Console.WriteLine($"{(ok?"OK":"ERROR")} {topic} {ms?.ToString()} {info}");
    }
    static async Task Wait(Func<bool> yes,int seconds=30)
    {
        var start=Stopwatch.StartNew();
        while(!yes())
        {
            if(start.Elapsed.TotalSeconds>seconds)throw new TimeoutException("El estado esperado no llegó en "+seconds+" segundos.");
            await Task.Delay(15);
        }
    }
    static float[] Resample(float[] x,int rate)
    {
        using var stream=new RawSourceWaveStream(new MemoryStream(Wire.ToBytes(x)),WaveFormat.CreateIeeeFloatWaveFormat(rate,1));
        var converted=new WdlResamplingSampleProvider(stream.ToSampleProvider(),16000);
        var samples=new float[(int)(x.Length*16000L/rate)+22000];
        converted.Read(samples,3400,samples.Length-3400);
        return samples;
    }
    static bool Alive(int id)
    {
        try{using var p=Process.GetProcessById(id);return !p.HasExited;}
        catch(ArgumentException){return false;}
    }
    public static async Task<int> Run(string[] args)
    {
        string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisBuild");
        string qa=Environment.GetEnvironmentVariable("JARVIS_QA")??Path.Combine(cache,"qa");
        Directory.CreateDirectory(qa);
        var home=Path.Combine(qa,"test-"+Guid.NewGuid().ToString("N"));
        var paths=new LocalPaths(args.FirstOrDefault()??Path.Combine(cache,"fast"),home);
        var prefs=new Preferences{Configured=true,Volume=1,Spoken=true,Microphone=true,UnloadSeconds=5,Permissions=[Permission.Memory]};
        using(var db=new LocalMemory(paths.Database))db.Save(prefs);
        var input=new Replay();
        var ui=new DialogProbe();
        var core=new Assistant(paths,ui,new Microphone(_=>input));
        var pids=new HashSet<int>();
        int peak=0;
        string output="",heard="";
        var states=new ConcurrentQueue<Phase>();
        var period=new ConcurrentQueue<(float level,double seconds)>();
        long activation=-1;
        int wakes=0;
        core.Wake+=()=>{Interlocked.Increment(ref wakes);activation=wall.ElapsedMilliseconds;};
        core.Heard+=msg=>heard=msg;
        core.Output+=s=>output=s;
        core.States.Changed+=(s,_)=>{states.Enqueue(s);Console.WriteLine(s);};
        core.Voice.Speaker.Frame+=(x,t)=>period.Enqueue((x,t));
        using var end=new CancellationTokenSource();
        var sample=Task.Run(async()=>
        {
            while(!end.IsCancellationRequested)
            {
                peak=Math.Max(peak,(int)core.Engines.MemoryMb);
                foreach(int pid in core.Engines.ProcessIds)pids.Add(pid);
                await Task.Delay(50);
            }
        });
        try
        {
            await core.Start();
            Check("Captura de prueba en espera",input.Running && core.Mic.Mode==InputMode.Standby && core.States.State==Phase.Espera);
            Check("Saludo precalculado",core.Voice.HasPhrase(Voice.Profesional,"Buenas tardes, Deyson."));
            var timer=Stopwatch.StartNew();
            foreach(var m in Models.All.Where(x=>x.Bundled))
                Check("Integridad "+m.Name,await core.Models.CheckAsync(m,default));
            Check("Verificación de modelos",true,"SHA-256",timer.ElapsedMilliseconds);
            async Task<Reply> Synthesize(string text,Voice voice)
            {
                timer.Restart();
                var r=await core.Engines.Run(Role.Tts,new(text,Voice:voice),prefs,default);
                var samples=Wire.FromBytes(r.Pcm);
                Check("Síntesis "+voice,samples.Length>r.Rate*.2 && samples.All(float.IsFinite) && samples.Max()>.01,
                    $"{samples.Length/(double)r.Rate:F3} s de PCM a {r.Rate} Hz",timer.ElapsedMilliseconds);
                return r;
            }
            var spoken=await Synthesize("Dime la hora, por favor.",Voice.Dave);
            float[] phrase=Resample(Wire.FromBytes(spoken.Pcm),spoken.Rate);
            var clapPaths=Directory.GetFiles(Path.Combine(qa,"same-channel"),"*.pcm").Order(StringComparer.Ordinal).Take(2).ToArray();
            var pair=AcousticTests.Mix(Wire.FromBytes(File.ReadAllBytes(clapPaths[0])),Wire.FromBytes(File.ReadAllBytes(clapPaths[1])),420,new Random(174),.53f,23,2);
            var calibration=new ClapCalibration();
            int seen=0;
            void Count(ClapEvent e){if(e.Accepted)seen++;calibration.Feed(e);}
            core.Mic.Impulse+=Count;
            core.Mic.Configure(new ClapTuning(84,130,1200),true);
            core.Mic.SetMode(InputMode.Calibration);
            await input.Send(new float[48000]);
            calibration.SetAmbient(core.Mic.Noise);
            // Tres individuales separadas por un segundo y dos parejas separadas por dos.
            float[] single=pair[..10000];
            for(int j=0;j<3;j++){await input.Send(single);await input.Send(new float[6000]);}
            await input.Send(pair);await input.Send(new float[16000]);await input.Send(pair);
            core.Mic.Impulse-=Count;
            Check("Calibración completa por audio",calibration.Step==3&&seen==7&&wakes==0&&calibration.Finish().MaxMs>=420,$"{seen} impulsos aceptados");
            core.Mic.Configure(prefs.Tuning,true);core.Mic.SetMode(InputMode.Standby,400);
            await input.Send(new float[10400]);
            long at=wall.ElapsedMilliseconds;
            await input.Send(pair,true);
            await Wait(()=>wakes==1,5);
            long dt=activation-at-420-4900/16;
            Check("Doble palmada a evento de activación",dt>=0 && dt<500,"Entrada temporizada de 20 ms",dt);
            await Wait(()=>core.States.State==Phase.Hablando);
            Check("Bloqueo durante el saludo",core.Mic.Mode==InputMode.Suspend);
            await input.Send(pair);
            await input.Send(phrase);
            await Wait(()=>core.Mic.Mode==InputMode.Utterance);
            Check("Sin reactivación durante la reproducción",wakes==1 && heard=="");
            timer.Restart();
            await input.Send(phrase);
            await Wait(()=>heard.Length>0 || !core.Busy,120);
            Check("VAD y reconocimiento de orden de hora",heard.Length>0&&IntentParser.Plan(heard,prefs).FirstOrDefault()?.Tool==Tool.Time,heard,timer.ElapsedMilliseconds);
            await Wait(()=>!core.Busy,150);
            Check("Respuesta de hora",output.StartsWith("Son las")||output.StartsWith("Es la"),output);
            Check("Secuencia de estados",states.Contains(Phase.Activando)&&states.Contains(Phase.Hablando)&&states.Contains(Phase.Escuchando)&&states.Contains(Phase.Ejecutando)&&!states.Contains(Phase.Error)&&core.States.State==Phase.Espera,string.Join(" → ",states));
            Check("PCM real y retorno a cero",period.Count(x=>x.level>0)>10 && core.Voice.Speaker.Level==0,$"{period.Count} lecturas del reloj de audio");
            core.Engines.UnloadIdle();
            await core.SetInput(false,"");
            Check("Privacidad",!input.Running && !core.Mic.Open && !core.Settings.Microphone);
            var p=core.Settings.Copy();p.Spoken=false;await core.Apply(p);
            timer.Restart();await core.Submit("¿Cuánta RAM tengo?");
            Check("Consulta directa sin motores",core.Engines.ProcessIds.Length==0 && output.Length>3,output,timer.ElapsedMilliseconds);
            await core.Submit("Abre la calculadora");
            Check("Permiso denegado",output.Contains("habilita"),output);
            timer.Restart();
            var deltas=new ConcurrentQueue<string>();
            core.Output+=s=>{if(s.Length>0)deltas.Enqueue(s);};
            await core.Submit("Traduce al inglés: el libro está sobre la mesa.");
            Check("Modelo Qwen en fragmentos",deltas.Count>2&&output.Contains("book",StringComparison.OrdinalIgnoreCase),output,timer.ElapsedMilliseconds);
            timer.Restart();
            var task=core.Submit("Explica paso a paso las fases del ciclo del agua en un párrafo.");
            await Task.Delay(240);timer.Restart();core.Stop();await task;
            Check("Cancelar una inferencia",!core.Busy&&core.Engines.ProcessIds.Length==0&&output=="Acción detenida.",output,timer.ElapsedMilliseconds);
            await Synthesize("Listo.",Voice.Profesional);
            timer.Restart();await Wait(()=>core.Engines.ProcessIds.Length==0,20);
            Check("Descarga por inactividad",true,"Espera configurada de cinco segundos",timer.ElapsedMilliseconds);
            var testgroup=Models.Set(Voice.Dave.Model()).ToArray();
            Directory.CreateDirectory(paths.Extra);
            File.WriteAllText(Path.Combine(paths.Extra,testgroup.First(m=>m.Name.EndsWith(".json")).Name),"prueba");
            Check("Un archivo opcional suelto no sustituye el grupo",testgroup.All(m=>core.Models.FilePath(m).StartsWith(paths.Models)));
            await core.Models.DownloadAsync(Voice.Dave.Model(),new Progress<double>(),default);
            Check("Reparación desde copias locales",testgroup.All(m=>core.Models.FilePath(m).StartsWith(paths.Extra))&&core.Models.Available(Voice.Dave.Model()));
        }
        catch(Exception ex){Check("Excepción del recorrido",false,ex.ToString().Replace(qa,"<QA>").Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"<USUARIO>"));}
        finally
        {
            await end.CancelAsync();await sample;
            await core.Shutdown();
            await Task.Delay(400);
            Check("Sin procesos huérfanos",pids.Count>0 && pids.All(id=>!Alive(id)) && !input.Running,$"{pids.Count} procesos distintos.");
            Check("Memoria del ensayo",peak>0&&peak<2560,$"{peak} MiB de conjunto residente agregado. Muestreo cada 50 ms.");
            using(var db=new LocalMemory(paths.Database))Check("Persistencia del cierre del micrófono",!db.Load().Microphone);
            File.WriteAllText(Path.Combine(qa,"integration.json"),JsonSerializer.Serialize(evidence,new JsonSerializerOptions{WriteIndented=true}));
            if(Path.GetDirectoryName(home)==qa && Path.GetFileName(home).StartsWith("test-") && !File.GetAttributes(home).HasFlag(FileAttributes.ReparsePoint))Directory.Delete(home,true);
        }
        return failures==0?0:1;
    }
}
