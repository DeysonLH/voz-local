using System.Runtime.InteropServices;
using System.Text.Json;
using Jarvis.Audio;

namespace Jarvis;
public enum Permission { Applications, Windows, Media, Internet, Session, ReadFiles, WriteFiles, Removal, Power, Memory }
public sealed record Location(string Alias,string Path);
public sealed record AppAlias(string Alias,string Target);
public sealed record Routine(string Name,string[] Actions);
public sealed class Preferences
{
    public bool Configured{get;set;}
    public string Name{get;set;}="Deyson";
    public Profile Performance{get;set;}=Profile.Equilibrado;
    public Voice Voice{get;set;}=Voice.Profesional;
    public float Speed{get;set;}=1;
    public int Volume{get;set;}=76;
    public bool Spoken{get;set;}=true;
    public bool Microphone{get;set;}
    public bool Claps{get;set;}=true;
    public bool HeadphoneInterrupt{get;set;}
    public ClapTuning Tuning{get;set;}=new();
    public string Input{get;set;}="";
    public string Output{get;set;}="";
    public string Hotkey{get;set;}="Ctrl+Alt+J";
    public int SilenceMs{get;set;}=700;
    public int WaitSeconds{get;set;}=9;
    public bool AutoStart{get;set;}
    public bool Topmost{get;set;}
    public bool Compact{get;set;}
    public bool MotionOff{get;set;}
    public int HistoryDays{get;set;}=14;
    public int UnloadSeconds{get;set;}=60;
    public int BudgetMb{get;set;}=2200;
    public bool OnlySelectedApps{get;set;}
    public List<string> AllowedApps{get;set;}=[];
    public List<AppAlias> AppAliases{get;set;}=[];
    public List<Location> Roots{get;set;}=[];
    public List<Routine> Routines{get;set;}=[];
    public HashSet<Permission> Permissions{get;set;}=
        [Permission.Applications,Permission.Windows,Permission.Media,Permission.Internet,Permission.Session,
         Permission.ReadFiles,Permission.WriteFiles,Permission.Memory];
    public Preferences Copy()=>JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(this,Wire.Json),Wire.Json)!;
    public void Validate()
    {
        Name=string.IsNullOrWhiteSpace(Name)?"Deyson":new string(Name.Trim().Where(c=>char.IsLetter(c) || c is ' ' or '-').Take(32).ToArray());
        if(Name.Length==0)Name="Deyson";
        if(!Enum.IsDefined(Voice))Voice=Voice.Profesional;
        if(!Enum.IsDefined(Performance))Performance=Profile.Equilibrado;
        Speed=Math.Clamp(Speed,.76f,1.3f);Volume=Math.Clamp(Volume,0,100);
        HistoryDays=Math.Clamp(HistoryDays,0,365);UnloadSeconds=Math.Clamp(UnloadSeconds,5,600);
        BudgetMb=Math.Clamp(BudgetMb,750,3500);SilenceMs=Math.Clamp(SilenceMs,300,2000);
        WaitSeconds=Math.Clamp(WaitSeconds,3,45);Tuning=(Tuning??new()).Safe();
        Input??="";Output??="";Hotkey??="Ctrl+Alt+J";
        AllowedApps??=[];AppAliases??=[];Roots??=[];Routines??=[];Permissions??=[];
        if(AppAliases.Any(a=>a==null||a.Alias==null||a.Target==null) ||
            Roots.Any(a=>a==null||a.Alias==null||a.Path==null) ||
            Routines.Any(r=>r==null||r.Name==null||r.Actions==null||r.Actions.Any(a=>a==null)))throw new InvalidDataException();
    }
}
public sealed record Hardware(ulong TotalMb,ulong AvailableMb,int Threads)
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length,Load;
        public ulong Total,Available,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,Extended;
    }
    [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemoryStatus data);
    public static Hardware Read()
    {
        var m=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
        GlobalMemoryStatusEx(ref m);
        return new(m.Total>>20,m.Available>>20,Environment.ProcessorCount);
    }
    public Profile Recommended=>TotalMb<6000 || Threads<3?Profile.Lite:TotalMb>=14000 && Threads>=8?Profile.Calidad:Profile.Equilibrado;
    public static int Parallelism(Profile p,Role role)=>Math.Clamp(Environment.ProcessorCount-1,1,
        p==Profile.Lite?2:role==Role.Tts && p!=Profile.Calidad?2:p==Profile.Calidad?5:3);
    public static string Size(double bytes)=>bytes>=1073741824?$"{bytes/1073741824:0.0} GiB":$"{bytes/1048576:0} MiB";
}

public sealed class LocalPaths
{
    public string Application{get;}
    public string Data{get;}
    public string Models=>Path.Combine(Application,"Models");
    public string Extra=>Path.Combine(Data,"Models");
    public string EngineFolder=>Directory.Exists(Path.Combine(Application,"Engine"))?Path.Combine(Application,"Engine"):Application;
    public string Engine=>Path.Combine(EngineFolder,"Jarvis.Engine.exe");
    public string Bank=>Path.Combine(Application,"Voices");
    public string Database=>Path.Combine(Data,"jarvis.sqlite");
    public LocalPaths(string? folder=null,string? data=null)
    {
        Application=Path.GetFullPath(folder??AppContext.BaseDirectory);
        Data=Path.GetFullPath(data??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisDesktop"));
        Directory.CreateDirectory(Data);
    }
}
