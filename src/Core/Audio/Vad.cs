namespace Jarvis.Audio;

public enum InputMode { Suspend, Standby, Calibration, Utterance, Interrupt }

// La palabra inicial se conserva en un anillo de 240 ms. No hay persistencia de audio.
public sealed class Vad
{
    const int Frame=160;
    readonly float[] pre=new float[Frame*24];
    readonly float[] data=new float[16000*31];
    readonly float[] window=new float[Frame];
    float lastIn,lastOut,floor;
    int offset,pointer,filled,prefix,activeFrames,quiet,frames,voiced;
    int maxFrames,quietFrames,waitFrames;
    bool stopped;
    public bool IsSpeaking=>!stopped && filled>0;
    public float Noise=>floor;
    public void Start(float ambient,int waitSeconds=8,int endMs=650,int maxSeconds=25)
    {
        offset=pointer=filled=prefix=activeFrames=quiet=frames=voiced=0;
        stopped=false;lastIn=lastOut=0;
        floor=Math.Clamp(ambient,.0004f,.06f);
        maxFrames=Math.Clamp(maxSeconds,2,30)*100;
        quietFrames=Math.Clamp(endMs/10,30,200);
        waitFrames=Math.Clamp(waitSeconds,2,45)*100;
        Array.Clear(pre);
    }
    public void Clear()
    {
        stopped=true;
        if(filled>0)Array.Clear(data,0,filled);
        Array.Clear(pre);Array.Clear(window);filled=0;
    }
    public float[]? Feed(ReadOnlySpan<float> samples)
    {
        if(stopped)return null;
        foreach(float sample in samples)
        {
            float v=sample-lastIn+.966f*lastOut;lastIn=sample;lastOut=v;
            window[offset++]=v;
            if(offset!=Frame)continue;
            offset=0;
            float energy=0,peak=0;int crossings=0;float prev=0;
            foreach(float x in window)
            {
                energy+=x*x;peak=Math.Max(peak,MathF.Abs(x));
                if(x*prev<0)crossings++;
                prev=x;
            }
            var rms=MathF.Sqrt(energy/Frame);
            bool speech=rms>Math.Max(.0028f,floor*(filled==0?2.65f:1.8f)) && crossings is >=1 and <112 && peak<rms*9;
            frames++;
            if(filled==0)
            {
                window.CopyTo(pre,pointer);
                pointer=(pointer+Frame)%pre.Length;
                prefix=Math.Min(pre.Length,prefix+Frame);
                activeFrames=speech?activeFrames+1:Math.Max(0,activeFrames-2);
                if(!speech) floor=Math.Clamp(.95f*floor+.05f*Math.Min(rms,2*floor),.00035f,.06f);
                if(activeFrames>=5)
                {
                    int split=prefix==pre.Length?pointer:0;
                    Array.Copy(pre,split,data,0,prefix-split);
                    Array.Copy(pre,0,data,prefix-split,split);
                    filled=prefix;voiced=activeFrames;
                }
                else if(frames>=waitFrames){stopped=true;return [];}
            }
            else
            {
                window.CopyTo(data,filled);filled+=Frame;
                if(speech){quiet=0;voiced++;}else quiet++;
                if(quiet>=quietFrames || filled>=maxFrames*Frame)
                {
                    if(voiced<13 && frames<waitFrames)
                    {
                        Array.Clear(data,0,filled);
                        filled=activeFrames=quiet=voiced=0;continue;
                    }
                    stopped=true;
                    if(voiced<13)return [];
                    int n=Math.Max(Frame,filled-Math.Max(0,quiet-28)*Frame);
                    var response=data[..n];
                    float max=0;
                    foreach(float x in response)max=Math.Max(max,Math.Abs(x));
                    var gain=Math.Min(10f,.89f/Math.Max(.001f,max));
                    for(int i=0;i<n;i++) response[i]*=gain;
                    return response;
                }
            }
        }
        return null;
    }
}

public sealed record AudioClip(float[] Samples,int SampleRate)
{
    public double Seconds=>(double)Samples.Length/SampleRate;
    public static AudioClip Cue(bool alert=false)
    {
        const int rate=24000;
        float[] data=new float[alert?16800:5680];
        for(int i=0;i<data.Length;i++)
        {
            double t=(double)i/rate;
            double tone=0;
            for(int k=0;k<3;k++)
            {
                double offset=t-k*(alert?.12:.036);
                if(offset<0)continue;
                double f=(alert?554.365:703.55)*(k==0?1:k==1?1.5:2);
                tone+=Math.Sin(2*Math.PI*f*offset)*(1-Math.Exp(-340*offset))*Math.Exp(-(alert?9:23)*offset);
            }
            data[i]=(float)(.16*tone*Math.Min(1,(data.Length-i)/160d));
        }
        return new(data,rate);
    }
    public float[] Envelope(float volume=1)
    {
        // Resolución 10 ms. Compresión perceptual y seguidor de ataque/caída asimétrico.
        var hop=SampleRate/100;
        float[] levels=new float[(Samples.Length+hop-1)/hop];
        float smoothed=0,previous=0;
        for(int i=0;i<levels.Length;i++)
        {
            float power=0,max=0;int start=i*hop,end=Math.Min(start+hop,Samples.Length);
            for(int j=start;j<end;j++)
            {
                float x=Samples[j]*volume;
                power+=x*x;max=Math.Max(max,MathF.Abs(x));
            }
            float rms=MathF.Sqrt(power/(end-start));
            float attack=Math.Max(0,rms-previous);previous=rms;
            var value=Math.Clamp(MathF.Log(1+11*rms+1.4f*max+4*attack)/1.65f,0,1);
            smoothed+=(value-smoothed)*(value>smoothed?.69f:.22f);
            levels[i]=smoothed;
        }
        return levels;
    }
}
