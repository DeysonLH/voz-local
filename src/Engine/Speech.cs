using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Jarvis;

namespace Jarvis.Engine;

internal sealed class Speech : IDisposable
{
    readonly InferenceSession session;
    readonly bool piper;
    readonly Dictionary<char,long> vocabulary=[];
    readonly float[] alex=[], santa=[];
    readonly float noise, variance;
    readonly int rate;
    readonly string model;
    public Speech(string path,int threads)
    {
        OrtEnv.Instance().DisableTelemetryEvents();
        model=Path.GetFileName(path);
        var root=Path.GetDirectoryName(path)!;
        piper=model.StartsWith("es_");
        using var options=new SessionOptions
        {
            IntraOpNumThreads=threads,InterOpNumThreads=1,
            ExecutionMode=ExecutionMode.ORT_SEQUENTIAL,EnableCpuMemArena=false,
            EnableMemoryPattern=false,GraphOptimizationLevel=GraphOptimizationLevel.ORT_ENABLE_ALL,
            LogSeverityLevel=OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
        };
        options.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
        options.AddSessionConfigEntry("session.inter_op.allow_spinning","0");
        using var config=JsonDocument.Parse(File.ReadAllBytes(piper?path+".json":Path.Combine(root,"tokenizer.json")));
        var json=config.RootElement;
        if(piper)
        {
            foreach(var item in json.GetProperty("phoneme_id_map").EnumerateObject())
                if(item.Name.Length==1) vocabulary[item.Name[0]]=item.Value[0].GetInt64();
            noise=json.GetProperty("inference").GetProperty("noise_scale").GetSingle();
            variance=json.GetProperty("inference").GetProperty("noise_w").GetSingle();
            rate=json.GetProperty("audio").GetProperty("sample_rate").GetInt32();
        }
        else
        {
            foreach(var item in json.GetProperty("model").GetProperty("vocab").EnumerateObject())
                if(item.Name.Length==1)vocabulary[item.Name[0]]=item.Value.GetInt64();
            alex=Wire.FromBytes(File.ReadAllBytes(Path.Combine(root,"em_alex.bin")));
            santa=Wire.FromBytes(File.ReadAllBytes(Path.Combine(root,"em_santa.bin")));
            if(alex.Length!=510*256 || santa.Length!=alex.Length) throw new InvalidDataException("Estilo inválido.");
            rate=24000;
        }
        session=new InferenceSession(path,options);
    }

    public Reply Generate(Request req)
    {
        if(req.Text.Length is <1 or >220 || req.Voice.Model()!=model) throw new ArgumentException("Fragmento o voz incorrectos.");
        var ipa=Phonetics.Ipa(req.Text,req.Voice==Voice.Dave);
        if(piper) ipa=ipa.Replace("ʧ","tʃ").Replace("ʤ","dʒ").Replace("dˈejson","dˈeɪson").Replace("ˈej","ˈeɪ");
        var ids=ipa.Where(vocabulary.ContainsKey).Select(c=>vocabulary[c]).ToArray();
        if(ids.Length is <1 or >509) throw new ArgumentException("Longitud fonética no válida.");
        var speed=Math.Clamp(req.Speed*req.Voice.Rate(),.72f,1.35f);
        NamedOnnxValue[] inputs;
        if(piper)
        {
            long[] encoded=new long[ids.Length*2+3];
            encoded[0]=vocabulary['^'];encoded[^1]=vocabulary['$'];
            for(int i=0;i<ids.Length;i++)encoded[2+i*2]=ids[i];
            inputs=[
                NamedOnnxValue.CreateFromTensor("input",new DenseTensor<long>(encoded,[1,encoded.Length])),
                NamedOnnxValue.CreateFromTensor("input_lengths",new DenseTensor<long>(new long[]{encoded.Length},[1])),
                NamedOnnxValue.CreateFromTensor("scales",new DenseTensor<float>(new float[]{noise,1f/speed,variance},[3]))
            ];
        }
        else
        {
            long[] encoded=[0,..ids,0];
            var style=new float[256];
            var mix=req.Voice.SantaMix();
            for(int i=0;i<style.Length;i++)
            {
                int index=ids.Length*256+i;
                style[i]=alex[index]*(1-mix)+santa[index]*mix;
            }
            inputs=[
                NamedOnnxValue.CreateFromTensor("input_ids",new DenseTensor<long>(encoded,[1,encoded.Length])),
                NamedOnnxValue.CreateFromTensor("style",new DenseTensor<float>(style,[1,256])),
                NamedOnnxValue.CreateFromTensor("speed",new DenseTensor<float>(new float[]{speed},[1]))
            ];
        }
        using var results=session.Run(inputs);
        var waveform=results.First().AsTensor<float>().ToArray();
        if(waveform.Length<100 || waveform.Any(x=>!float.IsFinite(x))) throw new InvalidDataException("Audio neuronal inválido.");
        // Atenuación de discontinuidades en los extremos y nivel de pico acotado.
        var peak=waveform.Max(x=>Math.Abs(x));
        if(peak<.0001f) throw new InvalidDataException("La voz produjo silencio.");
        var gain=Math.Min(.90f/peak,3.5f);
        int fade=rate/200;
        for(int i=0;i<waveform.Length;i++)
            waveform[i]*=gain*Math.Min(1f,(float)Math.Min(i,waveform.Length-i-1)/fade);
        return new(Pcm:Wire.ToBytes(waveform),Rate:rate,Done:true);
    }
    public void Dispose()=>session.Dispose();
}
