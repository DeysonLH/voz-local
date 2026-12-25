#if QA
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Jarvis.Audio;

namespace Jarvis.Desktop;

// El símbolo QA se define únicamente en el ejecutable de validación, nunca en la publicación.
static class QaDesktop
{
    [DllImport("kernel32.dll")]static extern uint SetThreadExecutionState(uint state);
    static string run="";
    static void Note(string s)=>File.AppendAllText(Path.Combine(run,"run.txt"),DateTimeOffset.Now.ToString("o")+" "+s+"\n");
    public static async Task Run(Application app,string[] args)
    {
        int rc=1;
        bool soak=args.Contains("soak");
        string basePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisBuild");
        run=Path.Combine(basePath,"qa",soak?(args.Contains("revision")?"soak-revision":args.Contains("final")?"soak-final":"soak"):args.Contains("flows")?"flujo":"ui");
        if(soak&&args.Contains("entrega"))run=Path.Combine(basePath,"qa","soak-entrega");
        if(args.Contains("flows")&&args.Contains("lite"))run=Path.Combine(basePath,"qa","flujo-lite");
#if QA_SOAK
        if(!soak||args.Contains("wake")||args.Contains("flows")){app.Shutdown(2);return;}
#endif
        if(args.Contains("wake")){run=Path.Combine(basePath,"qa","activacion");QaWake.Source=new();}
        Directory.CreateDirectory(run);
        try
        {
            var local=new LocalPaths(Environment.GetEnvironmentVariable("JARVIS_QA_HOME")??Path.Combine(basePath,"fast"),Path.Combine(run,"data"));
            using(var db=new LocalMemory(local.Database))
            {
                if(QaWake.Source!=null)db.Save(new(){Configured=true,Microphone=true,Spoken=true,Volume=1,HistoryDays=0,Permissions=[]});
                else db.Save(new(){Configured=true,Microphone=false,Spoken=false,Volume=15,HistoryDays=1});
            }
            var w=new MainWindow(local,true){WindowStartupLocation=WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false,Left=-9000,Top=-9000};
            app.MainWindow=w;
            await w.Start(true);
            var core=w.Core;
            if(QaWake.Source!=null)
            {
                await QaWake.Run(w,run,Note);
            }
            else if(args.Contains("flows"))
            {
                await QaFlows.Run(w,run,Note,args.Contains("lite"));
            }
            else if(soak)
            {
                // Medimos el detector sin transcribir ni ejecutar sonido ambiental. No hay audio en el informe.
                int pairs=0;
                core.Mic.Pair+=()=>{Interlocked.Increment(ref pairs);core.Mic.SetMode(Jarvis.Audio.InputMode.Standby,3000);};
                await core.SetInput(true,"",false);
                if(!core.Mic.Open || core.Settings.Microphone)throw new InvalidOperationException("No hay captura aislada.");
                if(System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online)
                    SetThreadExecutionState(0x80000001);
                await Task.Delay(2500);
                var watch=Stopwatch.StartNew();
                using var proc=Process.GetCurrentProcess();
                var first=proc.TotalProcessorTime;
                Note("Inicio de 60 minutos · "+proc.Id);
                using(var log=new StreamWriter(Path.Combine(run,"stability.csv"),false){AutoFlush=true})
                {
                    log.WriteLine("utc,elapsed_s,cpu_s,working_MiB,private_MiB,threads,handles,mic,frames,claps,workers,turn_ms");
                    double next=0;int turn=0;
                    while(true)
                    {
                        int duration=0;
                        if(watch.Elapsed.TotalSeconds>=300*(turn+1))
                        {
                            var cmd=Stopwatch.StartNew();await core.Submit(turn%2==0?"Qué hora es":"Cuánta memoria tengo");
                            duration=(int)cmd.ElapsedMilliseconds;turn++;
                        }
                        proc.Refresh();
                        var cputime=proc.TotalProcessorTime-first;
                        log.WriteLine(FormattableString.Invariant($"{DateTime.UtcNow:o},{watch.Elapsed.TotalSeconds:F3},{cputime.TotalSeconds:F4},{proc.WorkingSet64/1048576d:F3},{proc.PrivateMemorySize64/1048576d:F3},{proc.Threads.Count},{proc.HandleCount},{core.Mic.Open},{core.Mic.HasSignal},{pairs},{core.Engines.ProcessIds.Length},{duration}"));
                        if(watch.Elapsed.TotalSeconds>=3600)break;
                        next+=15;await Task.Delay(Math.Max(50,(int)((next-watch.Elapsed.TotalSeconds)*1000)+10));
                    }
                }
                Note("Fin · "+watch.Elapsed.TotalSeconds+" s · Captura activa "+core.Mic.HasSignal);
            }
            else
            {
                w.Show();await Task.Delay(450);
                Capture(w,"principal");
                w.Display(Phase.Espera,"");w.Response.Text="Todo preparado, Deyson.";
                await Task.Delay(320);Capture(w,"espera");
                w.Display(Phase.Escuchando,"");await Task.Delay(3200);
                Note("Temporizador HUD activo "+w.Dial.MeasuredFps);
                Capture(w,"escucha");
                w.Display(Phase.Procesando,"Reconociendo tu voz…");
                w.Request.Text="¿Cuánta memoria tengo?";w.Request.Visibility=Visibility.Visible;
                w.Response.Text="";await Task.Delay(250);Capture(w,"procesando");
                w.Hide();
                await core.Submit("¿Cuánta RAM tengo?");
                Note("Consulta finalizada · "+core.States.State);
                w.Show();await Task.Delay(240);Capture(w,"respuesta");
                w.CompactButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(320);Capture(w,"compacto");
                w.CompactButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var wizard=new SettingsWindow(core,true){Owner=w,WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,ShowActivated=false};
                wizard.Show();
                await Task.Delay(300);Capture(wizard,"bienvenida");
                wizard.Close();
                var panel=new SettingsWindow(core,false){Owner=w,WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,ShowActivated=false};
                panel.Show();
                for(int i=0;i<10;i++)
                {
                    panel.PageIndex=i;
                    await Task.Delay(i==3?1800:210);
                    Capture(panel,"ajustes-"+i);
                    Note(panel.TitleText.Text+" · "+panel.Status.Text+" · "+panel.Page.Children.Count+" elementos.");
                }
                panel.Close();
            }
            await w.Quit();
            Note("Fin correcto · entrada abierta "+core.Mic.Open+" · procesos "+core.Engines.ProcessIds.Length);
            rc=0;
        }
        catch(Exception ex){Note(ex.ToString());}
        finally{if(soak)SetThreadExecutionState(0x80000000);app.Shutdown(rc);}
    }
    static void Capture(Window w,string file)
    {
        w.UpdateLayout();
        var v=(FrameworkElement)w.Content;
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(v.ActualWidth),(int)Math.Ceiling(v.ActualHeight),96,96,PixelFormats.Pbgra32);
        bmp.Render(v);
        using var output=File.Create(Path.Combine(run,file+".png"));
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));enc.Save(output);
    }
}
#endif
