using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Jarvis.Audio;

public sealed record DeviceOption(string Id,string Name)
{
    public override string ToString()=>Name;
}
public static class SoundDevices
{
    public static List<DeviceOption> All(bool input)
    {
        List<DeviceOption> options=[new("","Predeterminado de Windows")];
        using var list=new MMDeviceEnumerator();
        foreach(var device in list.EnumerateAudioEndPoints(input?DataFlow.Capture:DataFlow.Render,DeviceState.Active))
            using(device) options.Add(new(device.ID,device.FriendlyName));
        return options;
    }
    public static MMDevice Resolve(bool input,string id)
    {
        using var e=new MMDeviceEnumerator();
        return string.IsNullOrWhiteSpace(id)?e.GetDefaultAudioEndpoint(input?DataFlow.Capture:DataFlow.Render,NAudio.CoreAudioApi.Role.Multimedia):e.GetDevice(id);
    }
}

public sealed class Microphone : IDisposable
{
    readonly object sync=new();
    readonly ClapDetector detector=new();
    readonly Vad vad=new();
    readonly Func<string,IWaveIn>? sourceFactory;
    IWaveIn? capture;
    MMDevice? device;
    InputMode mode;
    TaskCompletionSource<float[]>? waiting;
    bool detect=true;
    float level;
    long lastFrame;
    public event Action? Pair;
    public event Action<ClapEvent>? Impulse;
    public event Action<string>? Disconnected;
    public bool Open=>Volatile.Read(ref capture)!=null;
    public float Level=>Volatile.Read(ref level);
    public float Noise=>detector.Ambient;
    public bool HasSignal=>Open && Environment.TickCount64-Interlocked.Read(ref lastFrame)<1500;
    public InputMode Mode { get { lock(sync) return mode; } }
    public Microphone()
    {
        detector.Pair+=()=>{
            if(mode!=InputMode.Standby)return;
            mode=InputMode.Suspend;
            ThreadPool.QueueUserWorkItem(_=>Pair?.Invoke());
        };
        detector.Detected+=e=>{if(mode==InputMode.Calibration) Impulse?.Invoke(e);};
    }
    internal Microphone(Func<string,IWaveIn> factory):this()=>sourceFactory=factory;
    public void Configure(ClapTuning settings,bool enabled)
    {
        lock(sync){detector.Configure(settings);detect=enabled;}
    }
    public void Start(string id)
    {
        Close();
        MMDevice? dev=null;
        IWaveIn? c=null;
        try
        {
            if(sourceFactory!=null)c=sourceFactory(id);
            else
            {
                dev=SoundDevices.Resolve(true,id);
                c=new WasapiCapture(dev,true,30){WaveFormat=new WaveFormat(16000,16,1)};
            }
            c.DataAvailable+=Audio;
            c.RecordingStopped+=OnStopped;
            lock(sync){device=dev;capture=c;lastFrame=-100000;mode=InputMode.Suspend;}
            c.StartRecording();
        }
        catch
        {
            lock(sync){device=null;capture=null;}
            c?.Dispose();dev?.Dispose();throw;
        }
    }
    void OnStopped(object? sender,StoppedEventArgs e)
    {
        lock(sync)
        {
            if(!ReferenceEquals(sender,capture))return;
            mode=InputMode.Suspend;
            waiting?.TrySetException(new IOException("El micrófono se desconectó."));
        }
        Disconnected?.Invoke("Se interrumpió la entrada de audio. Revisa el dispositivo y los permisos de Windows.");
    }
    void Audio(object? sender,WaveInEventArgs e)
    {
        ReadOnlySpan<short> source=MemoryMarshal.Cast<byte,short>(e.Buffer.AsSpan(0,e.BytesRecorded));
        Span<float> temp=stackalloc float[512];
        lock(sync)
        {
            if(!ReferenceEquals(sender,capture))return;
            Interlocked.Exchange(ref lastFrame,Environment.TickCount64);
            if(mode==InputMode.Suspend){Volatile.Write(ref level,0);return;}
            for(int start=0;start<source.Length;start+=temp.Length)
            {
                var block=temp[..Math.Min(temp.Length,source.Length-start)];
                float sum=0;
                for(int j=0;j<block.Length;j++)
                {
                    float f=source[j+start]*(1f/32768);
                    block[j]=f;sum+=f*f;
                }
                var rms=MathF.Sqrt(sum/block.Length);
                Volatile.Write(ref level,Math.Min(1,Math.Max(level*.76f,MathF.Sqrt(rms*4f))));
                if(mode==InputMode.Calibration || mode==InputMode.Standby && detect)
                    detector.Add(block);
                if(mode is InputMode.Utterance or InputMode.Interrupt && vad.Feed(block) is { } samples)
                {
                    mode=InputMode.Suspend;waiting?.TrySetResult(samples);
                }
            }
        }
    }
    public void SetMode(InputMode value,int quietMs=0)
    {
        lock(sync)
        {
            waiting?.TrySetCanceled();waiting=null;vad.Clear();
            detector.Reset(quietMs);detector.CalibrationOnly=value==InputMode.Calibration;
            mode=value;level=0;
        }
    }
    public async Task<float[]> ListenAsync(int timeoutSeconds,int endMs,CancellationToken ct,bool interrupt=false)
    {
        TaskCompletionSource<float[]> done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(sync)
        {
            if(capture==null)throw new InvalidOperationException("El micrófono está desactivado.");
            waiting?.TrySetCanceled();waiting=done;
            vad.Start(detector.Ambient,timeoutSeconds,endMs,interrupt?3:25);
            mode=interrupt?InputMode.Interrupt:InputMode.Utterance;
        }
        try{return await done.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds+(interrupt?4:27)),ct).ConfigureAwait(false);}
        finally
        {
            lock(sync)
            {
                if(waiting==done){waiting=null;mode=InputMode.Suspend;vad.Clear();level=0;}
            }
        }
    }
    public void Close()
    {
        IWaveIn? c;MMDevice? d;
        lock(sync)
        {
            SetMode(InputMode.Suspend);
            c=capture;d=device;capture=null;device=null;
        }
        if(c!=null)
        {
            c.DataAvailable-=Audio;c.RecordingStopped-=OnStopped;
            try{c.StopRecording();}catch(COMException){}
            finally{try{c.Dispose();}finally{d?.Dispose();}}
        }
    }
    public void Dispose()=>Close();
}

