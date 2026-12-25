namespace Jarvis.Audio;

public sealed record ClapTuning(int Sensitivity=55, int MinMs=180, int MaxMs=850, float Ambient=0,
    float TypicalPeak=0, float CenterHz=0)
{
    public ClapTuning Safe()=> new(Math.Clamp(Sensitivity,0,100),Math.Clamp(MinMs,120,500),
        Math.Clamp(MaxMs,Math.Clamp(MinMs,120,500)+80,1400),Math.Clamp(Ambient,0,.20f),
        Math.Clamp(TypicalPeak,0,1),Math.Clamp(CenterHz,0,7000));
}
public readonly record struct Impulse(long Sample,float Peak,float CenterHz,float Treble,float Crest,float Tail,float Flatness,float Snr);
public readonly record struct ClapEvent(Impulse Impulse,int Count,bool Accepted);

// Entrada mono, 16 000 muestras/s. La ruta habitual solo actualiza energía y máximos
// en ventanas de 2.5 ms. El espectro se calcula una vez por ataque candidato.
public sealed class ClapDetector
{
    const int Rate=16000,Frame=40,N=512,Mask=4095;
    readonly float[] ring=new float[Mask+1],re=new float[N],im=new float[N];
    readonly float[] levels=new float[32];
    static readonly float[] Cos=Enumerable.Range(0,N/2).Select(i=>MathF.Cos(2*MathF.PI*i/N)).ToArray();
    static readonly float[] Sin=Enumerable.Range(0,N/2).Select(i=>-MathF.Sin(2*MathF.PI*i/N)).ToArray();
    int frameAt, levelAt;
    long clock, attack=-1, blockUntil,peakAt,notifyAt,lastActivity=-16000;
    float prevX,prevY,peak,power,noise=.001f,burstPeak,burstNoise,preLevel;
    long checkTailUntil;
    float expectedDecay;
    Impulse? first;
    bool firstSpread,firstRoom;
    readonly float[] firstDetail=new float[320];
    readonly Impulse[] recentImpulses=new Impulse[8];
    int recentIndex;
    ClapTuning tuning=new();
    public float Ambient=>noise;
    public bool IsSuppressed=>clock<blockUntil;
    public long Samples=>clock;
    public int AcceptedBursts{get;private set;}
    internal bool CalibrationOnly{get;set;}
    public event Action<ClapEvent>? Detected;
    public event Action? Pair;
    public void Configure(ClapTuning settings)
    {
        tuning=settings.Safe();noise=Math.Max(.0004f,tuning.Ambient);Reset();
    }
    public void Reset(int quietMs=0)
    {
        first=null; notifyAt=checkTailUntil=0;attack=-1;lastActivity=clock-Rate;peak=power=prevX=prevY=0;frameAt=levelAt=0;
        blockUntil=clock+quietMs*16;Array.Clear(levels);Array.Clear(ring);
        Array.Clear(firstDetail);Array.Clear(recentImpulses);recentIndex=0;
    }
    public void Add(ReadOnlySpan<float> x)
    {
        foreach(float raw in x)
        {
            // Bloqueo de continua y atenuación del retumbo por debajo de unos 130 Hz.
            float v=raw-prevX+.95f*prevY;prevX=raw;prevY=v;
            ring[(int)clock&Mask]=v;clock++;
            power+=v*v;
            float a=Math.Abs(v);
            if(a>peak)peak=a;
            if(attack>=0 && a>burstPeak && clock-attack<=240){peakAt=clock-1;burstPeak=a;}
            if(++frameAt<Frame)continue;
            Evaluate(MathF.Sqrt(power/Frame),peak);
            power=peak=0;frameAt=0;
        }
    }
    void Evaluate(float rms,float high)
    {
        if(clock<checkTailUntil && high>expectedDecay)
        {
            // Muchos mecanismos producen un segundo impacto al soltar la tecla.
            first=null;notifyAt=0;checkTailUntil=0;lastActivity=clock;
        }
        if(notifyAt>0 && clock>=notifyAt && attack<0)
        {
            notifyAt=0;first=null;attack=-1;blockUntil=clock+Rate*3;
            Pair?.Invoke();return;
        }
        if(attack<0&&first is { } old && clock-old.Sample>(tuning.MaxMs+90)*16L && notifyAt==0)
        {first=null;Array.Clear(firstDetail);}
        float recent=0;
        for(int i=2;i<=11;i++)recent+=levels[(levelAt-i)&31];
        recent*=.1f;
        levels[levelAt++&31]=rms;
        if(attack>=0)
        {
            if(clock-attack>=1600)
            {
                Analyze();
                attack=-1;
                blockUntil=Math.Max(blockUntil,clock);
            }
            return;
        }
        float f=tuning.Sensitivity/100f;
        float gate=Math.Max(.006f,.068f-.059f*f);
        if(tuning.TypicalPeak>.005f)gate=Math.Max(.004f,Math.Min(gate,tuning.TypicalPeak*(.29f-.2f*f)));
        var threshold=Math.Max(gate, noise*(13f-7*f));
        if(clock>=blockUntil && high>threshold && rms>Math.Max(noise*(4.6f-2.5f*f),recent*(2.65f-1.2f*f)))
        {
            attack=clock-Frame;peakAt=clock-1;burstPeak=0;burstNoise=noise;preLevel=recent;
            for(long i=attack;i<clock;i++)
            {
                float a=MathF.Abs(ring[(int)i&Mask]);
                if(a>burstPeak){burstPeak=a;peakAt=i;}
            }
            return;
        }
        // La estimación no aprende de los picos aislados.
        if(high<Math.Max(.015f,noise*7))
            noise+= (Math.Min(rms,noise*2.5f)-noise)*(rms<noise?.025f:.008f);
        noise=Math.Clamp(noise,.00025f,.15f);
    }
    void Analyze()
    {
        // Algunas salas y palmadas con varias superficies de contacto producen
        // varios máximos en los primeros 65 ms. Medimos la duración efectiva de
        // ese grupo y exigimos que la señal haya decaído al terminar los 100 ms.
        float sum=0,sumSq=0,post=0,max=0,groupPeak=0,before=0;
        long groupAt=attack;
        int bandCount=0;
        Span<float> bands=stackalloc float[20];
        for(int i=-640;i<0;i++)
        {
            float x=ring[(int)(attack+i)&Mask];before+=x*x;
        }
        for(int j=0;j<20;j++)
        {
            float e=0;
            for(int k=0;k<80;k++)
            {
                long n=attack+j*80+k;
                float x=ring[(int)n&Mask];e+=x*x;
                if(j<14&&MathF.Abs(x)>groupPeak){groupAt=n;groupPeak=MathF.Abs(x);}
            }
            bands[j]=e;
            if(j<14){sum+=e;sumSq+=e*e;max=MathF.Max(e,max);}
            if(j>=16)post+=e;
        }
        for(int j=0;j<14;j++)if(bands[j]>.14f*max)bandCount++;
        bool spread=bandCount>=4 && sum*sum>3.0f*sumSq && before<.08f*sum &&
            post<.18f*max && post<.059f*sum && groupPeak>burstNoise*16;
        if(spread){burstPeak=groupPeak;peakAt=groupAt;}
        float early=0,late=0,pre=0,energy=0,lead=0;
        int pos=(int)peakAt;
        for(int i=-800;i< -100;i++)
        {
            float sample=ring[(pos+i)&Mask];
            lead+=sample*sample;
        }
        int until=(int)Math.Min(752,clock-peakAt);
        for(int i=-80;i<until;i++)
        {
            var x=ring[(pos+i)&Mask];float e=x*x;
            if(i<432){re[i+80]=x;im[i+80]=0;energy+=e;}
            if(i< -35)pre+=e;
            if(i<160)early+=e;
            if(i>=352)late+=e;
        }
        if(early<1e-8f)return;
        Fft();
        double total=0,weighted=0,high=0,broad=0,logSum=0;
        for(int i=2;i<=245;i++)
        {
            double e=re[i]*re[i]+im[i]*im[i]+1e-12;
            total+=e;weighted+=i*e;
            if(i>=64) high+=e;
            if(i>=8){logSum+=Math.Log(e);broad+=e;}
        }
        var centroid=(float)(weighted*Rate/N/total);
        var flat=(float)(Math.Exp(logSum/238)*238/broad);
        var treble=(float)(high/total);
        var crest=burstPeak/MathF.Sqrt(energy/N);
        var tail=late*.6f/early;
        var snr=20*MathF.Log10(burstPeak/Math.Max(.0001f,burstNoise));
        var imp=new Impulse(peakAt,burstPeak,centroid,treble,crest,tail,flat,snr);
        float s=tuning.Sensitivity/100f;
        bool compatible=centroid>700-350*s && (centroid<4190+1000*s ||
            centroid<5750 && flat>.31f && tail<.07f) &&
            treble>.010f-.009f*s && flat>.017f-.016f*s && crest>4.68f-1.85f*s && crest<18f &&
            tail<.052f+.134f*s && pre/early<.40f && lead/early<.18f+.20f*s &&
            burstPeak>preLevel*(9-5*s);
        // En una sala, las reflexiones alargan la cola. Una caída distribuida
        // y progresiva se distingue de un nuevo golpe, una vocal o una tecla.
        float direct=bands[0]+bands[1]+bands[2]+bands[3]+bands[4];
        float r1=bands[5]+bands[6]+bands[7]+bands[8];
        float r2=bands[9]+bands[10]+bands[11]+bands[12];
        float r3=bands[13]+bands[14]+bands[15]+bands[16];
        float r4=bands[17]+bands[18]+bands[19];
        bool room=before<.04f*direct && direct>0 && r1>.018f*direct && r1<.82f*direct &&
            r2>.075f*r1 && r2<.85f*r1 && r2<.21f*direct && r3<.96f*r2 &&
            r3<.09f*direct && r4<.91f*r3+.002f*direct && r4<.045f*direct &&
            centroid is >600 and <5100 && treble>.01f && flat>.013f &&
            crest is >2.45f and <13 && burstPeak>burstNoise*(18-7*s);
        spread=spread && centroid is >1000 and <4300 && treble>.10f && flat>.20f && crest>3.1f && crest<13f;
        compatible|=spread||room;
        if(treble>.87f && flat<.046f)compatible=false; // tono metálico concentrado en agudos
        // La ventana de análisis se prolongó hasta 100 ms. Hay que conservar el
        // veto del impacto de retorno que antes se aplicaba desde los 62,5 ms.
        if(compatible && !spread)
        {
            for(long n=attack+1000;n<clock;n++)
                if(MathF.Abs(ring[(int)n&Mask])>burstPeak*.35f)
                {
                    compatible=false;first=null;break;
                }
        }
        if(tuning.CenterHz>0 && (centroid>tuning.CenterHz*2.25f || centroid<tuning.CenterHz*.38f))compatible=false;
        bool quietBefore=peakAt-lastActivity>=Rate*.36;
        // Al abrir el dispositivo el ruido de fondo aún puede superar el umbral.
        // Solo se omite la señal estacionaria, no un impacto previo de menor nivel.
        if(!(flat>.32f && crest<5 && tail>.85f))lastActivity=peakAt;
        if(notifyAt>0 && first is { } pending && burstPeak>pending.Peak*.27f)
        {
            // Un tercer impulso cercano cancela la pareja ya pendiente.
            notifyAt=0;first=null;blockUntil=clock+Rate;Detected?.Invoke(new(imp,3,false));return;
        }
        if(!compatible)
        {
            if(first is { } prev && burstPeak>prev.Peak*.38f)first=null;
            Detected?.Invoke(new(imp,0,false));return;
        }
        AcceptedBursts++;
        // El calibrador recibe cada impulso por separado. Sus ejemplos de un segundo
        // de separación no deben armar una pareja ni activar el bloqueo de tres segundos.
        if(CalibrationOnly)
        {
            Detected?.Invoke(new(imp,1,true));
            return;
        }
        recentImpulses[recentIndex++&7]=imp;
        checkTailUntil=peakAt+16*116;
        expectedDecay=burstPeak*(spread?.48f:.35f);
        if(first is { } a)
        {
            double diff=(peakAt-a.Sample)/16.0;
            if(diff<tuning.MinMs-1){ first=null; Detected?.Invoke(new(imp,0,false));return; }
            float ratio=burstPeak/a.Peak, color=centroid/a.CenterHz;
            bool sameRoom=room&&firstRoom;
            if(diff<=tuning.MaxMs+1 && (spread==firstSpread||sameRoom) && ratio is >.34f and <2.94f && color is >.30f and <3.33f &&
                Math.Abs(a.Treble-treble)<.79f && Math.Abs(a.Crest-crest)<9 &&
                (sameRoom || (Math.Min(a.Tail,tail)<.025f+.098f*s && Math.Max(a.Crest,crest)>5.45f-1.40f*s) ||
                 (spread&&firstSpread&&color is >.5f and <2.0f)) && !Mechanical(a,imp))
            {
                notifyAt=peakAt+16*330;
                Detected?.Invoke(new(imp,2,true));return;
            }
        }
        first=quietBefore ? imp : null;firstSpread=spread;firstRoom=room;
        if(first!=null)Detail(imp,firstDetail);
        Detected?.Invoke(new(imp,1,true));
    }
    void Detail(Impulse pulse,Span<float> dst)
    {
        int pos=(int)pulse.Sample-80;
        float rms=0;
        for(int i=0;i<dst.Length;i++,pos++)
        {
            float x=ring[pos&Mask]-2*ring[(pos-1)&Mask]+ring[(pos-2)&Mask];
            dst[i]=x;rms+=x*x;
        }
        float gain=1f/MathF.Sqrt(Math.Max(1e-12f,rms));
        for(int i=0;i<dst.Length;i++)dst[i]*=gain;
    }
    bool Mechanical(Impulse a,Impulse b)
    {
        // Un interruptor repite la forma fina del ataque. Se compara un fragmento
        // de 20 ms blanqueado, únicamente para dos impulsos de timbre muy similar.
        if(Math.Abs(a.Treble-b.Treble)>.10f || Math.Abs(a.CenterHz/b.CenterHz-1)>.19f)return false;
        int similar=0,stable=0;
        foreach(var pulse in recentImpulses)
            if(pulse.Peak>0 && b.Sample-pulse.Sample<Rate*2.5 &&
                Math.Abs(pulse.CenterHz/b.CenterHz-1)<.20f && Math.Abs(pulse.Treble-b.Treble)<.11f)
            {
                similar++;
                if(Math.Abs(pulse.Crest/b.Crest-1)<.12f && pulse.Tail<.03f && pulse.Flatness<.16f)stable++;
            }
        // Los clics de un mismo mecanismo conservan cresta y espectro en sucesivos ataques.
        if(stable>=4)return true;
        bool repetitive=similar>=4;
        if(!repetitive && Math.Min(a.Flatness,b.Flatness)<.20f)return false;
        Span<float> second=stackalloc float[320];
        Detail(b,second);
        for(int lag=-22;lag<=22;lag++)
        {
            float corr=0;
            for(int i=Math.Max(0,-lag);i<Math.Min(320,320-lag);i++)corr+=firstDetail[i]*second[i+lag];
            if(Math.Abs(corr)>(repetitive?.46f:.73f))return true;
        }
        return false;
    }
    void Fft()
    {
        for(int i=1,j=0;i<N;i++)
        {
            int bit=N>>1;
            for(;(j&bit)!=0;bit>>=1)j^=bit;
            j^=bit;
            if(i<j)(re[i],re[j])=(re[j],re[i]);
        }
        for(int len=2;len<=N;len<<=1)
        {
            int half=len>>1,step=N/len;
            for(int i=0;i<N;i+=len)
                for(int j=0;j<half;j++)
                {
                    int a=i+j,b=a+half,k=j*step;
                    float x=re[b]*Cos[k]-im[b]*Sin[k],y=re[b]*Sin[k]+im[b]*Cos[k];
                    re[b]=re[a]-x;im[b]=im[a]-y;re[a]+=x;im[a]+=y;
                }
        }
    }
}
