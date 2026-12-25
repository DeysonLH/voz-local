using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Security.Cryptography;

namespace Jarvis.Setup
{
    // El lector ZIP recibe el desplazamiento cero de la carga útil, sin copiarla a un archivo temporal.
    sealed class Payload:Stream
    {
        readonly FileStream file;
        readonly long offset,size;
        public long StubSize=>offset;
        public Payload(string path)
        {
            file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.SequentialScan);
            try
            {
                file.Seek(-24,SeekOrigin.End);
                using(var footer=new BinaryReader(file,Encoding.ASCII,true))
                {
                    offset=footer.ReadInt64();size=footer.ReadInt64();
                    if(Encoding.ASCII.GetString(footer.ReadBytes(8))!="JARVZIP1"||offset<1024||offset>5000000||
                       size<=0||size!=file.Length-offset-24)throw new InvalidDataException("El instalador está incompleto. Vuelve a obtener el archivo original.");
                }
                Position=0;
            }
            catch{file.Dispose();throw;}
        }
        public override bool CanRead=>true;
        public override bool CanWrite=>false;
        public override bool CanSeek=>true;
        public override long Length=>size;
        public override long Position {get=>file.Position-offset;set=>Seek(value,SeekOrigin.Begin);}
        public override long Seek(long d,SeekOrigin origin)
        {
            long n=checked(d+(origin==SeekOrigin.Begin?0:origin==SeekOrigin.Current?Position:size));
            if(n<0||n>size)throw new InvalidDataException("Se detectó una posición ZIP no válida.");
            file.Position=n+offset;return n;
        }
        public override int Read(byte[] b,int at,int n)=>file.Read(b,at,(int)Math.Min(n,size-Position));
        public override void Flush(){}
        public override void Write(byte[] b,int at,int n)=>throw new NotSupportedException();
        public override void SetLength(long n)=>throw new NotSupportedException();
        protected override void Dispose(bool disposing){if(disposing)file.Dispose();base.Dispose(disposing);}
    }
    sealed class CatalogEntry
    {
        public readonly string Hash,Name;
        public readonly long Length;
        public CatalogEntry(string line)
        {
            var cols=line.Split('\t');
            if(cols.Length!=3||cols[0].Length!=64||!long.TryParse(cols[1],out Length)||Length<0||
               cols[2].Contains(":")||cols[2].Contains("\\")||cols[2].Split('/').Any(x=>x==""||x=="."||x==".."))
                throw new InvalidDataException("No se reconoce el catálogo integrado.");
            Hash=cols[0];Name=cols[2];
        }
    }
    static class Package
    {
        public static readonly Dictionary<string,CatalogEntry> Entries=Load();
        public static readonly long Bytes=Entries.Values.Sum(x=>x.Length);
        static Dictionary<string,CatalogEntry> Load()
        {
            var all=new Dictionary<string,CatalogEntry>(StringComparer.OrdinalIgnoreCase);
            using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream("Jarvis.Catalog"))
            using(var reader=new StreamReader(f,Encoding.UTF8))
            {
                string row;
                while((row=reader.ReadLine())!=null)
                {
                    var item=new CatalogEntry(row);all.Add(item.Name,item);
                }
            }
            if(!all.ContainsKey("JARVIS.exe")||!all.ContainsKey("Engine/Jarvis.Engine.exe")||!all.Keys.Any(x=>x.StartsWith("Models/")))
                throw new InvalidDataException("Faltan componentes del paquete.");
            return all;
        }
        public static string Full(string root,string rel)
        {
            string file=Path.GetFullPath(Path.Combine(root,rel.Replace('/','\\')));
            if(!file.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Ruta fuera de la instalación.");
            CheckParents(file);
            return file;
        }
        public static void CheckParents(string path)
        {
            while(!string.IsNullOrEmpty(path))
            {
                if((Directory.Exists(path)||File.Exists(path)) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("Elige una carpeta local sin enlaces ni puntos de unión.");
                path=Path.GetDirectoryName(path);
            }
        }
        static string Hex(byte[] digest)=>BitConverter.ToString(digest).Replace("-","").ToLowerInvariant();
        public static string HashFile(string path)
        {
            using(var sha=new SHA256Cng())
            using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.SequentialScan))
                return Hex(sha.ComputeHash(s));
        }
        public static void Extract(string installer,string root,List<string> written,Action<int,string> report,CancellationToken ct)
        {
            using(var payload=new Payload(installer))
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read,true,Encoding.UTF8))
            {
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var buf=new byte[262144];
                int last=-1;long total=0;
                foreach(var member in zip.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    string rel=member.FullName.StartsWith("JARVIS/",StringComparison.Ordinal)?member.FullName.Substring(7):"";
                    CatalogEntry desc;
                    if(!Entries.TryGetValue(rel,out desc)||member.Length!=desc.Length||!seen.Add(rel))
                        throw new InvalidDataException("Archivo inesperado, duplicado o incompleto en el paquete.");
                    string file=Full(root,desc.Name);
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using(var src=member.Open())
                    using(var dst=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,buf.Length))
                    using(var sha=new SHA256Cng())
                    {
                        written.Add(file);
                        long size=0;
                        int n;
                        while((n=src.Read(buf,0,buf.Length))>0)
                        {
                            ct.ThrowIfCancellationRequested();
                            size+=n;total+=n;
                            if(size>desc.Length)throw new InvalidDataException("Tamaño incorrecto en "+rel);
                            sha.TransformBlock(buf,0,n,null,0);
                            dst.Write(buf,0,n);
                            int progress=(int)(total*96/Bytes);
                            if(progress!=last){last=progress;report(progress,rel.StartsWith("Models/")?"Verificando modelos locales":"Instalando componentes");}
                        }
                        sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
                        if(size!=desc.Length||Hex(sha.Hash)!=desc.Hash)
                            throw new InvalidDataException("No se pudo verificar "+rel+". La instalación se canceló.");
                    }
                }
                if(seen.Count!=Entries.Count)throw new InvalidDataException("El paquete no contiene todos los archivos.");
                string remove=Full(root,"Desinstalar.exe");
                using(var input=File.OpenRead(installer))
                using(var output=new FileStream(remove,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    written.Add(remove);
                    long pending=payload.StubSize;
                    while(pending>0)
                    {
                        int n=input.Read(buf,0,(int)Math.Min(pending,buf.Length));
                        if(n<=0)throw new EndOfStreamException();
                        output.Write(buf,0,n);pending-=n;
                    }
                }
            }
        }
    }
}