public sealed class ClapCalibration
{
    readonly List<Impulse> singles=[];
    readonly List<int> gaps=[];
    Impulse? pending;
    long endOfLast=-16000;
    public float Ambient{get;private set;}
    public int Step{get;private set;}
    public string Instruction=>Step switch
    {
        0=>"Mantén silencio durante tres segundos.",
        1=>$"Da una palmada y espera un segundo. {singles.Count} de 3",
        2=>$"Da dos palmadas seguidas. Separa cada pareja por dos segundos. {gaps.Count} de 2",
        _=>"Calibración completada. Guarda los ajustes."
    };
    public void SetAmbient(float value)
    {
        Ambient=Math.Clamp(value,.00025f,.1f);Step=1;
    }
    public void Feed(ClapEvent e)
    {
        if(Step is not (1 or 2) || !e.Accepted)return;
        var imp=e.Impulse;
        if(Step==1)
        {
            if(imp.Sample-endOfLast<12000)return;
            singles.Add(imp);endOfLast=imp.Sample;
            if(singles.Count==3)Step=2;
        }
        else
        {
            if(imp.Sample-endOfLast<15000)return;
            if(pending is { } a && (imp.Sample-a.Sample)/16 is >=130 and <=1200)
            {
                int gap=(int)((imp.Sample-a.Sample)/16);
                gaps.Add(gap);pending=null;endOfLast=imp.Sample;
                if(gaps.Count==2)Step=3;
            }
            else pending=imp;
        }
    }
    public ClapTuning Finish()
    {
        if(Step!=3)throw new InvalidOperationException("Completa las muestras de calibración.");
        var peak=singles.OrderBy(x=>x.Peak).ElementAt(1).Peak;
        var center=singles.OrderBy(x=>x.CenterHz).ElementAt(1).CenterHz;
        int sensitivity=Math.Clamp((int)(55+(.23f-peak)*85+Ambient*95),28,91);
        return new ClapTuning(sensitivity,Math.Min(180,gaps.Min()-65),Math.Max(650,gaps.Max()+200),Ambient,peak,center).Safe();
    }
}
