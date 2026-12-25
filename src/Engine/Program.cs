using System.Text;
using System.Text.Json;
using LLama;
using LLama.Common;
using LLama.Sampling;
using Whisper.net;
using Jarvis;
using Jarvis.Engine;

// Proceso no interactivo. No escucha puertos, no inicia programas, no interpreta órdenes del modelo.
Console.InputEncoding=new UTF8Encoding(false);
Console.OutputEncoding=new UTF8Encoding(false);
if(args.Length!=3 || !Enum.TryParse<Role>(args[0],out var role) ||
   !Path.IsPathFullyQualified(args[1]) || !File.Exists(args[1]) ||
   !int.TryParse(args[2],out int threads) || !Console.IsInputRedirected) return 2;
string path=args[1];
threads=Math.Clamp(threads,1,Math.Min(Environment.ProcessorCount,6));
Speech? speech=null;
WhisperFactory? whisper=null;
LLamaWeights? weights=null;
static void Write(Reply reply)=> Console.WriteLine(JsonSerializer.Serialize(reply,Wire.Json));
try
{
    while(await Console.In.ReadLineAsync() is { } line && line.Length<=Wire.MaxLine)
    {
        var req=JsonSerializer.Deserialize<Request>(line,Wire.Json) ?? throw new InvalidDataException();
        switch(role)
        {
            case Role.Tts:
                speech??=new Speech(path,threads);
                if(req.Prepare){Write(new(Done:true));break;}
                Write(speech.Generate(req));
                break;
            case Role.Asr:
                if(req.Prepare)
                {
                    whisper??=WhisperFactory.FromPath(path);
                    using(var ready=whisper.CreateBuilder().WithLanguage("es").WithThreads(threads).Build()){}
                    Write(new(Done:true));break;
                }
                var samples=Wire.FromBytes(req.Pcm);
                if(samples.Length is <1600 or >32*16000) throw new ArgumentException("Duración no válida.");
                whisper??=WhisperFactory.FromPath(path);
                var builder=whisper.CreateBuilder().WithThreads(threads).WithLanguage("es")
                    .WithNoContext().WithTemperature(0).WithTemperatureInc(0).WithNoSpeechThreshold(.60f)
                    .WithMaxTokensPerSegment(Math.Clamp(samples.Length/1200,24,220));
                if(samples.Length<8*16000)builder.WithSingleSegment();
                // Una unidad de contexto acústico representa 20 ms en Whisper.
                int frames=Math.Clamp(((samples.Length/320+191)/64)*64,320,1500);
                if(frames<1500)builder.WithAudioContextSize(frames);
                if(!string.IsNullOrWhiteSpace(req.Text))builder.WithPrompt(req.Text[..Math.Min(req.Text.Length,200)]);
                using(var decoder=builder.Build())
                {
                    var result=new StringBuilder();
                    await foreach(var segment in decoder.ProcessAsync(samples))
                        result.Append(segment.Text.Trim()).Append(' ');
                    Write(new(Text:result.ToString().Trim(),Done:true));
                }
                break;
            case Role.Llm:
                if(req.Text.Length>12000)throw new ArgumentException("Contexto demasiado grande.");
                var config=new ModelParams(path)
                {
                    ContextSize=(uint)Math.Clamp(req.Context,512,4096),GpuLayerCount=0, Threads=threads,
                    BatchThreads=threads,BatchSize=128,UBatchSize=128
                };
                weights??=LLamaWeights.LoadFromFile(config);
                var generator=new StatelessExecutor(weights,config){ApplyTemplate=false};
                using(var sampler=new DefaultSamplingPipeline {Temperature=.38f,TopP=.86f,RepeatPenalty=1.11f,TopK=30,Seed=141})
                {
                    var inference=new InferenceParams
                    {
                        MaxTokens=Math.Clamp(req.Tokens,8,384), AntiPrompts=["<|im_end|>","<|im_start|>","<|endoftext|>"],
                        SamplingPipeline=sampler
                    };
                    await foreach(var part in generator.InferAsync(req.Text,inference))
                        if(!string.IsNullOrEmpty(part))Write(new(Text:part));
                }
                Write(new(Done:true));
                break;
        }
    }
    return 0;
}
catch(Exception ex)
{
    Console.Error.WriteLine(ex);
    Write(new(Error:ex.GetBaseException().GetType().Name,Done:true));
    return 3;
}
finally { speech?.Dispose(); whisper?.Dispose(); weights?.Dispose(); }
