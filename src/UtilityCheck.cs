using System;
using System.IO;
using System.Linq;

internal static class UtilityCheck
{
    static void Need(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static Frame F(int id=0){
        var f=new Frame{Actor=22,Hp=90};f.Mark(id);return f;
    }
    static double Energy(float[] clip,int ch,int a,int z){
        double sum=0;
        for(int j=a*192+ch;j<z*192;j+=4)sum+=clip[j]*clip[j];
        return sum;
    }
    static int Main(string[] args){
        try{
            var b=new FeelBank(null,FeelSettings.Read(args[1]));
            var p=new PadState{LX=128,LY=128,RX=128,RY=128};
            var rows=File.ReadAllLines(args[0]).Skip(1).Select(x=>x.Split(',')).ToArray();
            Need(rows.Length==9&&rows.Count(x=>x[5]=="3999743")==8,"markers");
            foreach(var row in rows){
                int id=int.Parse(row[5]),k=int.Parse(row[1]),when=int.Parse(row[3])+40;
                bool water=id==3999743;
                Cue expected=water?Cue.Sip:Cue.Swap;
                var h=new HandTest();h.Sample(b,p,0,true,Cue.Sip);
                var preview=p;preview.Keys=water?PadState.Up:PadState.Triangle;
                var w=h.Sample(b,preview,10,true,Cue.Sip);
                Need(h.Play.Current==expected,"preview");
                var sample=Grip.Render(expected,w.Gain,w.Shape,w.Tune);
                Need(sample.Length==b.Ms(expected)*192,"duration");
                double l=0,r=0;
                for(int i=0;i<sample.Length;i+=4){
                    Need(sample[i]==0&&sample[i+1]==0,"speaker");
                    l+=sample[i+2];r+=sample[i+3];
                }
                Need(Math.Abs(l)<.01&&Math.Abs(r)<.01&&sample[sample.Length-1]==0&&sample[sample.Length-2]==0,"brake");
                if(water){
                    Need(Energy(sample,3,0,75)>Energy(sample,2,0,75),"right");
                    Need(Energy(sample,2,100,170)>Energy(sample,3,100,170),"left");
                    Need(Energy(sample,3,220,285)>Energy(sample,2,220,285),"return");
                    Need(Energy(sample,2,100,170)>Energy(sample,2,325,395)&&Energy(sample,2,325,395)>Energy(sample,2,510,580),"decay");
                }else{
                    Need(Energy(sample,2,0,15)>Energy(sample,2,33,48)&&Energy(sample,3,33,48)>0,"two taps");
                    Need(Energy(sample,2,16,32)+Energy(sample,3,16,32)==0,"separation");
                }
                h.Sample(b,preview,1050,true,Cue.Swap);Need(h.Serial==1,"held button");
                var c=new SenseCombat(b);c.Step(0,F(),p,-1);int n=0;
                for(int t=1;t<when+980;t++){
                    var f=F(t>=when&&t<when+55?id:0);f.Anim=k;
                    var outp=c.Step(t,f,preview,-1);
                    if(t<when)Need(!outp.Motors,"button without marker");
                    if(!c.Fresh)continue;
                    Need(t==when&&c.Current==expected&&!outp.R2.On&&!outp.L2.On,"unexpected trigger");
                    var actual=Grip.Render(c.Current,outp.Gain,outp.Shape,outp.Tune);
                    Need(actual.SequenceEqual(sample),"game mismatch");
                    n++;
                }
                Need(n==1,"duplicate");
                c.Reset();c.Step(0,F(id),p,-1);c.Step(50,F(id),p,-1);Need(!c.Fresh,"attach");
                c.Step(100,F(),p,-1);c.Step(500,F(id),p,3);Need(c.Current==Cue.Heavy,"combat priority");
                c.Step(535,F(id),p,-1);Need(!c.Fresh,"delayed cue");
                c.Step(770,F(),p,-1);c.Step(945,F(id),p,-2);Need(c.Current==Cue.Hurt,"hurt priority");
            }
            foreach(int anim in new[]{250005,250006,250015,250016,250035,250036,250045,250046,250300,299029,412092}){
                var c=new SenseCombat(b);c.Step(0,F(),p,-1);
                var f=F(100359);f.Mark(100394);f.Anim=anim;
                var pressed=p;pressed.Keys=PadState.Up|PadState.Triangle;
                c.Step(300,f,pressed,-1);Need(!c.Fresh,"failed use "+anim);
            }
            var sticks=StickSettings.Load(args[2]);Need(sticks.Left==1&&sticks.Right==1,"defaults");
            foreach(int floor in new[]{0,1000,2250,3000,4500}){
                double last=0;
                for(int n=128;n<=255;n++){
                    int v=StickSettings.Map(n,128,1,floor);
                    double now=StickSettings.Magnitude(v);
                    Need(n==128?v==0:now>last,"monotonic");
                    last=now;
                }
                Need(last==1,"full travel");
            }
            Console.WriteLine("PASS 8 valid sips at 700/300ms, one tool change. No empty gourd, failed use, menu request, held repeat, stale signal or damage overlap.");
            Console.WriteLine("PASS USB-only grip data: ripple right-left-return, decreasing amplitude. Two light detents separated by silence. In-game vs workshop sample parity. Dual 1% radial response.");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
