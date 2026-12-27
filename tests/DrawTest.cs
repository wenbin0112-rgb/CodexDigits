using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;
using CodexDigits;

class DrawTest
{
    public static void Main()
    {
        int[] sizes = {16,20,24,32,40,48,64};
        int?[] numbers = {null,0,1,5,6,10,11,22,38,57,75,81,92,95,99,100};
        using (var sample = new Bitmap(912, 440))
        using (var g = Graphics.FromImage(sample)) {
            g.Clear(Color.FromArgb(241,245,250));
            using (var brush = new SolidBrush(Color.FromArgb(31,33,37))) g.FillRectangle(brush,0,220,912,220);
            for (int mode=0;mode<2;mode++) {
                for (int row=0;row<5;row++) {
                    int size=sizes[row];
                    for (int i=0;i<numbers.Length;i++) {
                        var value=numbers[i];
                        using (var d=Digits.Render(size,value,Digits.Ink(mode==0,value ?? 0))) {
                            g.DrawImageUnscaled(d, i*57+(57-size)/2, mode*220+row*44+(44-size)/2);
                        }
                    }
                }
            }
            sample.Save(@"tests\digit-sizes.png",ImageFormat.Png);
        }
        var images = new List<byte[]>();
        foreach (int size in sizes) {
            using (var ms = new MemoryStream())
            using (var d = Digits.Render(size,-1,Color.FromArgb(35,108,211))) {
                d.Save(ms,ImageFormat.Png);
                images.Add(ms.ToArray());
            }
        }
        using (var w=new BinaryWriter(File.Create(@"src\app.ico"))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int off=6+16*sizes.Length;
            for (int i=0;i<sizes.Length;i++) {
                w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);
                w.Write((short)1);w.Write((short)32);
                w.Write(images[i].Length);w.Write(off);
                off+=images[i].Length;
            }
            foreach (var bytes in images) w.Write(bytes);
        }
        Console.WriteLine("Rendered 160 number samples on light/dark backgrounds.");
    }
}
