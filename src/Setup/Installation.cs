using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;

namespace Jarvis.Setup
{
    sealed class Installation
    {
        public const string Caption="Voz Local";
        const string KeyName="JARVIS.Desktop";
        public static readonly string Self=Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
        public static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static readonly StringComparison Names=StringComparison.OrdinalIgnoreCase;
        public readonly bool Test;
        public readonly string Registration,Startup,Workspace;
        public string Root{get;private set;}
        public string App=>Path.Combine(Root,"JARVIS.exe");
        public string Remove=>Path.Combine(Root,"Desinstalar.exe");
        public string[] Shortcuts=>new[]{Link(Environment.SpecialFolder.DesktopDirectory,"Escritorio"),Link(Environment.SpecialFolder.Programs,"Programas")};
        public Installation(Guid testId)
        {
            Test=testId!=Guid.Empty;
            Workspace=Test?Path.Combine(Local,"JarvisBuild","qa","install-"+testId.ToString("N")):Local;
            string reg=Test?@"Software\JarvisDesktopQA\"+testId.ToString("N")+@"\":@"Software\Microsoft\Windows\CurrentVersion\";
            Registration=reg+@"Uninstall\"+KeyName;Startup=reg+"Run";
            Root=Test?Path.Combine(Workspace,"Aplicación"):Path.Combine(Local,"Programs","JARVIS");
        }
        string Link(Environment.SpecialFolder folder,string test)
        {
            var path=Test?Path.Combine(Workspace,test):Environment.GetFolderPath(folder);
            if(string.IsNullOrEmpty(path))throw new IOException("Windows no devolvió la ruta del acceso directo.");
            return Path.Combine(path,Caption+".lnk");
        }
        public string Installed()
        {
            using(var key=Registry.CurrentUser.OpenSubKey(Registration))return key?.GetValue("InstallLocation") as string;
        }
        public void Locate()
        {
            string path=Installed();
            if(string.IsNullOrEmpty(path))throw new IOException("Windows no tiene registrada esta instalación.");
            if(Test&&!string.Equals(path,Root,Names))throw new IOException("La carpeta de prueba no coincide.");
            Root=Validate(path,false);
            if(!File.Exists(Remove)||Package.HashFile(Self)!=Package.HashFile(Remove))
                throw new IOException("Abre el desinstalador que acompaña a tu instalación de Voz Local.");
        }
        public static string Validate(string path,bool empty)
        {
            if(string.IsNullOrWhiteSpace(path)||path.Length>155||path.Length<4||path[1]!=':'||path[2]!='\\'||
               path.IndexOfAny(new[]{'/','*','?','"','<','>','|'})>=0||path.Substring(2).Contains(":")||
               path.Substring(3).TrimEnd('\\').Split('\\').Any(s=>s.Length==0||s==".."||s=="."||s.EndsWith(" ")||s.EndsWith(".")))
                throw new IOException("Usa una ruta local de hasta 155 caracteres, por ejemplo C:\\Mis programas\\JARVIS.");
            path=Path.GetFullPath(path).TrimEnd('\\');
            var drive=new DriveInfo(Path.GetPathRoot(path));
            if(!drive.IsReady||drive.DriveType==DriveType.Network||drive.DriveType==DriveType.CDRom)
                throw new IOException("Elige una unidad local con espacio disponible.");
            Package.CheckParents(path);
            if(empty)
            {
                if(File.Exists(path)||Directory.Exists(path)&&Directory.EnumerateFileSystemEntries(path).Any())
                    throw new IOException("Elige una carpeta vacía. El instalador protege los archivos que ya tienes.");
                if(drive.AvailableFreeSpace<Package.Bytes+33554432)throw new IOException("No hay espacio suficiente en esa unidad.");
            }
            return path;
        }
        string StartupValue=>"\""+App+"\" --tray";
        public string ReadStartup()
        {
            using(var key=Registry.CurrentUser.OpenSubKey(Startup))return key?.GetValue(KeyName) as string;
        }
        public string Shortcut(string path,bool create)
        {
            object shell=null,link=null;
            try
            {
                if(create)
                {
                    if(File.Exists(path))throw new IOException("Ya existe un acceso directo llamado "+Caption+" en esa ubicación.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                }
                else if(!File.Exists(path))return "";
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                link=((dynamic)shell).CreateShortcut(path);
                dynamic lnk=link;
                if(create)
                {
                    lnk.TargetPath=App;lnk.WorkingDirectory=Root;lnk.Description="Asistente personal local";
                    lnk.IconLocation=App+",0";lnk.Save();
                }
                return (string)lnk.TargetPath;
            }
            finally
            {
                if(link!=null)Marshal.FinalReleaseComObject(link);
                if(shell!=null)Marshal.FinalReleaseComObject(shell);
            }
        }
        void Register(bool startup)
        {
            using(var reg=Registry.CurrentUser.CreateSubKey(Registration))
            {
                reg.SetValue("DisplayName",Caption+" · Asistente local");
                reg.SetValue("InstallLocation",Root);
                reg.SetValue("DisplayVersion","1.0.0");
                reg.SetValue("Publisher","Voz Local Desktop");
                reg.SetValue("DisplayIcon",App+",0");
                reg.SetValue("UninstallString","\""+Remove+"\"");
                reg.SetValue("NoModify",1,RegistryValueKind.DWord);
                reg.SetValue("NoRepair",1,RegistryValueKind.DWord);
                reg.SetValue("InstallDate",DateTime.Today.ToString("yyyyMMdd"));
                reg.SetValue("EstimatedSize",(int)(Package.Bytes/1024),RegistryValueKind.DWord);
            }
            if(startup)using(var reg=Registry.CurrentUser.CreateSubKey(Startup))reg.SetValue(KeyName,StartupValue);
        }
        void UndoRegistry()
        {
            if(string.Equals(ReadStartup(),StartupValue,Names))
                using(var k=Registry.CurrentUser.OpenSubKey(Startup,true))k?.DeleteValue(KeyName,false);
            if(string.Equals(Installed(),Root,Names))Registry.CurrentUser.DeleteSubKey(Registration,false);
        }
        void EmptyFolders(IEnumerable<string> files,bool includeRoot)
        {
            var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string f in files)
            {
                string dir=Path.GetDirectoryName(f);
                while(dir!=null&&dir.StartsWith(Root+"\\",Names))
                {
                    dirs.Add(dir);dir=Path.GetDirectoryName(dir);
                }
            }
            if(includeRoot)dirs.Add(Root);
            foreach(var d in dirs.OrderByDescending(x=>x.Length))
            {
                try
                {
                    Package.CheckParents(d);
                    if(Directory.Exists(d)&&!Directory.EnumerateFileSystemEntries(d).Any())Directory.Delete(d,false);
                }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
        }
        public void Install(string path,bool startup,Action<int,string> report,CancellationToken ct)
        {
            if(Test&&!string.Equals(path,Root,Names))throw new IOException("Ruta de prueba no válida.");
            Root=Validate(path,true);
            if(Installed()!=null)throw new IOException("Ya hay una instalación registrada. Desinstálala primero. Conservarás tus datos locales.");
            if(startup&&ReadStartup()!=null)throw new IOException("Ya existe una entrada de inicio para Voz Local. Desmarca el inicio automático.");
            var links=Shortcuts;
            if(links.Any(File.Exists))throw new IOException("Ya existe un acceso directo a Voz Local en el escritorio o en Inicio. Revisa la instalación anterior.");
            bool created=!Directory.Exists(Root),registration=false;
            var written=new List<string>();
            var shortcuts=new List<string>();
            try
            {
                Directory.CreateDirectory(Root);
                Package.Extract(Self,Root,written,report,ct);
                ct.ThrowIfCancellationRequested();
                report(97,"Creando accesos directos");
                foreach(string link in links)
                {
                    Shortcut(link,true);shortcuts.Add(link);
                    if(!string.Equals(Shortcut(link,false),App,Names))throw new IOException("El acceso directo no apunta a la aplicación instalada.");
                }
                report(99,"Registrando para el usuario actual");
                registration=true;
                Register(startup);
                report(100,"Instalación completa");
            }
            catch
            {
                if(registration)try{UndoRegistry();}catch{}
                foreach(var link in shortcuts)try{if(string.Equals(Shortcut(link,false),App,Names))File.Delete(link);}catch{}
                foreach(var f in written)try{Package.CheckParents(f);File.Delete(f);}catch{}
                EmptyFolders(written,created);
                throw;
            }
        }
        public int Uninstall(Action<int,string> report)
        {
            Locate();
            foreach(var p in Process.GetProcessesByName("JARVIS").Concat(Process.GetProcessesByName("Jarvis.Engine")))
            using(p)
            {
                try
                {
                    string folder=Path.GetDirectoryName(p.MainModule.FileName);
                    if(folder.Equals(Root,Names)||folder.Equals(Path.Combine(Root,"Engine"),Names))
                        throw new IOException("Voz Local sigue abierto. Usa Salir en el icono de la bandeja y vuelve a intentarlo.");
                }
                catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){}
            }
            var removal=new List<string>();
            int count=0,last=-1,kept=0;
            foreach(var desc in Package.Entries.Values)
            {
                int pct=++count*86/Package.Entries.Count;
                if(pct!=last){report(pct,"Comprobando los archivos instalados");last=pct;}
                var file=Package.Full(Root,desc.Name);
                if(!File.Exists(file))continue;
                if(new FileInfo(file).Length!=desc.Length||Package.HashFile(file)!=desc.Hash){kept++;continue;}
                removal.Add(file);
            }
            report(88,"Retirando componentes");
            foreach(var file in removal){Package.CheckParents(file);File.Delete(file);}
            foreach(var link in Shortcuts)
                if(string.Equals(Shortcut(link,false),App,Names))File.Delete(link);
            for(int n=0;n<40;n++)
            {
                try{File.Delete(Remove);break;}
                catch(IOException) when(n<39){Thread.Sleep(125);}
            }
            UndoRegistry();
            EmptyFolders(removal,true);
            report(100,"Desinstalación completa");
            return kept;
        }
    }
}
