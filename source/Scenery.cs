using System;
using System.Windows;
using System.Windows.Media;

// Three original landscape illustrations. All coordinates are in the 280 x 360 design space.
static class Scenery {
    static Brush Ink(string color) {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+color));
    }
    static Brush Fade(string a, string b) {
        return new LinearGradientBrush(((SolidColorBrush)Ink(a)).Color,((SolidColorBrush)Ink(b)).Color,90);
    }
    static void Shape(DrawingContext d, Brush b, string path) {
        d.DrawGeometry(b,null,Geometry.Parse(path));
    }
    static void Dot(DrawingContext d, Brush b, double x,double y,double r) {
        d.DrawEllipse(b,null,new Point(x,y),r,r);
    }
    static void Stroke(DrawingContext d, Brush b,double w,string path) {
        d.DrawGeometry(null,new Pen(b,w),Geometry.Parse(path));
    }
    static void Ridge(DrawingContext d, Random rnd, Brush b, int[] ys, double rough) {
        var g = new StreamGeometry();
        using(var c=g.Open()) {
            c.BeginFigure(new Point(0,365),true,true);
            double n=0;
            for(int i=0;i<280;i++) {
                double v=(double)i*(ys.Length-1)/280;
                int p=(int)v;
                n=n*0.83+(rnd.NextDouble()-.5)*rough;
                c.LineTo(new Point(i,ys[p]+(ys[p+1]-ys[p])*(v-p)+n),true,false);
            }
            c.LineTo(new Point(282,ys[ys.Length-1]),true,false);
            c.LineTo(new Point(282,365),true,false);
        }
        d.DrawGeometry(b,null,g);
    }
    static void Roof(DrawingContext d, Brush ink, Brush gold, double x,double y,double w) {
        d.PushTransform(new TranslateTransform(x,y));
        d.PushTransform(new ScaleTransform(w/100,w/100));
        Shape(d,ink,"M-50,-6 Q-39,3 -6,-12 L0,-17 6,-12 Q39,3 50,-6 L45,1 33,5 31,9 -31,9 -33,5 -45,1 Z");
        Stroke(d,gold,1.15,"M-50,-6 Q-39,3 -6,-12 L0,-17 6,-12 Q39,3 50,-6 M-42,1 Q0,5 42,1");
        for(int i=-3;i<=3;i++) Stroke(d,gold,.48,"M"+i*6+",-6 L"+i*10+",2");
        d.Pop(); d.Pop();
    }
    static void Tower(DrawingContext d, double x, double y, double s, int floors, Brush ink,Brush gold) {
        d.PushTransform(new TranslateTransform(x,y));
        d.PushTransform(new ScaleTransform(s,s));
        for(int i=0;i<floors;i++) {
            double w=96-i*9;
            d.DrawRectangle(ink,null,new Rect(-w*.30,-28,w*.60,31));
            for(int j=-2;j<=2;j++)
                d.DrawRectangle(gold,null,new Rect(j*w*.11-1.8,-17,3.6,11));
            Roof(d,ink,gold,0,-27,w);
            d.PushTransform(new TranslateTransform(0,-26));
        }
        Stroke(d,ink,1.5,"M0,-36 L0,-6");
        for(int i=0;i<4;i++) Dot(d,ink,0,-16-i*4,3.5-i*.6);
        for(int i=0;i<floors+2;i++) d.Pop();
    }
    static void Tree(DrawingContext d, Random rand, Brush b, double x, double y, double scale) {
        d.PushTransform(new TranslateTransform(x,y));
        d.PushTransform(new ScaleTransform(scale,Math.Abs(scale)));
        Shape(d,b,"M-4,0 Q6,-18 -5,-32 L7,-51 2,-66 9,-51 -1,-32 Q12,-10 4,0 Z");
        for(int i=0;i<5;i++) {
            int k=(i%2==0?1:-1);
            double px=(i>2?5:0)+k*(28-i*6), py=-25-i*10;
            d.DrawLine(new Pen(b,2), new Point(i>2?5:0,py+8), new Point(px,py));
            for(int j=0;j<46;j++) {
                double delta=rand.NextDouble()*2-1;
                d.DrawEllipse(b,null,new Point(px+delta*(19-i*2),py+Math.Abs(delta)*3-rand.NextDouble()*5),rand.NextDouble()*5+1,rand.NextDouble()*2+1);
            }
        }
        d.Pop();d.Pop();
    }
    static void Mist(DrawingContext d, Random rand, int y,int count) {
        Brush b=Ink("32FFF2CF");
        for(int j=0;j<count;j++) {
            double x=rand.Next(-20,300), h=rand.Next(y,y+34);
            d.DrawEllipse(b,null,new Point(x,h),rand.Next(12,76),rand.NextDouble()*1.2+.2);
        }
    }
    public static DrawingImage Draw(int chapter) {
        var art=new DrawingGroup();
        Random rand=new Random(150+chapter);
        using(var d=art.Open()) {
            d.PushClip(new RectangleGeometry(new Rect(0,0,280,360),8,8));
            bool sea=chapter==1, fire=chapter==2;
            Brush dark=Ink(sea?"123B40":fire?"391722":"172745");
            Brush night=Ink(sea?"092B31":fire?"220F1A":"0B1834");
            Brush gold=Ink("FFE3A1");
            d.DrawRectangle(sea?Fade("62ADAB","FFF2C0"):fire?Fade("762739","FFB15E"):Fade("193169","DFACBC"),null,new Rect(0,0,280,220));
            int cx=sea?168:fire?140:111;
            for(int r=72;r>48;r-=3) Dot(d,Ink("09FFE8A3"),cx,85,r);
            Dot(d,sea?Ink("FFF3CD"):fire?Ink("FFBD64"):Ink("FFF1CD"),cx,85,46);
            if(fire) Dot(d,Ink("9F3434"),140,85,40);
            if(!sea) for(int i=0;i<66;i++) Dot(d,gold,rand.Next(280),rand.Next(114),rand.NextDouble()*.8);
            Mist(d,rand,67,19);
            Ridge(d,rand,Ink(sea?"6FA7A0":fire?"B64E3E":"847EAA"),new[]{132,110,129,102,146,134,164,119,139,98,126,100},4);
            if(sea) {
                Ridge(d,rand,Fade("347B7F","B6D0AA"),new[]{88,105,143,167,129,171,186,174,155,131,112,84},6);
                Mist(d,rand,151,26);
                Ridge(d,rand,Fade("1E575A","70A394"),new[]{122,97,133,130,137,189,190,196,173,165,184,122},5);
                Tower(d,62,132,.41,3,dark,gold);
                Shape(d,Fade("C7EBD9","76ACA3"),"M85,135 Q105,139 113,172 L122,234 97,235 Q100,153 85,135");
                Stroke(d,Ink("E6F4D6"),1.4,"M85,135 Q110,140 115,210 M89,139 Q105,147 106,190");
                for(int i=0;i<4;i++) {
                    d.PushTransform(new TranslateTransform(122+i*14,63+Math.Sin(i*2)*10));
                    d.PushTransform(new ScaleTransform(1-i*.13,1-i*.13));
                    Shape(d,dark,"M-9,-3 Q-3,-3 0,0 Q3,-5 10,-5 Q4,-4 0,3 Q-3,-1 -9,-3");
                    d.Pop();d.Pop();
                }
                Mist(d,rand,199,42);
                Tree(d,rand,dark,240,193,-1.12);
                Ridge(d,rand,dark,new[]{160,179,197,243,239,210,190,156},5);
                Tree(d,rand,night,24,204,.95);
            } else if(fire) {
                Ridge(d,rand,Fade("802232","E57140"),new[]{94,144,129,155,195,187,143,156,98},5);
                for(int x=0;x<=280;x+=35) if(x<80 || x>200)
                    Tower(d,x,184,.42+(x%3)*.08,3,Ink("682432"),gold);
                Mist(d,rand,171,22);
                Shape(d,dark,"M0,162 L55,188 225,188 280,159 280,360 0,360 Z");
                Shape(d,Fade("FFAD53","AE2829"),"M118,187 Q140,190 162,187 L250,295 30,295 Z");
                for(int i=0;i<15;i++){
                    double h=i+i*i*.36;
                    d.DrawRectangle(dark,null,new Rect(117-h*.8,190+h,46+h*1.6,.7+i*.28));
                }
                Shape(d,night,"M84,195 L89,117 191,117 196,195 164,195 162,164 C162,133 118,133 118,164 L116,195 Z");
                Roof(d,night,gold,140,121,159);
                Tower(d,140,116,.82,1,night,gold);
                for(int x=78;x<=202;x+=124){
                    d.DrawLine(new Pen(night,1),new Point(x,121),new Point(x,163));
                    d.DrawEllipse(Ink("FF6732"),null,new Point(x,142),6,9);
                    Dot(d,gold,x,142,3);
                    d.DrawRectangle(gold,null,new Rect(x-1,152,2,7));
                }
                for(int i=0;i<82;i++) Dot(d,gold,rand.Next(280),rand.Next(161,266),rand.NextDouble()*1.2);
            } else {
                Ridge(d,rand,Fade("40548B","D2B4C4"),new[]{162,141,176,161,181,136,169,105,148},5);
                Tower(d,46,180,.64,3,Ink("39497C"),gold);
                Tower(d,231,153,.45,3,Ink("39497C"),gold);
                Tower(d,148,164,.87,4,dark,gold);
                Tower(d,102,174,.61,2,dark,gold);
                Tower(d,198,176,.64,2,dark,gold);
                Shape(d,dark,"M46,183 L102,166 159,157 257,186 165,252 88,234 Z");
                for(int i=0;i<3;i++){
                    Brush b=Ink(i==0?"F6D7BD":i==1?"ABA6C5":"52638F");
                    for(int x=-12;x<320;x+=14) Dot(d,b,x,200+Math.Sin(x*.033+i)*12+i*16,rand.Next(13,34));
                    d.DrawRectangle(b,null,new Rect(0,208+i*16,280,80));
                }
                Mist(d,rand,198,36);
                Ridge(d,rand,dark,new[]{169,204,244,266,246,213,188},4);
                Tree(d,rand,night,262,211,-.83);
            }
            Ridge(d,rand,night,new[]{205,234,252,272,259,217,206},4);
            if(fire) d.DrawRectangle(Fade("00220F1A","220F1A"),null,new Rect(0,199,280,43));
            if(fire) d.DrawRectangle(night,null,new Rect(0,242,280,118));
            d.DrawRectangle(Fade("00000000",sea?"08272B":fire?"230E17":"0A1530"),null,new Rect(0,203,280,157));
            // Light paper grain
            Brush fleck=Ink("22FFF7E0");
            for(int i=0;i<2200;i++) Dot(d,fleck,rand.Next(280),rand.Next(360),rand.NextDouble()*.48);
            d.Pop();
        }
        art.Freeze();
        return new DrawingImage(art);
    }
}
