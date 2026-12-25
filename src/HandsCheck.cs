using System;
using System.IO;
internal sealed class HandsCheck
{
    static void Expect(bool ok,string why){if(!ok)throw new Exception(why);}
    static PadState Press(int mask){
        if(mask==-1)return new PadState{L2=245};
        if(mask==-2)return new PadState{R2=240};
        return new PadState{Keys=mask};
    }
    static int Main(string[] argv) {
        try{Run(argv);return 0;}catch(Exception e){Console.Error.WriteLine("FAIL: "+e.Message);return 1;}
    }
    static void Run(string[] a){
        var b=new FeelBank(null,new FeelSettings());var idle=new PadState();
        int[] mappings={-2,-1,PadState.Up,PadState.Triangle,PadState.R1,PadState.Sq,0,PadState.L1,PadState.Cross,PadState.Down,PadState.Circle,PadState.Left,PadState.L3};
        Expect(HandTest.Order.Length==12,"only two defense results");
        foreach(int i in HandTest.Order){
            var h=new HandTest();var active=Press(mappings[i]);
            Expect(!h.Sample(b,active,0,true,Cue.Cut).Hot,"attach with held key");
            Expect(!h.Sample(b,active,7,true,Cue.Cut).Hot,"attach must prime baseline");
            h.Sample(b,idle,10,true,Cue.Star);
            var f=h.Sample(b,active,11,true,Cue.Star);
            Expect(h.Serial==1&&h.Play.Current==(Cue)i&&f.Hot,"routing "+i);
            for(int j=12;j<1520;j+=2)h.Sample(b,active,j,true,Cue.Star);
            Expect(h.Serial==1&&!h.Play.Playing,"hold "+i);
            h.Sample(b,idle,1522,true,Cue.Star);
            Expect(h.Sample(b,active,1525,true,Cue.Star).Hot&&h.Serial==2,"retrigger "+i);
            Expect(!h.Sample(b,Press(PadState.Options),1529,true,Cue.Hook).Hot&&!h.Play.Playing,"STOP");
            Expect(!h.Sample(b,active,1540,false,Cue.Cut).Hot&&!h.Sample(b,active,1542,true,Cue.Cut).Hot,"background");
            Expect(h.Serial==2,"focus held");
            h.Sample(b,idle,1560,true,Cue.Cut);
            h.Sample(b,Press(PadState.Touch),1570,true,(Cue)i);
            Expect(h.Serial==3&&h.Play.Current==(Cue)i,"touch replay");
            h.Reset("inhibit");
            Expect(!h.Sample(b,active,1579,true,Cue.Cut).Hot&&h.Serial==3,"editing while held");
        }
        Console.WriteLine("PASS all 12 active buttons: startup, holds, retrigger, stop, touch, blur, edit. No hardware.");
        for(int i=0;i<2;i++){
            var h=new HandTest();h.Sample(b,idle,1,true,Cue.Cut);
            var p=i==0?new PadState{R2=45}:new PadState{L2=45};
            var v=h.Sample(b,p,3,true,Cue.Cut);
            Expect(h.Play.Armed&&v.Hot&&!v.Motors,"trigger pre-load");
            Expect(!h.Sample(b,idle,8,true,Cue.Cut).Hot&&!h.Play.Playing,"partial pull cancel");
            h.Sample(b,p,11,true,Cue.Cut);
            Expect(h.Sample(b,Press(-2+i),25,true,Cue.Cut).Motors,"release");
            h.Sample(b,idle,30,true,Cue.Cut);
            Expect(h.Play.Playing,"full pull release must complete");
        }
        var cfg=new FeelSettings{Body=72,Force=5,Swing=2,Echo=2,Flight=0};
        for(int j=0;j<13;j++){
            var tune=cfg.Curves[j];
            tune.Left=130-j;tune.Right=53+j;tune.Duration=48+j;tune.Delay=j-5;
            tune.Fade=52;tune.Speed=88;tune.Power=j%8;tune.Point=4+j%5;
        }
        string file=Path.Combine(a[0],"sim-tuning.ini");
        cfg.Save(file);cfg.Save(file);
        var restored=FeelSettings.Read(file);
        Expect(cfg.Body==restored.Body&&cfg.Force==restored.Force&&cfg.Flight==restored.Flight&&cfg.Echo==restored.Echo&&cfg.Swing==restored.Swing&&cfg.Sway==restored.Sway&&cfg.FingerDelay==restored.FingerDelay&&cfg.WandPower==restored.WandPower,"round trip");
        for(int j=0;j<13;j++)Expect(cfg.Curves[j].Serialize()==restored.Curves[j].Serialize(),"persist");
        int checkedCount=0;
        foreach(int len in new int[]{10,101,780})foreach(int lag in new int[]{-120,0,120})foreach(int speed in new int[]{60,100,160})
        for(int j=0;j<=13;j++){
            var c=(Cue)j;var t=cfg.For(c);t.Duration=len;t.Delay=lag;t.Speed=speed;
            var bank=new FeelBank(null,cfg);var x=Grip.Render(c,100,cfg.Shape(c),t);
            Expect(x.Length==bank.Ms(c)*192&&x.Length<=900*192,"length");
            Expect(!bank.Release(c,bank.Ms(c)).Hot,"stop");
            double l=0,r=0;
            for(int i=0;i<x.Length;i+=4){
                Expect(x[i]==0&&x[i+1]==0&&Math.Abs(x[i+2])<=1&&Math.Abs(x[i+3])<=1,"channel limit");
                if(c!=Cue.Draw&&i<Math.Abs(lag)*192)Expect(x[i+(lag>0?3:2)]==0,"onset delay");
                l+=x[i+2];r+=x[i+3];
            }
            Expect(Math.Abs(l)<0.0001&&Math.Abs(r)<0.0001,"neutral");
            checkedCount++;
        }
        Console.WriteLine("PASS two-stage triggers, 13 saved presets and "+checkedCount+" length/delay/speed combinations.");
    }
}
