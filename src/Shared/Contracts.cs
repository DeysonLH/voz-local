using System.Text.Json;

namespace Jarvis;

public enum Role { Tts, Asr, Llm }
public enum Profile { Lite, Equilibrado, Calidad }
public enum Voice { Profesional, Amigo, Ejecutivo, Alex, Santa, Ald, Dave }
public enum Phase { Apagado, Espera, Activando, Escuchando, Procesando, Ejecutando, Hablando, Error, SinMicrofono }

public static class Voices
{
    public static string Label(this Voice voice) => voice switch
    {
        Voice.Profesional => "Asistente profesional",
        Voice.Amigo => "Amigo",
        Voice.Ejecutivo => "Asistente ejecutivo",
        Voice.Alex => "Kokoro · Alex",
        Voice.Santa => "Kokoro · Santa",
        Voice.Ald => "Piper · Ald (México)",
        _ => "Piper · Dave (España)"
    };

    public static float Rate(this Voice voice) => voice switch
    {
        Voice.Profesional => .96f, Voice.Amigo => 1.04f, Voice.Ejecutivo => 1.01f, _ => 1
    };
    public static float SantaMix(this Voice voice) => voice switch
    {
        Voice.Profesional => .32f, Voice.Amigo => 0, Voice.Ejecutivo => .87f, Voice.Santa => 1, _ => 0
    };
    public static string Model(this Voice voice) => voice switch
    {
        Voice.Ald => "es_MX-ald-medium.onnx", Voice.Dave => "es_ES-davefx-medium.onnx",
        _ => "model_quantized.onnx"
    };
}

public sealed record Request(string Text = "", byte[]? Pcm = null, Voice Voice = Voice.Profesional,
    float Speed = 1, int Tokens = 128, int Context = 1024, bool Prepare = false);
public sealed record Reply(string? Text = null, byte[]? Pcm = null, int Rate = 0,
    string? Error = null, bool Done = false);
public sealed record ModelInfo(string Name, string Url, long Bytes, string Sha256, string License, string Revision, string File, string Repo, bool Bundled);
public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };
    public const int MaxLine = 5_000_000;
    public static byte[] ToBytes(ReadOnlySpan<float> pcm)
        => System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm).ToArray();
    public static float[] FromBytes(byte[]? bytes)
        => bytes is { Length: > 0 } && bytes.Length % 4 == 0
        ? System.Runtime.InteropServices.MemoryMarshal.Cast<byte,float>(bytes).ToArray() : [];
}
