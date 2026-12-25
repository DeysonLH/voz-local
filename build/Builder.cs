// Compilador de arranque de Windows 11. El usuario final no necesita este programa.
// C# 5 para el compilador que ya forma parte de .NET Framework en Windows.
using System;
using System.IO;
using System.IO.Compression;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Diagnostics;

static class Builder
{
    const string Version="10.0.405";
    const string SdkUrl="https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip";
    const string SdkHash="0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282";
    static readonly string Work=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JarvisBuild");
    static readonly string Root=Directory.GetCurrentDirectory();
    static readonly string Sdk=Path.Combine(Work,"sdk");
    static readonly string Dotnet=Path.Combine(Sdk,"dotnet.exe");
    static readonly string Framework=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"Microsoft.NET\Framework64\v4.0.30319");
    static readonly string[] Documents={"Manual_Usuario.pdf","THIRD_PARTY_LICENSES.txt","manifest.json"};
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer(){MaxJsonLength=5000000};
    class Model
    {
        public string name{get;set;}
        public string url{get;set;}
        public string sha256{get;set;}
        public long bytes{get;set;}
        public bool bundled{get;set;}
    }
    static string Dir(string path){Directory.CreateDirectory(path);return path;}
    static string Quote(string item)
    {
        if(item.Contains("\"")||item.EndsWith("\\"))throw new ArgumentException("Argumento no válido.");
        return "\""+item+"\"";
    }
    static void Run(string file,params string[] args)
    {
        var p=new ProcessStartInfo(file,string.Join(" ",args.Select(Quote))){UseShellExecute=false,WorkingDirectory=Root};
        using(var child=Process.Start(p))
        {
            child.WaitForExit();
            if(child.ExitCode!=0)throw new InvalidOperationException(Path.GetFileName(file)+" devolvió "+child.ExitCode+".");
        }
    }
    static string Hash(string file,bool sdk=false)
    {
        using(HashAlgorithm algorithm=sdk?(HashAlgorithm)new SHA512Cng():new SHA256Cng())
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.SequentialScan))
            return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static void Obtain(string url,string target,string sha,bool sdk=false)
    {
        if(File.Exists(target))
        {
            if(Hash(target,sdk)==sha)return;
            throw new InvalidDataException("Copia local dañada. Revisa "+target);
        }
        Dir(Path.GetDirectoryName(target));
        string partial=target+"."+Guid.NewGuid().ToString("N")+".part";
        try
        {
            Uri uri=new Uri(url);
            if(uri.Scheme!="https"||(uri.Host!="huggingface.co"&&uri.Host!="builds.dotnet.microsoft.com"))
                throw new InvalidDataException("Origen inesperado.");
            Run(Path.Combine(Environment.SystemDirectory,"curl.exe"),"-q","--proto","=https","--proto-redir","=https","--fail","--show-error",
                "--location","--retry","4","--output",partial,url);
            if(Hash(partial,sdk)!=sha)throw new InvalidDataException("Huella incorrecta en "+Path.GetFileName(target));
            File.Move(partial,target);
        }
        finally{if(File.Exists(partial))File.Delete(partial);}
    }
    static void Prepare()
    {
        if(!File.Exists("Jarvis.slnx"))throw new IOException("Abre la raíz del proyecto.");
        if(!File.Exists(Dotnet))
        {
            string zip=Path.Combine(Work,"cache","sdk.zip");
            Obtain(SdkUrl,zip,SdkHash,true);
            ZipFile.ExtractToDirectory(zip,Sdk);
        }
        Environment.SetEnvironmentVariable("DOTNET_ROOT",Sdk);
        Environment.SetEnvironmentVariable("DOTNET_CLI_HOME",Dir(Path.Combine(Work,"home")));
        Environment.SetEnvironmentVariable("NUGET_PACKAGES",Dir(Path.Combine(Work,"packages")));
        Environment.SetEnvironmentVariable("DOTNET_CLI_TELEMETRY_OPTOUT","1");
        Environment.SetEnvironmentVariable("DOTNET_NOLOGO","1");
        Environment.SetEnvironmentVariable("DOTNET_GENERATE_ASPNET_CERTIFICATE","false");
        Environment.SetEnvironmentVariable("MSBUILDDISABLENODEREUSE","1");
        Run(Dotnet,"--version");
    }
    static void Compile(string file,string catalog)
    {
        var args=new List<string>{Path.Combine(Sdk,"sdk",Version,@"Roslyn\bincore\csc.dll"),"/nologo","/noconfig","/nostdlib",
            "/deterministic+","/platform:x64","/optimize+","/langversion:14","/utf8output","/codepage:65001","/out:"+file};
        foreach(string a in new[]{"mscorlib","System","System.Core","System.IO.Compression","System.IO.Compression.FileSystem",
            "System.Windows.Forms","System.Drawing","Microsoft.CSharp"})
            args.Add("/reference:"+Path.Combine(Framework,a+".dll"));
        if(catalog==null)args.AddRange(new[]{"/target:exe",@"build\Pack.cs"});
        else
        {
            args.AddRange(new[]{"/target:winexe","/resource:"+catalog+",Jarvis.Catalog",@"/win32icon:src\Desktop\jarvis.ico",@"/win32manifest:src\Desktop\app.manifest"});
            args.AddRange(Directory.GetFiles(@"src\Setup","*.cs").OrderBy(x=>x,StringComparer.Ordinal));
        }
        Run(Dotnet,args.ToArray());
    }
    static void Pe(string path)
    {
        using(var f=new BinaryReader(File.OpenRead(path)))
        {
            if(f.ReadUInt16()!=0x5a4d)throw new InvalidDataException("Falta MZ.");
            f.BaseStream.Position=0x3c;
            int at=f.ReadInt32();
            f.BaseStream.Position=at;
            if(f.ReadUInt32()!=0x4550||f.ReadUInt16()!=0x8664)throw new InvalidDataException("Se esperaba un PE de AMD64.");
            f.BaseStream.Position=at+24;
            if(f.ReadUInt16()!=0x20b)throw new InvalidDataException("Se esperaba PE32+.");
            Console.WriteLine("PE32+ AMD64   "+Path.GetFileName(path));
        }
    }
    static bool Skip(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("No se copiarán enlaces. "+path);
        return new[]{"bin","obj",".git",".vs","__pycache__",".pytest_cache","win-arm64","win-x86"}.Contains(Path.GetFileName(path),StringComparer.OrdinalIgnoreCase);
    }
    static void Tree(string input,string destination,bool binary)
    {
        if(Skip(input))return;
        Dir(destination);
        foreach(string file in Directory.EnumerateFiles(input))
        {
            string ext=Path.GetExtension(file).ToLowerInvariant();
            if(Skip(file)||new[]{".user",".pdb",".lib",".exp",".pyc",".sqlite",".partial"}.Contains(ext))continue;
            if(!binary&&new[]{".bin",".exe",".dll",".gguf",".onnx",".zip"}.Contains(ext))throw new IOException("Binario fuera de la lista de fuentes. "+file);
            File.Copy(file,Path.Combine(destination,Path.GetFileName(file)),false);
        }
        foreach(string dir in Directory.EnumerateDirectories(input))Tree(dir,Path.Combine(destination,Path.GetFileName(dir)),binary);
    }
    static void Publish(string project,string dest)
    {
        Run(Dotnet,"publish","src\\"+project+"\\"+project+".csproj","-c","Release","-r","win-x64","--no-restore",
            "--self-contained","true","-p:JarvisQA=false","--nologo","-m:1","-o",dest);
    }
    static void Stage(string temp,string app,bool already)
    {
        if(Directory.Exists(app))throw new IOException("La salida ya existe. Elige una nueva carpeta vacía.");
        string desk=Path.Combine(temp,"desktop"),engine=Path.Combine(temp,"engines");
        if(already){desk=Path.Combine(Work,"pubD");engine=Path.Combine(Work,"pubE");}
        else
        {
            Run(Dotnet,"restore","Jarvis.slnx","--locked-mode","--disable-parallel","-p:SelfContained=true","-m:1","--nologo");
            Run(Dotnet,"build","tests/Tests.csproj","-c","Release","--no-restore","-p:SelfContained=true","-m:1","--nologo","-o",Path.Combine(temp,"tests"));
            Run(Path.Combine(temp,"tests","Jarvis.Tests.exe"));
            Publish("Engine",engine);
            Publish("Desktop",desk);
        }
        Tree(desk,app,true);
        Tree(engine,Path.Combine(app,"Engine"),true);
        Pe(Path.Combine(app,"JARVIS.exe"));Pe(Path.Combine(app,@"Engine\Jarvis.Engine.exe"));
        string weights=Dir(Path.Combine(app,"Models"));
        foreach(var item in Json.Deserialize<Model[]>(File.ReadAllText(@"assets\models.json",Encoding.UTF8)))
        {
            if(!item.bundled)continue;
            if(Path.GetFileName(item.name)!=item.name)throw new InvalidDataException();
            Console.WriteLine("Comprobando "+item.name);
            string cached=Path.Combine(Work,"models",item.name);
            Obtain(item.url,cached,item.sha256);
            if(new FileInfo(cached).Length!=item.bytes)throw new InvalidDataException("El tamaño del modelo no coincide.");
            File.Copy(cached,Path.Combine(weights,item.name),false);
        }
        Tree(@"assets\Voices",Path.Combine(app,"Voices"),true);
        Run(Path.Combine(app,"JARVIS.exe"),"--verificar-paquete");
        Console.WriteLine("La aplicación x64 superó su comprobación de paquete.");
    }
    static void Bundle(string temp,string output,string app)
    {
        foreach(var doc in Documents)
        {
            File.Copy(Path.Combine("docs",doc),Path.Combine(app,doc),false);
            File.Copy(Path.Combine("docs",doc),Path.Combine(output,doc),false);
        }
        string pack=Path.Combine(temp,"Pack.exe"),stub=Path.Combine(temp,"Instalar.exe"),catalog=Path.Combine(temp,"archivos.tsv");
        Compile(pack,null);
        string portable=Path.Combine(output,"JARVIS_Portable.zip"),setup=Path.Combine(output,"JARVIS_Setup_x64.exe");
        Run(pack,"zip",app,portable,"JARVIS",catalog);
        File.Copy(catalog,Path.Combine(output,"ARCHIVOS_SHA256.tsv"));
        Compile(stub,catalog);
        Run(pack,"setup",stub,portable,setup);
        Pe(setup);
        Console.WriteLine("Comprobando instalación y desinstalación aisladas.");
        Run(setup,"--verificar-instalador");
        Console.WriteLine("Instalación verificada.");
    }
    static void Source(string temp,string output)
    {
        string source=Dir(Path.Combine(temp,"Source"));
        foreach(var folder in new[]{"build","src","qa","docs","assets","tests"})Tree(folder,Path.Combine(source,folder),false);
        foreach(var file in new[]{".gitignore","global.json","Jarvis.slnx","NuGet.Config","Directory.Build.props","README.md"})
            File.Copy(file,Path.Combine(source,file));
        string pack=Path.Combine(temp,"Pack.exe");
        if(!File.Exists(pack))Compile(pack,null);
        Run(pack,"zip",source,Path.Combine(output,"JARVIS_Source.zip"),"JARVIS_Source","-");
        foreach(var doc in new[]{"Informe_QA.md","Informe_Rendimiento.md","DECISIONES.md","PROGRESO.md","REPRODUCIR_QA.md"})
            File.Copy(Path.Combine("docs",doc),Path.Combine(output,doc),false);
        string evidence=Path.Combine("docs","evidencia");
        if(Directory.Exists(evidence))Tree(evidence,Path.Combine(output,"evidencia"),false);
    }
    static void Sums(string output)
    {
        var files=Directory.EnumerateFiles(output).Where(f=>Path.GetFileName(f)!="SHA256SUMS.txt");
        string evidence=Path.Combine(output,"evidencia");
        if(Directory.Exists(evidence))files=files.Concat(Directory.EnumerateFiles(evidence,"*",SearchOption.AllDirectories));
        var list=files.OrderBy(f=>f,StringComparer.Ordinal)
            .Select(f=>Hash(f)+"  "+f.Substring(output.TrimEnd('\\').Length+1).Replace('\\','/')).ToArray();
        File.WriteAllLines(Path.Combine(output,"SHA256SUMS.txt"),list,Encoding.ASCII);
    }
    static int Main(string[] args)
    {
        try
        {
            if(args.Length>2)throw new ArgumentException("Uso: Build.cmd [carpeta de salida] [all|stage|bundle|source]");
            string mode=args.Length>1?args[1]:"all";
            string output=Path.GetFullPath(args.Length>0?args[0]:Path.Combine(Root,"dist","JARVIS-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            if(mode=="all"&&Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new IOException("La carpeta de entrega contiene archivos.");
            Prepare();
            string temp=Dir(Path.Combine(Work,"out-"+Guid.NewGuid().ToString("N")));
            string app=Path.Combine(Dir(output),"JARVIS");
            if(mode=="all"||mode=="stage"||mode=="stage-existing")Stage(temp,app,mode=="stage-existing");
            if(mode=="all"||mode=="bundle")Bundle(temp,output,app);
            if(mode=="all"||mode=="source"){Source(temp,output);Sums(output);}
            if(!new[]{"all","stage","stage-existing","bundle","source"}.Contains(mode))throw new ArgumentException("Modo de compilación desconocido.");
            Console.WriteLine("Entrega en "+output);
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
    }
}
