using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Jarvis;

public sealed class EnginePool : IDisposable
{
    sealed class Slot(Role role)
    {
        public readonly Role Role=role;
        public readonly SemaphoreSlim Gate=new(1);
        public Process? Child;
        public string Model="";
        public int Threads,Mb;
        public bool Busy;
        public long Last;
        public int Lifetime;
        public void End()
        {
            var p=Child;Child=null;
            if(p==null)return;
            try{if(!p.HasExited){p.Kill(true);p.WaitForExit(1500);}}
            catch(InvalidOperationException){}
            catch(System.ComponentModel.Win32Exception){}
            finally{p.Dispose();}
        }
    }
    readonly LocalPaths paths;
    readonly Models models;
    readonly object sync=new();
    readonly Slot[] slots=Enum.GetValues<Role>().Select(r=>new Slot(r)).ToArray();
    readonly WorkerJob job=new();
    readonly Timer cleaner;
    bool disposed;
    public EnginePool(LocalPaths paths,Models models)
    {
        this.paths=paths;this.models=models;
        cleaner=new Timer(_=>Sweep(),null,3000,3000);
    }
    public int[] ProcessIds
    {
        get {lock(sync)return slots.Where(s=>s.Child is {HasExited:false}).Select(s=>s.Child!.Id).ToArray();}
    }
    public long MemoryMb
    {
        get
        {
            lock(sync)
            {
                long bytes=Environment.WorkingSet;
                foreach(var slot in slots)
                {
                    try{if(slot.Child is {HasExited:false} p){p.Refresh();bytes+=p.WorkingSet64;}}
                    catch(InvalidOperationException){}
                }
                return bytes>>20;
            }
        }
    }
    void Sweep()
    {
        lock(sync)
        {
            if(disposed||slots.All(s=>s.Child==null))return;
            bool low=Hardware.Read().AvailableMb<500;
            foreach(var s in slots)
                if(!s.Busy && (low || Environment.TickCount64-s.Last>s.Lifetime*1000L))s.End();
        }
    }
    public void UnloadIdle()
    {
        lock(sync)foreach(var slot in slots)if(!slot.Busy)slot.End();
    }
    public void StopAll(){lock(sync)foreach(var slot in slots)slot.End();}
    Process Acquire(Slot slot,string path,Preferences prefs)
    {
        lock(sync)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            int threads=Hardware.Parallelism(prefs.Performance,slot.Role);
            string file=Path.GetFileName(path);
            int estimate=slot.Role switch
            {
                Role.Llm=>file==Models.SmallQwen?665:1320,
                Role.Asr=>file switch { Models.Tiny=>190,Models.Small=>560,_=>320 },
                _=>file.StartsWith("es_")?215:330
            };
            slot.Lifetime=prefs.Performance==Profile.Lite?Math.Min(prefs.UnloadSeconds,20):prefs.UnloadSeconds;
            if(slot.Child is {HasExited:false} existing && slot.Model==path && slot.Threads==threads && MemoryMb<prefs.BudgetMb)
                return existing;
            slot.End();
            int resident=slots.Where(s=>s.Child!=null).Sum(s=>s.Mb)+(int)(Environment.WorkingSet>>20);
            foreach(var s in slots.Where(s=>s.Child!=null && !s.Busy).OrderBy(s=>s.Last))
            {
                if(resident+estimate<=prefs.BudgetMb && Hardware.Read().AvailableMb>(ulong)(estimate+420))break;
                resident-=s.Mb;s.End();
            }
            if(resident+estimate>prefs.BudgetMb)
                throw new InvalidOperationException("El motor supera tu límite de memoria. Ajusta el presupuesto o instala los modelos Lite.");
            var available=Hardware.Read().AvailableMb;
            int minimum=slot.Role==Role.Llm?Math.Max(380,estimate/2):240;
            if(available<(ulong)minimum)
            {
                var tip=slot.Role==Role.Llm && file==Models.Qwen
                    ?" Puedes usar el perfil Lite con Qwen 0.5B desde Ajustes · Modelos.":"";
                throw new InvalidOperationException($"Hay {available} MiB libres. Para iniciar este motor se requieren al menos {minimum} MiB. Cierra alguna aplicación y vuelve a intentarlo."+tip);
            }
            if(!File.Exists(paths.Engine))throw new FileNotFoundException("Falta el motor local. Reinstala el paquete completo.");
            var info=new ProcessStartInfo(paths.Engine)
            {
                CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=paths.EngineFolder,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=new UTF8Encoding(false),
                ArgumentList={slot.Role.ToString(),path,threads.ToString()}
            };
            info.Environment["OMP_NUM_THREADS"]=threads.ToString();
            info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
            var p=Process.Start(info)??throw new IOException("No se inició la inferencia.");
            slot.Child=p;
            try
            {
                job.Add(p);
                p.BeginErrorReadLine(); // Drenar advertencias nativas sin escribir texto de usuario en disco.
                // La inferencia solo se inicia durante una interacción. Mantener la prioridad
                // normal y acotar los hilos evita que un turno caduque con la CPU ocupada.
                slot.Model=path;slot.Threads=threads;slot.Mb=estimate;
                return p;
            }
            catch{slot.End();throw;}
        }
    }
    public async Task<Reply> Run(Role role,Request request,Preferences prefs,CancellationToken ct,Action<string>? token=null)
    {
        var slot=slots[(int)role];
        using var max=CancellationTokenSource.CreateLinkedTokenSource(ct);
        max.CancelAfter(TimeSpan.FromSeconds(role==Role.Llm?240:100));
        var t=max.Token;
        await slot.Gate.WaitAsync(t).ConfigureAwait(false);
        try
        {
            string name=models.Choose(role,prefs,request.Voice);
            string path=await models.VerifyAsync(name,t).ConfigureAwait(false);
            lock(sync)slot.Busy=true;
            await Task.Yield();
            var p=await Task.Run(()=>Acquire(slot,path,prefs),t).ConfigureAwait(false);
            using var cancel=t.Register(()=>{lock(sync) if(slot.Child==p)slot.End();});
            string input=JsonSerializer.Serialize(request,Wire.Json);
            if(input.Length>Wire.MaxLine)throw new ArgumentException("Entrada demasiado extensa.");
            await p.StandardInput.WriteLineAsync(input.AsMemory(),t).ConfigureAwait(false);
            await p.StandardInput.FlushAsync(t).ConfigureAwait(false);
            while(true)
            {
                var line=await p.StandardOutput.ReadLineAsync(t).ConfigureAwait(false);
                if(line==null)throw new IOException("El motor local se cerró. Comprueba las dependencias y la memoria disponible.");
                if(!line.StartsWith('{'))continue;
                if(line.Length>Wire.MaxLine)throw new InvalidDataException("Respuesta demasiado grande.");
                var r=JsonSerializer.Deserialize<Reply>(line,Wire.Json)??throw new InvalidDataException();
                if(r.Error!=null)throw new IOException($"El motor {role} devolvió {r.Error}. Revisa Modelos y Diagnóstico.");
                if(r.Text!=null)token?.Invoke(r.Text);
                if(r.Done)return r;
            }
        }
        catch(Exception) when(t.IsCancellationRequested)
        {
            lock(sync)slot.End();
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException("El motor local tardó demasiado. Prueba con un texto más corto.");
        }
        catch{lock(sync)slot.End();throw;}
        finally
        {
            lock(sync)
            {
                slot.Last=Environment.TickCount64;slot.Busy=false;
                if(!disposed && MemoryMb>prefs.BudgetMb)slot.End();
            }
            slot.Gate.Release();
        }
    }
    public void Dispose()
    {
        lock(sync)
        {
            if(disposed)return;disposed=true;cleaner.Dispose();
            foreach(var slot in slots)slot.End();
            job.Dispose();
        }
    }
}
