using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using NAudio.Wave;

namespace Jarvis.Audio;

public sealed class VoiceService(EnginePool engines,LocalPaths paths)
{
    sealed record Phrase(Voice Voice,string PhraseText,string Name,string Sha256);
    readonly object sync=new();
    readonly Dictionary<(Voice,string,float),AudioClip> cache=[];
    readonly Queue<(Voice,string,float)> order=new();
    Dictionary<(Voice,string),Phrase>? bank;
    public Speaker Speaker{get;}=new();
    public static bool IsStop(string phrase)=>Spanish.Key(phrase) is "detente" or "etente" or "ethente" or "deten" or "para" or "cancelar" or "cancela" or "cancella" or "cancelo" or "silencio" or "basta" or "jarvis detente" or "jarvis cancela";
    public async Task<string> Transcribe(float[] samples,Preferences p,CancellationToken ct,bool interrupt=false)
    {
        if(samples.Length<2400)return "";
        try
        {
            var custom=p.AppAliases.Select(a=>a.Alias).Concat(p.Roots.Select(r=>r.Alias))
                .Concat(p.Routines.Select(r=>r.Name)).Where(n=>!LocalMemory.Sensitive(n)).Take(5);
            string cue=interrupt?"Detente. Cancela. Para.":string.Join(", ",
                new[]{p.Name,"Jarvis","Google Chrome","Excel","Visual Studio Code","NetBeans","Bloc de notas"}.Concat(custom))+".";
            if(cue.Length>190)cue=cue[..190];
            var r=await engines.Run(Role.Asr,new(Text:cue,Pcm:Wire.ToBytes(samples)),p,ct).ConfigureAwait(false);
            var words=r.Text?.Trim()??"";
            var sentences=System.Text.RegularExpressions.Regex.Split(words,@"(?<=[.!?])\s+");
            if(sentences.Length>1 && sentences.All(x=>Spanish.Key(x)==Spanish.Key(sentences[0]))) words=sentences[0];
            words=System.Text.RegularExpressions.Regex.Replace(words,@"^(?:[Aa]br[ée]s?|[Aa]brre)\s+","Abre ");
            words=System.Text.RegularExpressions.Regex.Replace(words,@"(?i)^abre (la )?calculadoras\b","Abre la calculadora");
            string key=Spanish.Key(words);
            if(key.Length<2 || key==Spanish.Key(cue) || key.Contains("gracias por ver") ||key.Contains("subtitulos") ||
                key.Contains("suscribete") || key is "musica" or "aplausos" or "silencio de fondo" || words.StartsWith('['))return "";
            return words;
        }
        finally{Array.Clear(samples);}
    }
    AudioClip? FromBank(Voice voice,string fragment)
    {
        lock(sync)
        {
            try
            {
                if(bank==null)
                {
                    bank=[];
                    var path=Path.Combine(paths.Bank,"phrases.json");
                    if(!File.Exists(path))return null;
                    using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
                    foreach(var row in doc.RootElement.EnumerateArray())
                    {
                        var e=new Phrase((Voice)row.GetProperty("voice").GetInt32(),row.GetProperty("phrase").GetString()!,
                            row.GetProperty("name").GetString()!,row.GetProperty("sha256").GetString()!);
                        if(Path.GetFileName(e.Name)==e.Name && e.Name.EndsWith(".wav"))bank[(e.Voice,e.PhraseText)]=e;
                    }
                }
                if(!bank.TryGetValue((voice,fragment),out var item))return null;
                var file=Path.Combine(paths.Bank,item.Name);
                if(new FileInfo(file).Length>1_000_000)return null;
                byte[] data=File.ReadAllBytes(file);
                if(!Convert.ToHexString(SHA256.HashData(data)).Equals(item.Sha256,StringComparison.OrdinalIgnoreCase))return null;
                using var wave=new WaveFileReader(new MemoryStream(data));
                if(wave.WaveFormat.BitsPerSample!=16||wave.WaveFormat.Channels!=1)return null;
                byte[] pcm=new byte[wave.Length];wave.ReadExactly(pcm);
                float[] samples=new float[pcm.Length/2];
                for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(pcm,i*2)/32768f;
                return new(samples,wave.WaveFormat.SampleRate);
            }
            catch(Exception e) when(e is IOException or JsonException or FormatException or InvalidOperationException or ArgumentException or KeyNotFoundException)
            {return null;}
        }
    }
    public bool HasPhrase(Voice voice,string text)=>FromBank(voice,Spanish.Speakable(text))!=null;
    public void Clear(){lock(sync){cache.Clear();order.Clear();}}
    async Task<AudioClip> Synthesize(string fragment,Preferences p,CancellationToken ct)
    {
        var key=(p.Voice,fragment,p.Speed);
        lock(sync) if(cache.TryGetValue(key,out var cached))return cached;
        if(p.Speed==1 && FromBank(p.Voice,fragment) is { } clip)return clip;
        var r=await engines.Run(Role.Tts,new(fragment,Voice:p.Voice,Speed:p.Speed),p,ct).ConfigureAwait(false);
        if(r.Rate is <8000 or >48000 || r.Pcm is not {Length:>0})throw new IOException("No se recibió audio de la voz seleccionada.");
        var result=new AudioClip(Wire.FromBytes(r.Pcm),r.Rate);
        if(fragment.Length<=70 && result.Seconds<5 && !LocalMemory.Sensitive(fragment))
            lock(sync)
            {
                while(cache.Count>=10)cache.Remove(order.Dequeue());
                if(cache.TryAdd(key,result))order.Enqueue(key);
            }
        return result;
    }
    public Task SpeakAsync(string text,Preferences p,CancellationToken ct,Action? playing=null)
        =>PlayChunksAsync(Parts(text),p,ct,playing);
    static async IAsyncEnumerable<string> Parts(string text)
    {
        await Task.CompletedTask;
        yield return text;
    }
    public async Task PlayChunksAsync(IAsyncEnumerable<string> sentences,Preferences p,CancellationToken ct,Action? playing=null)
    {
        if(!p.Spoken||p.Volume==0)return;
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var queue=Channel.CreateBounded<(AudioClip Clip,int Gap)>(new BoundedChannelOptions(2){SingleReader=true,SingleWriter=true});
        var producer=Task.Run(async()=>
        {
            try
            {
                await foreach(var text in sentences.WithCancellation(stop.Token).ConfigureAwait(false))
                {
                    // Una muestra del comparador puede incluir dos oraciones en un WAV.
                    // Usar la toma completa evita cargar el motor para la segunda mitad.
                    int mark=text.IndexOfAny(['.','?','!']);
                    if(p.Speed==1 && text.Length<=120 && mark>=0 && mark<text.Length-1 &&
                        FromBank(p.Voice,Spanish.Speakable(text)) is { } whole)
                    {
                        await queue.Writer.WriteAsync((whole,110),stop.Token).ConfigureAwait(false);
                        continue;
                    }
                    foreach(var part in Spanish.Chunks(text,p.Voice==Voice.Dave?132:78))
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        var audio=await Synthesize(part,p,stop.Token).ConfigureAwait(false);
                        await queue.Writer.WriteAsync((audio,part[^1] switch{'?' or '!'=>125,'.'=>95,',' or ';' or ':'=>50,_=>10}),stop.Token).ConfigureAwait(false);
                    }
                }
                queue.Writer.TryComplete();
            }
            catch(Exception e){queue.Writer.TryComplete(e);}
        },CancellationToken.None);
        try
        {
            bool started=false;int gap=0;
            await foreach(var item in queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if(started)await Task.Delay(gap,ct).ConfigureAwait(false);
                else{playing?.Invoke();started=true;}
                await Speaker.PlayAsync(item.Clip,p.Output,p.Volume/100f,ct).ConfigureAwait(false);
                gap=item.Gap;
            }
        }
        finally{await stop.CancelAsync();await producer.ConfigureAwait(false);}
    }
}
