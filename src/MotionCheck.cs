using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
internal class MotionCheck
{
    static void Must(bool x,string why){if(!x)throw new Exception(why);}
    static Frame Actor(int id=0){var f=new Frame{Actor=11,Hp=100};f.Mark(id);return f;}
    static void Markers(string file,FeelBank b){
        var rows=File.ReadAllLines(file).Skip(1).Select(r=>r.Split(',')).ToArray();
        Must(rows.Length==761,"new map");
        int total=0,tracks=0;var counts=new int[18];
        foreach(var group in rows.GroupBy(r=>r[0]+"/"+r[1])){
            var fight=new SenseCombat(b);var p=new PadState();
            var ordered=group.OrderBy(r=>int.Parse(r[3])).ToArray();int index=0;
            fight.Step(0,Actor(),p,-1);tracks++;
            for(int t=4;t<int.Parse(ordered.Last()[3])+300;t+=4){
                var f=Actor();
                foreach(var row in ordered){
                    int m=int.Parse(row[3])+60;
                    if(t>=m&&t<m+55)f.Mark(int.Parse(row[5]));
                }
                Must(f.Mask==0&&f.Actions==0,"marker collision");
                var v=fight.Step(t,f,p,-1);
                if(!fight.Fresh)continue;
                Must(index<ordered.Length,"repeat "+group.Key);
                var item=ordered[index++];
                int off=t-int.Parse(item[3])-60;
                string text=MotionProfile.Label(fight.Current,fight.Variant);
                Must(off>=0&&off<4&&text==item[2],group.Key+" "+text+" expected "+item[2]+" delay "+off);
                Must(v.Burst>0&&!v.R2.On&&!v.L2.On,"body only");
                counts[int.Parse(item[5])-3999718]++;total++;
            }
            Must(index==ordered.Length,"miss "+group.Key+" got "+index+" expected "+ordered.Length);
        }
        Must(total==761&&tracks==341&&counts.Min()>0,"coverage");
        Console.WriteLine("PASS "+total+" fresh cues on "+tracks+" player tracks, including "+counts[14]+" finish impacts, no repeats.");
    }
    static double Energy(float[] data,int channel){
        double a=0,sum=0;
        for(int i=channel;i<data.Length;i+=4){
            Must(Math.Abs(data[i])<=0.981&&data[i-2]==0,"unsafe sample");
            a+=data[i]*data[i];sum+=data[i];
        }
        Must(Math.Abs(sum)<0.01&&data[data.Length-4+channel]==0,"balance and stop");
        return a;
    }
    static double Power(FeelBank b,Cue k,int shape){
        var c=b.Release(k,0,shape);var clip=Grip.Render(k,c.Gain,c.Shape,c.Tune);
        Must(clip.Length==b.Ms(k)*192&&clip.Length>0,"duration");
        double l=Energy(clip,2),r=Energy(clip,3);
        if(k!=Cue.Finish&&!(k==Cue.Climb&&(shape==2||shape==3)))
            Must(shape>0?l>r:r>l,"side "+k+" "+shape);
        return l+r;
    }
    static void Curves(FeelBank b){
        var w=Power(b,Cue.Walk,1);var r=Power(b,Cue.Run,1);var s=Power(b,Cue.Sneak,1);var a=Power(b,Cue.Run,2);
        Must(s<w&&w<r&&r<a&&Power(b,Cue.Finish,1)>a,"energy order");
        for(int j=0;j<18;j++){
            int shape;Cue k=MotionProfile.Decode(1<<j,out shape);
            double n=Power(b,k,shape);
            if(k!=Cue.Finish&&!(k==Cue.Climb&&(shape==2||shape==3)))Must(Math.Abs(n-Power(b,k,-shape))<0.002,"mirror");
            foreach(int len in new[]{10,75,780}){
              var l=b.Levels.Copy();var x=l.For(k);x.Duration=len;x.Delay=-23;x.Speed=160;x.Fade=30;
              var data=Grip.Render(k,100,shape,x);
              Must(Energy(data,2)+Energy(data,3)>0,"custom");
            }
        }
        Console.WriteLine("PASS isolated coils, silence on speaker pair, side balance, hard cut, custom curves. Relative squared samples: crouch {0:f2} walk 1.00 run {1:f2} launch {2:f2}",s/w,r/w,a/w);
    }
    static void Combat(FeelBank b){
        var c=new SenseCombat(b);var p=new PadState();
        c.Step(0,Actor(3999718),p,-1);
        c.Step(8,Actor(3999718),p,-1);Must(!c.Fresh,"held on attach");
        c.Step(90,Actor(),p,-1);
        c.Step(120,Actor(3999719),p,3);Must(c.Current==Cue.Heavy,"parry wins");
        c.Step(130,Actor(3999723),p,-1);Must(!c.Fresh&&c.Current==Cue.Heavy,"retain parry");
        c.Step(240,Actor(3999722),p,-1);Must(c.Current==Cue.Run,"resume gait");
        c.Step(250,Actor(3999732),p,-1);Must(c.Current==Cue.Finish,"finish wins");
        c.Step(286,Actor(3999725),p,-1);Must(!c.Fresh&&c.Current==Cue.Finish,"protect strike");
        c.Step(310,Actor(3999726),p,-2);Must(c.Current==Cue.Hurt,"hurt wins");
        c.Step(700,Actor(3999705),p,-1);
        c.Step(733,Actor(),p,4);
        c.Step(804,Actor(3999718),p,-1);Must(!c.Fresh,"preserve flying right grip");
        var f=Actor(3999720);f.Hp=0;c.Step(950,f,p,-1);Must(!c.Fresh,"dead");
        c.Step(990,Actor(3999720),p,-1);Must(!c.Fresh,"held at revival");
        Console.WriteLine("PASS actor attach, combat priority, launch over movement, no delayed steps on death.");
    }
    static void Hands(FeelBank b){
        var h=new HandTest();
        var p=new PadState{LX=128,LY=128,RX=128,RY=128};
        h.Sample(b,p,0,true,Cue.Walk);p.LY=68;h.Sample(b,p,10,true,Cue.Walk);
        var foot=h.Sample(b,p,60,true,Cue.Walk);
        Must(foot.Burst==15&&foot.Low>foot.High&&h.Serial==1,"walk stick");
        var other=h.Sample(b,p,705,true,Cue.Walk);Must(other.High>other.Low&&h.Serial==2,"opposite");
        p.LY=0;Must(h.Sample(b,p,750,true,Cue.Walk).Shape==2&&h.Play.Current==Cue.Run,"run");
        Must(h.Sample(b,p,1000,true,Cue.Walk).Shape==-3,"sprint");
        p.LY=128;h.Sample(b,p,1220,true,Cue.Run);h.Sample(b,p,2450,true,Cue.Run);Must(h.Serial==4,"neutral");
        p.RY=252;h.Sample(b,p,2460,true,Cue.Run);Must(h.Sample(b,p,2520,true,Cue.Run).Burst==17,"sneak");
        p.RY=128;p.RX=255;Must(h.Sample(b,p,2600,true,Cue.Run).Shape==-1&&h.Play.Current==Cue.Climb,"hang");
        p.RX=128;p.RY=0;Must(h.Sample(b,p,2700,true,Cue.Run).Shape==3,"mantle");
        p.RY=128;p.Keys=PadState.Create;Must(h.Sample(b,p,3100,true,Cue.Run).Shape==2,"grip");
        p.Keys=PadState.R3;Must(h.Sample(b,p,3600,true,Cue.Run).Burst==19,"finish");
        p.Keys=PadState.Options;Must(!h.Sample(b,p,3610,true,Cue.Run).Hot,"cancel");
        p.Keys=0;p.LY=0;h.Sample(b,p,3620,false,Cue.Run);
        h.Sample(b,p,3650,true,Cue.Run);Must(!h.Sample(b,p,4000,true,Cue.Run).Motors,"neutral on return");
        Console.WriteLine("PASS movement workshop, alternating hands and feet, run, sprint, crouch, climb, R3, stop and focus.");
    }
    static void Gates(FeelBank b){
        var p=new SnapPair(b);p.World=true;
        Must(p.Enabled&&p.L.Threshold==85&&p.R.Threshold==85&&p.R.ResetAt==39&&p.L.Wall.Same(p.R.Wall)&&p.R.Wall.Mask==12&&p.L.Wall.Values==6,"wall");
        for(int x=0;x<256;x++)for(int y=0;y<256;y++){
            p.Filter(new PadState(),false,0);p.Filter(new PadState(),true,5);
            var f=p.Filter(new PadState{L2=x,R2=y},true,9);var gates=p.Apply(new SenseFrame(),true);
            Must(f.L2==(x<85?0:255)&&f.R2==(y<85?0:255)&&gates.L2.On==(x<85)&&gates.R2.On==(y<85),"switch");
        }
        Console.WriteLine("PASS 65536 input pairs at 85/255 with two identical 7/8 walls and no post-break resistance.");
    }
    static int Main(string[] args){
        try{
          var b=new FeelBank(null,FeelSettings.Read(args[1]));
          Gates(b);Hands(b);Combat(b);Curves(b);Markers(args[0],b);return 0;
        }catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
    }
}
