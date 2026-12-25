using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.VisualBasic.FileIO;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Jarvis.Commands;

public sealed record FoundItem(string Path,bool IsDirectory)
{
    public string Name=>System.IO.Path.GetFileName(Path);
}
public sealed record Relocation(string Source,string Destination);
public sealed record DocumentText(string Text,bool Partial);
public sealed class Files(Preferences settings)
{
    public static readonly HashSet<string> SafeDocuments=new(
        [".pdf",".txt",".md",".docx",".xlsx",".pptx",".csv",".rtf",".odt",".ods",".odp",
         ".jpg",".jpeg",".png",".bmp",".gif",".webp",".mp3",".wav",".flac",".mp4",".m4a",".mkv",".webm"],StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> TextFiles=new([".txt",".md",".csv",".log",".json",".xml",".cs",".py",".js",".css"],StringComparer.OrdinalIgnoreCase);
    static readonly string[] DenyPrefixes=[".git",".ssh",".aws",".config",".gnupg",".vs","AppData","node_modules","System Volume Information","$Recycle.Bin"];
    static readonly string[] SecretNames=["credential","password","contrasena","clave privada","secret","cookie","token","id rsa","login data","wallet","keychain","keepass","privado"];
    static bool Disallowed(string n)=>n.StartsWith('.') || DenyPrefixes.Contains(n,StringComparer.OrdinalIgnoreCase)||
        SecretNames.Any(Spanish.Key(n).Contains);
    static bool Inside(string root,string path)=>path.Equals(root,StringComparison.OrdinalIgnoreCase)||
        path.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    static bool Local(string path)=>Path.IsPathFullyQualified(path)&&!path.StartsWith('\\')&&path.Length>=3&&path[1]==':'&&
        !path[2..].Contains(':') && !path.Contains('\0') && !path.Contains('/') && !path.Split('\\').Any(q=>q is ".." or "." ||q.EndsWith(' ')||q.EndsWith('.'));
    static bool UnsafeAttributes(FileSystemInfo info)
    {
        var attributes=info.Attributes;
        if((attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline|(FileAttributes)0x00400000))!=0)return true;
        return (attributes & FileAttributes.ReparsePoint)!=0 && info.LinkTarget!=null;
    }
    public static string ValidateRoot(string raw)
    {
        if(!Local(raw))throw new UnauthorizedAccessException("Elige una carpeta local de este equipo.");
        string path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        if(!Directory.Exists(path) || path.Length<=3 || new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new UnauthorizedAccessException("Selecciona una carpeta disponible, no una unidad completa.");
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string profiles=Directory.GetParent(profile)!.FullName;
        string[] protectedPaths=[
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Path.Combine(profile,"AppData")];
        if(protectedPaths.Where(x=>x.Length>0).Any(x=>Inside(x,path)) || Inside(profiles,path)&&(!Inside(profile,path)||path.Equals(profile,StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Esa ubicación es de sistema, de otra cuenta o demasiado amplia.");
        for(DirectoryInfo? p=new(path);p!=null && p.Parent!=null;p=p.Parent)
            if(p.LinkTarget!=null || Disallowed(p.Name) || p.Attributes.HasFlag(FileAttributes.Offline))
                throw new UnauthorizedAccessException("No se admiten enlaces, carpetas privadas o contenido solo en la nube.");
        return path;
    }
    public static string Leaf(string name)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Length>125 || name!=name.Trim() || name.EndsWith('.') || Disallowed(name) ||
            name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            Regex.IsMatch(name,@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\..*)?$",RegexOptions.IgnoreCase))
            throw new UnauthorizedAccessException("Usa un nombre de archivo sencillo, sin rutas ni caracteres reservados.");
        return name;
    }
    public string Authorize(string path,bool newLeaf=false)
    {
        if(!Local(path))throw new UnauthorizedAccessException("La ruta no está permitida.");
        string full=Path.GetFullPath(path);
        var match=settings.Roots.FirstOrDefault(t=>Inside(t.Path,full)) ??
            throw new UnauthorizedAccessException("La ubicación no se ha autorizado.");
        string root=ValidateRoot(match.Path);
        string relative=Path.GetRelativePath(root,full);
        if(relative==".")return full;
        string parent=root;
        foreach(string name in relative.Split(Path.DirectorySeparatorChar))
        {
            Leaf(name);parent=Path.Combine(parent,name);
            if(newLeaf && parent==full && !Path.Exists(parent))break;
            FileSystemInfo item=Directory.Exists(parent)?new DirectoryInfo(parent):new FileInfo(parent);
            if(!item.Exists || UnsafeAttributes(item))throw new UnauthorizedAccessException("Ubicación no disponible o protegida.");
        }
        return full;
    }
    public string Root(string alias="")
    {
        if(settings.Roots.Count==0)throw new UnauthorizedAccessException("Primero elige una carpeta en Ajustes · Permisos.");
        if(alias=="")return ValidateRoot(settings.Roots[0].Path);
        var place=settings.Roots.FirstOrDefault(l=>Spanish.Key(l.Alias)==Spanish.Key(alias)||Spanish.Key(Path.GetFileName(l.Path))==Spanish.Key(alias));
        return place!=null?ValidateRoot(place.Path):throw new UnauthorizedAccessException("No hay una ubicación autorizada llamada «"+alias+"».");
    }
    public List<FoundItem> Search(string name,string extension,string rootName,CancellationToken ct,int limit=30)
    {
        string key=Spanish.Key(name);
        if(key==""&&extension=="")throw new InvalidOperationException("Indica un nombre o extensión.");
        if(extension!=""&&extension!="*"&&!Regex.IsMatch(extension,"^[a-z0-9]{1,8}$"))throw new InvalidOperationException("Extensión no válida.");
        if(settings.Roots.Count==0)throw new UnauthorizedAccessException("Autoriza una carpeta antes de buscar.");
        if(name!=""&&extension=="")
        {
            var direct=settings.Roots.FirstOrDefault(x=>Spanish.Key(x.Alias)==key);
            if(direct!=null)return [new(ValidateRoot(direct.Path),true)];
        }
        string[] roots=rootName!=""?[Root(rootName)]:settings.Roots.Select(r=>r.Path).ToArray();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var todo=new Queue<(string Folder,int Level)>();
        var found=new List<FoundItem>();
        foreach(var root in roots)
        {
            try{todo.Enqueue((ValidateRoot(root),0));}catch(UnauthorizedAccessException){}
        }
        if(todo.Count==0)throw new DirectoryNotFoundException("Ninguna carpeta autorizada está disponible.");
        int visited=0;var timer=Stopwatch.StartNew();
        while(todo.Count>0 && visited<35000 && timer.ElapsedMilliseconds<6000 && found.Count<limit)
        {
            ct.ThrowIfCancellationRequested();
            var (dir,level)=todo.Dequeue();
            if(!seen.Add(dir))continue;
            try
            {
                foreach(var f in new DirectoryInfo(dir).EnumerateFileSystemInfos("*",new EnumerationOptions{IgnoreInaccessible=true,RecurseSubdirectories=false}))
                {
                    if(++visited>35000||found.Count>=limit || (visited%128==0 && timer.ElapsedMilliseconds>6000))break;
                    ct.ThrowIfCancellationRequested();
                    if(UnsafeAttributes(f)||Disallowed(f.Name))continue;
                    bool directory=f is DirectoryInfo;
                    if(directory && level<8)todo.Enqueue((f.FullName,level+1));
                    if(extension!="" && (directory||extension!="*"&&!f.Extension.Equals("."+extension,StringComparison.OrdinalIgnoreCase)))continue;
                    if(!directory && !TextFiles.Contains(f.Extension)&&!SafeDocuments.Contains(f.Extension)&&!f.Extension.Equals(".zip",StringComparison.OrdinalIgnoreCase))continue;
                    if(key!=""&&!Spanish.Key(f.Name).Contains(key))continue;
                    found.Add(new(f.FullName,directory));
                }
            }
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        }
        return found.OrderByDescending(f=>Spanish.Key(f.Name)==key).ThenBy(x=>x.Path.Length).ToList();
    }
    public void Open(FoundItem item)
    {
        var path=Authorize(item.Path);
        if(!Directory.Exists(path)&&!SafeDocuments.Contains(Path.GetExtension(path)))throw new UnauthorizedAccessException("Tipo de archivo sin autorización de apertura.");
        using var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb="open"});
    }
    public string CreateDirectory(string name)
    {
        var path=Authorize(Path.Combine(Root(),Leaf(name)),true);
        if(Path.Exists(path))throw new IOException("Ya existe un elemento con ese nombre.");
        Directory.CreateDirectory(path);
        return Authorize(path);
    }
    public string SaveNote(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||LocalMemory.Sensitive(text))throw new InvalidOperationException("Escribe una nota sin credenciales.");
        var path=Authorize(Path.Combine(Root(),"Nota "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff")+".txt"),true);
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var writer=new StreamWriter(stream,new UTF8Encoding(false));writer.WriteLine(text);
        return path;
    }
    public string Rename(string source,string newName)
    {
        var input=Authorize(source);var name=Leaf(newName);
        if(!File.Exists(input) || !SafeDocuments.Contains(Path.GetExtension(input)))throw new UnauthorizedAccessException("Solo se pueden renombrar documentos permitidos.");
        if(!Path.HasExtension(name))name+=Path.GetExtension(input);
        if(!Path.GetExtension(input).Equals(Path.GetExtension(name),StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("No puedo cambiar la extensión.");
        var dest=Authorize(Path.Combine(Path.GetDirectoryName(input)!,name),true);
        if(Path.Exists(dest))throw new IOException("El nombre ya existe. El archivo original sigue intacto.");
        File.Move(input,dest,false);return dest;
    }
    public void Recycle(string source)
    {
        var input=Authorize(source);
        if(!File.Exists(input)||!SafeDocuments.Contains(Path.GetExtension(input))||
            new DriveInfo(input[..3]).DriveType!=DriveType.Fixed)
            throw new UnauthorizedAccessException("Solo se admiten documentos locales en una unidad fija.");
        FileSystem.DeleteFile(input,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
    }
    static string Group(string extension)=>extension.ToLowerInvariant() switch
    {
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp"=>"Imágenes",
        ".mp3" or ".wav" or ".flac" or ".m4a"=>"Audio",
        ".mp4" or ".mkv" or ".webm"=>"Vídeos",
        ".csv" or ".xlsx" or ".ods"=>"Hojas de cálculo",
        ".pdf"=>"PDF",_=>"Documentos"
    };
    public List<Relocation> Propose(string root)
    {
        var folder=Root(root);var moves=new List<Relocation>();
        foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*",System.IO.SearchOption.TopDirectoryOnly).Take(1500))
        {
            if(moves.Count>=100)break;
            if(UnsafeAttributes(f)||Disallowed(f.Name)||!SafeDocuments.Contains(f.Extension))continue;
            var target=Path.Combine(folder,Group(f.Extension),f.Name);
            if(!Path.Exists(target))moves.Add(new(f.FullName,target));
        }
        return moves;
    }
    public int Organize(List<Relocation> moves,CancellationToken ct)
    {
        int done=0;
        foreach(var move in moves.Take(100))
        {
            if(ct.IsCancellationRequested)break;
            string original=Authorize(move.Source);
            var sub=Authorize(Path.Combine(Path.GetDirectoryName(original)!,Group(Path.GetExtension(original))),true);
            if(move.Destination!=Path.Combine(sub,Path.GetFileName(original)))throw new UnauthorizedAccessException("Destino de organización inválido.");
            Directory.CreateDirectory(sub);
            var dest=Authorize(move.Destination,true);
            if(!Path.Exists(dest)){File.Move(original,dest,false);done++;}
        }
        return done;
    }
    public DocumentText Read(string file,CancellationToken ct)
    {
        const int cap=10000;
        var path=Authorize(file); string ext=Path.GetExtension(path).ToLowerInvariant();
        if(!File.Exists(path)||new FileInfo(path).Length>8*1024*1024)throw new InvalidOperationException("Elige un documento local de hasta 8 MiB.");
        var text=new StringBuilder();bool partial=false;
        if(ext==".docx")
        {
            using var zip=ZipFile.OpenRead(path);
            var doc=zip.GetEntry("word/document.xml")??throw new InvalidDataException("No se encontró el contenido de Word.");
            if(doc.Length>16*1024*1024)throw new InvalidDataException("Este documento es demasiado grande.");
            using var xml=XmlReader.Create(doc.Open(),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16000000,CloseInput=true});
            while(xml.Read()&&text.Length<cap)
            {
                ct.ThrowIfCancellationRequested();
                if(xml.NodeType==XmlNodeType.Text)text.Append(xml.Value).Append(' ');
            }
            partial=!xml.EOF;
        }
        else if(ext==".pdf")
        {
            using var pdf=PdfDocument.Open(path);
            for(int n=1;n<=Math.Min(pdf.NumberOfPages,20);n++)
            {
                ct.ThrowIfCancellationRequested();
                text.AppendLine(ContentOrderTextExtractor.GetText(pdf.GetPage(n)));
                if(text.Length>=cap){partial=true;break;}
            }
            partial|=pdf.NumberOfPages>20;
        }
        else if(TextFiles.Contains(ext))
        {
            using var sr=new StreamReader(path,Encoding.UTF8,true);
            var buffer=new char[cap+1];
            int n=sr.ReadBlock(buffer,0,buffer.Length);text.Append(buffer,0,n);
        }
        else throw new InvalidOperationException("Puedo leer texto, Markdown, CSV, PDF con texto y DOCX.");
        if(text.Length>cap){text.Length=cap;partial=true;}
        var body=text.ToString().Trim();
        if(body.Length==0)throw new InvalidDataException("No encuentro texto legible en ese documento.");
        if(LocalMemory.Sensitive(body))throw new UnauthorizedAccessException("Parece contener credenciales o datos sensibles. He detenido la lectura.");
        return new(body,partial);
    }
}
