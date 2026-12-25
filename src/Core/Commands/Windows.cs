using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Net.NetworkInformation;
using Jarvis.Audio;

namespace Jarvis.Commands;

public sealed record WindowInfo(nint Handle,int ProcessId,string Process,string Caption)
{
    public override string ToString()=>Caption;
}
public static class WindowControl
{
    delegate bool EnumCallback(nint hwnd,nint state);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumCallback callback,nint data);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")]static extern bool IsIconic(nint h);
    [DllImport("user32.dll")]static extern bool IsZoomed(nint h);
    [DllImport("user32.dll")]static extern bool IsWindow(nint h);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(nint h,int cmd);
    [DllImport("user32.dll")]public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern nint GetShellWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindowEx(nint parent,nint after,string className,string? name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(nint h,StringBuilder text,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(nint h,StringBuilder text,int n);
    [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(nint h,uint msg,nint wParam,nint lParam);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(nint hwnd,int attribute,out int value,int cb);
    public static List<WindowInfo> Visible()
    {
        var windows=new List<WindowInfo>();
        var text=new StringBuilder(350);
        EnumWindows((h,_)=>
        {
            if(!IsWindowVisible(h)||h==GetShellWindow())return true;
            GetWindowThreadProcessId(h,out int pid);
            if(pid==Environment.ProcessId||pid<=4)return true;
            if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0 && cloaked!=0)return true;
            if(GetClassName(h,text,text.Capacity)>0 && text.ToString() is "Progman" or "Shell_TrayWnd" or "WorkerW" or "Windows.UI.Core.CoreWindow")return true;
            if(GetWindowText(h,text,text.Capacity)==0||string.IsNullOrWhiteSpace(text.ToString()))return true;
            try
            {
                using var p=Process.GetProcessById(pid);
                if(p.ProcessName is "ShellExperienceHost" or "StartMenuExperienceHost" or "SearchHost" or "TextInputHost")return true;
                string processName=p.ProcessName;
                if(processName=="ApplicationFrameHost")
                {
                    var child=FindWindowEx(h,0,"Windows.UI.Core.CoreWindow",null);
                    if(child!=0 && GetWindowThreadProcessId(child,out var owner)!=0 && owner!=pid)
                    {
                        using var hosted=Process.GetProcessById(owner);
                        processName=hosted.ProcessName;
                    }
                }
                windows.Add(new(h,pid,processName,text.ToString()));
            }
            catch(Exception e)when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){}
            return windows.Count<96;
        },0);
        return windows;
    }
    public static List<WindowInfo> Match(Intent i,Preferences p,nint former)
    {
        var list=Visible();
        if(i.Value.Length==0 || i.Tool==Tool.Previous)
        {
            if(i.Tool==Tool.Previous)
            {
                var foreground=GetForegroundWindow();
                return list.Where(w=>w.Handle!=foreground).Take(1).ToList();
            }
            var exact=list.FirstOrDefault(w=>w.Handle==former);
            return exact!=null?[exact]:list.Take(1).ToList();
        }
        string query=p.AppAliases.FirstOrDefault(x=>Spanish.Key(x.Alias)==Spanish.Key(i.Value))?.Target??i.Value;
        string id=ApplicationIndex.Id(query);
        var proc=list.Where(w=>w.Process.Equals(id,StringComparison.OrdinalIgnoreCase)).ToList();
        if(proc.Count>0)return proc;
        return list.Where(w=>Spanish.Key(w.Caption).Contains(Spanish.Key(query),StringComparison.Ordinal)).ToList();
    }
    public static async Task<string> Apply(Tool action,WindowInfo item,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var h=item.Handle;
        if(GetWindowThreadProcessId(h,out int pid)==0||pid!=item.ProcessId || pid==Environment.ProcessId)
            return "Esa ventana ya no está disponible.";
        switch(action)
        {
            case Tool.Close:
                if(!PostMessage(h,0x0010,0,0))return "Windows bloqueó la solicitud de cierre.";
                await Task.Delay(260,ct);
                return !IsWindow(h)?"Ventana cerrada.":"Solicité el cierre. Revisa si hay cambios pendientes de guardar.";
            case Tool.Minimize:ShowWindowAsync(h,6);break;
            case Tool.Maximize:ShowWindowAsync(h,3);break;
            case Tool.Restore:ShowWindowAsync(h,9);break;
            case Tool.Previous:case Tool.Focus:
                if(IsIconic(h))ShowWindowAsync(h,9);
                SetForegroundWindow(h);break;
            default:throw new ArgumentException("Acción de ventana desconocida.");
        }
        await Task.Delay(180,ct);
        bool valid=action switch{Tool.Minimize=>IsIconic(h),Tool.Maximize=>IsZoomed(h),Tool.Restore=>!IsIconic(h)&&!IsZoomed(h),_=>GetForegroundWindow()==h};
        return valid?"Listo.":"Windows no confirmó el cambio de ventana.";
    }
    public static bool Media(Tool action)
    {
        int code=action switch {Tool.PlayPause=>14,Tool.Next=>11,Tool.Back=>12,_=>throw new ArgumentOutOfRangeException(nameof(action))};
        var shell=GetShellWindow();
        return shell!=0 && PostMessage(shell,0x0319,shell,(nint)(code<<16));
    }
}

