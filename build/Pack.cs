// Herramienta de construcción. Se compila con el Roslyn del SDK fijado.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

static class Pack
{
    static readonly DateTimeOffset Stamp=new DateTimeOffset(2026,12,20,12,0,0,TimeSpan.Zero);
    static IEnumerable<string> Files(string root)
    {
        foreach(string file in Directory.EnumerateFileSystemEntries(root).OrderBy(x=>x,StringComparer.Ordinal))
        {
            var a=File.GetAttributes(file);
            if((a&FileAttributes.ReparsePoint)!=0)throw new IOException("No se distribuyen enlaces. "+file);
            if((a&FileAttributes.Directory)!=0)
            {
                foreach(string child in Files(file))yield return child;
            }
            else yield return file;
        }
    }
    static void Zip(string root,string output,string name,string catalog)
    {
        root=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        var entries=new List<string>();
        var block=new byte[262144];
        using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None,block.Length))
        using(var zip=new ZipArchive(f,ZipArchiveMode.Create,true,Encoding.UTF8))
        {
            foreach(string path in Files(root))
            {
                string rel=path.Substring(root.Length).Replace('\\','/');
                long length=new FileInfo(path).Length;
                var level=length>=25000000?CompressionLevel.NoCompression:CompressionLevel.Fastest;
                var e=zip.CreateEntry(name+"/"+rel,level);e.LastWriteTime=Stamp;
                using(var src=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,block.Length,FileOptions.SequentialScan))
                using(var dst=e.Open())
                using(var hash=new SHA256Cng())
                {
                    int n;long count=0;
                    while((n=src.Read(block,0,block.Length))>0)
                    {
                        hash.TransformBlock(block,0,n,null,0);
                        dst.Write(block,0,n);
                        count+=n;
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if(length!=count)throw new IOException("El archivo cambió durante el empaquetado.");
                    entries.Add(BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant()+"\t"+length+"\t"+rel);
                }
            }
        }
        if(catalog!="-")File.WriteAllLines(catalog,entries,new UTF8Encoding(false));
        Console.WriteLine("{0} archivos en {1}",entries.Count,Path.GetFileName(output));
    }
    static void Combine(string stub,string payload,string result)
    {
        using(var dst=new FileStream(result,FileMode.CreateNew,FileAccess.Write,FileShare.None,262144))
        using(var a=File.OpenRead(stub))
        using(var b=File.OpenRead(payload))
        using(var tail=new BinaryWriter(dst))
        {
            a.CopyTo(dst,262144);b.CopyTo(dst,262144);
            tail.Write(a.Length);tail.Write(b.Length);tail.Write(Encoding.ASCII.GetBytes("JARVZIP1"));
        }
    }
    public static int Main(string[] args)
    {
        if(args.Length==5 && args[0]=="zip") Zip(args[1],args[2],args[3],args[4]);
        else if(args.Length==4 && args[0]=="setup") Combine(args[1],args[2],args[3]);
        else return 2;
        return 0;
    }
}
