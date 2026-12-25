using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.Globalization;

// Builds an original three-slide Flash input check, without a Flash authoring tool.
class MakeDemo {
    const int W=740,H=420;
    class Bits {
        BinaryWriter b;
        int count,acc;
        public Bits(BinaryWriter w) { b=w; }
        public void Put(int n,int value) {
            for(int i=n-1;i>=0;--i) {
                acc=acc*2+((value>>i)&1);
                if(++count==8) {b.Write((byte)acc);acc=count=0;}
            }
        }
        public void End() { if(count!=0) Put(8-count,0); }
    }
    static byte[] Data(Action<BinaryWriter> fn) {
        using(var ms=new MemoryStream()) {
            using(var b=new BinaryWriter(ms)) fn(b);
            return ms.ToArray();
        }
    }
    static void Tag(BinaryWriter w,int type,byte[] bytes) {
        w.Write((ushort)((type<<6)|Math.Min(63,bytes.Length)));
        if(bytes.Length>=63) w.Write(bytes.Length);
        w.Write(bytes);
    }
    static void Bounds(BinaryWriter b) {
        Bits t=new Bits(b);t.Put(5,15);t.Put(15,0);t.Put(15,W*20);t.Put(15,0);t.Put(15,H*20);t.End();
    }
    static void Quad(BinaryWriter b,int id) {
        b.Write((ushort)(10+id));Bounds(b);
        b.Write(new byte[]{1,0x41});b.Write((ushort)id);
        Bits t=new Bits(b);
        t.Put(1,1); t.Put(5,22);t.Put(22,20<<16);t.Put(22,20<<16);t.Put(6,0);t.End();
        b.Write(new byte[]{0,0x10});
        t.Put(6,4);t.Put(1,1);
        for(int i=0;i<4;i++) {
            t.Put(2,3);t.Put(4,13);t.Put(1,0);t.Put(1,i%2);
            t.Put(15,(i<2?20:-20)*(i%2==0?W:H));
        }
        t.Put(6,0);t.End();
    }
    static void Text(DrawingContext d,string caption,double x,double y,double size,Brush ink,string family) {
        d.DrawText(new FormattedText(caption,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(family),size,ink,1.0),new Point(x,y));
    }
    static byte[] Slide(int n) {
        DrawingVisual v=new DrawingVisual();
        using(var d=v.RenderOpen()) {
            var paper=new SolidColorBrush(Color.FromRgb(247,243,233));
            var label=new SolidColorBrush(Color.FromRgb(164,53,35));
            var ink=new SolidColorBrush(Color.FromRgb(30,59,57));
            d.DrawRectangle(paper,null,new Rect(0,0,W,H));
            d.DrawImage(Scenery.Draw(n),new Rect(30,30,280,360));
            Text(d,"本地播放测试     /     0"+n+"   —   03",350,82,16,label,"Microsoft YaHei UI");
            Text(d,new[]{"","远山听瀑","落日城关","云上楼阁"}[n],345,133,47,ink,"KaiTi");
            Text(d,n==1?"已载入本地 SWF，点击画面测试交互。":n==2?"点击响应正常，再点一次切换场景。":"测试完成，关闭窗口即可返回启动器。",350,219,17,ink,"Microsoft YaHei UI");
            Text(d,"原创测试画面  ·  不含游戏内容",350,269,14,Brushes.DimGray,"Microsoft YaHei UI");
            Text(d,n==3?"重新测试  →":"下一幅  →",350,325,19,label,"Microsoft YaHei UI");
        }
        var img=new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);img.Render(v);
        var jpg=new JpegBitmapEncoder{QualityLevel=95};jpg.Frames.Add(BitmapFrame.Create(img));
        using(var ms=new MemoryStream()){jpg.Save(ms);return ms.ToArray();}
    }
    [STAThread] public static void Main() {
        DrawingVisual logo=new DrawingVisual();
        using(var dc=logo.RenderOpen()) {
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(171,57,41)),null,new Rect(1,1,126,126),26,26);
            Text(dc,"梦",10,5,108,Brushes.FloralWhite,"KaiTi");
        }
        var image=new RenderTargetBitmap(128,128,96,96,PixelFormats.Pbgra32);image.Render(logo);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var ms=new MemoryStream()){
            png.Save(ms);
            File.WriteAllBytes(@"source\logo.ico",Data(b=>{
                b.Write(new byte[]{0,0,1,0,1,0,128,128,0,0,1,0,32,0});
                b.Write((int)ms.Length);b.Write(22);b.Write(ms.ToArray());
            }));
        }
        byte[] body=Data(w=>{
            Bounds(w);w.Write((ushort)(24<<8));w.Write((ushort)3);
            Tag(w,9,new byte[]{247,243,233});
            for(int i=1;i<=3;i++) {
                Tag(w,21,Data(b=>{b.Write((ushort)i);b.Write(Slide(i));}));
                Tag(w,32,Data(b=>Quad(b,i)));
            }
            for(int i=1;i<=3;i++) {
                if(i!=1) Tag(w,28,new byte[]{1,0});
                Tag(w,26,new byte[]{6,1,0,(byte)(10+i),0,0});
                byte[] msg=Encoding.ASCII.GetBytes("OFFLINE_CHECK_"+i);
                Tag(w,12,Data(b=>{
                    b.Write(new byte[]{0x96,(byte)(msg.Length+2),0,0});b.Write(msg);b.Write(new byte[]{0,0x26,7});
                    // Named AVM1 timeline handler. The function body follows the DefineFunction header.
                    byte[] name=Encoding.ASCII.GetBytes("onMouseDown");
                    b.Write(new byte[]{0x9B,(byte)(name.Length+5),0});b.Write(name);
                    b.Write(new byte[]{0,0,0,6,0,0x81,2,0,(byte)(i%3),0,0,0});
                }));
                Tag(w,1,new byte[0]);
            }
            Tag(w,0,new byte[0]);
        });
        Directory.CreateDirectory("runtime");
        File.WriteAllBytes(@"runtime\check.swf",Data(b=>{b.Write(new byte[]{70,87,83,8});b.Write(body.Length+8);b.Write(body);}));
    }
}
