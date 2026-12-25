#if QA
using Jarvis.Audio;
using NAudio.Wave;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Jarvis.Desktop;

// Ensayo temporizado desde el segundo impulso hasta una imagen WPF completa.
// La fuente sustituye a WASAPI solo en la compilación de QA. No se accede al micrófono físico.
internal sealed class QaWake : IWaveIn
{
    internal static QaWake? Source;
    public WaveFormat WaveFormat {get;set;}=new(16000,16,1);
    public event EventHandler<WaveInEventArgs>? DataAvailable;
    public event EventHandler<StoppedEventArgs>? RecordingStopped;
    bool active;
    public void StartRecording()=>active=true;
    public void StopRecording(){active=false;RecordingStopped?.Invoke(this,new StoppedEventArgs());}
    public void Dispose()=>active=false;
    void Push(byte[] packet)
    {
        if(!active)throw new InvalidOperationException("Captura de prueba cerrada.");
        DataAvailable?.Invoke(this,new WaveInEventArgs(packet,packet.Length));
    }
    static double Since(long start)=>Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds,2);
    public static async Task Run(MainWindow w,string run,Action<string> note)
    {
        string dir=Path.GetDirectoryName(run)!;
        var file=File.ReadAllBytes(Path.Combine(dir,"room-hold","canal-03.pcm"));
        float[] samples=MemoryMarshal.Cast<byte,float>(file).ToArray();
        using var dict=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"room-hold-source.json")));
        var cases=dict.RootElement.EnumerateArray().Where(i=>i.GetProperty("channel").GetInt32()==3).ToList();
        if(samples.Length!=640000||cases.Count!=20)throw new InvalidDataException();
        var replay=Source!;
        var core=w.Core;
        if(!replay.active||!core.Mic.Open||core.Settings.Permissions.Count!=0)throw new InvalidOperationException();
        var rows=new List<object>();
        var path=Path.Combine(run,"activacion.json");
        int hits=0;
        long onset=0,wake=0;
        void Woke()=>Interlocked.Exchange(ref wake,Stopwatch.GetTimestamp());
        core.Wake+=Woke;
        try
        {
            for(int j=0;j<cases.Count;j++)
            {
                if(j==1)
                {
                    // Solo el primer ensayo reproduce un saludo para no repetir el sonido.
                    var quiet=core.Settings.Copy();quiet.Spoken=false;quiet.Volume=0;await core.Apply(quiet);
                }
                await core.StopAsync();w.Hide();
                if(core.Mic.Mode!=InputMode.Standby)throw new InvalidOperationException("Se esperaba el detector de palmadas.");
                replay.Push(new byte[16000]);
                int expected=4800+16*cases[j].GetProperty("gap").GetInt32();
                int start=32000*j;
                var clip=samples[start..(start+32000)];
                int peak=expected;
                for(int n=expected;n<expected+1600;n++)
                    if(Math.Abs(clip[n])>Math.Abs(clip[peak]))peak=n;
                Interlocked.Exchange(ref onset,0);Interlocked.Exchange(ref wake,0);
                var sending=Task.Run(async()=>
                {
                    var packet=new byte[640];
                    var timer=Stopwatch.StartNew();
                    for(int from=0;from<clip.Length && core.Mic.Mode==InputMode.Standby;from+=320)
                    {
                        double next=(from+320)/16d;
                        for(int k=0;k<320;k++)BitConverter.TryWriteBytes(packet.AsSpan(2*k),(short)(clip[from+k]*32767));
                        var left=next-timer.Elapsed.TotalMilliseconds;
                        if(left>0)await Task.Delay(TimeSpan.FromMilliseconds(left));
                        if(peak>=from&&peak<from+320)
                        {
                            // El ataque ocurre dentro del paquete ya adquirido.
                            long delta=(long)((from+320-peak)*Stopwatch.Frequency/16000d);
                            Interlocked.Exchange(ref onset,Stopwatch.GetTimestamp()-delta);
                        }
                        replay.Push(packet);
                    }
                });
                var timeout=Stopwatch.StartNew();
                while(timeout.Elapsed.TotalSeconds<4&&(!w.IsVisible||w.StateLabel.Text!="ACTIVANDO"))await Task.Delay(4);
                long origin=Interlocked.Read(ref onset);
                bool visible=w.IsVisible&&w.StateLabel.Text=="ACTIVANDO"&&origin!=0;
                double? shown=visible?Since(origin):null;
                double? rendered=null;
                if(visible)
                {
                    await Dispatcher.Yield(DispatcherPriority.Render);
                    w.UpdateLayout();
                    var area=(FrameworkElement)w.Content;
                    var bmp=new RenderTargetBitmap((int)Math.Ceiling(area.ActualWidth),(int)Math.Ceiling(area.ActualHeight),96,96,PixelFormats.Pbgra32);
                    bmp.Render(area);
                    rendered=Since(origin);
                    if(j==0)
                    {
                        using var pic=File.Create(Path.Combine(run,"activacion.png"));
                        var encoder=new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bmp));encoder.Save(pic);
                    }
                    hits++;
                }
                await sending;
                long t=Interlocked.Read(ref wake);
                double? dispatched=t>origin&&origin>0?Math.Round((t-origin)*1000d/Stopwatch.Frequency,2):null;
                bool? listened=null;
                if(j==0)
                {
                    while(core.Mic.Mode!=InputMode.Utterance && timeout.Elapsed.TotalSeconds<25)await Task.Delay(30);
                    listened=core.Mic.Mode==InputMode.Utterance && core.States.State==Phase.Escuchando;
                }
                rows.Add(new{index=j,gap=cases[j].GetProperty("gap").GetInt32(),visible,dispatched,shown,rendered,listened});
                note($"Secuencia {j+1} · evento {dispatched} ms · visible {shown} ms · mapa de bits {rendered} ms");
                File.WriteAllText(path,JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
                await core.StopAsync();
                if(listened==false)throw new InvalidOperationException("El primer saludo no llegó a escucha.");
                await Task.Delay(190);
            }
        }
        finally{core.Wake-=Woke;await core.SetInput(false,"");}
        if(hits!=cases.Count)throw new InvalidOperationException("Faltaron activaciones en el ensayo gráfico.");
    }
}
#endif