public static class SystemTools
{
    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus { public byte AC,Flags,Percent,Saver;public uint Remaining,Full;}
    [DllImport("kernel32.dll")]static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("user32.dll")]static extern bool LockWorkStation();
    public static string Describe(Tool tool)
    {
        var hw=Hardware.Read();
        switch(tool)
        {
            case Tool.Memory:
                return $"Quedan {hw.AvailableMb/1024d:0.0} GiB de {hw.TotalMb/1024d:0.0} GiB de memoria."+
                    (hw.AvailableMb<750?" Conviene cerrar alguna aplicación.":"");
            case Tool.Battery:
                if(!GetSystemPowerStatus(out var s)||s.Percent>100 || (s.Flags&128)!=0)return "Windows no reporta una batería disponible.";
                return $"Batería al {s.Percent} %. "+(s.AC==1?"El equipo está conectado.":s.AC==0?"Está funcionando con batería.":"");
            case Tool.Disk:
                return string.Join(Environment.NewLine,DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)
                    .Select(d=>$"Unidad {d.Name[0]} · {Hardware.Size(d.AvailableFreeSpace)} libres de {Hardware.Size(d.TotalSize)}."));
            case Tool.Machine:
                using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    return $"Windows {(Environment.OSVersion.Version.Build>=22000?"11":"10")} x64, compilación {Environment.OSVersion.Version.Build}. {key?.GetValue("ProcessorNameString")?.ToString()?.Trim()}, {hw.Threads} hilos y {hw.TotalMb/1024d:0.0} GiB de RAM utilizables.";
            case Tool.Windows:
                var windows=WindowControl.Visible();
                return windows.Count==0?"No encuentro otras ventanas.":$"{windows.Count} ventanas abiertas.\n"+string.Join("\n",windows.Take(16).Select(w=>w.Caption));
            case Tool.Processes:
                var list=Process.GetProcesses();
                var names=new List<(string name,long bytes)>();
                foreach(var process in list)
                    using(process)try{names.Add((process.ProcessName,process.WorkingSet64));}catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
                return $"Hay {list.Length} procesos. Los de mayor consumo son\n"+string.Join("\n",names.OrderByDescending(t=>t.bytes).Take(12).Select(t=>$"{t.name} · {Hardware.Size(t.bytes)}"));
            default:throw new ArgumentException("Consulta no válida.");
        }
    }
    public static string Volume(Intent i)
    {
        using var device=SoundDevices.Resolve(false,"");
        var audio=device.AudioEndpointVolume;
        switch(i.Tool)
        {
            case Tool.Mute:audio.Mute=true;break;
            case Tool.Unmute:audio.Mute=false;break;
            case Tool.Volume or Tool.RelativeVolume:
                if(i.Amount is <-100 or >100 || i.Tool==Tool.Volume && i.Amount<0)throw new ArgumentException("Volumen inválido.");
                float volume=(i.Tool==Tool.Volume?0:audio.MasterVolumeLevelScalar)+i.Amount/100f;
                audio.MasterVolumeLevelScalar=Math.Clamp(volume,0,1);break;
            default:throw new ArgumentException("Acción de volumen inválida.");
        }
        int actual=(int)Math.Round(100*audio.MasterVolumeLevelScalar);
        return audio.Mute?$"El equipo está en silencio. Volumen al {actual} %.":$"Volumen al {actual} %.";
    }
    public static bool IsOnline()
    {
        if(!NetworkInterface.GetIsNetworkAvailable())return false;
        object? manager=null;
        try
        {
            manager=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"))!);
            return manager!=null && (bool)((dynamic)manager).IsConnectedToInternet;
        }
        catch(Exception e)when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){return false;}
        finally{if(manager!=null&&Marshal.IsComObject(manager))Marshal.ReleaseComObject(manager);}
    }
    public static Uri WebAddress(Intent i)
    {
        if(i.Tool is not (Tool.Web or Tool.SearchWeb) || string.IsNullOrWhiteSpace(i.Value)||i.Value.Length>1500 ||
            LocalMemory.Sensitive(i.Value)||i.Value.Any(char.IsControl) || i.Value.Contains('\\'))throw new UnauthorizedAccessException("El enlace no está permitido.");
        string value=i.Tool==Tool.SearchWeb?"https://www.google.com/search?q="+Uri.EscapeDataString(i.Value):
            i.Value.Contains("://")?i.Value:"https://"+i.Value;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var url) || url.Scheme is not ("http" or "https") || url.HostNameType!=UriHostNameType.Dns ||
            !url.Host.Contains('.') || url.UserInfo!=""||url.IsLoopback || !url.IsDefaultPort || url.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Solo puedo abrir direcciones web públicas HTTP o HTTPS.");
        return url;
    }
    public static string Web(Intent i)
    {
        var url=WebAddress(i);
        if(!IsOnline())return "Windows indica que no hay conexión a Internet.";
        using var proc=Process.Start(new ProcessStartInfo(url.AbsoluteUri){UseShellExecute=true,Verb="open"});
        return $"Envié la página de {url.Host} al navegador.";
    }
    internal static async Task<string> Session(Tool t,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(t==Tool.Lock)return LockWorkStation()?"Bloqueo solicitado.":"Windows no permitió bloquear la sesión.";
        if(t is not (Tool.Restart or Tool.Shutdown))throw new UnauthorizedAccessException();
        using var proc=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true,ArgumentList={t==Tool.Restart?"/r":"/s","/t","0"}
        })??throw new InvalidOperationException("No se pudo solicitar la operación.");
        await proc.WaitForExitAsync(token);
        return proc.ExitCode==0?"Windows aceptó la solicitud.":"Windows no aceptó la solicitud.";
    }
}
