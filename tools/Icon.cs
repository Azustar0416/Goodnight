using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class IconMaker
{
    static byte[] Render(int n)
    {
        DrawingVisual v = new DrawingVisual();
        using (DrawingContext c = v.RenderOpen())
        {
            c.PushTransform(new ScaleTransform(n/64.0, n/64.0));
            c.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(126,144,255),Color.FromRgb(76,51,164),65),
                                   null,new Rect(1,1,62,62),16,16);
            c.DrawGeometry(Brushes.White,null,Geometry.Parse("M 34,12 C 15,11 6,33 18,46 C 29,58 50,53 53,35 C 47,43 35,43 29,36 C 22,28 25,17 34,12 Z"));
            c.DrawGeometry(Brushes.LemonChiffon,null,Geometry.Parse("M44,10 Q45,20 54,21 Q45,22 44,32 Q43,22 34,21 Q43,20 44,10 Z"));
            c.Pop();
        }
        RenderTargetBitmap b = new RenderTargetBitmap(n,n,96,96,PixelFormats.Pbgra32);
        b.Render(v);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(b));
        using (var m = new MemoryStream()) { png.Save(m); return m.ToArray(); }
    }

    [STAThread] static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        var images = new List<byte[]>();
        using (var writer = new BinaryWriter(File.Create(args[0])))
        {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            foreach (int n in sizes)
            {
                byte[] png = Render(n);
                images.Add(png);
                writer.Write((byte)n); writer.Write((byte)n); writer.Write((short)0);
                writer.Write((short)1); writer.Write((short)32);
                writer.Write(png.Length); writer.Write(offset); offset += png.Length;
            }
            foreach (var png in images) writer.Write(png);
        }
    }
}
