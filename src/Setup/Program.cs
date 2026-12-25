using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using System.Runtime.InteropServices;

[assembly:AssemblyTitle("Voz Local · Instalación")]
[assembly:AssemblyProduct("Voz Local Desktop")]
[assembly:AssemblyDescription("Asistente de instalación local para Windows x64")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]

namespace Jarvis.Setup
{
    static class Program
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
        public static void Dark(IntPtr window){int dark=1;DwmSetWindowAttribute(window,20,ref dark,4);}
        public static Process Start(string path,string args,bool hidden)
        {
            return Process.Start(new ProcessStartInfo(path,args){
                WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false,CreateNoWindow=hidden,
                WindowStyle=hidden?ProcessWindowStyle.Hidden:ProcessWindowStyle.Normal
            });
        }
        static string TemporaryCopy()
        {
            string copy=Path.Combine(Path.GetTempPath(),"JARVIS-Retirar-"+Guid.NewGuid().ToString("N")+".exe");
            File.Copy(Installation.Self,copy,false);
            if(Package.HashFile(copy)!=Package.HashFile(Installation.Self))throw new IOException("No se pudo preparar la desinstalación.");
            return copy;
        }
        static int Wait(Process p)
        {
            using(p)
            {
                if(!p.WaitForExit(480000))throw new TimeoutException("Timeout en la comprobación.");
                return p.ExitCode;
            }
        }
        // Comprueba el rechazo antes de registrar una instalación. Se usa un fichero
        // de datos mínimo con un único componente de tamaño correcto y contenido distinto.
        static void DamagedSample(Installation job,Action<bool,string> expect)
        {
            var entry=Package.Entries.Values.Where(x=>x.Name.StartsWith("Models/")).OrderBy(x=>x.Length).First();
            if(entry.Length>1048576)throw new IOException("No hay componente pequeño para el ensayo.");
            string sample=Path.Combine(job.Workspace,"ensayo.dat");
            using(var zip=new MemoryStream())
            {
                using(var files=new ZipArchive(zip,ZipArchiveMode.Create,true,Encoding.UTF8))
                using(var member=files.CreateEntry("JARVIS/"+entry.Name).Open())
                {
                    var wrong=new byte[(int)entry.Length];
                    member.Write(wrong,0,wrong.Length);
                }
                using(var output=new BinaryWriter(new FileStream(sample,FileMode.CreateNew,FileAccess.Write)))
                {
                    output.Write(new byte[1024]);output.Write(zip.ToArray());
                    output.Write(1024L);output.Write(zip.Length);output.Write(Encoding.ASCII.GetBytes("JARVZIP1"));
                }
            }
            var written=new List<string>();bool rejected=false;
            try{Package.Extract(sample,job.Root,written,(n,s)=>{},CancellationToken.None);}
            catch(InvalidDataException e){rejected=e.Message.Contains(entry.Name);}
            finally
            {
                File.Delete(sample);
                foreach(var file in written)
                    if(file==Package.Full(job.Root,entry.Name))File.Delete(file);
                foreach(var folder in new[]{Path.Combine(job.Root,"Models"),job.Root})
                    if(Directory.Exists(folder)&&!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder,false);
            }
            expect(rejected&&written.Count==1&&!Directory.Exists(job.Root),"Rechazo de un modelo alterado del mismo tamaño por SHA-256");
        }
        // Circuito de QA sin cambios en Inicio, el escritorio ni las preferencias reales.
        // Su raíz y subclaves se derivan siempre de un GUID generado en esta ejecución.
        static int Exercise()
        {
            var id=Guid.NewGuid();
            var job=new Installation(id);
            Directory.CreateDirectory(job.Workspace);
            var sw=Stopwatch.StartNew();
            Action<string> trace=s=>File.AppendAllText(Path.Combine(job.Workspace,"install.log"),sw.ElapsedMilliseconds+" ms   "+s+"\n",Encoding.UTF8);
            Action<bool,string> expect=(ok,s)=>{trace((ok?"OK ":"ERROR ")+s);if(!ok)throw new IOException(s);};
            try
            {
                trace("Prueba aislada de instalación x64");
                DamagedSample(job,expect);
                using(var stop=new CancellationTokenSource())
                {
                    bool stopped=false;
                    try{job.Install(job.Root,false,(i,s)=>stop.Cancel(),stop.Token);}
                    catch(OperationCanceledException){stopped=true;}
                    expect(stopped&&!Directory.Exists(job.Root)&&job.Installed()==null&&job.ReadStartup()==null&&
                        job.Shortcuts.All(p=>!File.Exists(p)),"Cancelación y reversión tras escribir el primer bloque");
                }
                Directory.CreateDirectory(job.Root);
                string marker=Path.Combine(job.Root,"existente.txt");
                File.WriteAllText(marker,"intacto");
                bool blocked=false;
                try{Installation.Validate(job.Root,true);}catch(IOException){blocked=true;}
                expect(blocked&&File.ReadAllText(marker)=="intacto","Protección de ruta no vacía");
                File.Delete(marker);Directory.Delete(job.Root,false);
                job.Install(job.Root,true,(i,s)=>{if(i%10==0)trace(s+" "+i+" %");},CancellationToken.None);
                expect(job.Root==job.Installed(),"Registro de desinstalación del usuario de prueba");
                expect(job.ReadStartup()=="\""+job.App+"\" --tray","Valor de inicio opcional aislado");
                expect(job.Shortcuts.All(p=>string.Equals(job.Shortcut(p,false),job.App,StringComparison.OrdinalIgnoreCase)),"Dos archivos .lnk resueltos al ejecutable instalado");
                expect(File.Exists(job.Remove)&&Package.Entries.Count>1,"Desinstalador y catálogo de "+Package.Entries.Count+" entradas");
                expect(Wait(Start(job.App,"--verificar-paquete",true))==0,"Inicio, consulta WPF, verificación de modelos y salida de JARVIS.exe");
                string user=Path.Combine(job.Root,"prueba-usuario.txt");File.WriteAllText(user,"original");
                var item=Package.Entries.Values.First(e=>e.Name.StartsWith("Voices/")&&e.Name.EndsWith(".wav"));
                string changed=Package.Full(job.Root,item.Name);
                File.AppendAllText(changed,"QA");
                string copy=Path.Combine(job.Workspace,"RetirarQA.exe");
                File.Copy(job.Remove,copy,false);
                expect(Wait(Start(copy,"--retirar-prueba "+id.ToString("N"),true))==0,"Ejecución del desinstalador aislado");
                File.Delete(copy);
                expect(job.Installed()==null&&job.ReadStartup()==null&&job.Shortcuts.All(p=>!File.Exists(p)),"Limpieza de subclaves y accesos");
                expect(File.Exists(user)&&File.ReadAllText(user)=="original"&&File.Exists(changed),"Se conservan el documento propio y el archivo modificado");
                expect(!File.Exists(job.App)&&!File.Exists(job.Remove)&&Directory.GetFiles(job.Root,"*",SearchOption.AllDirectories).Length==2,"Solo permanecen los dos archivos protegidos");
                File.Delete(changed);File.Delete(user);
                foreach(string f in new[]{Path.GetDirectoryName(changed),job.Root,Path.Combine(job.Workspace,"Programas"),Path.Combine(job.Workspace,"Escritorio")})
                    if(Directory.Exists(f)&&!Directory.EnumerateFileSystemEntries(f).Any())Directory.Delete(f,false);
                string key=@"Software\JarvisDesktopQA\"+id.ToString("N");
                foreach(var part in new[]{@"\Run",@"\Uninstall",""})Registry.CurrentUser.DeleteSubKey(key+part,false);
                using(var par=Registry.CurrentUser.OpenSubKey(@"Software\JarvisDesktopQA"))
                    if(par!=null&&par.SubKeyCount==0&&par.ValueCount==0)Registry.CurrentUser.DeleteSubKey(@"Software\JarvisDesktopQA",false);
                trace("FIN CORRECTO");
                return 0;
            }
            catch(Exception e)
            {
                trace("ERROR "+e.ToString().Replace(job.Workspace,"<QA>").Replace(Installation.Local,"<LOCAL>"));
                return 1;
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if(args.Length==1&&args[0]=="--verificar-instalador")return Exercise();
                if(args.Length==2&&args[0]=="--retirar-prueba")
                {
                    var id=Guid.ParseExact(args[1],"N");
                    if(id==Guid.Empty)return 3;
                    var sample=new Installation(id);
                    if(!string.Equals(Installation.Self,Path.Combine(sample.Workspace,"RetirarQA.exe"),StringComparison.OrdinalIgnoreCase))return 3;
                    return sample.Uninstall((i,s)=>{})==1?0:1;
                }
                using(var guard=new Mutex(true,@"Local\JARVIS.Desktop.Setup",out bool owns))
                {
                    var job=new Installation(Guid.Empty);
                    bool helper=args.Length==1&&args[0]=="--retirar";
                    if(!owns && (!helper||!guard.WaitOne(4000)))
                        throw new IOException("Ya hay una instalación o desinstalación en curso.");
                    if(Path.GetFileName(Installation.Self).Equals("Desinstalar.exe",StringComparison.OrdinalIgnoreCase))
                    {
                        job.Locate();
                        string copy=TemporaryCopy();
                        guard.ReleaseMutex();
                        using(var p=Start(copy,"--retirar",false))return 0;
                    }
                    if(helper)job.Locate();
                    else using(var file=new Payload(Installation.Self)){}
                    using(var ui=new SetupWindow(job,helper))
                    {
                        Application.Run(ui);
                        return ui.Success?0:2;
                    }
                }
            }
            catch(Exception e)
            {
                if(args.Length!=0&&args[0].Contains("prueba"))return 2;
                MessageBox.Show(e.Message,Installation.Caption,MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
