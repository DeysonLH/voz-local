$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
public static class JarvisIcon
{
    static byte[] Size(int pixels)
    {
        using (var b=new Bitmap(pixels,pixels,PixelFormat.Format32bppArgb))
        using (var g=Graphics.FromImage(b))
        using (var background=new LinearGradientBrush(new Point(0,0),new Point(0,256),Color.FromArgb(14,56,77),Color.FromArgb(3,13,23)))
        using (var ms=new MemoryStream())
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(pixels/256f,pixels/256f);
            g.FillEllipse(background,3,3,250,250);
            using(var p=new Pen(Color.FromArgb(43,128,155),4))g.DrawEllipse(p,14,14,228,228);
            for(int n=0;n<3;n++)
            {
                using(var p=new Pen(Color.FromArgb(79,224,244),pixels<32?14:10))g.DrawArc(p,25,25,206,206,-97+n*120,86);
                using(var p=new Pen(Color.FromArgb(46,147,177),pixels<32?7:4))g.DrawArc(p,43,43,170,170,-50+n*120,90);
            }
            using(var p=new Pen(Color.FromArgb(118,248,250),pixels<=24?12:6))g.DrawEllipse(p,62,62,132,132);
            using(var p=new Pen(Color.FromArgb(220,255,255),pixels<=24?17:13))
            {
               g.DrawLine(p,113,96,166,96);g.DrawLine(p,147,96,147,141);g.DrawArc(p,101,118,46,46,0,170);
            }
            b.Save(ms,ImageFormat.Png);return ms.ToArray();
        }
    }
    public static void Save(string path)
    {
        int[] sizes={16,24,32,48,64,128,256};
        using(var output=new BinaryWriter(File.Create(path)))
        {
            output.Write((short)0);output.Write((short)1);output.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            byte[][] data=new byte[sizes.Length][];
            for(int j=0;j<sizes.Length;j++)
            {
                int n=sizes[j];data[j]=Size(n);
                output.Write((byte)n);output.Write((byte)n);output.Write((short)0);
                output.Write((short)1);output.Write((short)32);output.Write(data[j].Length);
                output.Write(offset);offset+=data[j].Length;
            }
            foreach(var frame in data)output.Write(frame);
        }
    }
}
'@
[JarvisIcon]::Save([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\Desktop\jarvis.ico')))
