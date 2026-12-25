using System;
using System.IO;
using System.Threading;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;
internal static class InputCheck
{
    static void Require(bool ok,string label){if(!ok)throw new Exception("Input check: "+label);}
    class Fake:IGripPort
    {
        public bool broken,dead;
        public int count;
        public void Check(){if(broken||dead)throw new IOException("endpoint changed");}
        public void Push(float[] v){Check();count++;}
        public void Clear(){Check();}
        public void Dispose(){dead=true;}
    }
    static void Routing()
    {
        var a=new Fake();var b=new Fake();var c=new Fake();int attempts=0;
        using(var route=new GripRoute(delegate(){attempts++;return attempts==1?a:attempts==2?b:attempts==3?null:c;})){
            float[] frame=new float[16];
            Require(route.Push(20,frame)&&a.count==1,"first send");
            a.broken=true;
            Require(route.Push(140,frame)&&a.dead&&b.count==1&&route.Recovered==1,"swap inside a hit");
            b.broken=true;
            route.Refresh(1400);
            Require(!route.Connected&&b.dead&&!route.Push(1500,frame),"unplug");
            route.Refresh(2560);Require(attempts==3,"bounded retry");
            route.Refresh(2700);
            Require(route.Connected&&route.Recovered==2&&c.count==0,"no stale effect after reconnect");
            Require(route.Push(2800,frame)&&c.count==1,"new hit");
        }
        Require(c.dead,"close");
        Console.WriteLine("PASS audio endpoint replaced, disappeared, recovered, no replay, correct port release.");
    }
    static void Mapping()
    {
        int[] keys={PadState.Cross,PadState.Circle,PadState.Sq,PadState.Triangle,PadState.R1,PadState.L1,
                    PadState.Up,PadState.Down,PadState.Left,PadState.Right,PadState.L3,PadState.R3,PadState.Create,PadState.Options,PadState.Touch};
        int[] mask={0x1000,0x2000,0x4000,0x8000,0x200,0x100,1,2,4,8,0x40,0x80,0x20,0x10,0x20};
        PadState p=new PadState{LX=127,LY=128,RX=127,RY=128};
        for(int j=0;j<keys.Length;j++){
            p.Keys=keys[j];
            var f=GameButtons.Translate(p,true);
            Require(f.Buttons==mask[j]&&f.Left==0&&f.Right==0,"PS key "+j);
            Require(GameButtons.Translate(p,false).Same(new GameButtons()),"suspended input");
        }
        p.Keys=0;
        for(int i=0;i<256;i++)for(int j=0;j<256;j++){
            p.R2=i;p.L2=j;
            var f=GameButtons.Translate(p,true);
            Require(f.Left==0&&f.Right==0&&f.Buttons==(((i>=5?i:0)<<24)|((j>=5?j:0)<<16)),"trigger to camera");
        }
        p.L2=p.R2=0;
        for(int x=0;x<256;x++)for(int y=0;y<256;y++){
            p.LX=p.RX=x;p.LY=p.RY=y;
            var f=GameButtons.Translate(p,true);
            int dx=x<127?x-127:x>128?x-128:0,dy=y<127?y-127:y>128?y-128:0;
            Require((f.Left==0)==(dx==0&&dy==0)&&f.Right==f.Left,"1 percent centered band");
            Require(Math.Sign((short)f.Right)==Math.Sign(dx)&&Math.Sign((short)(f.Right>>16))==-Math.Sign(dy),"direction");
            var custom=GameButtons.Translate(p,true,new StickSettings{Left=8,Right=15,LeftFloor=1300,RightFloor=2100});
            double s=StickSettings.Radius(x,y);
            Require((custom.Left==0)==(s<=.08)&&(custom.Right==0)==(s<=.15),"custom dead zones");
            Require(s<=.08||StickSettings.Magnitude(custom.Left)>.129,"left floor");
            Require(s<=.15||StickSettings.Magnitude(custom.Right)>.209,"right floor");
        }
        Require(StickSettings.Map(126,128,1,0)!=0&&StickSettings.Map(129,128,1,0)!=0,"light pressure");
        p.LX=p.RY=0;p.RX=p.LY=255;
        var end=GameButtons.Translate(p,true);
        Require((short)end.Left==-32768&&(end.Left>>16)==-32768&&(short)end.Right==32767&&(end.Right>>16)==32767,"range");
        Console.WriteLine("PASS 15 PS keys, 65536 trigger pairs, 65536 stick positions, release, direction, saturation and focus.");
    }
    static void Adaptive()
    {
        var set=new FeelSettings{SnapGates=true};
        set.For(Cue.Star).Power=5;set.For(Cue.Star).Point=4;
        set.For(Cue.Hook).Power=5;set.For(Cue.Hook).Point=4;
        var b=new FeelBank(null,set);
        var pair=new SnapPair(b);
        var p=new PadState{LX=128,LY=128,RX=128,RY=128};
        var empty=new SenseFrame();
        Require(!pair.Apply(empty,false).Hot,"no menu gate");
        pair.World=true;
        pair.Filter(p,true,0);
        var primed=pair.Apply(empty,true);
        Require(primed.R2.Mode==0x25&&primed.R2.Mask==24&&primed.R2.Values==4&&!primed.Motors&&primed.L2.Same(primed.R2),"both 3-4, no buzz");
        var raw=new byte[48];var outDev=new SenseOutput(delegate(SenseFrame frame){SenseWire.Fill(raw,false,true,0,frame);},false);
        outDev.Flush(primed,0);
        Require(raw[1]==12&&raw[11]==0x25&&raw[12]==24&&raw[14]==4&&raw[22]==0x25&&raw[23]==24&&raw[25]==4,"HID dual wall");
        Require(pair.R.Threshold==106&&pair.L.ResetAt==60,"exact points");
        for(int i=0;i<106;i++){
            p.R2=p.L2=i;
            var sample=pair.Filter(p,true,i+1);
            Require(GameButtons.Translate(sample,true).Buttons==0&&pair.Apply(empty,true).Same(primed),"no premature action "+i);
        }
        p.R2=106;var r=pair.Filter(p,true,110);
        var contact=pair.Apply(b.Release(Cue.Star,17),true);
        outDev.Flush(contact,110);
        Require(r.R2==255&&r.L2==0&&pair.R.Edge&&!contact.R2.On&&contact.L2.On&&contact.Motors,"snap right");
        Require(raw[11]==5&&raw[22]==0x25&&raw[20]==0,"unload R only");
        p.R2=0;Require(pair.Filter(p,true,113).R2==255,"fast tap");
        p.R2=92;p.L2=173;
        var both=pair.Filter(p,true,132);
        Require(both.L2==255&&both.R2==255&&pair.L.Edge&&!pair.R.Edge,"overlap");
        for(int i=0;i<500;i++){
            p.R2=61+i%195;p.L2=255-i%195;
            both=pair.Filter(p,true,133+i);
            var v=pair.Apply(b.Release(Cue.Reel,i),true);
            Require(!v.L2.On&&!v.R2.On&&!pair.R.Edge&&!pair.L.Edge&&both.R2==255&&both.L2==255,"held no friction or repeat");
        }
        p.L2=60;p.R2=61;pair.Filter(p,true,700);
        var rearm=pair.Apply(empty,true);Require(rearm.L2.On&&!rearm.R2.On,"separate reset");
        p.L2=106;pair.Filter(p,true,730);
        Require(pair.L.Count==2&&pair.R.Count==1,"retrigger left");
        p.L2=p.R2=245;pair.Filter(p,false,733);
        Require(!pair.Apply(primed,true).Hot&&pair.Filter(p,true,766).R2==0&&pair.Filter(p,true,955).L2==0,"focus loss and held reconnect");
        p.L2=p.R2=0;pair.Filter(p,true,1000);
        p.L2=p.R2=241;pair.World=false;
        var scene=pair.Filter(p,true,1040);Require(scene.L2==0&&scene.R2==0&&!pair.Apply(primed,false).Hot,"no stale on death");
        pair.World=true;scene=pair.Filter(p,true,1080);Require(scene.L2==0&&scene.R2==0,"held on spawn");
        byte[] bytes=new byte[64];bytes[0]=1;bytes[8]=8;bytes[42]=0x13;bytes[43]=4;bytes[48]=0x22;
        Require(PadState.Decode(bytes,false,out p)&&p.R2Mode==2&&p.L2Mode==2&&p.R2Zone==3&&p.L2Zone==4,"L/R device response");
        p=new PadState{LX=128,LY=128,RX=128,RY=128,Keys=PadState.Cross};
        for(int i=0;i<=255;i++)for(int j=0;j<=255;j++){
            p.R2=p.L2=0;pair.Filter(p,true,1200);
            p.R2=i;p.L2=j;
            var state=GameButtons.Translate(pair.Filter(p,true,1201),true);
            Require(state.Buttons==(0x1000|((i>=106?255:0)<<24)|((j>=106?255:0)<<16))&&state.Left==0&&state.Right==0,"gated pair");
            pair.Filter(p,false,1202);
        }
        foreach(int zone in new[]{4,5,6,7,8}){
            set.For(Cue.Star).Point=zone;set.For(Cue.Hook).Point=12-zone;
            var f=new FeelBank(null,set);var sw=new SnapPair(f);var h=new HandTest();
            p=new PadState();h.Sample(f,p,0,true,Cue.Star);
            p.R2=sw.R.Threshold-1;p.L2=sw.L.Threshold-1;
            Require(!h.Sample(f,p,5,true,Cue.Star).Motors&&h.Serial==0,"quiet before snap");
            p.R2++;var v=h.Sample(f,p,20,true,Cue.Star);
            Require(v.Motors&&!v.R2.On&&v.L2.On&&h.Serial==1&&h.Play.Current==Cue.Star,"preview 1");
            p.R2=0;p.L2++;v=h.Sample(f,p,60,true,Cue.Hook);
            Require(v.Motors&&!v.L2.On&&v.R2.On&&h.Serial==2&&h.Play.Current==Cue.Hook,"preview 2");
            p.Keys=PadState.Options;Require(!h.Sample(f,p,90,true,Cue.Cut).Hot,"preview stop");
        }
        set.Force=0;pair=new SnapPair(new FeelBank(null,set));pair.Filter(new PadState(),true,1);
        Require(!pair.Apply(primed,true).Hot,"force off");
        Console.WriteLine("PASS 65536 snap pairs, USB arm and release, shallow pull, hold, tap, independent retrigger, all 5 points, menu/death, reconnect, workshop.");
    }
    static int Main(string[] args)
    {
        Mapping();Routing();Adaptive();
        var fight=new SenseCombat(new FeelBank(null,new FeelSettings()));
        var wolf=new Frame{Actor=1,Hp=10};
        fight.Step(10,wolf,new PadState(),-1);wolf.Actions=1;
        fight.Step(20,wolf,new PadState(),4);
        Require(fight.Current==Cue.StarHit&&fight.SameFrameThrow,"simultaneous throw and contact");
        fight.Step(25,wolf,new PadState(),-1);Require(!fight.SameFrameThrow,"no repeated throw");
        if(args.Length==0)return 0;
        if(args[0]!="--hardware")return 2;
        var proc=Process.GetCurrentProcess();
        using(var link=new PadLink(proc.Id,Console.WriteLine))
        using(var f=MemoryMappedFile.OpenExisting(@"Local\SekiroPS5_v1_"+proc.Id))
        using(var s=f.CreateViewAccessor(0,64,MemoryMappedFileAccess.Read)){
            Thread.Sleep(540);link.Inspect(1000);
            Require(s.ReadInt32(0)>20&&s.ReadInt32(4)==0x35445331&&s.ReadInt32(8)==proc.Id,"report stream");
            Require(s.ReadInt32(20)==0&&s.ReadInt32(24)==0&&s.ReadInt32(28)==0,"no foreground input");
            Console.WriteLine("PASS physical reader with neutral background input. Frames="+s.ReadInt32(0)/2);
        }
        return 0;
    }
}
