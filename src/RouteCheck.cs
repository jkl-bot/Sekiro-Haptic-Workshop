using System;
using System.IO;

internal static class RouteCheck
{
    static void Test(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    class Meter:IGripPort
    {
        public float[] Last;
        public int Writes;
        public void Check(){}
        public void Clear(){Last=null;}
        public void Push(float[] data){Last=data;Writes++;}
        public void Dispose(){Last=null;}
    }
    static float[] Motion(FeelBank bank,Cue k){
        var v=bank.Release(k,0);
        return Grip.Render(k,v.Gain,v.Shape,v.Tune);
    }
    static bool Equal(float[] a,float[] b){
        if(a.Length!=b.Length)return false;
        for(int j=0;j<a.Length;j++)if(a[j]!=b[j])return false;
        return true;
    }
    static double Power(float[] v)
    {
        double n=0;
        for(int j=0;j<v.Length;j+=4){
            Test(v[j]==0&&v[j+1]==0,"speaker leakage");
            Test(Math.Abs(v[j+2])<=0.981&&Math.Abs(v[j+3])<=0.981,"clip");
            n+=v[j+2]*v[j+2]+v[j+3]*v[j+3];
        }
        Test(v[v.Length-1]==0&&v[v.Length-2]==0,"tail");
        return n;
    }
    public static int Main(string[] args)
    {
        if(args.Length!=2||!File.Exists(args[0])||!File.Exists(args[1]))return 1;
        var old=new FeelBank(null,FeelSettings.Read(args[0]));
        var current=new FeelBank(null,FeelSettings.Read(args[1]));
        int same=0;
        foreach(Cue k in Enum.GetValues(typeof(Cue))){
            if(MotionProfile.New(k))continue;
            var a=Motion(old,k);var b=Motion(current,k);
            double ratio=Power(b)/Power(a);
            if(k==Cue.Parry||k==Cue.Light||k==Cue.Heavy){
                Console.WriteLine("{0}: {1}->{2} ms, sum of squared command samples x{3:0.000}",k,a.Length/192,b.Length/192,ratio);
                Test(ratio>1.1&&ratio<2.1&&b.Length<=40*192,"deflection bounds");
            }else{Test(Equal(a,b),"changed "+k);same++;}
        }
        var primary=new Meter();var secondary=new Meter();
        var release=Motion(current,Cue.Star);var hit=Motion(current,Cue.StarHit);
        var baseline=Motion(current,Cue.Star);
        int[] at={28,48,32,64,68,62,0,1,143};
        using(var bus=new GripPair(delegate{return primary;},delegate{return secondary;})){
            foreach(int d in at){
                bus.Stop();
                Test(bus.Push(0,Cue.Star,3,release)&&bus.Push(d,Cue.StarHit,1,hit),"render");
                Test(Equal(primary.Last,baseline)&&primary.Last.Length==144*192,"shortened release");
                for(int j=0;j<hit.Length;j+=4){
                    Test(hit[j+2]==secondary.Last[j+2]&&secondary.Last[j+3]==0,"late impact touched right side");
                }
                Test(Power(secondary.Last)>0&&Power(primary.Last)>0,"missing side");
                Test(bus.Push(190,Cue.StarHit,1,hit)&&Equal(primary.Last,hit)&&secondary.Last==null,"distant hit");
                bus.Stop();Test(primary.Last==null&&secondary.Last==null,"cancel");
            }
            Test(bus.Layers==at.Length,"overlap count");
            bus.Push(240,Cue.Star,3,release);bus.Stop();bus.Push(242,Cue.StarHit,1,hit);
            Test(Equal(primary.Last,hit)&&secondary.Last==null,"focus lost");
        }
        Console.WriteLine("PASS {0} unchanged clips. Near hits at 28,48,32,64,68,62 ms and boundaries preserve the full right grip. Clean releases.",same);
        return 0;
    }
}
