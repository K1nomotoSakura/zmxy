using System;
using System.Windows;
using System.Windows.Media;

// Three original landscape illustrations. All coordinates are in the 980 x 354 design space.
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
            for(int i=0;i<980;i++) {
                double v=(double)i*(ys.Length-1)/980;
                int p=(int)v;
                n=n*0.83+(rnd.NextDouble()-.5)*rough;
                c.LineTo(new Point(i,ys[p]+(ys[p+1]-ys[p])*(v-p)+n),true,false);
            }
            c.LineTo(new Point(982,ys[ys.Length-1]),true,false);
            c.LineTo(new Point(982,365),true,false);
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
            double x=rand.Next(-20,1000), h=rand.Next(y,y+34);
            d.DrawEllipse(b,null,new Point(x,h),rand.Next(12,76),rand.NextDouble()*1.2+.2);
        }
    }
    // Letterbox and chapter thumbnails use the same drawing, at different crops.
    public static DrawingImage Draw(int chapter) {
        var art=new DrawingGroup();
        Random rand=new Random(551+chapter);
        bool sea=chapter==1, fire=chapter==2;
        using(var d=art.Open()){
            d.PushClip(new RectangleGeometry(new Rect(0,0,980,354)));
            Brush deep=Ink(fire?"321521":sea?"113737":"072D33");
            Brush night=Ink(fire?"221321":sea?"0B292E":"07242A");
            Brush gold=Ink(fire?"FFD681":"FFDF9F");
            d.DrawRectangle(fire?Fade("551A36","FC9B57"):sea?Fade("367D85","FAE5AE"):Fade("105762","F1D5A1"), null,new Rect(0,0,980,354));
            var glow=new RadialGradientBrush(Color.FromArgb(130,255,222,159),Colors.Transparent);
            d.DrawEllipse(glow,null,new Point(763,130),352,320);
            for(int i=0;i<150;i++) Dot(d,Ink("99F7DB9B"),rand.Next(980),rand.Next(134),rand.NextDouble());
            double cx=sea?770:fire?711:742,cy=122;
            for(int r=162;r>90;r-=4) Dot(d,Ink("07FFF1C1"),cx,cy,r);
            d.DrawEllipse(Fade("FFF6CF","FFCA84"),null,new Point(cx,cy),90,90);
            if(fire) Dot(d,Ink("BD4424"),cx,cy,83);
            d.DrawEllipse(null,new Pen(Ink("55FEE3A9"),1),new Point(cx,cy),102,102);
            Mist(d,rand,83,43);
            Ridge(d,rand,fire?Fade("963137","FF9758"):Fade("4A8686","EED6AC"),new[]{103,135,92,164,136,106,180,151,207,184,214,159,102,172,155},8);
            Mist(d,rand,180,56);
            Brush mid=Ink(fire?"A93B36":sea?"367471":"2F666B");
            Tower(d,572,210,.53,3,mid,gold);
            Tower(d,884,190,.47,3,mid,gold);
            Ridge(d,rand,fire?Fade("5C1E38","C04F38"):Fade("114950","79AB9B"),new[]{109,169,150,198,142,116,162,215,184,214,242,220,160,94},6);
            var fog=Fade("00FEEBBA",fire?"FFA768":"EFCF98");
            d.DrawRectangle(fog,null,new Rect(0,197,980,112));
            Mist(d,rand,220,140);
            // Bird silhouettes in the negative space beside the sun.
            for(int i=0;i<8;i++){
                double k=1.1-i*.09;
                d.PushTransform(new TranslateTransform(520+18*i,62+15*Math.Sin(i*1.35)-i*3));
                d.PushTransform(new ScaleTransform(k,k));
                Shape(d,deep,"M-11,-5 Q-4,-5 0,0 Q4,-6 11,-6 Q5,-4 0,3 Q-5,-3 -11,-5");
                d.Pop();d.Pop();
            }
            if(fire){
                Shape(d,deep,"M606,244 L635,154 810,154 848,244 762,244 761,215 C761,172 694,172 694,215 L694,244 Z");
                Roof(d,deep,gold,724,152,238);
                Tower(d,724,148,1.24,2,deep,gold);
                for(int x=631;x<=820;x+=186){
                    d.DrawLine(new Pen(gold,1),new Point(x,156),new Point(x,205));
                    d.DrawEllipse(Ink("E4441B"),null,new Point(x,187),9,14);
                    Dot(d,gold,x,187,5);
                }
                Shape(d,deep,"M502,354 L550,247 675,232 696,227 560,354 Z M765,227 L958,230 980,354 918,354 Z");
                for(int i=0;i<16;i++){
                    double h=i*2+i*i*.4;
                    d.DrawRectangle(deep,null,new Rect(694-h*1.1,228+h,70+h*2.5,1+i*.31));
                }
            }else{
                if(sea){
                    Tower(d,651,224,.84,2,deep,gold);
                    Tree(d,rand,deep,739,227,-1.2);
                }else{
                    Tower(d,750,218,1.15,5,deep,gold);
                    Shape(d,deep,"M773,238 L800,218 819,216 841,218 850,215 857,223 849,235 847,255 857,276 864,282 841,305 803,280 Z");
                    Tower(d,824,221,.78,3,deep,gold);
                    Tower(d,663,220,.93,2,deep,gold);
                    Tower(d,599,243,.68,2,deep,gold);
                }
                Ridge(d,rand,deep,new[]{202,188,245,235,244,275,272,295,289,241,210,211,222,287,265,213},6);
                if(sea){
                    Shape(d,Fade("D1F7D4","5CA4A3"),"M718,216 Q767,208 794,349 L750,355 Q752,216 718,216");
                    Stroke(d,Ink("E7F5D0"),1.5,"M720,217 Q764,218 780,352 M730,217 Q758,222 759,332");
                }
                d.DrawRectangle(Fade("006CA296","CF6DA69E"),null,new Rect(0,214,980,140));
                Mist(d,rand,250,118);
            }
            Tree(d,rand,deep,538,313,-1.12);
            Tree(d,rand,deep,916,264,1.43);
            Ridge(d,rand,night,new[]{268,216,252,176,240,277,266,235,290,327,301,325,332,304,265,202},7);
            Tree(d,rand,night,958,239,-2.15);
            Tree(d,rand,night,463,281,1.5);
            var wash=new LinearGradientBrush{EndPoint=new Point(1,0)};
            wash.GradientStops.Add(new GradientStop(((SolidColorBrush)night).Color,0));
            wash.GradientStops.Add(new GradientStop(((SolidColorBrush)night).Color,.30));
            wash.GradientStops.Add(new GradientStop(Color.FromArgb(0,8,35,41),.62));
            d.DrawRectangle(wash,null,new Rect(0,0,980,354));
            var goldSpeck=Ink("B4F2BF71");
            for(int i=0;i<155;i++)Dot(d,goldSpeck,rand.Next(348,980),rand.Next(233,354),rand.NextDouble()*1.5);
            var speck=Ink("21FFF0CE");
            for(int i=0;i<6500;i++)Dot(d,speck,rand.Next(980),rand.Next(354),rand.NextDouble()*.61);
            d.Pop();
        }
        art.Freeze();
        return new DrawingImage(art);
    }
}
