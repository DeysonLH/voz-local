using System.Buffers;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace Jarvis;

public sealed class Models(LocalPaths paths)
{
    public const string Qwen="qwen2.5-1.5b-instruct-q4_k_m.gguf",SmallQwen="qwen2.5-0.5b-instruct-q4_k_m.gguf";
    public const string Tiny="ggml-tiny-q5_1.bin",Base="ggml-base-q5_1.bin",Small="ggml-small-q5_1.bin";
    public static readonly ModelInfo[] All=Load();
    readonly ConcurrentDictionary<string,(long Size,long Stamp)> verified=new();
    readonly ConcurrentDictionary<string,SemaphoreSlim> checks=new(StringComparer.OrdinalIgnoreCase);
    static ModelInfo[] Load()
    {
        using var s=typeof(Models).Assembly.GetManifestResourceStream("Models")!;
        return JsonSerializer.Deserialize<ModelInfo[]>(s,Wire.Json)!;
    }
    public static IEnumerable<ModelInfo> Set(string model)
    {
        if(model==Voice.Alex.Model())return All.Where(x=>x.Repo.StartsWith("onnx-community/"));
        return All.Where(x=>x.Name==model||x.Name==model+".json");
    }
    public string FilePath(ModelInfo info)
    {
        string main=info.Repo.StartsWith("onnx-community/",StringComparison.Ordinal)?Voice.Alex.Model():
            info.Name.EndsWith(".onnx.json",StringComparison.Ordinal)?info.Name[..^5]:info.Name;
        // El proceso abre la configuración y los vectores al lado del modelo.
        // Una descarga incompleta nunca debe sustituir un grupo instalado.
        var root=Set(main).All(x=>File.Exists(Path.Combine(paths.Extra,x.Name)))?paths.Extra:paths.Models;
        return Path.Combine(root,info.Name);
    }
    public bool Available(string model)
    {
        var list=Set(model).ToArray();
        return list.Length>0 && list.All(m=>new FileInfo(FilePath(m)) is {Exists:true} f && f.Length==m.Bytes);
    }
    public string Choose(Role role,Preferences p,Voice? voice=null)=>role switch
    {
        Role.Tts=>(voice??p.Voice).Model(),
        Role.Llm=>p.Performance==Profile.Lite && Available(SmallQwen)?SmallQwen:Qwen,
        _=>p.Performance==Profile.Lite && Available(Tiny)?Tiny:
            p.Performance==Profile.Calidad && Available(Small) && p.BudgetMb>=1500 && Hardware.Read().AvailableMb>850?Small:Base
    };
    public Task<bool> CheckAsync(ModelInfo info,CancellationToken token,bool force=false)
        =>CheckFileAsync(info,FilePath(info),token,force);
    async Task<bool> CheckFileAsync(ModelInfo info,string file,CancellationToken token,bool force)
    {
        var guard=checks.GetOrAdd(file,_=>new SemaphoreSlim(1));
        await guard.WaitAsync(token).ConfigureAwait(false);
        try{return await VerifyFile(info,file,token,force).ConfigureAwait(false);}
        finally{guard.Release();}
    }
    async Task<bool> VerifyFile(ModelInfo info,string file,CancellationToken token,bool force)
    {
        var f=new FileInfo(file);
        if(!f.Exists || f.Length!=info.Bytes || f.Attributes.HasFlag(FileAttributes.ReparsePoint) && f.LinkTarget!=null)return false;
        var identity=(f.Length,f.LastWriteTimeUtc.Ticks);
        if(!force && verified.TryGetValue(f.FullName,out var current) && current==identity)return true;
        // Una lectura asíncrona por bloque grande. Así no se despachan cientos de miles
        // de lecturas pequeñas al validar un GGUF de 1 GiB en un Ryzen de cuatro hilos.
        using var stream=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,1,FileOptions.Asynchronous|FileOptions.SequentialScan);
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=ArrayPool<byte>.Shared.Rent(512*1024);
        try
        {
            int n;
            while((n=await stream.ReadAsync(buffer.AsMemory(),token).ConfigureAwait(false))>0)
                digest.AppendData(buffer,0,n);
        }
        finally{ArrayPool<byte>.Shared.Return(buffer);}
        var hash=Convert.ToHexString(digest.GetHashAndReset());
        if(!hash.Equals(info.Sha256,StringComparison.OrdinalIgnoreCase))return false;
        verified[f.FullName]=identity;return true;
    }
    public async Task<string> VerifyAsync(string model,CancellationToken token)
    {
        var group=Set(model).ToArray();
        if(group.Length==0)throw new InvalidOperationException("Modelo desconocido.");
        foreach(var item in group)
            if(!await CheckAsync(item,token).ConfigureAwait(false))throw new InvalidDataException($"Falta {item.Name} o tiene daños. Abre Ajustes · Modelos para repararlo.");
        return FilePath(group.Single(x=>x.Name==model));
    }
    // Solo se llama desde una selección explícita en la interfaz. Catálogo inmutable integrado en la DLL.
    public async Task DownloadAsync(string model,IProgress<double> progress,CancellationToken token)
    {
        var group=Set(model).ToArray();
        if(group.Length==0)throw new InvalidOperationException("Modelo desconocido.");
        Directory.CreateDirectory(paths.Extra);
        using var client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=true,UseCookies=false,UseDefaultCredentials=false})
            {Timeout=TimeSpan.FromMinutes(25)};
        var total=group.Sum(m=>m.Bytes);long done=0;
        foreach(var m in group)
        {
            string local=Path.Combine(paths.Extra,m.Name);
            if(await CheckFileAsync(m,local,token,true).ConfigureAwait(false)){done+=m.Bytes;progress.Report((double)done/total);continue;}
            var url=new Uri(m.Url);
            if(url.Scheme!="https"||url.Host!="huggingface.co")throw new InvalidOperationException("Origen desconocido.");
            string tmp=local+"."+Guid.NewGuid().ToString("N")+".partial";
            try
            {
                var original=Path.Combine(paths.Models,m.Name);
                bool copy=await CheckFileAsync(m,original,token,true).ConfigureAwait(false);
                using var response=copy?null:await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                response?.EnsureSuccessStatusCode();
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using(Stream stream=copy?File.OpenRead(original):await response!.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                await using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                {
                    byte[] buf=new byte[131072];int n;long count=0,mark=0;
                    while((n=await stream.ReadAsync(buf,token).ConfigureAwait(false))>0)
                    {
                        count+=n;
                        if(count>m.Bytes)throw new InvalidDataException("Tamaño incorrecto.");
                        hash.AppendData(buf,0,n);
                        await dst.WriteAsync(buf.AsMemory(0,n),token).ConfigureAwait(false);
                        if(count-mark>=262144){mark=count;progress.Report((double)(done+count)/total);}
                    }
                    if(count!=m.Bytes||!Convert.ToHexString(hash.GetHashAndReset()).Equals(m.Sha256,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("La descarga no coincide con la huella del modelo.");
                }
                File.Move(tmp,local,true);verified.TryRemove(local,out _);
                done+=m.Bytes;progress.Report((double)done/total);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        await VerifyAsync(model,token).ConfigureAwait(false);
    }
}
