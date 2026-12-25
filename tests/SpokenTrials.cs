using Jarvis.Audio;
using Jarvis.Commands;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System.Diagnostics;
using System.Text.Json;

namespace Jarvis.Tests;

// Solo clasificación. Ninguna transcripción se entrega al ejecutor de herramientas.
// La reproducción de interrupción es una prueba separada sin permisos de escritorio.
static class SpokenTrials
{
    sealed record Example(int Index,string Phrase,Tool Tool);
    static readonly Example[] List=[
        new(1,"Abre la calculadora.",Tool.Launch),
        new(2,"Abre Google Chrome.",Tool.Launch),
        new(3,"¿Qué hora es?",Tool.Time),
        new(4,"Busca el archivo AcademiGO.",Tool.Find),
        new(5,"Baja el volumen al treinta por ciento.",Tool.Volume),
        new(6,"Abre Visual Studio Code.",Tool.Launch),
        new(8,"Crea una carpeta llamada Proyecto Visión.",Tool.NewFolder),
        new(9,"Recuerda que prefiero trabajar por la mañana.",Tool.Remember),
        new(11,"Explícame cómo funciona la energía solar.",Tool.Chat),
        new(12,"Detente.",Tool.Stop),
        new(13,"Cancela.",Tool.Stop),
        new(20,"Dime la hora, por favor.",Tool.Time),
        new(21,"Dime la fecha de hoy.",Tool.Date),
        new(22,"¿Cuánta memoria tengo?",Tool.Memory),
        new(23,"Abre el bloc de notas.",Tool.Launch),
        new(24,"Muéstrame las ventanas abiertas.",Tool.Windows),
        new(25,"Pon un temporizador de cinco minutos.",Tool.Remind),
        new(26,"Abre el explorador de archivos.",Tool.Launch),
        new(27,"Dime la hora actual.",Tool.Time),
        new(28,"Baja el volumen.",Tool.RelativeVolume),
        new(29,"Silencia el sonido.",Tool.Mute),
        new(30,"Muestra mis notas.",Tool.Notes),
        new(31,"Quiero entrar a Chrome.",Tool.Launch)
    ];
    static float[] Mono(ISampleProvider input)
    {
        if(input.WaveFormat.Channels!=1)throw new InvalidDataException("La muestra debe ser mono.");
        var converter=new WdlResamplingSampleProvider(input,16000);
        var x=new float[16000*10];
        int n=converter.Read(x,0,x.Length);
        if(n<3200||n==x.Length)throw new InvalidDataException("Duración no válida.");
        float peak=x.Max(v=>Math.Abs(v));
        if(peak<.01f)throw new InvalidDataException("Sin señal");
        for(int i=0;i<n;i++)x[i]*=.58f/peak;
        return x[..n];
    }
    static float[] Saved(string qa,int voice,int id)
    {
        using var reader=new WaveFileReader(Path.Combine(qa,"engine",$"voice{voice}_{id}.wav"));
        return Mono(reader.ToSampleProvider());
    }
    static async Task<float[]> Generate(EnginePool engines,Preferences p,string phrase)
    {
        var response=await engines.Run(Role.Tts,new(Spanish.Speakable(phrase),Voice:Voice.Dave),p,default);
        if(response.Pcm==null)throw new InvalidDataException();
        using var stream=new RawSourceWaveStream(new MemoryStream(response.Pcm),WaveFormat.CreateIeeeFloatWaveFormat(response.Rate,1));
        return Mono(stream.ToSampleProvider());
    }
    static float[] WithSpace(float[] input, int snr, int seed)
    {
        var data=new float[input.Length+16000*3];
        if(snr!=0)
        {
            var rng=new Random(seed);
            double rms=Math.Sqrt(input.Average(s=>(double)s*s));
            double sum=0;
            float last=0;
            for(int i=0;i<data.Length;i++)
            {
                last=.58f*last+(rng.NextSingle()-.5f);
                data[i]=last;
                sum+=last*last;
            }
            float gain=(float)(rms/Math.Pow(10,snr/20d)/Math.Sqrt(sum/data.Length));
            for(int i=0;i<data.Length;i++)data[i]*=gain;
        }
        for(int i=0;i<input.Length;i++)data[24000+i]+=input[i];
        return data;
    }
    static bool Equivalent(Intent x,Intent y)
    {
        if(x.Tool!=y.Tool||x.Amount!=y.Amount)return false;
        if(x.Tool==Tool.Chat || x.Tool==Tool.Stop)return true;
        return Spanish.Key(x.Value)==Spanish.Key(y.Value)&&Spanish.Key(x.Extra)==Spanish.Key(y.Extra);
    }
    static async Task<int> Recognize(string qa,LocalPaths paths)
    {
        var p=new Preferences{Configured=true,Microphone=true,Permissions=[],Spoken=false,HistoryDays=0};
        var models=new Models(paths);
        using var engines=new EnginePool(paths,models);
        var service=new VoiceService(engines,paths);
        var input=new Replay();
        using var mic=new Microphone(_=>input);
        mic.Start("");
        var rows=new List<object>();
        var values=new List<(Example sample,int voice,float[] pcm)>();
        var file=Path.Combine(qa,"intenciones.json");
        foreach(var sample in List)
        {
            var control=IntentParser.Plan(sample.Phrase,p).Single();
            if(control.Tool!=sample.Tool)throw new InvalidOperationException($"Referencia incoherente {sample.Phrase} {control.Tool}");
            if(sample.Index<20)
                foreach(int v in new[]{0,6})values.Add((sample,v,Saved(qa,v,sample.Index)));
            else values.Add((sample,6,await Generate(engines,p,sample.Phrase)));
        }
        engines.UnloadIdle();
        int ok=0;
        foreach(var (sample,v,pcm) in values)
        foreach(int snr in new[]{0,17})
        {
            var control=IntentParser.Plan(sample.Phrase,p).Single();
            bool interrupt=sample.Tool==Tool.Stop;
            mic.Configure(new(),true);mic.SetMode(InputMode.Standby);
            var data=WithSpace(pcm,snr,2812+sample.Index*43+v);
            await input.Send(data[..16000]);
            using var cts=new CancellationTokenSource(6000);
            var listen=mic.ListenAsync(4,interrupt?340:700,cts.Token,interrupt);
            await input.Send(data[16000..]);
            bool ended=mic.Mode==InputMode.Suspend;
            if(!ended)await input.Send(new float[16000*5]);
            var received=await listen;
            int length=received.Length;
            var time=Stopwatch.StartNew();
            string transcript=await service.Transcribe(received,p,default,interrupt);
            long elapsed=time.ElapsedMilliseconds;
            var plan=transcript.Length==0?new List<Intent>():IntentParser.Plan(transcript,p);
            bool tool=plan.Count==1&&plan[0].Tool==sample.Tool;
            bool match=ended&&tool&&Equivalent(plan[0],control);
            if(match)ok++;
            rows.Add(new{index=sample.Index,voice=((Voice)v).ToString(),snr,phrase=sample.Phrase,expected=sample.Tool.ToString(),
                transcript,actual=string.Join("+",plan.Select(t=>t.Tool)),tool,match,ended,interrupt,frames=length,asrMs=elapsed});
            Console.WriteLine($"{rows.Count} · {sample.Index} · {v} · {snr} · {match} · {transcript}");
            File.WriteAllText(file,JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
        }
        mic.Close();engines.UnloadIdle();
        Console.WriteLine($"{ok}/{rows.Count} con parámetros. Ninguna herramienta ejecutada.");
        return rows.Count==values.Count*2&&engines.ProcessIds.Length==0&&!mic.Open?0:1;
    }
    public static async Task<int> Run(string[] args)
    {
        var qa=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisBuild","qa");
        if(args.Length==0)throw new ArgumentException("Indica la carpeta de la aplicación.");
        var paths=new LocalPaths(args[0],Path.Combine(qa,"spoken-"+Guid.NewGuid().ToString("N")));
        return await Recognize(qa,paths);
    }
}
