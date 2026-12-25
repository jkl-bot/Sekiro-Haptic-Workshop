using System;
using System.IO;
internal static class ImpactCheck {
    static void Verify(bool good,string why){if(!good)throw new Exception(why);}
    static void Main(string[] args) {
        long t=0;
        bool connected=true;
        ushort l=0,r=0;
        int[] L={60292,65535,65535,65535,60292}, R={52428,61603,65535,65535,52428};
        int[] holds={78,96,110,168,78};
        int[] duration={125,150,110,168,125};
        ushort[] swordL=new ushort[duration[0]+1],swordR=new ushort[duration[0]+1];
        using(var m=new Motors(null,args[0],true,delegate{return t;},delegate(int n){return n==0 && connected?0u:1167u;},delegate(int d,ushort a,ushort b){ if(!connected)return 1167u; l=a;r=b;return 0u; })){
            for(int k=0;k<5;k++){
                m.Tick();m.Pulse(k); int total=0,decays=0;
                Verify(l==L[k] && r==R[k],"weak onset");
                if(k==0){swordL[0]=l;swordR[0]=r;}
                if(k==4) Verify(l==swordL[0] && r==swordR[0] && duration[0]==duration[4],"throw onset must match sword");
                for(int n=1;n<=duration[k];++n){
                    int ol=l,or=r;
                    t++;m.Tick();
                    if(n<duration[k] && n<=holds[k]) Verify(l==L[k] && r==R[k],"early fall");
                    if(k==0){swordL[n]=l;swordR[n]=r;}
                    if(k==4) Verify(l==swordL[n] && r==swordR[n],"throw must match sword at every tick");
                    Verify(l<=ol && r<=or,"rebound");
                    if(l<ol || r<or) decays++;
                    if(n<duration[k]) Verify(l>0 && r>0 && m.Playing,"too short");
                    total+=ol+or;
                }
                Verify(l==0 && r==0 && !m.Playing,"stop");
                if(k==2 || k==3)
                    Verify(decays==1 && total==duration[k]*131070,"deflect should hold both motors at full speed up to cutoff");
                else Verify(decays>=5,"gradual release");
                Console.WriteLine("kind {0} hold={1} duration={2} decay steps={3} normalized full output={4:F1} ms",k,holds[k],duration[k],decays,total/131070.0);
                t+=500;
            }
            var detector=new Contacts();
            Frame f=new Frame{Actor=7,Hp=50};
            Verify(detector.Update(f,t++)==-1,"attach");
            f.Mark(30500); Verify(detector.Update(f,t++)==-1,"no vibration on throw");
            f.Mask=0;Verify(detector.Update(f,t+=100)==-1,"miss");
            f.Mark(3999704);Verify(detector.Update(f,t+=100)==4,"impact");
            f.Mark(3999704);Verify(detector.Update(f,t+=10)==-1,"dedup two sources");
            f.Mask=0; detector.Update(f,t+=65);
            f.Mark(3999701);f.Mark(110200); Verify(detector.Update(f,t+=80)==1,"chase");
            f.Hp--;Verify(detector.Update(f,t++)==-2,"protect damage");
            m.Pulse(4);m.Suppress(185);t+=95;m.Pulse(3);
            Verify(m.Accepted==6,"damage suppression");
            t+=300; m.Tick();Verify(l==0 && r==0,"damage cleanup");
            m.Pulse(4);connected=false;t+=10;m.Tick();Verify(!m.Playing,"disconnect");
            connected=true;t+=311;m.Tick();m.Pulse(4);Verify(m.Playing,"reconnect");
            t+=70;m.Pulse(0); Verify(l==L[0] && r==R[0],"new attack overriding tail");
            m.Stop();Verify(!m.Playing && l==0 && r==0,"unfocus");
            for(int n=0;n<11;n++){m.Pulse(4); t+=60;m.Tick();}
            Verify(!m.Playing && l==0 && r==0,"burst cap");
        }
        Console.WriteLine("OK No physical output. 5 profiles, miss, dedup, chase, damage, reconnect, refocus and burst limit.");
    }
}
