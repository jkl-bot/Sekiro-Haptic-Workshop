using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
internal static class GameCheck
{
    static void Need(bool ok,string s){if(!ok)throw new Exception(s);}
    static Frame New(int actor=9,int hp=100){return new Frame{Actor=actor,Hp=hp};}
    static Frame Read(int ix){var f=New();f.Mark(ix);return f;}
    static void MarkerPaths(string file,FeelBank b)
    {
        var data=File.ReadAllLines(file).Skip(1).Select(s=>s.Split(',')).ToArray();
        Need(data.Length==305&&data.Count(r=>r[2]=="非完美招架")==39&&data.Count(r=>r[2]=="完美招架")==29,"rows");
        int shoots=0,hits=0,tracks=0,pre=0,travels=0;
        foreach(var group in data.GroupBy(row=>row[0]+"/"+row[1])){
            var c=new SenseCombat(b);
            var d=new Contacts(true);
            var p=new PadState();
            var f=New();
            c.Step(0,f,p,d.Update(f,0));
            var triggers=new SnapPair(b);triggers.World=true;
            triggers.Filter(p,true,0);
            var marks=group.Select(row=>new int[]{Int32.Parse(row[3])+50,Int32.Parse(row[5])}).ToArray();
            bool pull=marks.Any(e=>e[1]==3999707);
            int expected=marks.Count(e=>e[1]<=3999709||e[1]==3999714||e[1]==3999715||(pull&&e[1]==3999716));
            int count=0;tracks++;
            for(int t=4;t<marks.Max(x=>x[0])+1000;t+=4)
            {
                f=New();
                foreach(var e in marks)if(t>=e[0]&&t-e[0]<55)f.Mark(e[1]);
                if(triggers.Enabled){
                    // Hold both triggers past the detent through every animation.
                    // A cast, cable cue or hit must never reengage a held finger.
                    p.R2=p.L2=247;
                    var input=triggers.Filter(p,true,t);
                    Need(input.R2==255&&input.L2==255,"both held");
                }
                var v=c.Step(t,f,p,d.Update(f,t));
                if(triggers.Enabled){
                    v=triggers.Apply(v,true);
                    Need(!v.R2.On&&!v.L2.On&&triggers.R.Count==1&&triggers.L.Count==1,"unexpected detent "+group.Key);
                }
                if(c.Fresh){
                    count++;
                    var cue=c.Current;
                    string action=cue==Cue.Draw?"手里剑蓄力":FeelBank.Names[(int)cue];
                    if(cue==Cue.Swing){
                        int threshold=Math.Max(50+Int32.Parse(group.First(r=>r[2]=="空中摆荡")[3]),52+b.Ms(Cue.Reel));
                        Need(t>=threshold&&t<threshold+4,"swing early/late "+group.Key);
                    }else Need(group.Any(row=>row[2]==action&&t>=Int32.Parse(row[3])+50&&t<Int32.Parse(row[3])+54),"wrong route "+group.Key+" "+action);
                    if(cue==Cue.Draw)pre++;
                    else if(cue==Cue.Swing)travels++;
                    else if(cue==Cue.Parry||cue==Cue.Heavy||cue==Cue.Light)hits++;
                    else shoots++;
                    if(cue==Cue.Star)Need(!v.R2.On&&v.Motors,"clean break");
                }
            }
            Need(count==expected,"missing/doubled "+group.Key);
            Need(!c.Tick(4500).Hot,"stuck effect "+group.Key);
        }
        Need(pre==17&&hits==68&&shoots==111&&travels==9&&tracks==182,"routes");
        Console.WriteLine("PASS replayed "+data.Length+" markers on "+tracks+" full action tracks, "+shoots+" releases/pulls, "+pre+" anticipations, "+hits+" block/deflection results, "+travels+" distinct wire traversals.");
    }
    static int Main(string[] argv) {
        try{Run(argv);return 0;}catch(Exception e){Console.Error.WriteLine("FAIL: "+e.Message);return 1;}
    }
    static void Run(string[] args){
        var b=new FeelBank(null,new FeelSettings());
        MarkerPaths(args[0],b);
        if(args.Length>1){
            var live=new FeelBank(null,FeelSettings.Read(args[1]));
            Need(live.Levels.SnapGates,"snap preset");
            MarkerPaths(args[0],live);
            Console.WriteLine("PASS snap preset: no second trigger pulse or resistance on either held finger during all 182 tracks.");
        }
        var input=new PadState();
        var d=new Contacts(true);var c=new SenseCombat(b);var f=New();
        Func<long,Frame,SenseFrame> sample=(t,m)=>c.Step(t,m,input,d.Update(m,t));
        Need(!sample(0,Read(3999705)).Hot,"no stale action at attach");
        input.R2=32;var v=sample(10,Read(30500));
        Need(!v.Motors&&v.R2.On,"raw trigger has no body pulse");
        Need(!sample(300,f).Hot,"unconfirmed R2 expired");
        input.R2=0;sample(317,f);
        input.R2=140;Need(sample(335,Read(3999711)).R2.On,"star load");
        Need(sample(400,Read(3999715)).R2.On,"held");
        Need(sample(451,Read(3999715)).Motors,"draw");
        v=sample(500,Read(3999705));
        Need(v.Motors&&!v.R2.On&&c.Current==Cue.Star,"shuriken release");
        Need(sample(550,Read(3999705)).R2.Mode==0x26&&!c.Fresh,"fingertip is not a second shot");
        Need(!sample(616,f).R2.On,"release after fingertip");
        Need(!sample(800,f).Hot,"no hit after miss");
        Need(sample(900,Read(3999704)).Motors&&c.Current==Cue.StarHit,"contact");
        Need(!sample(925,Read(3999704)).Hot&&!c.Fresh,"do not echo a hit");
        input.R2=0;sample(940,f);
        var snap=sample(980,Read(3999706));Need(!snap.L2.On&&snap.Motors,"hook");
        Need(!sample(1150,f).Hot,"no simulated latch");
        Need(sample(1200,Read(3999707)).L2.On&&c.Current==Cue.Reel,"real reel");
        f.Hp=78;
        v=sample(1270,f);
        Need(v.Motors&&!v.L2.On&&c.Current==Cue.Hurt&&c.Shield(1270),"damage replaces pull");
        Need(sample(1325,f).Motors&&!sample(1360,f).Hot,"short echo");
        Need(!sample(1490,New(44)).Hot&&c.Cancelled,"character change");
        d.Reset();c.Reset();
        Need(!sample(1520,Read(3999703)).Hot,"focus suppresses stale contact");
        sample(1580,New());
        v=sample(1650,Read(3999714));Need(c.Current==Cue.Light&&v.Motors,"small deflect");
        sample(1690,New());sample(1710,Read(3999702));Need(c.Current==Cue.Heavy,"perfect result at any incoming force");
        sample(1770,New());sample(1800,Read(3999703));Need(c.Current==Cue.Heavy,"large deflect");
        sample(1850,New());var chip=Read(3999714);chip.Hp=98;
        sample(1860,chip);Need(c.Current==Cue.Light&&c.Fresh,"ordinary chip damage stays a block");
        sample(1900,New());sample(2000,Read(3999713));Need(!sample(4200,New()).Hot,"canceled charge");
        sample(4500,New());Need(sample(4580,New(9,0)).Motors&&c.Current==Cue.Hurt,"fatal damage");
        Need(!sample(4700,New(9,0)).Hot,"dead");
        d.Reset();c.Reset();
        sample(5000,New());
        sample(5004,Read(3999706));Need(!sample(5024,New()).Hot,"L2 must end independently");
        Need(!sample(6100,New()).Hot,"no travel after a miss");
        sample(6200,Read(3999707));
        Need(sample(6367,Read(3999716)).Motors&&c.Current==Cue.Reel&&!c.Fresh,"preserve pull while in transit");
        sample(6433,New());
        Need(!sample(6470,Read(3999717)).Hot&&c.Cancelled,"landing kills pending travel");
        Need(!sample(6950,New()).Hot,"no late sway");
        sample(7100,Read(3999707));sample(7300,New());sample(7600,Read(3999716));
        Need(sample(7606,New()).Motors&&c.Current==Cue.Swing&&c.Fresh,"start at end of reel");
        sample(7670,Read(3999716));Need(!c.Fresh,"movement loop dedup");
        Need(!sample(7720,Read(3999717)).Hot&&c.Cancelled,"end interrupts sway");
        sample(7800,New());Need(!sample(7900,Read(3999716)).Hot,"no detached movement pulse");
        sample(8000,Read(3999707));Need(!sample(8550,New()).Hot,"no movement signal, no sway");
        Console.WriteLine("PASS L2 miss, reel only, actual traversal, early landing, travel loop, end-of-flight cancellation.");
        Console.WriteLine("PASS miss, real hit, held trigger, focus, actor swap, independent grapple, damage, block vs deflection and recovery. No game or hardware.");
    }
}
