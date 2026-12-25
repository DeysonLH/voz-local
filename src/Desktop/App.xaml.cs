using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace Jarvis.Desktop;

public partial class App : Application
{
    Mutex? instance;
    EventWaitHandle? wake;
    RegisteredWaitHandle? wait;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException+=Failure;
        try
        {
            if(e.Args is ["--verificar-paquete"])
            {
                Shutdown(await PackageCheck());return;
            }
#if QA
            if(e.Args.FirstOrDefault()=="--qa")
            {
                await QaDesktop.Run(this,e.Args);
                return;
            }
#endif
            string id=System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
            instance=new Mutex(true,@"Local\JarvisDesktop."+id,out bool owner);
            wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\JarvisShow."+id);
            if(!owner){wake.Set();Shutdown();return;}
            var window=new MainWindow(new LocalPaths());
            MainWindow=window;
            wait=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>Dispatcher.BeginInvoke(()=>window.Reveal()),null,Timeout.Infinite,false);
            await window.Start(e.Args.Contains("--tray"));
        }
        catch(Exception ex)
        {
            Log(ex);
            MessageBox.Show("No se pudo iniciar Voz Local. Comprueba que la instalación esté completa y que se pueda escribir en el perfil de Windows.\n\n"+ex.GetType().Name,
                "Voz Local",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown(1);
        }
    }
    // Prueba de la versión publicada. No toca la base real, la bandeja, los atajos ni el micrófono.
    async Task<int> PackageCheck()
    {
        string path=Path.Combine(Path.GetTempPath(),"jarvis-check-"+Guid.NewGuid().ToString("N"));
        try
        {
            var paths=new LocalPaths(data:path);
            using(var db=new LocalMemory(paths.Database))
                db.Save(new(){Configured=true,Microphone=false,Spoken=false,Permissions=[],HistoryDays=0});
            var w=new MainWindow(paths,true){ShowInTaskbar=false,ShowActivated=false};
            MainWindow=w;
            try
            {
                await w.Start(true);
                if(!File.Exists(paths.Engine)||!File.Exists(Path.Combine(paths.EngineFolder,"onnxruntime.dll"))
                  ||!File.Exists(Path.Combine(paths.EngineFolder,@"runtimes\win-x64\whisper.dll"))
                  ||!File.Exists(Path.Combine(paths.EngineFolder,@"runtimes\win-x64\native\avx2\llama.dll")))return 10;
                var core=w.Core;
                await core.Submit("¿Qué hora es?");
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
                if(!w.Response.Text.Contains(':')||core.Mic.Open||core.Engines.ProcessIds.Length!=0)return 11;
                if(!core.Voice.HasPhrase(Voice.Profesional,"Buenos días, Deyson."))return 12;
                foreach(var model in Models.All.Where(m=>m.Bundled))
                    if(!await core.Models.CheckAsync(model,CancellationToken.None))return 13;
                return 0;
            }
            finally{await w.Quit();}
        }
        catch(Exception){return 14;}
        finally
        {
            try
            {
                if(Directory.Exists(path)&&!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                {
                    foreach(var ext in new[]{"","-journal","-wal","-shm"})File.Delete(Path.Combine(path,"jarvis.sqlite"+ext));
                    Directory.Delete(path,false);
                }
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
    }
    static void Log(Exception e)
    {
        try
        {
            string f=Path.Combine(new LocalPaths().Data,"inicio.log");
            if(File.Exists(f) && new FileInfo(f).Length>65000)File.WriteAllText(f,"");
            File.AppendAllText(f,DateTime.Now.ToString("s")+" "+e.GetBaseException().GetType().Name+" "+e.TargetSite?.Name+Environment.NewLine,Encoding.UTF8);
        }
        catch{}
    }
    void Failure(object sender,DispatcherUnhandledExceptionEventArgs e)
    {
        Log(e.Exception);
        if(MainWindow is MainWindow w)
        {
            w.Recover("Ocurrió un error de interfaz. Puedes volver a intentarlo o abrir Diagnóstico.");
            e.Handled=true;
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        wait?.Unregister(null);wake?.Dispose();instance?.Dispose();base.OnExit(e);
    }
}
