using System.Text;
using System.Threading.Channels;
using Jarvis.Audio;
using Jarvis.Commands;

namespace Jarvis;

public sealed class Assistant : IInteraction,IDisposable
{
    readonly object sync=new();
    readonly SemaphoreSlim devices=new(1);
    readonly IInteraction interaction;
    readonly Commander commander;
    CancellationTokenSource? active;
    Task current=Task.CompletedTask;
    bool shuttingDown;
    volatile bool paused;
    Preferences prefs;
    public Preferences Settings=>Volatile.Read(ref prefs);
    public bool Busy{get{lock(sync)return active!=null;}}
    public LocalPaths Paths{get;}
    public LocalMemory Memory{get;}
    public ApplicationIndex Apps{get;}=new();
    public Models Models{get;}
    public EnginePool Engines{get;}
    public VoiceService Voice{get;}
    public Microphone Mic{get;}
    public StateMachine States{get;}=new();
    public event Action? Wake;
    public event Action<string>? Output,Heard;
    public event Action<bool>? MicStatus;
    public Assistant(LocalPaths paths,IInteraction ui):this(paths,ui,new Microphone()){}
    internal Assistant(LocalPaths paths,IInteraction ui,Microphone mic)
    {
        Mic=mic;
        Paths=paths;interaction=ui;
        Memory=new(paths.Database);prefs=Memory.Load();
        Models=new(paths);Engines=new(paths,Models);
        Voice=new(Engines,paths);
        commander=new(Memory,Apps,new Conversation(Engines,Memory),this);
        Mic.Pair+=()=>{
            if(!paused && !Busy && Mic.Open && Settings.Microphone)
            {
                var previous=WindowControl.GetForegroundWindow();
                Wake?.Invoke();_ = Activate(previous);
            }
        };
        Mic.Disconnected+=message=>_ = HandleDisconnect(message);
    }
    public async Task Start()
    {
        States.Go(Phase.SinMicrofono);
        _=Apps.List();
        if(Settings.Configured)
        {
            await SetInput(Settings.Microphone,Settings.Input);
            _=Task.Run(VerifyInBackground);
        }
        if(Memory.Warning is { } warning)Output?.Invoke(warning);
    }
    readonly CancellationTokenSource lifetime=new();
    async Task VerifyInBackground()
    {
        try
        {
            foreach(var m in Models.All.Where(m=>m.Bundled).OrderBy(x=>x.Bytes))
                if(!await Models.CheckAsync(m,lifetime.Token))
                    Event("Modelo ausente o dañado · "+m.Name);
        }
        catch(OperationCanceledException){}
        catch(Exception){Event("No se pudo verificar el catálogo de modelos.");}
    }
    void Event(string text)
    {
        if(!shuttingDown && Settings.HistoryDays>0)try{Memory.Add(RecordType.Event,text);}catch(IOException){}
    }
    async Task HandleDisconnect(string message)
    {
        await StopAsync();
        try{await SetInput(false,"",false);}catch(Exception){}
        if(!shuttingDown){States.Go(Phase.Error,message);Output?.Invoke(message);Event("Entrada de audio interrumpida");}
    }
    public async Task Apply(Preferences value)
    {
        await StopAsync();Engines.UnloadIdle();Voice.Clear();
        value.Validate();Volatile.Write(ref prefs,value.Copy());Memory.Save(value);
        await SetInput(value.Microphone,value.Input);
    }
    public async Task SetInput(bool enabled,string id,bool persist=true)
    {
        await devices.WaitAsync();
        try
        {
            if(shuttingDown)return;
            if(!enabled)await StopAsync();
            await Task.Run(()=>
            {
                Mic.Close();
                Mic.Configure(Settings.Tuning,Settings.Claps);
                if(enabled)Mic.Start(id);
            });
            if(persist)
            {
                var q=Settings.Copy();q.Microphone=enabled;q.Input=id;
                Volatile.Write(ref prefs,q);Memory.Save(q);
            }
            MicStatus?.Invoke(Mic.Open);
            Idle();
        }
        catch(Exception e)
        {
            try{Mic.Close();}catch{}
            Event("Error de micrófono · "+e.GetType().Name);
            MicStatus?.Invoke(false);
            States.Go(Phase.Error,"Micrófono no disponible");
            Output?.Invoke("No pude abrir el micrófono. Revisa el dispositivo y el permiso para aplicaciones de escritorio en Windows.");
        }
        finally{devices.Release();}
    }
    void Idle()
    {
        if(shuttingDown)return;
        Mic.SetMode(!paused&&Mic.Open?InputMode.Standby:InputMode.Suspend,400);
        States.Go(Mic.Open?Phase.Espera:Phase.SinMicrofono);
    }
    public async Task SetPaused(bool value)
    {
        paused=value;
        if(value)await StopAsync();
        Idle();
    }
    public float Level=>States.State==Phase.Hablando||States.State==Phase.Activando?Voice.Speaker.Level:States.State==Phase.Escuchando?Mic.Level:0;
    public void Display(Phase phase,string caption)=>States.Go(phase,caption);
    public Task<int> Choose(string title,string[] choices,CancellationToken ct)=>interaction.Choose(title,choices,ct);
    public Task<bool> Confirm(string title,string details,CancellationToken ct)=>interaction.Confirm(title,details,ct);
    public void MicrophoneOff()
    {
        Mic.Close();var p=Settings.Copy();p.Microphone=false;Volatile.Write(ref prefs,p);
        Memory.Save(p);MicStatus?.Invoke(false);interaction.MicrophoneOff();
    }
    public void Stop()
    {
        lock(sync)if(active!=null)_=active.CancelAsync();
        Mic.SetMode(InputMode.Suspend);
        if(!Busy)Idle();
    }
    public async Task StopAsync()
    {
        Task running;
        lock(sync)
        {
            running=current;if(active!=null)_=active.CancelAsync();
        }
        try{await running.ConfigureAwait(false);}catch(OperationCanceledException){}
    }
    Task Run(Func<CancellationToken,Task> task)
    {
        lock(sync)
        {
            if(active!=null||shuttingDown||paused)return Task.CompletedTask;
            var op=active=new();
            Mic.SetMode(InputMode.Suspend);
            current=Task.Run(async()=>
            {
                bool error=false;
                try{op.Token.ThrowIfCancellationRequested();await task(op.Token).ConfigureAwait(false);}
                catch(OperationCanceledException){if(!shuttingDown)Output?.Invoke("Acción detenida.");}
                catch(Exception e)
                {
                    error=true;
                    var message=e is IOException or InvalidOperationException or TimeoutException or InvalidDataException
                        ?e.Message:"No pude completar la solicitud. Revisa Ajustes · Diagnóstico.";
                    Event("Error de turno · "+e.GetType().Name);
                    if(!shuttingDown){Output?.Invoke(message);States.Go(Phase.Error,"Revisa el mensaje y vuelve a intentar");}
                }
                finally
                {
                    if(!shuttingDown && Mic.Open && Voice.Speaker.Level<=0)
                        await Task.Delay(90).ConfigureAwait(false);
                    lock(sync)
                    {
                        if(active==op)
                        {
                            active=null;
                            if(!shuttingDown)
                            {
                                if(error)Mic.SetMode(!paused&&Mic.Open?InputMode.Standby:InputMode.Suspend,550);
                                else Idle();
                            }
                        }
                    }
                    op.Dispose();
                }
            });
            return current;
        }
    }
    async Task InterruptListener(Preferences p,CancellationToken ct)
    {
        // Opción exclusiva para auriculares. Solo se aceptan palabras de parada.
        try
        {
            while(!ct.IsCancellationRequested)
            {
                float[] input=await Mic.ListenAsync(15,340,ct,true).ConfigureAwait(false);
                if(input.Length==0)continue;
                var words=await Voice.Transcribe(input,p,ct,true).ConfigureAwait(false);
                if(VoiceService.IsStop(words)){Stop();return;}
            }
        }
        catch(OperationCanceledException){}
        catch(Exception e){Event("Interrupción por voz no disponible · "+e.GetType().Name);}
    }
    async Task WithAudio(Preferences p,Func<Action,Task> play,CancellationToken ct)
    {
        using var end=CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task listening=Task.CompletedTask;
        Mic.SetMode(InputMode.Suspend);
        try
        {
            await play(()=>
            {
                States.Go(Phase.Hablando);
                if(p.HeadphoneInterrupt && Mic.Open)listening=InterruptListener(p,end.Token);
            }).ConfigureAwait(false);
        }
        finally
        {
            await end.CancelAsync();await listening.ConfigureAwait(false);
            Mic.SetMode(InputMode.Suspend);
        }
    }
    Task Say(string text,Preferences p,CancellationToken ct)=>WithAudio(p,playing=>Voice.SpeakAsync(text,p,ct,playing),ct);
    async Task PrepareInput(Preferences p,CancellationToken ct)
    {
        // Solo tras la activación explícita. La carga se solapa con el saludo.
        if(!Mic.Open || Hardware.Read().AvailableMb<570)return;
        try
        {
            await Engines.Run(Role.Asr,new(Prepare:true),p,ct).ConfigureAwait(false);
            if(p.Performance!=Profile.Lite && p.Spoken && p.Volume>0 && Hardware.Read().AvailableMb>=720)
                await Engines.Run(Role.Tts,new(Voice:p.Voice,Prepare:true),p,ct).ConfigureAwait(false);
        }
        catch(OperationCanceledException){}
        catch(Exception e){Event("Preparación de voz · "+e.GetType().Name);}
    }
    public Task Activate(nint previous=0)=>Run(async ct=>
    {
        var p=Settings;
        States.Go(Phase.Activando);
        string welcome=Commander.Welcome(p);
        Heard?.Invoke("");Output?.Invoke(welcome);
        using var prepare=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var warm=PrepareInput(p,prepare.Token);
        try
        {
            if(p.Spoken&&p.Volume>0)
            {
                await Voice.Speaker.PlayAsync(AudioClip.Cue(),p.Output,.40f*p.Volume/100,ct);
                await Say(welcome,p,ct).ConfigureAwait(false);
            }
            if(Mic.Open)
            {
                await Task.Delay(250,ct).ConfigureAwait(false);
                await Hear(p,previous,ct).ConfigureAwait(false);
            }
            else Output?.Invoke(welcome+" El micrófono está desactivado. También puedes escribir.");
        }
        finally
        {
            await prepare.CancelAsync();
            await warm.ConfigureAwait(false);
        }
    });
    public Task Listen(nint previous=0)=>Run(ct=>Hear(Settings,previous,ct));
    async Task Hear(Preferences p,nint previous,CancellationToken ct)
    {
        if(!Mic.Open){Output?.Invoke("Activa el micrófono para hablar o escribe un mensaje.");return;}
        ct.ThrowIfCancellationRequested();States.Go(Phase.Escuchando);
        var input=await Mic.ListenAsync(p.WaitSeconds,p.SilenceMs,ct).ConfigureAwait(false);
        if(input.Length==0){Output?.Invoke("No escuché tu respuesta.");return;}
        States.Go(Phase.Procesando,"Reconociendo tu voz…");
        var phrase=await Voice.Transcribe(input,p,ct).ConfigureAwait(false);
        if(phrase.Length==0){Output?.Invoke("No pude reconocer la frase. Vuelve a intentarlo.");return;}
        await Handle(phrase,p,previous,ct).ConfigureAwait(false);
    }
    public Task Submit(string text,nint previous=0)
    {
        if(VoiceService.IsStop(text)){Stop();return Task.CompletedTask;}
        if(string.IsNullOrWhiteSpace(text))return Task.CompletedTask;
        return Run(ct=>Handle(text,Settings,previous,ct));
    }
    async Task Handle(string text,Preferences p,nint previous,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Heard?.Invoke(LocalMemory.Sensitive(text)?"Texto reservado":text);Output?.Invoke("");
        States.Go(Phase.Procesando);
        var stream=new StringBuilder();
        var sentence=new StringBuilder();
        Channel<string>? queue=null;
        Task? audio=null;
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Send()
        {
            if(!p.Spoken||p.Volume==0||sentence.Length==0)return;
            queue??=Channel.CreateBounded<string>(new BoundedChannelOptions(24){SingleReader=true,SingleWriter=true});
            audio??=WithAudio(p,play=>Voice.PlayChunksAsync(queue.Reader.ReadAllAsync(linked.Token),p,linked.Token,play),linked.Token);
            if(queue.Writer.TryWrite(sentence.ToString()))sentence.Clear();
        }
        try
        {
            var response=await commander.Execute(text,p,previous,chunk=>
            {
                stream.Append(chunk);sentence.Append(chunk);
                Output?.Invoke(stream.ToString());
                if(sentence.Length>=24 && ".!?\n".Contains(sentence[^1]))Send();
            },ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            Output?.Invoke(response.Text);
            if(audio!=null)
            {
                Send();
                if(sentence.Length>0)
                {
                    var tail=queue!.Writer.WriteAsync(sentence.ToString(),linked.Token).AsTask();
                    if(await Task.WhenAny(tail,audio).ConfigureAwait(false)==audio)await audio.ConfigureAwait(false);
                    await tail.ConfigureAwait(false);
                }
                queue!.Writer.TryComplete();await audio.ConfigureAwait(false);
            }
            else if(p.Spoken&&p.Volume>0&&response.ToSpeak.Length>0)
            {
                States.Go(Phase.Procesando,"Preparando la voz…");
                await Say(response.ToSpeak,p,ct).ConfigureAwait(false);
            }
        }
        finally
        {
            queue?.Writer.TryComplete();await linked.CancelAsync();
            if(audio!=null && !audio.IsCompleted)try{await audio.ConfigureAwait(false);}catch(OperationCanceledException){}
        }
    }
    public Task Announce(string text)=>Run(async ct=>
    {
        var p=Settings;
        Output?.Invoke(text);States.Go(Phase.Activando,"Recordatorio");
        if(p.Volume>0)await Voice.Speaker.PlayAsync(AudioClip.Cue(true),p.Output,.5f*p.Volume/100f,ct);
        if(p.Spoken)await Say(text,p,ct);
    });
    public async Task Shutdown()
    {
        shuttingDown=true;await lifetime.CancelAsync();await StopAsync();
        Dispose();
    }
    public void Dispose()
    {
        shuttingDown=true;
        if(!lifetime.IsCancellationRequested)lifetime.Cancel();
        lock(sync){if(active!=null)_=active.CancelAsync();}
        Mic.Dispose();Engines.Dispose();Memory.Dispose();States.Go(Phase.Apagado);
    }
}
