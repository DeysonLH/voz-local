using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Jarvis.Audio;

namespace Jarvis.Tests;

static class AcousticTests
{
    static readonly List<object> Results=[];
    static int Pairs(float[] audio,ClapTuning settings,out List<ClapEvent> events)
    {
        var detector=new ClapDetector();
        detector.Configure(settings);
        int count=0;
        detector.Pair+=()=>count++;
        var log=new List<ClapEvent>();
        detector.Detected+=log.Add;
        detector.Add(audio);
        events=log;return count;
    }
    static float[] Read(string file)=>MemoryMarshal.Cast<byte,float>(File.ReadAllBytes(file)).ToArray();
    internal static float[] Mix(float[] a,float[] b,int ms,Random random,float gain,double snr,int count,bool reverberate=true)
    {
        float[] signal=new float[16000+ms*16*(count-1)];
        float level=0;
        for(int i=0;i<count;i++)
        {
            var input=i%2==0?a:b;
            var peak=input.Max(x=>Math.Abs(x));
            var volume=gain*(.76f+.48f*random.NextSingle())/peak;
            int start=4900+i*ms*16;
            float sum=0;
            for(int j=0;j<input.Length;j++)
            {
                float v=volume*input[j];signal[start+j]+=v;sum+=v*v;
                if(reverberate)
                {
                    signal[start+j+98]+=.25f*v;
                    signal[start+j+241]-=.18f*v;
                    signal[start+j+382]+=.13f*v;
                    signal[start+j+602]-=.095f*v;
                    signal[start+j+1084]+=.05f*v;
                    signal[start+j+1390]-=.03f*v;
                }
            }
            level+=MathF.Sqrt(sum/input.Length)/count;
        }
        float noise=level*(float)Math.Pow(10,-snr/20)*MathF.Sqrt(3);
        for(int i=0;i<signal.Length;i++)signal[i]+=noise*(2*random.NextSingle()-1);
        return signal;
    }
    public static int Run(string[] args)
    {
        bool validation=args.Contains("holdout");
        var dir=Environment.GetEnvironmentVariable("JARVIS_QA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisBuild","qa");
        if(args.Contains("external"))return External(dir);
        if(args.Contains("room"))return Room(dir,args.Contains("hold")?"room-hold":"room");
        bool coherent=args.Contains("coherent");
        bool challenge=args.Contains("challenge");
        var clips=Directory.GetFiles(Path.Combine(dir,challenge?"challenge":coherent?"same-channel":"claps"),"*.pcm")
            .Where(f=>challenge||(int.Parse(Path.GetFileName(f).Substring(11,2))>10)==validation)
            .Order(StringComparer.Ordinal).GroupBy(f=>Path.GetFileName(f).Split("_clap")[0]);
        var settings=new ClapTuning();
        var watch=Stopwatch.StartNew();
        int singles=0,singleFalse=0,triples=0,tripleFalse=0;
        var rng=new Random(challenge ? 866142 : coherent ? 204735 : 511108);
        var missed=new List<string>();
        int totalAll=0,passedAll=0;
        foreach(var type in clips.GroupBy(g=>g.Key.Split('_')[1]))
        {
            int total=0,hits=0;
            foreach(var group in type)
            {
                var files=group.ToArray();
                for(int i=0;i+1<files.Length;i+=2)
                {
                    var a=Read(files[i]);var b=Read(files[i+1]);
                    var gain=.095f+.48f*rng.NextSingle();
                    double snr=rng.Next(12,31);int gap=rng.Next(190,841);
                    var x=Mix(a,b,gap,rng,gain,snr,2);
                    if(challenge)
                    {
                        float prior=0;
                        // Respuesta de un micrófono con atenuación de agudos y cuantización PCM16.
                        for(int j=0;j<x.Length;j++)
                        {
                            float dry=x[j];
                            x[j]=MathF.Round(32767*(dry*.78f+prior*.22f))/32768f;
                            prior=dry;
                        }
                    }
                    int count=Pairs(x,settings,out var impulses);
                    if(count==1)hits++;
                    else missed.Add(Path.GetFileName(files[i])+" "+gap+" ms "+snr+" dB "+JsonSerializer.Serialize(impulses));
                    total++;
                    if(i==0)
                    {
                        if(Pairs(Mix(a,b,300,rng,gain,snr,1),settings,out _)!=0)singleFalse++;
                        singles++;
                        if(Pairs(Mix(a,b,270,rng,gain,snr,3),settings,out _)!=0)tripleFalse++;
                        triples++;
                    }
                }
            }
            Report(type.Key,hits,total);
            totalAll+=total;passedAll+=hits;
        }
        Report("Dos palmadas",passedAll,totalAll);
        Report("Una · falsos",singleFalse,singles);
        Report("Tres a 270 ms · activaciones",tripleFalse,triples);
        string negative=Path.Combine(dir,"negatives");
        if(Directory.Exists(negative))
        {
            foreach(var g in Directory.GetFiles(negative,"*.pcm").Order().GroupBy(f=>Path.GetFileName(f).Split('-')[0]))
            {
                int alarms=0,total=0;double seconds=0;
                foreach(string file in g)
                {
                    var x=Read(file);seconds+=x.Length/16000d;
                    int n=Pairs(x,settings,out var details);total++;
                    if(n>0){alarms++; missed.Add(Path.GetFileName(file)+" "+JsonSerializer.Serialize(details));}
                }
                Report(g.Key+" · falsos",alarms,total,seconds);
            }
        }
        string key=challenge?"challenge":(coherent?"same-":"")+(validation?"holdout":"development");
        File.WriteAllText(Path.Combine(dir,"clap-"+key+".json"),JsonSerializer.Serialize(Results,new JsonSerializerOptions{WriteIndented=true}));
        File.WriteAllLines(Path.Combine(dir,"misses-"+key+".txt"),missed);
        Console.WriteLine($"Duración {watch.Elapsed.TotalSeconds:F2} s");
        return totalAll>0 && passedAll>=.95*totalAll && singleFalse==0 ? 0:1;
    }
    static int Room(string dir,string group)
    {
        int total=0,hits=0;
        var details=new List<object>();
        foreach(string file in Directory.GetFiles(Path.Combine(dir,group),"*.pcm").Order(StringComparer.Ordinal))
        {
            int seen=0;
            var frames=Read(file);
            if(frames.Length!=20*32000)throw new InvalidDataException();
            for(int index=0;index<20;index++)
            {
                var count=Pairs(frames.AsSpan(index*32000,32000).ToArray(),new(),out var impulses);
                if(count==1)seen++;
                else details.Add(new{channel=Path.GetFileNameWithoutExtension(file),index,events=count,impulses});
            }
            hits+=seen;total+=20;
            Report(Path.GetFileNameWithoutExtension(file),seen,20);
        }
        Report("Sala medida · parejas",hits,total);
        File.WriteAllText(Path.Combine(dir,group+".json"),JsonSerializer.Serialize(new{Results,details},new JsonSerializerOptions{WriteIndented=true}));
        return total==440&&hits>=.95*total?0:1;
    }
    static int External(string dir)
    {
        var rows=new List<object>();
        int success=0,count=0,alarms=0;
        foreach(var group in Directory.GetFiles(Path.Combine(dir,"external"),"*.pcm")
            .Order(StringComparer.Ordinal).GroupBy(f=>Path.GetFileName(f).Split('-')[0]))
        {
            int found=0,files=0;double seconds=0;
            bool positive=group.Key.StartsWith("pareja_");
            foreach(var file in group)
            {
                var data=Read(file);seconds+=data.Length/16000d;
                var n=Pairs(data,new(),out var bursts);
                files++;
                if(positive){if(n==1){found++;success++;}count++;}
                else if(n>0){found++;alarms++;}
                rows.Add(new{name=Path.GetFileName(file),positive,events=n,valid=bursts.Count(e=>e.Accepted)});
            }
            Report(group.Key+(positive?" · aciertos":" · falsos"),found,files,seconds);
        }
        Report("VCSL · parejas",success,count);
        File.WriteAllText(Path.Combine(dir,"external.json"),JsonSerializer.Serialize(new{Results,rows},new JsonSerializerOptions{WriteIndented=true}));
        return count==210&&success>=.95*count&&alarms==0?0:1;
    }
    static void Report(string group,int hits,int total,double seconds=0)
    {
        Results.Add(new{group,hits,total,seconds});
        Console.WriteLine($"{group,-38} {hits,4} / {total,-5} {100d*hits/Math.Max(1,total),6:F2} %   {seconds:F1} s");
    }
}
