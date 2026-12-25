using Jarvis.Tests;
using Jarvis.Audio;
using System.Diagnostics;
using Jarvis;
using Jarvis.Commands;

if(args.FirstOrDefault()=="integration")return await Integration.Run(args.Skip(1).ToArray());
if(args.FirstOrDefault()=="spoken")return await SpokenTrials.Run(args.Skip(1).ToArray());
if(args.FirstOrDefault()=="claps")return AcousticTests.Run(args.Skip(1).ToArray());
if(args.FirstOrDefault()=="apps")
{
    var timer=Stopwatch.StartNew();
    var index=new ApplicationIndex();
    var settings=new Preferences();
    var apps=await index.List();
    Console.WriteLine($"{apps.Count} aplicaciones en {timer.ElapsedMilliseconds} ms.");
    foreach(string name in new[]{"Visual Studio Code","NetBeans","Chrome","Microsoft Edge","Word","Excel","PowerPoint","SSMS","MySQL Workbench","Calculadora","Bloc de notas","Explorador","Configuración","Terminal","Navegador"})
    {
        var results=await index.Match(name,settings,default);
        Console.WriteLine($"{name} · "+string.Join(" / ",results.Select(a=>a.Name+" ("+a.Kind+", "+a.ProcessName+")")));
    }
    Console.WriteLine(SystemTools.Describe(Tool.Memory)+" "+SystemTools.Describe(Tool.Machine));
    Console.WriteLine($"Windows informa Internet {SystemTools.IsOnline()}");
    if(args.Contains("open"))
    {
        var before=WindowControl.Visible().Select(w=>w.Handle).ToArray();
        var calc=(await index.Match("calculadora",settings,default)).Single();
        if(WindowControl.Visible().Any(w=>w.Process.Equals("CalculatorApp",StringComparison.OrdinalIgnoreCase)))return 0;
        timer.Restart();
        var result=await index.Launch(calc,settings,default);
        Console.WriteLine($"{result.Message} {timer.ElapsedMilliseconds} ms.");
        for(int n=0;n<35;n++)
        {
            await Task.Delay(150);
            var win=WindowControl.Visible().FirstOrDefault(w=>!before.Contains(w.Handle) && w.Process.Equals("CalculatorApp",StringComparison.OrdinalIgnoreCase));
            if(win==null)continue;
            Console.WriteLine($"Ventana verificada tras {timer.ElapsedMilliseconds} ms.");
            Console.WriteLine(await WindowControl.Apply(Tool.Minimize,win,default));
            Console.WriteLine(await WindowControl.Apply(Tool.Restore,win,default));
            Console.WriteLine(await WindowControl.Apply(Tool.Close,win,default));
            return result.Verified?0:1;
        }
        return 1;
    }
    return 0;
}
if(args.FirstOrDefault()=="audio")
{
    Console.WriteLine($"Entradas activas {SoundDevices.All(true).Count-1}. Salidas {SoundDevices.All(false).Count-1}.");
    int tests=0;
    using var input=new Microphone();
    input.Configure(new(),true);
    input.Pair+=()=>Console.WriteLine("FALLO. Pareja durante bloqueo.");
    for(int i=0;i<2;i++)
    {
        input.Start("");
        input.SetMode(InputMode.Suspend);
        await Task.Delay(550);
        if(input.HasSignal && input.Open) tests++;
        Console.WriteLine($"Flujo WASAPI {i} · {input.HasSignal}");
        input.Close();if(!input.Open)tests++;
    }
    var output=new Speaker();
    var sw=Stopwatch.StartNew();
    int frames=0;
    double previous=0;
    output.Frame+=(x,t)=>{if(t>previous && x>0)frames++;previous=t;};
    await output.PlayAsync(AudioClip.Cue(),"",.10f,CancellationToken.None);
    Console.WriteLine($"Cierre real {tests}/4 · {frames} niveles no nulos. Nivel final {output.Level}. Duración con apertura {sw.ElapsedMilliseconds} ms.");
    return tests==4 && frames>2 && output.Level==0 ? 0:1;
}
return await CoreTests.Run();
