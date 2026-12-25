using System.Diagnostics;
using NAudio.Wave;
using NAudio.CoreAudioApi;

namespace Jarvis.Audio;

public sealed class Speaker
{
    readonly SemaphoreSlim gate=new(1);
    float level;
    public float Level=>Volatile.Read(ref level);
    public event Action<float,double>? Frame;
    public async Task PlayAsync(AudioClip clip,string device,float volume,CancellationToken ct)
    {
        if(clip.Samples.Length==0 || volume<=0)return;
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Task.Run(()=>Pump(clip,device,Math.Clamp(volume,0,1),ct),ct).ConfigureAwait(false);
        }
        finally { Volatile.Write(ref level,0);gate.Release(); }
    }
    void Pump(AudioClip clip,string device,float volume,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var envelope=clip.Envelope(volume);
        using var endpoint=SoundDevices.Resolve(false,device);
        using var output=new WasapiOut(endpoint,AudioClientShareMode.Shared,true,35);
        var stream=new ClipProvider(clip,volume);
        using var done=new ManualResetEventSlim(false);
        Exception? fault=null;
        output.PlaybackStopped+=(_,e)=>{fault=e.Exception;done.Set();};
        output.Init(stream);
        ct.ThrowIfCancellationRequested();
        var elapsed=Stopwatch.StartNew();
        output.Play();
        try
        {
            while(!done.Wait(12,ct))
            {
                double pos;
                try{pos=(double)output.GetPosition()/output.OutputWaveFormat.AverageBytesPerSecond;}
                catch(System.Runtime.InteropServices.COMException){pos=Math.Max(0,elapsed.Elapsed.TotalSeconds-.035);}
                var index=Math.Max(0,(int)(pos*100));
                float current=index<envelope.Length ? envelope[index] : 0;
                Volatile.Write(ref level,current); Frame?.Invoke(current,pos);
                if(elapsed.Elapsed.TotalSeconds>clip.Seconds+3)throw new IOException("Tiempo de espera del altavoz agotado.");
            }
            if(fault!=null)throw new IOException("No se pudo reproducir el sonido.",fault);
        }
        finally
        {
            output.Stop();Volatile.Write(ref level,0);Frame?.Invoke(0,clip.Seconds);
        }
    }
    sealed class ClipProvider(AudioClip clip,float gain) : IWaveProvider
    {
        int at;
        public WaveFormat WaveFormat {get;}=WaveFormat.CreateIeeeFloatWaveFormat(clip.SampleRate,1);
        public int Read(byte[] buffer,int offset,int count)
        {
            int n=Math.Min(count/4,clip.Samples.Length-at);
            var dst=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,float>(buffer.AsSpan(offset,n*4));
            for(int j=0;j<n;j++)dst[j]=clip.Samples[at++]*gain;
            return n*4;
        }
    }
}
