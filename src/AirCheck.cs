using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
class AirCheck {
    const int Jump=3999736,Drop=3999737,Land=3999738,Top=3999739,Hard=3999740,Wire=3999741,
              Pull=3999742,In=3999732,StartUp=3999729,Catch=3999728,Run=3999722;
    static void Must(bool ok,string why){if(!ok)throw new Exception(why);}
    static Frame F(int id=0,double y=0,bool pos=true){
        var f=new Frame{Actor=132,Hp=100,HeightValid=pos,Y=(float)y};
        f.Mark(id);return f;
    }
    static PadState p=new PadState{LX=128,LY=128,RX=128,RY=128};
    static string[][] Rows(string file){
        return File.ReadAllLines(file).Skip(1).Select(x=>x.Split(',')).ToArray();
    }
    static void Replay(FeelBank b,string motion,string air,string blade){
        var airRows=Rows(air);var outRows=Rows(blade);
        Must(airRows.Length==120&&outRows.Length==156,"coverage");
        var all=Rows(motion).Concat(airRows).Concat(outRows);
        var groups=all.GroupBy(r=>r[0]+"/"+r[1]).ToArray();
        foreach(int step in new int[]{4,9,16}){
            int total=0,swipes=0,taps=0,lands=0,main=0;
            foreach(var group in groups){
                var c=new SenseCombat(b);c.Step(0,F(),p,-1);
                var rows=group.OrderBy(r=>int.Parse(r[3])).ToArray();
                int index=0;// Backward running out of a fall has a left foot overlay at
                // 167 ms, inside the 76 ms landing that starts at 100 ms.
                var expected=rows.Where(x=>int.Parse(x[5])!=Drop&&
                    !(group.Key=="a00.tae/411"&&x[3]=="167"&&int.Parse(x[5])==Run)).ToArray();
                for(int t=step;t<int.Parse(rows.Last()[3])+320;t+=step){
                    var f=F(0,130);
                    foreach(var row in rows){
                        int u=int.Parse(row[3])+63;
                        if(t>=u&&t<u+55)f.Mark(int.Parse(row[5]));
                    }
                    var x=c.Step(t,f,p,-1);
                    if(!c.Fresh)continue;
                    Must(index<expected.Length,"spurious "+group.Key+" "+t);
                    var a=expected[index++];int id=int.Parse(a[5]);int delta=t-int.Parse(a[3])-63;
                    var cue=c.Current;
                    bool right=id==Jump?cue==Cue.Takeoff:id==Pull?cue==Cue.Withdraw:
                        id>=Land&&id<=Wire?cue==Cue.Land:MotionProfile.Label(cue,c.Variant)==a[2];
                    if(!right||delta<0||delta>=step)throw new Exception(group.Key+" expected "+id+" actual "+cue+" delta "+delta);
                    Must(!x.R2.On&&!x.L2.On&&x.Burst==1+(int)cue,"invalid output");
                    if(id==Pull)swipes++;
                    if(id==Jump)taps++;
                    if(id>=Land&&id<=Wire)lands++;
                    if(id==In)main++;
                    total++;
                }
                Must(index==expected.Length,"miss "+group.Key+" "+index+" vs "+expected.Length);
            }
            Must(swipes==156&&main==156&&taps==57&&lands==49&&total==1022,"motion totals");
            Console.WriteLine("PASS {0}ms polling, {1} tracks. {2} pulses. {3} takeoffs, {4} landings, {5} thrusts and {6} withdrawals. No repeats.",step,groups.Length,total,taps,lands,main,swipes);
        }
    }
    static int Fly(FeelBank b,double up,double down,bool jump,int how,bool height){
        var c=new SenseCombat(b);double start=215.125;
        c.Step(0,F(0,start),p,-1);int activations=0;
        for(int t=5;t<1350;t+=5){
            double r=Math.Min(1,Math.Max(0,(t-50)/750.0));
            double h=start+(r<.5?up*(4*r-4*r*r):up-down*4*(r-.5)*(r-.5));
            int label=t>=50&&t<105?(jump?Jump:Drop):t>=390&&t<445?Drop:t>=805&&t<860?how:t>=870&&t<925?Land:0;
            var f=F(label,h,height);
            if(t>=805&&t<860)f.Mark(Run);
            c.Step(t,f,p,-1);
            if(c.Fresh){
                if(t==50&&jump)Must(c.Current==Cue.Takeoff,"jump");
                else Must(t==805&&c.Current==Cue.Land,"contact gate "+t+" "+c.Current);
                activations++;
            }
        }
        Must(activations==(jump?2:1),"count");
        Must(c.Height.Measured==height,"telemetry");
        if(height){
            Must(Math.Abs(c.Height.Rise-up)<.01&&Math.Abs(c.Height.Descent-down)<.01,"height mismatch");
        }
        return c.Height.Level;
    }
    static void Heights(FeelBank b){
        int shortJump=Fly(b,.42,.42,true,Land,true),normal=Fly(b,1.65,1.65,true,Land,true),
            longFall=Fly(b,1.65,8,true,Land,true),shelf=Fly(b,1.65,.25,true,Land,true),
            drop=Fly(b,0,5,false,Land,true),cap=Fly(b,1.65,15,true,Hard,true);
        Must(shelf<normal&&shortJump<normal&&drop>normal&&longFall>drop&&cap==100,"levels");
        Must(Fly(b,0,5,false,Land,false)==MotionProfile.LandPercent(1),"fallback");
        int previous=0;
        for(int i=0;i<=360;i++){
            int current=MotionProfile.Landing(1.65,i/20.0);
            Must(current>=previous&&current<=100,"monotonic");previous=current;
        }
        Console.WriteLine("PASS small jump {0}%, normal {1}%, jump up to ledge {2}%, let go 5 units {3}%, 8 below apex {4}%, high fall {5}%, missing height fallback.",shortJump,normal,shelf,drop,longFall,cap);
        var c=new SenseCombat(b);c.Step(0,F(),p,-1);
        for(int u=5;u<=3500;u+=5){
            c.Step(u,F(0,Math.Sin(u/170.0)),p,-1);Must(!c.Fresh,"no trigger from height alone");
        }
        c.Step(3560,F(Jump),p,-1);c.Step(3620,F(0,1.5),p,-1);c.Step(3710,F(Catch,1),p,-1);
        Must(c.Current==Cue.Climb,"catch instead of contact");
        c.Step(4010,F(StartUp,1),p,-1);
        for(int i=4020;i<4760;i+=10)c.Step(i,F(0,1+(i-4010)*.002),p,-1);
        c.Step(4760,F(Top,2.5),p,-1);Must(c.Current==Cue.Land&&c.Variant==33,"mantle");
        c.Step(5200,F(Drop,22),p,-1);c.Step(5270,F(0,21),p,-1);c.Step(5340,F(0,20),p,-1);
        c.Step(5380,F(Land,-350),p,-1);Must(!c.Height.Measured&&c.Variant==normal,"warp");
        c.Step(6000,F(Jump),p,-1);c.Step(6100,F(0,1),p,-1);
        c.Step(6250,F(Land),p,3);Must(c.Fresh&&c.Current==Cue.Heavy,"deflect priority");
        c.Step(6360,F(),p,-1);c.Step(6600,F(Land),p,-2);Must(c.Current==Cue.Hurt,"hurt priority");
        c.Step(7000,F(In),p,-1);c.Step(7090,F(),p,-2);
        c.Step(7467,F(Pull),p,-1);Must(!c.Fresh,"cancel on hurt");
        c.Step(7800,F(In),p,-1);c.Reset();c.Step(7950,F(),p,-1);
        c.Step(8267,F(Pull),p,-1);Must(!c.Fresh,"orphan withdrawal");
        c.Step(8500,F(In),p,-1);for(int i=8510;i<9900;i+=10){
            c.Step(i,F(0),p,-1);Must(!c.Fresh,"do not infer an unmarked withdrawal");
        }
        Console.WriteLine("PASS height alone silent. Catch, vault, teleport, cancellation, parry and damage priority, no orphaned strokes.");
    }
    static void Hands(FeelBank b){
        var h=new HandTest();var q=p;
        h.Sample(b,p,0,true,Cue.Finish);
        q.Keys=PadState.R3;
        var a=h.Sample(b,q,10,true,Cue.Finish);
        Must(a.Burst==(int)Cue.Finish+1,"first R3 stage");
        for(int t=11;t<477;t++)h.Sample(b,q,t,true,Cue.Finish);
        Must(h.Serial==1,"early rip");
        var r=h.Sample(b,q,477,true,Cue.Finish);
        Must(h.Serial==2&&r.Burst==(int)Cue.Withdraw+1,"withdraw time");
        h.Sample(b,q,1267,true,Cue.Withdraw);Must(h.Serial==2,"held R3");
        h.Sample(b,p,1600,true,Cue.Land);
        q.Keys=PadState.Cross;
        Must(h.Sample(b,q,1610,true,Cue.Land).Burst==(int)Cue.Takeoff+1,"jump");
        h.Sample(b,p,1710,true,Cue.Takeoff);
        Must(h.Sample(b,p,1870,true,Cue.Takeoff).Shape==MotionProfile.SimulatedLanding(100),"small");
        int lo=h.Play.Variant;
        h.Sample(b,q,2080,true,Cue.Land);
        h.Sample(b,q,3110,true,Cue.Takeoff);h.Sample(b,p,3220,true,Cue.Takeoff);
        var contact=h.Sample(b,p,3280,true,Cue.Takeoff);
        Must(contact.Shape>lo&&h.Play.Current==Cue.Land,"long hold");
        q.Keys=PadState.Touch;
        Must(h.Sample(b,q,3900,true,Cue.Land).Shape==contact.Shape,"replay");
        q.Keys=PadState.Cross;Must(h.Sample(b,q,4200,true,Cue.Star).Burst==(int)Cue.ToolHit+1,"battle key unchanged");
        q.Keys=PadState.R3;h.Sample(b,q,4800,true,Cue.Finish);
        q.Keys=PadState.Options;h.Sample(b,q,5020,true,Cue.Finish);int saved=h.Serial;
        h.Sample(b,p,5400,true,Cue.Finish);Must(saved==h.Serial,"cancel second");
        q.Keys=PadState.Cross;h.Sample(b,q,5700,true,Cue.Land);saved=h.Serial;
        h.Sample(b,q,5999,false,Cue.Land);h.Sample(b,p,6300,true,Cue.Land);
        h.Sample(b,p,6600,true,Cue.Land);Must(saved==h.Serial,"blur");
        Console.WriteLine("PASS workshop R3 with a 467ms interval, held R3, light/high landing, individual replay, item hit on battle tab, OPTIONS, focus loss.");
    }
    static double CheckClip(FeelBank b,Cue k,int form){
        var f=b.Release(k,0,form);
        var x=Grip.Render(k,f.Gain,f.Shape,f.Tune);
        Must(x.Length==b.Ms(k)*192,"span");
        double l=0,r=0,sum=0;
        for(int i=0;i<x.Length;i+=4){
            Must(x[i]==0&&x[i+1]==0,"speaker bleed");
            Must(Math.Abs(x[i+2])<=.981&&Math.Abs(x[i+3])<=.981,"amplitude");
            l+=x[i+2];r+=x[i+3];sum+=x[i+2]*x[i+2]+x[i+3]*x[i+3];
        }
        Must(Math.Abs(l)<.01&&Math.Abs(r)<.01&&x[x.Length-1]==0&&x[x.Length-2]==0,"end");
        return sum;
    }
    static void Energy(FeelBank b,FeelBank old){
        double last=0;
        for(int n=24;n<=100;n++){
            double v=CheckClip(b,Cue.Land,n);
            Must(v>last,"increasing output "+n);last=v;
        }
        double kick=CheckClip(b,Cue.Takeoff,0),stab=CheckClip(b,Cue.Finish,0),outward=CheckClip(b,Cue.Withdraw,0);
        Must(kick<CheckClip(b,Cue.Land,40)&&stab>outward&&outward>kick,"relative strength");
        foreach(int i in new[]{0,1,2,3}){
            Cue k=i==0?Cue.Walk:Cue.Run;
            foreach(int side in new[]{1,-1}){
                int n=side*Math.Max(1,i);
                double scale=Math.Sqrt(CheckClip(b,k,n)/CheckClip(old,k,n));
                Must(Math.Abs(scale-(i==0?.82:.78))<.001,"gait adjustment");
            }
        }
        for(int i=0;i<3;i++){
            var j=new[]{Cue.Takeoff,Cue.Land,Cue.Withdraw}[i];
            foreach(int d in new int[]{10,34,76,780}){
                var l=b.Levels.Copy();var tune=l.For(j);tune.Duration=d;tune.Delay=45;tune.Fade=40;tune.Speed=160;
                Must(CheckClip(new FeelBank(null,l),j,1)>0,"tuned");
            }
        }
        Console.WriteLine("PASS 77 monotonically increasing landing levels. Walk x0.82, launch/run/sprint x0.78, both sides. Grip-only, silent fronts, no residual offset.");
    }
    static int Main(string[] args){
        try{
            var b=new FeelBank(null,FeelSettings.Read(args[3]));
            Replay(b,args[0],args[1],args[2]);Heights(b);Hands(b);
            Energy(b,new FeelBank(null,FeelSettings.Read(args[4])));
            return 0;
        }catch(Exception e){Console.WriteLine("FAIL: "+e);return 1;}
    }
}
