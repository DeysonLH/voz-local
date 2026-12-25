using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jarvis.Desktop;

// Cada capa es un dibujo vectorial congelado. El reloj únicamente actualiza transformaciones.
public sealed class Reactor : Grid
{
    sealed class Dial(Drawing drawing) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)=>dc.DrawDrawing(drawing);
    }
    sealed record Layer(Dial Visual,RotateTransform Rotation,ScaleTransform Expansion,double Rpm,double Response);
    readonly List<Layer> rings=[];
    readonly DispatcherTimer timer;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly ScaleTransform zoom=new(1,1,250,250);
    double last,started=-3,energy,radiance=.72;
    Phase phase=Phase.Espera;
    bool reduced,lite,enabled;
    double measurementStart;
    int frames;
    public double MeasuredFps{get;private set;}
#if QA
    internal bool ClockActive=>timer.IsEnabled;
    internal double CoreScale=>rings.Max(r=>r.Expansion.ScaleX);
    internal int Layers=>rings.Count;
#endif
    public Func<float>? Sample{get;set;}
    static SolidColorBrush Ink(string color)
    {
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));b.Freeze();return b;
    }
    static Pen Stroke(string color,double width,bool round=false)
    {
        var p=new Pen(Ink(color),width);
        if(round)p.StartLineCap=p.EndLineCap=PenLineCap.Round;
        p.Freeze();return p;
    }
    static Point Polar(double radius,double deg)=>new(250+radius*Math.Cos(deg*Math.PI/180),250+radius*Math.Sin(deg*Math.PI/180));
    static void Arc(DrawingContext dc,double radius,double start,double length,double width,string color,bool round=false)
    {
        var g=new StreamGeometry();
        using(var path=g.Open())
        {
            path.BeginFigure(Polar(radius,start),false,false);
            path.ArcTo(Polar(radius,start+length),new Size(radius,radius),0,length>180,SweepDirection.Clockwise,true,true);
        }
        g.Freeze();dc.DrawGeometry(null,Stroke(color,width,round),g);
    }
    static void Ring(DrawingContext dc,double radius,double width,string color)=>dc.DrawEllipse(null,Stroke(color,width),new Point(250,250),radius,radius);
    static void Tick(DrawingContext dc,double radius,double length,double angle,Pen pen)=>dc.DrawLine(pen,Polar(radius,angle),Polar(radius+length,angle));
    static void Glow(DrawingContext dc,double r,string c1,string c2,string c3)
    {
        var b=new RadialGradientBrush();
        b.GradientStops.Add(new((Color)ColorConverter.ConvertFromString(c1),0));
        b.GradientStops.Add(new((Color)ColorConverter.ConvertFromString(c2),.52));
        b.GradientStops.Add(new((Color)ColorConverter.ConvertFromString(c3),1));b.Freeze();
        dc.DrawEllipse(b,null,new(250,250),r,r);
    }
    static void Neon(DrawingContext dc,double r,double angle,double length,double width,string color)
    {
        Arc(dc,r,angle,length,width+22,"#0711E6FF",true);
        Arc(dc,r,angle,length,width+13,"#121AE8FF",true);
        Arc(dc,r,angle,length,width+6,"#2224DBF1",true);
        Arc(dc,r,angle,length,width,color);
        Arc(dc,r-.5,angle,length,Math.Max(.65,width*.28),"#A6C2FAFF");
    }
    void Add(double rpm,double response,Action<DrawingContext> render)
    {
        var group=new DrawingGroup();
        using(var dc=group.Open())render(dc);
        group.Freeze();
        var rot=new RotateTransform(0,250,250);
        var expand=new ScaleTransform(1,1,250,250);
        var transforms=new TransformGroup();transforms.Children.Add(rot);transforms.Children.Add(expand);
        var visual=new Dial(group){Width=500,Height=500,RenderTransform=transforms,IsHitTestVisible=false};
        if(rpm!=0)visual.CacheMode=new BitmapCache{RenderAtScale=1.25,SnapsToDevicePixels=false};
        Children.Add(visual);rings.Add(new(visual,rot,expand,rpm,response));
    }

    public Reactor()
    {
        Width=Height=500;RenderTransform=zoom;
        Add(0,.03,dc=>
        {
            Glow(dc,248,"#62306F92","#39154F75","#000E4569");
            Glow(dc,174,"#24187084","#251C838C","#0011304F");
            Ring(dc,224,.8,"#536FCBDF");Ring(dc,201,.8,"#60348BA6");
            Ring(dc,170,.8,"#692A819C");Ring(dc,138,.9,"#65449FB6");
            Ring(dc,118,.6,"#4B66B9CD");Ring(dc,103,.8,"#4051BCC9");
        });
        Add(.56,0,dc=>
        {
            Arc(dc,224,-180,66,1.2,"#9F5A9AB7");Arc(dc,224,87,55,1.35,"#783A95AE");
            Arc(dc,224,-98,33,5,"#8459B2C9");
            Neon(dc,224,-56,24,5.8,"#BB6CD8EA");
            Neon(dc,224,-31,18,5.9,"#865ACBE0");
            Arc(dc,224,-12,17,6.5,"#6B48A6B9");
            Neon(dc,224,6,53,6.5,"#CD60D5E8");
            Neon(dc,224,60,23,6,"#9D4BB9D3");
            Arc(dc,224,83.6,18,5.2,"#7763C6DB");
            Arc(dc,224,212,14,4.5,"#AD65B9CF");
            for(int i=0;i<6;i++) Arc(dc,224,-62+i*1.9,.9,6,"#E5A5FBFF");
            for(int i=0;i<9;i++)Arc(dc,224,69+i*.66,.25,5,"#BAA1F9FF");
        });
        Add(-.85,.01,dc=>
        {
            var p=Stroke("#997BDAE9",1.8);
            for(int i=0;i<180;i++)
            {
                if(i%45<4 || i is >=98 and <=120)continue;
                Tick(dc,211,i%15==0?5:1.5,i*2,p);
            }
            Arc(dc,202,148,67,.95,"#A578B9CF");Arc(dc,202,-111,43,1.2,"#7551ABBE");
            Arc(dc,202,-54,84,1.5,"#A263AFC4");Arc(dc,202,85,37,1.2,"#7A5DA3B5");
            for(int i=0;i<15;i++)Arc(dc,191,18+i*3.9,1.7,6,i%5==0?"#AE93DBED":"#794B9DB4");
            Arc(dc,193,117,26,2,"#786AC6DB");
        });
        Add(1.05,.025,dc=>
        {
            Arc(dc,174,4,211,2.6,"#533F90A7");
            Arc(dc,174,209,111,5,"#455CACBB");
            Arc(dc,173,202,23,3,"#9663CDDD");
            Arc(dc,171,-118,85,2.4,"#A86DB4CA");
            Neon(dc,173,112,23,4.3,"#A55AC3D1");
            Arc(dc,174,88,23,4,"#8255ABBE");
            for(int i=0;i<19;i++)Arc(dc,183,-142+i*2.1,1.55,3.8,"#8279CCE0");
            Arc(dc,186,-80,30,1.3,"#6956C1CF");
            Arc(dc,189,-80,30,.75,"#734599B1");
        });
        Add(-1.18,.02,dc=>
        {
            Ring(dc,155,1.6,"#9168BECE");
            Arc(dc,153,-90,88,1.8,"#9991D6DE");
            Arc(dc,153,120,65,2,"#7754B3CA");
            var p=Stroke("#B386D6EA",1.12);var q=Stroke("#674BB7CA",1);
            for(int i=0;i<312;i++)
            {
                if(i is >=52 and <=119 || i%78==0)continue;
                Tick(dc,156.5,i%13==0?6.8:3.4,i*(360.0/312),i%13==0?p:q);
            }
            Arc(dc,148,-24,70,.8,"#6F6DDBDB");
            Neon(dc,149,63,22,2.7,"#B36FDEEB");
            for(int i=0;i<3;i++)Arc(dc,148,195+i*16.4,15,2.7,"#545BE4EF");
        });
        Add(1.64,.045,dc=>
        {
            for(int i=0;i<19;i++)
            {
                var angle=155+i*3.35;
                Arc(dc,125,angle,2.64,11,i is >2 and <16?"#D369DEEC":"#805FC7D4");
            }
            Arc(dc,134,151,64,1,"#BF57C3D5");
            Arc(dc,115,156,60,.7,"#AA60BCCC");
            Arc(dc,129,225,38,1.8,"#A27BC6D4");
            Arc(dc,128,-88,90,1,"#772E879D");
            for(int j=0;j<2;j++)
            for(int i=0;i<(j==0?15:19);i++)
            {
                var angle=j==0?-89+i*5.7:58+i*4.2;
                var t=new RotateTransform(angle,250,250);t.Freeze();dc.PushTransform(t);
                double size=j==0?8.7:5.6;
                dc.DrawRoundedRectangle(null,Stroke(j==0?"#9C75CCDD":"#AD74D2DF",1.3),new Rect(375-size/2,250-size*.40,size,size*.82),1.7,1.7);
                dc.Pop();
            }
        });
        Add(-2.2,.08,dc=>
        {
            Ring(dc,110,.95,"#BB50A5B8");
            for(int i=0;i<110;i++)
            {
                if(i is <10 or >84 || i%7==0)continue;
                Tick(dc,104,i%5==0?5.5:2.3,i*360d/110,Stroke("#8071DFDD",1.1));
            }
            Arc(dc,109,184,67,2.2,"#B14FD4D4");Arc(dc,110,-67,49,1.8,"#9168CDD5");
        });
        Add(0,.107,dc=>
        {
            Glow(dc,95,"#F009263B","#EA0D2F47","#E80D3548");
            for(int i=0;i<5;i++)Ring(dc,92,4+6*i,"#102FDDD9");
            Ring(dc,92,2.75,"#D860EDE7");Ring(dc,90,1.5,"#D8ADFFFF");
            Ring(dc,96,1.15,"#A14BC7CF");
            Ring(dc,86,.8,"#5336A5AB");
        });
        Add(2.75,.107,dc=>
        {
            foreach(double angle in new[]{-98d,-36,26,88,149,205})
            {
                Neon(dc,92,angle,37,3.1,"#DD72FAF2");
                Arc(dc,98,angle+7,8,1.5,"#AB73FFFF");
                Arc(dc,92,angle+41,3.3,4,"#C8194860");
            }
        });
        Add(0,0,dc=>
        {
            var type=new Typeface(new FontFamily("Bahnschrift"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
            var ink=Ink("#DAFBFF");
            var ft=new FormattedText("Voz Local",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,type,21.5,ink,1.25);
            dc.DrawText(ft,new Point(250-ft.Width/2,250-ft.Height/2));
            var pen=Stroke("#9066BECC",1);
            Tick(dc,61,8,0,pen);Tick(dc,61,8,180,pen);
        });
        timer=new DispatcherTimer(DispatcherPriority.Render,Dispatcher){Interval=TimeSpan.FromMilliseconds(80)};
        timer.Tick+=(_,_)=>Advance();
        IsVisibleChanged+=(_,_)=>UpdateClock();
        Loaded+=(_,_)=>UpdateClock();Unloaded+=(_,_)=>timer.Stop();
        Advance();
    }
    public void Set(Phase value,bool motionOff,bool lowPower,bool visible)
    {
        if(phase!=Phase.Activando&&value==Phase.Activando)started=clock.Elapsed.TotalSeconds;
        phase=value;reduced=motionOff;lite=lowPower;enabled=visible;
        UpdateClock();
    }
    public void SetVisible(bool active){enabled=active;UpdateClock();}
    void UpdateClock()
    {
        bool idle=phase is Phase.Espera or Phase.SinMicrofono or Phase.Error;
        timer.Interval=TimeSpan.FromSeconds(1.0/(reduced?15:idle?lite?6:12:lite?30:45));
        if(enabled && IsVisible && IsLoaded && !(reduced&&idle)){last=clock.Elapsed.TotalSeconds;timer.Start();}
        else{timer.Stop();MeasuredFps=0;}
        Advance();
    }
    void Advance()
    {
        var t=clock.Elapsed.TotalSeconds;
        double dt=Math.Clamp(t-last,0,.2);last=t;
        if(t-measurementStart>2)
        {
            MeasuredFps=frames/Math.Max(.001,t-measurementStart);frames=0;measurementStart=t;
        }
        frames++;
        double since=t-started;
        var speed=phase switch{Phase.Procesando=>3.4,Phase.Ejecutando=>2.2,Phase.Escuchando=>1.4,Phase.Activando=>4,Phase.Hablando=>1.35,Phase.SinMicrofono=>.42,_=>.65};
        double desired=phase switch {Phase.Activando=>1,Phase.Hablando=>.90,Phase.Escuchando=>1,Phase.Procesando=>.94,Phase.Error=>.55,Phase.SinMicrofono=>.62,_=>.79};
        radiance=reduced?desired:radiance+(desired-radiance)*(1-Math.Exp(-dt*9));
        double target=phase is Phase.Hablando or Phase.Escuchando or Phase.Activando?Sample?.Invoke()??0:0;
        energy=target<=0?0:energy+(target-energy)*(target>energy?.83:.47);
        double idlePulse=!reduced&&phase==Phase.Espera?.032*Math.Sin(t*1.16):0;
        double activation=since<.62&&!reduced?.07*Math.Sin(since/.62*Math.PI):0;
        zoom.ScaleX=zoom.ScaleY=1+activation;
        for(int i=0;i<rings.Count;i++)
        {
            var layer=rings[i];
            if(!reduced && layer.Rpm!=0)layer.Rotation.Angle=(layer.Rotation.Angle+layer.Rpm*dt*speed*6)%360;
            var scale=1+layer.Response*energy*(reduced?.27:1);
            layer.Expansion.ScaleX=layer.Expansion.ScaleY=scale;
            layer.Visual.Opacity=i==rings.Count-1?1:Math.Clamp(radiance+energy*.25+idlePulse+(i>6?.06:0),.2,1);
        }
    }
}
