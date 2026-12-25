using System;
using System.Windows;
using System.Windows.Media;
using System.Globalization;
using System.Collections.Generic;

// All control art is drawn directly from primitives and responds to live inputs.
internal static class Paint
{
    static readonly Dictionary<string,Brush> colors=new Dictionary<string,Brush>();
    static readonly Dictionary<string,Geometry> shapes=new Dictionary<string,Geometry>();
    public static Brush B(string code)
    {
        Brush b;if(colors.TryGetValue(code,out b))return b;
        b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(code));b.Freeze();colors.Add(code,b);return b;
    }
    public static LinearGradientBrush Grad(string a,string b,double degrees)
    {
        var p=new LinearGradientBrush(((SolidColorBrush)B(a)).Color,((SolidColorBrush)B(b)).Color,degrees);
        p.Freeze();return p;
    }
    public static Pen Line(string c,double w)
    {
        var p=new Pen(B(c),w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        p.Freeze();return p;
    }
    public static Geometry Geo(string path)
    {
        Geometry g;if(shapes.TryGetValue(path,out g))return g;
        g=Geometry.Parse(path);g.Freeze();shapes.Add(path,g);return g;
    }
    public static void Label(DrawingContext d,string text,double x,double y,double size,string color)
    {
        var ft=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),size,B(color),1.0);
        d.DrawText(ft,new Point(x-ft.Width/2,y-ft.Height/2));
    }

    public static readonly string[] Icons={
      "M20 2 L25 14 38 20 25 25 20 38 15 25 2 20 15 15 Z M20 2 L20 13 15 15 M38 20 L27 20 25 14 M20 38 L20 27 25 25 M2 20 L13 20 15 25 M16.8 20 A3.2 3.2 0 1 0 23.2 20 A3.2 3.2 0 1 0 16.8 20",
      "M16 26 L32 10 M29 7 L35 13 M23 5 Q35 3 36 15 Q38 26 27 28 L30 21 M23 5 L18 12 25 10 M16 26 C6 17 2 25 7 32 Q10 37 17 33 L21 29 M5 35 L10 30",
      "M15 8 L26 8 25 14 Q34 17 32 28 Q31 35 20 36 Q9 35 8 27 Q7 17 16 14 Z M13 5 L28 5 M12 19 L19 25 28 18 M19 25 L22 32 M4 15 L10 12 M30 10 L36 7",
      "M6 35 L27 9 31 12 11 37 Z M18 11 L26 3 Q31 8 38 9 Q38 21 28 26 L25 19 29 15 M6 29 L14 36 M14 20 L21 25",
      "M3 36 L11 27 M7 22 L18 33 M12 25 L31 5 37 3 35 11 16 29 Z M18 22 L31 10 M21 33 L36 23 M5 14 L14 5",
      "M4 18 A16 16 0 0 1 18 4 M22 4 A16 16 0 0 1 36 18 M36 22 A16 16 0 0 1 22 36 M18 36 A16 16 0 0 1 4 22 M20 8 L23 17 32 20 23 23 20 32 17 23 8 20 17 17 Z",
      "M4 5 L12 9 30 27 M7 14 L13 8 M35 5 L28 9 9 28 M27 9 L33 15 M5 23 L15 33 M25 33 L35 23 M4 34 L10 28 M30 28 L36 34 M20 3 L20 10",
      "M20 3 L35 9 33 23 Q29 32 20 37 Q11 32 7 23 L5 9 Z M20 9 L23 17 30 19 23 22 20 30 17 22 10 19 17 17 Z",
      "M20 3 L24 13 34 7 29 17 38 21 28 24 32 35 22 28 17 38 14 27 4 31 10 22 2 16 13 16 12 6 19 13 Z M20 17 L23 20 20 23 17 20 Z",
      "M6 15 L34 15 M6 25 L34 25 M9 10 L2 20 9 30 M31 10 L38 20 31 30 M15 12 L12 28 M21 12 L18 28 M27 12 L24 28",
      "M20 35 L6 21 C-7 6 11 -2 20 11 C30 -2 46 8 34 21 Z M4 17 L13 17 17 12 22 25 26 17 36 17",
      "M5 33 L14 24 M8 21 L18 31 M12 25 L31 6 36 4 34 10 16 28 M12 4 L14 11 M3 13 L10 15 M25 24 L33 27 M21 30 L22 37",
      "M17 3 L23 3 M20 3 L9 28 M20 3 L30 27 M5 23 Q17 39 36 22 M29 21 L36 22 36 29 M7 29 A3 3 0 1 0 13 29 A3 3 0 1 0 7 29",
      "M5 18 L35 18",
      "M8 22 Q2 13 8 6 Q14 2 17 11 L18 22 Z M9 26 H18 V32 Q14 37 10 32 Z M24 14 Q20 6 28 3 Q36 4 33 15 L32 18 L25 18 Z M25 22 H32 V27 Q28 31 25 27 Z",
      "M18 14 L25 10 L31 17 L38 14 M26 11 L20 22 L29 26 L23 37 M20 22 L14 31 L4 30 M4 12 H13 M1 19 H11 M24 5 A4 4 0 1 0 32 5 A4 4 0 1 0 24 5",
      "M5 34 H36 M10 26 L17 14 L26 17 L33 25 L37 22 M16 15 L22 26 L14 31 M10 26 L4 29 M23 9 A4 4 0 1 0 31 9 A4 4 0 1 0 23 9",
      "M3 9 H37 M3 15 H10 M30 15 H37 M11 20 V6 Q13 2 16 7 V17 M16 12 L17 4 Q20 1 21 5 V16 M21 11 L22 5 Q25 2 26 6 V19 M26 12 Q31 9 31 14 V24 L26 32 V37 M11 36 V32 L4 22 Q3 16 7 18 L12 23",
      "M4 32 L11 20 L28 5 L35 4 L34 11 L19 27 L8 34 Z M8 20 L21 33 M18 20 L31 8 M6 8 L12 13 M16 2 L17 9 M2 17 L8 18 M32 24 L32 36 M26 30 L38 30",
      "M20 29 V4 M9 15 L20 4 31 15 M5 31 L9 26 M35 31 L31 26 M6 36 H34",
      "M20 3 V26 M9 15 L20 26 31 15 M3 33 H37 M3 22 L8 27 M37 22 L32 27",
      "M5 35 L12 23 26 9 31 14 17 28 Z M21 8 L32 19 M29 10 L36 3 M6 8 L15 8 M6 8 V17 M7 9 L15 17 M27 27 H36 M27 33 H33",
      "M14 4 H26 L24 10 Q35 15 28 21 Q37 27 31 34 Q20 41 9 34 Q3 27 12 21 Q5 15 16 10 Z M12 21 H28 M11 28 Q16 24 20 28 Q24 32 29 28 M12 4 H28",
      "M4 12 H33 L26 5 M33 12 L26 19 M36 28 H7 L14 21 M7 28 L14 35 M20 16 L24 20 20 24 16 20 Z"
    };
}
internal sealed class ControllerArt:FrameworkElement
{
    static readonly Brush shell=Paint.Grad("#FFFDFC","#A7B2BB",87),rim=Paint.Grad("#555D66","#14171B",90),
        matte=Paint.Grad("#424951","#1C2128",80),plate=Paint.Grad("#32383F","#14181F",95);
    static Brush B(string c){return Paint.B(c);}
    static Pen P(string c,double w){return Paint.Line(c,w);}
    static Geometry G(string s){return Paint.Geo(s);}
    public Cue CueID;
    public PadState Pad;
    public bool Live,Ready,Keys;
    public SenseFrame Pulse;
    void Key(DrawingContext d,int mask,double x,double y,string s,string color)
    {
        bool on=Pad.Held(mask);
        d.DrawEllipse(B("#53616E"),null,new Point(x,y+1),10,10);
        d.DrawEllipse(on?B("#FFF2D3"):Paint.Grad("#FBFBF8","#C3CFD8",90),P(on?"#BE7F40":"#B8BEC3",1),new Point(x,y),9.1,9.1);
        d.PushTransform(new TranslateTransform(x,y));
        d.DrawGeometry(null,P(on?"#A96825":color,1.55),G(s));
        d.Pop();
    }
    void Stick(DrawingContext d,int mask,double x,int q,int r)
    {
        double dx=Ready?(q-128)/19.0:0,dy=Ready?(r-128)/19.0:0;
        d.DrawEllipse(B("#0D1115"),P("#59616B",1.6),new Point(x,131),23,23);
        d.DrawEllipse(matte,P("#0F1319",1.3),new Point(x+dx,131+dy),18.7,18.7);
        d.DrawEllipse(plate,P(Pad.Held(mask)?"#F7C88D":"#626B72",1.5),new Point(x+dx,131+dy),15.9,15.9);
        d.DrawEllipse(null,P("#2E3438",1.5),new Point(x+dx,131+dy),13,13);
    }
    void Shoulder(DrawingContext d,bool left)
    {
        bool chosen=left?FeelBank.Left(CueID):FeelBank.IsAction(CueID)&&CueID!=Cue.Hook;
        chosen=chosen&&!Keys;
        bool act=left?(Pulse.L2.On||Pad.L2>15):(Pulse.R2.On||Pad.R2>15);
        string hue=left?"#71D6C3":"#F3B879";
        string edge=act||chosen?hue:"#62707A";
        if(!left)d.PushTransform(new MatrixTransform(-1,0,0,1,500,0));
        d.DrawGeometry(act?B(hue):chosen?Paint.Grad(hue,"#464952",85):rim,P(edge,1.35),
            G("M119 32 L125 16 Q127 8 158 8 L170 9 Q178 10 180 23 L181 37 Z"));
        d.DrawGeometry(Pad.Held(left?PadState.L1:PadState.R1)?B(hue):matte,P("#59616A",1.2),
            G("M110 48 Q112 27 129 24 Q151 18 180 22 L187 43 Z"));
        d.DrawGeometry(null,P(edge,1.0),G("M68 18 L101 18 114 23"));
        d.DrawEllipse(B(edge),null,new Point(114,23),2,2);
        if(!left)d.Pop();
        Paint.Label(d,left?"L2":"R2",left?51:449,18,14,act||chosen?hue:"#93A0AA");
    }
    void Glow(DrawingContext d,double x,double y,double w,double h,string accent,double opacity)
    {
        var glow=new RadialGradientBrush(((SolidColorBrush)B(accent)).Color,Color.FromArgb(0,35,45,53));
        glow.Opacity=opacity;
        d.DrawEllipse(glow,null,new Point(x,y),w,h);
    }
    protected override void OnRender(DrawingContext d)
    {
        double s=Math.Min(ActualWidth/500,ActualHeight/219);
        if(s<=0)return;
        d.PushTransform(new TranslateTransform((ActualWidth-500*s)/2,(ActualHeight-219*s)/2));
        d.PushTransform(new ScaleTransform(s,s));
        Glow(d,250,107,246,115,"#577386",0.26);
        d.DrawEllipse(null,P("#2034414D",1),new Point(250,109),222,81);
        d.DrawEllipse(null,P("#23556471",1),new Point(250,109),202,61);
        for(int j=1;j<=9;j++){
            double y=46+j*14;
            d.DrawLine(P("#39434A",1),new Point(28,y),new Point(j%3==0?38:32,y));
            d.DrawLine(P("#39434A",1),new Point(472,y),new Point(j%3==0?462:468,y));
        }
        Glow(d,251,178,200,40,"#000000",0.65);
        Shoulder(d,true);Shoulder(d,false);
        var hull=G("M250 36 Q195 35 172 31 Q130 24 110 44 C76 79 60 181 78 202 C92 219 105 209 120 190 C142 159 152 143 185 148 L315 148 C348 143 358 159 380 190 C395 209 408 219 422 202 C440 181 424 79 390 44 Q370 24 328 31 Q305 35 250 36 Z");
        d.PushTransform(new TranslateTransform(0,3));d.DrawGeometry(B("#68737C"),P("#141B21",3),hull);d.Pop();
        d.DrawGeometry(shell,P("#D1D9DB",1),hull);
        for(int half=0;half<2;half++)
        {
            if(half==1)d.PushTransform(new MatrixTransform(-1,0,0,1,500,0));
            d.DrawGeometry(Paint.Grad("#7C8996","#EFF2F3",8),null,G("M107 48 Q87 104 91 157 Q93 206 109 202 Q88 221 76 200 C62 174 79 78 107 48"));
            d.DrawGeometry(B("#929FA9"),null,G("M111 201 Q132 166 130 154 Q123 125 156 103 L201 136 153 152 Q136 161 111 201"));
            if(half==1)d.Pop();
        }
        d.DrawGeometry(plate,P("#2F3945",1.4),G("M164 35 Q181 58 172 86 C162 105 128 112 133 148 L115 196 Q141 160 155 154 Q171 147 179 154 Q202 173 222 149 L278 149 Q298 173 321 154 Q329 147 345 154 Q359 160 385 196 L367 148 C372 112 338 105 328 86 Q319 58 336 35 Q250 44 164 35"));
        d.DrawGeometry(null,P(Ready?"#6BCDDC":"#869199",2.5),G("M171 37 L186 94 Q188 101 197 102 M329 37 L314 94 Q312 101 303 102"));
        d.DrawGeometry(Pad.Held(PadState.Touch)?B("#FFC98A"):Paint.Grad("#F6F7F7","#BFC9D0",91),P("#313B45",1),
            G("M176 35 Q250 39 324 35 Q327 34 326 43 L313 88 Q311 96 299 96 L201 96 Q189 96 187 88 L174 43 Q173 34 176 35"));
        for(int i=0;i<5;i++)for(int j=0;j<17;j++)d.DrawEllipse(B("#496D808D"),null,new Point(202+6*j,54+6*i),0.65,0.65);
        for(int i=0;i<3;i++)for(int j=0;j<9-2*i;j++)d.DrawEllipse(B("#737D85"),null,new Point(234+4*j+i*4,103+i*3),0.84,0.84);
        for(int i=0;i<4;i++)
        {
            d.PushTransform(new RotateTransform(90*i,130,79));
            int m=new int[]{PadState.Up,PadState.Right,PadState.Down,PadState.Left}[i];
            d.DrawGeometry(Pad.Held(m)?B("#FBE0A7"):Paint.Grad("#F4F7F6","#B3BDC7",90),P(Pad.Held(m)?"#B57836":"#89949E",1.2),
                G("M122 67 L122 58 Q122 54 127 54 L133 54 Q138 54 138 58 L138 67 130 76 Z"));
            d.DrawGeometry(B("#727D85"),null,G("M130 57 L134 62 126 62 Z"));
            d.Pop();
        }
        Key(d,PadState.Triangle,369,59,"M0 -5 L5 4 -5 4 Z","#538E87");
        Key(d,PadState.Cross,369,99,"M-4 -4 L4 4 M4 -4 L-4 4","#567EAA");
        Key(d,PadState.Circle,389,79,"M0 -5 A5 5 0 1 0 0 5 A5 5 0 1 0 0 -5","#BD6562");
        Key(d,PadState.Sq,349,79,"M-4 -4 L4 -4 4 4 -4 4 Z","#A96390");
        Stick(d,PadState.L3,199,Pad.LX,Pad.LY);Stick(d,PadState.R3,301,Pad.RX,Pad.RY);
        d.DrawRoundedRectangle(Pad.Held(PadState.Create)?B("#E2A75B"):B("#414951"),null,new Rect(156,45,5,14),2,2);
        d.DrawRoundedRectangle(Pad.Held(PadState.Options)?B("#E2A75B"):B("#414951"),null,new Rect(339,45,5,14),2,2);
        d.DrawGeometry(B("#B8C0C6"),null,G("M249 115 L253 121 260 124 253 127 250 134 246 127 240 124 246 121 Z"));
        d.DrawRoundedRectangle(B("#626B74"),null,new Rect(244,139,12,3.4),1,1);
        if(Pulse.Low>0)Glow(d,106,163,71,65,"#54E6CF",0.78*Pulse.Low/255);
        if(Pulse.High>0)Glow(d,394,163,71,65,"#FFAC54",0.78*Pulse.High/255);
        d.Pop();d.Pop();
    }
}
internal sealed class SignalGraph:FrameworkElement
{
    public FeelBank Bank;
    public Cue Kind;
    public int Variant;
    public double Progress;
    public bool Live;
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight,mid=h/2;
        if(w<=1||h<=1||Bank==null)return;
        int length=Math.Max(1,Bank.Length(Kind));
        for(int i=1;i<12;i++)d.DrawLine(Paint.Line("#283239",0.65),new Point(w*i/12,4),new Point(w*i/12,h-4));
        d.DrawLine(Paint.Line("#3C474E",0.85),new Point(0,mid),new Point(w,mid));
        for(int side=0;side<2;side++)
        {
            var geom=new StreamGeometry();
            using(var c=geom.Open())
            {
                c.BeginFigure(new Point(0,mid),true,false);
                for(int x=0;x<=length;x++)
                {
                    var f=MotionProfile.New(Kind)?Bank.Release(Kind,x,Variant):Bank.Preview(Kind,x);
                    double y=mid+(mid-4)*(side==0?-f.Low:f.High)/255.0;
                    c.LineTo(new Point(w*x/length,y),true,false);
                }
                c.LineTo(new Point(w,mid),true,false);
            }
            geom.Freeze();
            d.DrawGeometry(Paint.B(side==0?"#584DBAA7":"#65EAA35E"),Paint.Line(side==0?"#74DECC":"#FDB46C",1.25),geom);
        }
        if(FeelBank.IsAction(Kind)){
            double x=w*FeelBank.LeadMs[(int)Kind]/length;
            for(int i=3;i<h-1;i+=6)d.DrawLine(Paint.Line("#BBD6D6D5",0.9),new Point(x,i),new Point(x,i+2));
        }
        if(Live){double x=w*Math.Max(0,Math.Min(1,Progress));d.DrawLine(Paint.Line("#FFF9F2",1.6),new Point(x,1),new Point(x,h-1));}
    }
}
