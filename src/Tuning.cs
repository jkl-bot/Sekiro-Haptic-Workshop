using System;
using System.Globalization;
using System.Text;

// Zero length means follow the unmodified preset length. Every action has
// its own independent settings. Existing 2.2 INI files need no migration.
internal sealed class Tuning
{
    public int Left=100,Right=100,Duration,Delay,Fade,Speed=100,Power=-1,Point;
    public Tuning Copy(){return (Tuning)MemberwiseClone();}
    public bool Flat{get{return Left==100&&Right==100&&Duration==0&&Delay==0&&Fade==0&&Speed==100;}}
    public bool Original{get{return Flat&&Power<0&&Point==0;}}
    public static string Name(Cue c){return "Tune"+c.ToString();}
    public string Serialize()
    {return String.Join(",",new[]{Left,Right,Duration,Delay,Fade,Speed,Power,Point});}
    public static Tuning Parse(string s)
    {
        var values=s.Trim().Split(',');
        if(values.Length!=8)return new Tuning();
        int[] p=new int[8];
        for(int j=0;j<8;j++)if(!Int32.TryParse(values[j],out p[j]))return new Tuning();
        return new Tuning{Left=Clip(p[0],0,160),Right=Clip(p[1],0,160),
            Duration=p[2]==0?0:Clip(p[2],10,780),Delay=Clip(p[3],-120,120),
            Fade=Clip(p[4],0,100),Speed=Clip(p[5],60,160),
            Power=Clip(p[6],-1,8),Point=p[7]==0?0:Clip(p[7],3,8)};
    }
    static int Clip(int a,int b,int c){return Math.Max(b,Math.Min(c,a));}
    public int Length(Cue k,int style){return Duration==0||k==Cue.Draw?FeelBank.Span(k,style):Duration;}
    public int Offset(Cue k,bool right){return k==Cue.Draw?0:Math.Max(0,right?Delay:-Delay);}
    public int Total(Cue k,int style){return Length(k,style)+(k==Cue.Draw?0:Math.Abs(Delay));}
    public int Strength(Cue k,int style,int elapsed,bool right)
    {
        int local=elapsed-Offset(k,right),len=Length(k,style);
        if(local<0||local>=len)return 0;
        var env=FeelBank.Envelope(k,style,local*FeelBank.Span(k,style)/len);
        int a=right?env.High:env.Low;
        return Clip((int)Math.Round(a*(right?Right:Left)*(1.0-Fade*local/(100.0*len))/100.0),0,255);
    }
}
