using System;
using System.IO;
using System.Collections.Generic;
internal static class SenseCheck
{
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
    static int Main(string[] argv) {
        try{Run(argv);return 0;}catch(Exception e){Console.Error.WriteLine("FAIL: "+e.Message);return 1;}
    }
    static void Run(string[] a){
        var levels=new FeelSettings();
        var bank=new FeelBank(a[0],levels);
        var input=new PadState();
        int writes=0;
        int[] lengths={534,448,452,480,20,20,22,30,24,506,80,16,744};
        for(int k=0;k<13;k++)
        {
            Cue c=(Cue)k;
            Check(bank.Length(c)==lengths[k],"length "+k+"="+bank.Length(c));
            for(int shape=0;shape<=2;shape++){
            var wave=Grip.Render(c,100,shape);
            Check(wave.Length==192*FeelBank.Span(c,shape),"duration");
            for(int ch=0;ch<4;ch++){
                double pos=0,vel=0,peak=0;
                for(int t=ch;t<wave.Length;t+=4){
                    vel+=wave[t];pos+=vel;peak=Math.Max(peak,Math.Abs(wave[t]));
                }
                Check(ch<2?peak==0:(peak>0.1&&peak<1.0),"route "+k+"/"+ch);
                Check(Math.Abs(pos)<0.0001&&Math.Abs(vel)<0.0001,"neutral "+k+"/"+ch);
                Check(wave[wave.Length-4+ch]==0,"hard end");
            }
            foreach(var v in Grip.Render(c,0,shape))Check(v==0,"mute coils");}
            var trial=new Trial();
            trial.Start(c,false,0,input);
            bool low=false,hi=false,lt=false,rt=false;
            var output=new SenseOutput(delegate(SenseFrame v){
                var pkt=new byte[48];
                SenseWire.Fill(pkt,false,true,0,v);writes++;
                Check((pkt[1]&0xF1)==0 && pkt[2]==0,"no volume or LED write");
                for(int u=5;u<=10;u++)Check(pkt[u]==0,"audio field");
                Check(pkt[4]==v.Low&&pkt[3]==v.High,"motor order");
                if(v.R2.On)Check(pkt[11]==v.R2.Mode&& (pkt[1]&4)!=0,"right trigger");
                if(v.L2.On)Check(pkt[22]==v.L2.Mode&& (pkt[1]&8)!=0,"left trigger");
            },false);
            for(int t=0;t<=bank.Length(c)+5;t++)
            {
                var f=trial.Sample(bank,t,input);
                low|=f.Low!=0;hi|=f.High!=0;lt|=f.L2.On;rt|=f.R2.On;
                output.Flush(f,t);
                if(c==Cue.StarHit)Check(f.Same(bank.Release(Cue.Cut,t)),"equivalent impacts");
                if((int)c>=4)Check(t>=bank.Length(c)?!f.Hot:f.Motors,"hard stop "+c+" at "+t);
                if(k==0&&t>=390)Check(t>=412&&t<456?f.R2.Mode==0x26:!f.R2.On,"break then fingertip");
            }
            Check((k==0?!low:low)&&hi&&!trial.Playing&&!output.Active,"incomplete output "+k);
            Check(lt==(k==1||k==9||k==12)&&rt==(k==0||k==2||k==3),"wrong trigger "+k);
            if(k<4)
            {
                input.L2=240;input.R2=240;
                trial.Start(c,true,0,input);
                Check(!trial.Sample(bank,10,input).Hot&&trial.Armed,"requires up");
                input.L2=0;input.R2=0;
                var prep=trial.Sample(bank,30,input);
                Check(prep.Hot&&!prep.Motors,"armed without motor");
                input.R2=255;input.L2=255;
                Check(trial.Sample(bank,50,input).Motors&&!trial.Armed,"physical release");
                input.L2=input.R2=0;
                trial.Start(c,true,0,input);
                Check(!trial.Sample(bank,9000,input).Hot&&!trial.Armed,"timeout");
                trial.Start(c,false,0,input);trial.Cancel("stop");Check(!trial.Sample(bank,1,input).Hot,"cancel");
            }
        }
        Console.WriteLine("PASS: all 13 actions, one-shot, trigger side, pull, timeout, contact parity, hard cut. Mock writes "+writes);
        for(int style=0;style<3;style++){
            var cfg=new FeelSettings{Flight=style};
            var j=new FeelBank(null,cfg);
            var q=Grip.Render(Cue.Star,100,style);
            double a1=0,b1=0,a2=0,b2=0;
            for(int n=0;n<q.Length/4;n++){
                if(n<70*48){a1+=Math.Abs(q[n*4+2]);b1+=Math.Abs(q[n*4+3]);}
                if(n>155*48){a2+=Math.Abs(q[n*4+2]);b2+=Math.Abs(q[n*4+3]);}
            }
            if(style==1)Check(a1>0&&b1==0&&a2==0&&b2>0,"rightward traversal");
            if(style==2)Check(b1>0&&a1==0&&b2==0&&a2>0,"leftward traversal");
            Check(!j.Preview(Cue.Star,390).R2.On&&j.Preview(Cue.Star,364).R2.On,"break on release");
            var u=new Trial();input=new PadState();u.Start(Cue.Star,true,300,input);
            input.R2=80;u.Sample(j,310,input);
            Check(u.Sample(j,351,input).Motors&&u.Armed,"preload");
            input.R2=150;var rel=u.Sample(j,362,input);
            Check(!rel.R2.On&&rel.Motors&&!u.Armed,"manual departure");
        }
        Console.WriteLine("PASS: palm, left to right, right to left. Early/late cross-channel leakage = 0.");
        Check(bank.Ms(Cue.Hook)==18&&bank.Ms(Cue.Reel)==506&&bank.Ms(Cue.Swing)==744,"independent rope stages");
        for(int t=448;t<2400;t++)Check(!bank.Preview(Cue.Hook,t).Hot,"no auto reel/swing");
        for(int t=506;t<2400;t++)Check(!bank.Preview(Cue.Reel,t).Hot,"no auto swing");
        foreach(Cue k in new Cue[]{Cue.Draw,Cue.Star}){
            var right=Grip.Render(k,100,3);double max=0,acc=0;
            for(int n=0;n<right.Length;n+=4){
                Check(right[n]==0&&right[n+1]==0&&right[n+2]==0,"wand isolation");
                max=Math.Max(max,Math.Abs(right[n+3]));acc+=right[n+3];
            }
            Check(max>0&&max<0.64&&Math.Abs(acc)<0.0001,"wand strength");
        }
        Console.WriteLine("PASS: isolated L2, reel + swing. Right-grip-only wand pre-load & release.");
        var q1=new FeelSettings{Flight=0,TipPower=0,TipDelay=30};
        var q2=new FeelBank(null,q1);
        Check(!q2.Release(Cue.Star,45).R2.On,"finger disable");
        q1.TipPower=4;q2=new FeelBank(null,q1);
        Check(!q2.Release(Cue.Star,29).R2.On&&q2.Release(Cue.Star,30).R2.On&&!q2.Release(Cue.Star,93).R2.On,"finger placement");
        var z=new SenseFrame{L2=Gate.Resistance(2,6,4,0),R2=Gate.Break(2,5,6),Low=253,High=74};
        byte[] bt=new byte[78];SenseWire.Fill(bt,true,true,0x11,z);
        Check(bt[0]==49&&bt[1]==16&&bt[2]==16&&bt[3]==14&&bt[13]==37&&bt[14]==36&&bt[16]==5&&bt[24]==33,"BT");
        if(a.Length>1)File.WriteAllBytes(a[1],bt);
        byte[] usb=new byte[64];SenseWire.Fill(usb,false,false,0,z);
        Check(usb[1]==15&&usb[11]==37&&usb[22]==33&&usb[39]==0,"old USB firmware");
        var released=new SenseFrame{SendMotors=true,SendL2=true,SendR2=true};
        SenseWire.Fill(usb,false,true,0,released);
        Check(usb[1]==14&&usb[3]==0&&usb[4]==0&&usb[11]==5&&usb[22]==5,"reset");
        byte[] state=new byte[64];state[0]=1;state[5]=58;state[6]=233;state[8]=0x22;state[9]=0x13;
        Check(PadState.Decode(state,false,out input)&&input.L2==58&&input.R2==233&&input.Keys==(PadState.Cross|PadState.Right|PadState.Create|PadState.R1|PadState.L1),"USB input");
        state[0]=49;state[6]=9;state[7]=111;state[9]=0x18;
        Check(PadState.Decode(state,true,out input)&&input.L2==9&&input.R2==111&&input.Keys==PadState.Sq,"BT input");
        state[0]=1;state[5]=0x08;state[8]=22;state[9]=91;
        Check(PadState.Decode(state,true,out input)&&input.L2==22&&input.R2==91,"BT simple");
        levels.Body=0;levels.Force=0;bank=new FeelBank(a[0],levels);
        for(int j=0;j<13;j++)for(int t=0;t<900;t++)Check(!bank.Preview((Cue)j,t).Hot,"mute");
        Console.WriteLine("PASS: trigger bytes, old firmware, USB/BT input, both levels zero. No device access.");
    }
}
