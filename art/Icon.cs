using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.IO;

class IconArt
{
    static GraphicsPath Round(float x,float y,float w,float h,float r)
    {
        GraphicsPath p=new GraphicsPath();
        float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    static void Shape(Graphics g,int design)
    {
        bool mini=design!=0;
        Color end=ColorTranslator.FromHtml(design==1?"#667383":(design==2?"#0aa754":"#005DE9"));
        Color top=ColorTranslator.FromHtml(design==1?"#bcc9d8":(design==2?"#52ea95":"#009AFF"));
        if(mini)
        {
            g.FillPath(Brushes.White,Round(6,26,244,195,49));
            using(SolidBrush color=new SolidBrush(end))
            {
                g.FillPath(color,Round(17,37,222,173,37));
                g.FillPath(Brushes.White,Round(0,177,256,50,22));
                g.FillPath(color,Round(9,186,238,30,15));
            }
            if(design==2)
            {
                using(Pen p=new Pen(Color.White,20))
                {
                    p.StartCap=LineCap.Round; p.EndCap=LineCap.Round; p.LineJoin=LineJoin.Round;
                    g.DrawLines(p,new Point[]{new Point(83,112),new Point(116,142),new Point(175,78)});
                }
            }
            else
            {
                using(GraphicsPath m=new GraphicsPath())
                {
                    m.AddBezier(132,62,62,59,60,160,129,161);
                    m.AddBezier(129,161,152,161,176,142,179,119);
                    m.AddBezier(179,119,132,136,109,92,132,62);
                    g.FillPath(Brushes.White,m);
                }
            }
            return;
        }
        using(GraphicsPath mask=Round(6,6,244,244,62))
        {
            g.SetClip(mask);
            using(LinearGradientBrush b=new LinearGradientBrush(new Point(99,1),new Point(165,253),top,end))
                g.FillPath(b,mask);
            using(LinearGradientBrush b=new LinearGradientBrush(new Point(128,4),new Point(128,246),Color.FromArgb(62,255,255,255),Color.FromArgb(15,28,75,215)))
                g.FillPath(b,mask);
            using(Pen rim=new Pen(Color.FromArgb(135,255,255,255),3))
                g.DrawPath(rim,Round(9,9,238,238,59));
            g.ResetClip();
            using(Pen pen=new Pen(Color.White,13))
                g.DrawPath(pen,Round(50,65,156,110,17));
            g.FillPath(Brushes.White,Round(28,176,200,15,7));
            GraphicsPath moon=new GraphicsPath();
            moon.AddBezier(129,87,84,85,83,151,127,151); moon.AddBezier(127,151,146,151,159,137,161,123);
            moon.AddBezier(161,123,130,137,110,105,129,87);
            g.FillPath(Brushes.White,moon);

        }
    }
    static void Build(string path,int design)
    {
        int[] sizes=design==0?new[]{16,20,24,32,40,48,64,128,256}:new[]{16,20,24,32,40,48,64};
        using(MemoryStream body=new MemoryStream())
        using(BinaryWriter ico=new BinaryWriter(File.Create(path)))
        {
            ico.Write((short)0);ico.Write((short)1);ico.Write((short)sizes.Length);
            foreach(int n in sizes)
            {
                using(Bitmap big=new Bitmap(512,512))
                using(Graphics g=Graphics.FromImage(big))
                using(Bitmap pic=new Bitmap(n,n))
                using(Graphics g2=Graphics.FromImage(pic))
                using(MemoryStream encoded=new MemoryStream())
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.ScaleTransform(2,2);Shape(g,design);
                    g2.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g2.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    g2.DrawImage(big,0,0,n,n);
                    if(n>=64) pic.Save(Path.ChangeExtension(path,"png"),ImageFormat.Png);
                    pic.Save(encoded,ImageFormat.Png);
                    ico.Write((byte)n);ico.Write((byte)n);ico.Write((short)0);ico.Write((short)1);ico.Write((short)32);
                    ico.Write((int)encoded.Length);ico.Write(6+sizes.Length*16+(int)body.Length);
                    encoded.WriteTo(body);
                }
            }
            ico.Write(body.ToArray());
        }
    }
    static void Main()
    {
        Build("app.ico",0);Build("gray.ico",1);Build("green.ico",2);
    }
}
