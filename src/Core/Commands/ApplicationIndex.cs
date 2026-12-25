using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Jarvis.Commands;

public enum LaunchKind { Exe,Packaged,Settings,Explorer }
public sealed record ProgramTarget(string Name,string Location,LaunchKind Kind,string ProcessName)
{
    public override string ToString()=>Name;
}
public sealed record LaunchResult(bool Verified,string Message);

public sealed class ApplicationIndex
{
    static readonly Dictionary<string,string[]> Known=new(StringComparer.OrdinalIgnoreCase)
    {
        ["Code"]=["Visual Studio Code","vs code","vscode","code","visual estudio code","visual studio cod","visual estudio código","visual studio coat","visual studio"],
        ["netbeans64"]=["NetBeans","net beans","apache netbeans","netbins","netbeans ide"],
        ["chrome"]=["Google Chrome","chrome","google crom","cróm","crome","google crome","google"],
        ["msedge"]=["Microsoft Edge","edge","edch","microsoft edch"],
        ["winword"]=["Word","microsoft word","uord","guord","world"],
        ["excel"]=["Excel","microsoft excel","exel","excel de microsoft"],
        ["powerpnt"]=["PowerPoint","power point","microsoft powerpoint","presentaciones"],
        ["ssms"]=["SQL Server Management Studio","sql server","ssms","management studio","secuél server"],
        ["mysqlworkbench"]=["MySQL Workbench","mysql","my sql","workbench","mi sql workbench"],
        ["calculatorapp"]=["Calculadora","calc","calculadoras","calculator","la calculadora","calculador"],
        ["notepad"]=["Bloc de notas","block de notas","blog de notas","bloc","notepad"],
        ["explorer"]=["Explorador de archivos","explorador","explorer","archivos","explorador de windows"],
        ["SystemSettings"]=["Configuración de Windows","configuracion","ajustes de windows"],
        ["WindowsTerminal"]=["Terminal","windows terminal","terminal de windows"]
    };
    static readonly HashSet<string> Disallowed=new(["cmd","powershell","pwsh","wscript","cscript","mshta","rundll32","regedit","reg","msiexec","shutdown","taskkill","format","diskpart","regsvr32","installutil","schtasks","control","conhost","jarvis","jarvis.engine"],StringComparer.OrdinalIgnoreCase);
    static bool SafeExe(string path)
    {
        string stem=Path.GetFileNameWithoutExtension(path);
        return Path.IsPathFullyQualified(path) && path.Length>3 && path[1]==':' && !path[2..].Contains(':') &&
               path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && !Disallowed.Contains(stem) &&
               !Regex.IsMatch(stem,@"(?i)uninst|unins\d|desinstal|setup|installer|updater|uninstall|^update$|unwise") && File.Exists(path);
    }
    readonly object sync=new();
    Task<IReadOnlyList<ProgramTarget>>? scan;
    public Task<IReadOnlyList<ProgramTarget>> List(bool refresh=false)
    {
        lock(sync)
        {
            if(refresh||scan==null||scan.IsFaulted)scan=Task.Run(Enumerate);
            return scan;
        }
    }
    public static string Id(string query)
    {
        var norm=Spanish.Key(query);
        foreach(var item in Known)
            if(item.Value.Any(v=>Spanish.Key(v)==norm))return item.Key;
        return norm;
    }
    static void Release(object? o){if(o!=null && Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
    static IReadOnlyList<ProgramTarget> Enumerate()
    {
        var apps=new Dictionary<string,ProgramTarget>(StringComparer.OrdinalIgnoreCase);
        void Add(string name,string path,LaunchKind kind=LaunchKind.Exe,string? proc=null)
        {
            if(string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(path)||name.Length>110)return;
            if(kind==LaunchKind.Exe)
            {
                path=Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                if(!SafeExe(path))return;
            }
            string stem=proc??Path.GetFileNameWithoutExtension(path);
            if(stem.Equals("netbeans",StringComparison.OrdinalIgnoreCase))stem="netbeans64";
            if(Known.TryGetValue(stem,out var aliases)) name=aliases[0];
            if(name.Contains("desinstal",StringComparison.OrdinalIgnoreCase)||name.Contains("uninstall",StringComparison.OrdinalIgnoreCase))return;
            apps.TryAdd(path,new(name,path,kind,stem));
        }
        string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string program=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string x86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Add("Configuración","ms-settings:",LaunchKind.Settings,"SystemSettings");
        Add("Explorador",Path.Combine(windows,"explorer.exe"),LaunchKind.Explorer,"explorer");
        foreach(var dir in new[]{program,x86,local,Path.Combine(local,"Programs")})
        foreach(var relative in new[]{@"Microsoft VS Code\Code.exe",@"Google\Chrome\Application\chrome.exe",@"Microsoft\Edge\Application\msedge.exe",
            @"Microsoft Office\root\Office16\WINWORD.EXE",@"Microsoft Office\root\Office16\EXCEL.EXE",@"Microsoft Office\root\Office16\POWERPNT.EXE",
            @"MySQL\MySQL Workbench 8.0\MySQLWorkbench.exe"})
            Add(Path.GetFileNameWithoutExtension(relative),Path.Combine(dir,relative));
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            try
            {
                using var reg=RegistryKey.OpenBaseKey(hive,view);
                using var keys=reg.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
                if(keys==null)continue;
                foreach(string name in keys.GetSubKeyNames())
                {
                    using var key=keys.OpenSubKey(name);
                    if(key?.GetValue(null) is string target)Add(Path.GetFileNameWithoutExtension(name),target);
                }
            }
            catch(Exception e)when(e is UnauthorizedAccessException or IOException or System.Security.SecurityException){}
        }
        // Las asociaciones documentadas aportan ejecutables reales sin abrir documentos.
        foreach(string ext in new[]{".docx",".xlsx",".pptx",".pdf",".txt",".html",".png",".mp3",".mp4"})
        {
            uint size=1024;var buffer=new System.Text.StringBuilder((int)size);
            if(AssocQueryString(0,2,ext,"open",buffer,ref size)==0)
                Add(Path.GetFileNameWithoutExtension(buffer.ToString()),buffer.ToString());
        }
        object? shell=null;
        try
        {
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            foreach(var loc in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms})
            {
                string dir=Environment.GetFolderPath(loc);
                if(!Directory.Exists(dir))continue;
                var opt=new EnumerationOptions {RecurseSubdirectories=true,MaxRecursionDepth=5,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden};
                foreach(var file in Directory.EnumerateFiles(dir,"*.lnk",opt).Take(900))
                {
                    object? link=null;
                    try
                    {
                        link=((dynamic)shell!).CreateShortcut(file);
                        string path=((dynamic)link).TargetPath;
                        if(!string.IsNullOrWhiteSpace(path) && !path.StartsWith(@"\\") && !path.Equals(Path.Combine(windows,"explorer.exe"),StringComparison.OrdinalIgnoreCase))
                            Add(Path.GetFileNameWithoutExtension(file),path);
                    }
                    catch(Exception e)when(e is COMException or ArgumentException or IOException){}
                    finally{Release(link);}
                }
            }
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or COMException){}
        finally{Release(shell);}
        object? collection=null,folder=null,browser=null;
        try
        {
            browser=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            folder=((dynamic)browser!).NameSpace("shell:AppsFolder");
            collection=((dynamic)folder!).Items();
            int count=((dynamic)collection).Count;
            for(int i=0;i<Math.Min(900,count);i++)
            {
                object? item=null;
                try
                {
                    item=((dynamic)collection).Item(i);
                    string path=((dynamic)item).Path;
                    if(string.IsNullOrWhiteSpace(path)||!Regex.IsMatch(path,@"^[a-zA-Z0-9_.-]{3,120}![a-zA-Z0-9._-]{1,80}$"))continue;
                    string label=((dynamic)item).Name;
                    string id=path.Split('_')[0].Split('.').Last();
                    if(id.Equals("immersivecontrolpanel",StringComparison.OrdinalIgnoreCase))continue;
                    id=id.ToLowerInvariant() switch{"windowscalculator"=>"CalculatorApp","windowsnotepad"=>"notepad",_=>id};
                    Add(label,path,LaunchKind.Packaged,id);
                }
                catch(COMException){}
                finally{Release(item);}
            }
        }
        catch(Exception e)when(e is COMException or ArgumentException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
        finally{Release(collection);Release(folder);Release(browser);}
        Add("Bloc de notas",Path.Combine(Environment.SystemDirectory,"notepad.exe"),proc:"notepad");
        Add("Calculadora",Path.Combine(Environment.SystemDirectory,"calc.exe"),proc:"CalculatorApp");
        return apps.Values.GroupBy(x=>Spanish.Key(x.Name)).Select(g=>g.OrderByDescending(x=>x.Kind==LaunchKind.Packaged).First()).OrderBy(a=>a.Name).ToList();
    }
    public async Task<List<ProgramTarget>> Match(string query,Preferences prefs,CancellationToken ct)
    {
        var apps=await List().WaitAsync(ct).ConfigureAwait(false);
        string key=Spanish.Key(query);
        var alias=prefs.AppAliases.FirstOrDefault(a=>Spanish.Key(a.Alias)==key);
        if(alias!=null)query=alias.Target;
        if(key=="navegador" && alias==null)
        {
            uint size=1024; var b=new System.Text.StringBuilder(1024);
            if(AssocQueryString(0,2,"https","open",b,ref size)==0)query=Path.GetFileNameWithoutExtension(b.ToString());
            else query="Microsoft Edge";
        }
        string id=Id(query);
        var exact=apps.Where(a=>a.ProcessName.Equals(id,StringComparison.OrdinalIgnoreCase) ||
            Spanish.Key(a.Name)==Spanish.Key(query) || Spanish.Key(a.ProcessName)==Spanish.Key(query)).ToList();
        if(exact.Count>0)return exact;
        if(id.Length<3 || key.Length>90 || query.Contains('\\') || query.Contains('/') || query.Contains(':'))return [];
        return apps.Where(a=>(" "+Spanish.Key(a.Name)+" ").Contains(" "+Spanish.Key(query)+" ")).Take(10).ToList();
    }
    [DllImport("shlwapi.dll",CharSet=CharSet.Unicode)]
    static extern uint AssocQueryString(uint flags,uint str,string assoc,string? extra,System.Text.StringBuilder result,ref uint length);
    [ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivation
    {
        [PreserveSig]int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]string? args,uint options,out uint processId);
    }
    public async Task<LaunchResult> Launch(ProgramTarget app,Preferences p,CancellationToken ct)
    {
        if(!(await List().WaitAsync(ct)).Contains(app))throw new UnauthorizedAccessException("La aplicación no está en el catálogo.");
        if(!p.Permissions.Contains(Permission.Applications) || p.OnlySelectedApps&&!p.AllowedApps.Contains(app.Name,StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Autoriza "+app.Name+" en Ajustes · Aplicaciones.");
        ct.ThrowIfCancellationRequested();
        int pid=0;
        if(app.Kind==LaunchKind.Packaged)
        {
            var manager=(IActivation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"))!)!;
            try{Marshal.ThrowExceptionForHR(manager.ActivateApplication(app.Location,null,0,out uint id));pid=(int)id;}
            finally{Release(manager);}
        }
        else
        {
            if(app.Kind==LaunchKind.Exe&&!SafeExe(app.Location))throw new FileNotFoundException("La aplicación ya no está disponible.");
            using var child=Process.Start(new ProcessStartInfo(app.Location){UseShellExecute=app.Kind==LaunchKind.Settings,
                WorkingDirectory=app.Kind==LaunchKind.Settings?"":Path.GetDirectoryName(app.Location)!});
            if(child!=null)pid=child.Id;
        }
        for(int i=0;i<12;i++)
        {
            await Task.Delay(i==0?110:125,ct).ConfigureAwait(false);
            if(pid>0 && app.Kind is LaunchKind.Exe or LaunchKind.Packaged)
            {
                try
                {
                    using var process=Process.GetProcessById(pid);
                    if(!process.HasExited)return new(true,$"{app.Name} está en ejecución.");
                }
                catch(ArgumentException){}
            }
            if(WindowControl.Visible().Any(w=>w.Process.Equals(app.ProcessName,StringComparison.OrdinalIgnoreCase)||
                w.ProcessId==pid || app.Kind==LaunchKind.Explorer&&w.Process=="explorer"))
                return new(true,$"{app.Name} está en ejecución.");
        }
        return new(false,$"Pedí abrir {app.Name}, pero Windows no confirmó el inicio.");
    }
}
