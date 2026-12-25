using System;

// Physical inputs in the tuning window. No Steam mapping is altered. Sampling
// on the I/O thread captures short down/up pairs, independent of WPF updates.
internal sealed class HandTest
{
    public static readonly int[] Buttons={-2,-1,PadState.Up,PadState.Triangle,PadState.R1,PadState.Sq,
        0,PadState.L1,PadState.Cross,PadState.Down,PadState.Circle,PadState.Left,PadState.L3};
    public static readonly string[] Keys={"R2","L2","↑","△","R1","□","L1","L1","×","↓","○","←","L3","","左杆轻推","左杆推深","右杆向下","右杆横推","R3","按下 ×","松开 ×","R3 后段","↑","△"};
    public static readonly int[] MovementOrder={14,15,16,17,19,20,18,21};
    public static readonly int[] Order={0,1,9,12,2,3,4,5,8,10,11,7};
    public readonly Trial Play=new Trial();
    public int Serial;
    public bool Cut,DrinkTiming=false;
    long sipDue=-1;
    bool baseline,blockR,blockL,stopped;
    FeelBank configured;
    SnapPair snaps;
    public void Stop(){stopped=true;}
    bool centered;
    int stride,lastRoute,handSide;
    long nextStep,settle;
    static bool Neutral(PadState p){
        return Math.Abs(p.LX-128)<25&&Math.Abs(p.LY-128)<25&&Math.Abs(p.RX-128)<25&&Math.Abs(p.RY-128)<25;
    }
    void ClearMotion(){
        centered=false;stride=lastRoute=handSide=0;nextStep=settle=0;
    }
    void Move(FeelBank bank,PadState p,long now)
    {
        if(Neutral(p)){
            centered=true;lastRoute=handSide=stride=0;nextStep=0;settle=0;
            return;
        }
        if(!centered||p.Keys!=0||p.L2>5||p.R2>5||
           (Play.Playing&&!MotionProfile.Travel(Play.Current)))return;
        int lx=p.LX-128,ly=p.LY-128,rx=p.RX-128,ry=p.RY-128;
        int len=lx*lx+ly*ly;
        // A short settling interval avoids a stray walking step on a fast push.
        if(settle==0){settle=now+43;return;}
        if(now<settle)return;
        int route=0,side=1,period=0;
        if(Math.Abs(rx)>60&&Math.Abs(rx)>Math.Abs(ry)){route=4;side=rx<0?1:-1;period=284;}
        else if(ry>60){route=3;period=ry>103?385:590;}
        else if(ry< -65){route=5;period=1100;}
        else if(len>31*31){route=len>(lastRoute==2?80*80:94*94)?2:1;period=route==1?642:len>120*120?247:329;}
        if(route==0)return;
        if(lastRoute!=route||handSide!=side){
            if(lastRoute!=0&&now<nextStep-100&&route==1)return;
            stride=0;lastRoute=route;handSide=side;nextStep=now;
        }
        if(now<nextStep)return;
        int variant=((stride%2)==0?1:-1)*side;
        Cue c=route==1?Cue.Walk:route==2?Cue.Run:route==3?Cue.Sneak:Cue.Climb;
        if(route==2)variant*=stride==0?2:period<280?3:1;
        if(route==5){if(stride!=0)return;variant=3;}
        Begin(c,false,now,p,false);Play.Variant=variant;
        Play.Notice=MotionProfile.Label(c,variant);
        nextStep=now+period;stride++;
    }
    // R3 previews the ordinary frontal execution. In the game the exact
    // withdrawal time comes from the paired animation, not this preview timer.
    long drawDue=-1,jumpAt=-1,touchDown=-1;
    int simulated=1;
    void ClearPair(){drawDue=jumpAt=touchDown=sipDue=-1;}
    bool NextPart(FeelBank bank,PadState p,long now,Cue focus)
    {
        if(sipDue>=0){
            if(focus<Cue.Sip){ClearPair();return false;}
            if(now>=sipDue)Begin(Cue.Sip,false,now,p,false);
            else Play.Notice="吞咽前  "+(sipDue-now)+" ms";
            return true;
        }
        if(jumpAt>=0){
            if(!MotionProfile.New(focus)){ClearPair();return false;}
            if(p.Held(PadState.Cross)){
                Play.Notice="松开 × 落地  "+MotionProfile.SimulatedLanding(now-jumpAt)+"%";
                return true;
            }
            if(touchDown<0){
                simulated=MotionProfile.SimulatedLanding(now-jumpAt);
                touchDown=Math.Max(jumpAt+260,now+58);
            }
            if(now>=touchDown){
                int level=simulated;
                Begin(Cue.Land,false,now,p,false);
                Play.Variant=level;
                Play.Notice=MotionProfile.Label(Cue.Land,level);
            }
            return true;
        }
        if(drawDue<0)return false;
        if(now>=drawDue){
            Begin(Cue.Withdraw,false,now,p,false);
            Play.Notice="忍杀  ·  拔刀";
        }
        return true;
    }
    int lastKeys;
    public void Reset(string text)
    {ClearPair();ClearMotion();baseline=false;Cut=true;Play.Cancel(text);configured=null;stopped=false;}
    void Begin(Cue cue,bool live,long now,PadState p,bool full)
    {
        ClearPair();Cut=true;Serial++;
        // If the first packet was already over the break point, fire in
        // this sample. The preceding baseline packet proved it was released.
        Play.Start(cue,live,now-(live||full?0:FeelBank.LeadMs[(int)cue]),new PadState());
    }
    public SenseFrame Sample(FeelBank bank,PadState p,long now,bool enabled,Cue focus)
    {
        if(!bank.Levels.SnapGates)return Run(bank,p,now,enabled,focus);
        if(configured!=bank){configured=bank;snaps=new SnapPair(bank);}
        if(p.Held(PadState.Options))stopped=true;
        else if(stopped&&enabled&&baseline&&(p.R2>8||p.L2>8||p.Keys!=0))stopped=false;
        var gated=snaps.Filter(p,enabled,unchecked((int)now));
        var v=Run(bank,gated,now,enabled,focus);
        return snaps.Apply(v,enabled&&!stopped);
    }
    SenseFrame Run(FeelBank bank,PadState p,long now,bool enabled,Cue focus)
    {
        Cut=false;
        if(!enabled||!baseline)
        {
            ClearPair();ClearMotion();centered=enabled&&Neutral(p);lastKeys=p.Keys;blockL=p.L2>5;blockR=p.R2>5;baseline=enabled;
            if(Play.Playing){Cut=true;Play.Cancel("已复位");}
            return new SenseFrame();
        }
        int rise=p.Keys&~lastKeys;lastKeys=p.Keys;
        if(p.L2<=5)blockL=false;
        if(p.R2<=5)blockR=false;
        bool left=!blockL&&p.L2>=9,right=!blockR&&p.R2>=9;
        if(left)blockL=true;if(right)blockR=true;
        if(p.Held(PadState.Options)){
            ClearPair();ClearMotion();
            if(Play.Playing||(rise&PadState.Options)!=0){Cut=true;Play.Cancel("已停止并复位");}
            return new SenseFrame();
        }
        if(Play.Armed&&(FeelBank.Left(Play.Current)?p.L2:p.R2)<=5){
            Cut=true;Play.Cancel("扳机已松开");
        }
        int before=Serial;
        if(right||left)Begin(right?Cue.Star:Cue.Hook,true,now,p,false);
        else if((rise&PadState.R3)!=0){
            Begin(Cue.Finish,false,now,p,false);
            Play.Notice="忍杀  ·  刺入";
            drawDue=now+Math.Max(MotionProfile.DrawGap,bank.Ms(Cue.Finish)+44);
        }
        else if(MotionProfile.New(focus)&&focus<Cue.Sip&&(rise&PadState.Cross)!=0){
            Begin(Cue.Takeoff,false,now,p,false);jumpAt=now;
            Play.Notice="起跳  ·  松开 × 落地";
        }
        else if((rise&PadState.Create)!=0){Begin(Cue.Climb,false,now,p,false);Play.Variant=2;}
        else if((rise&PadState.Touch)!=0){
            Begin(focus,false,now,p,true);
            if(focus==Cue.Land)Play.Variant=simulated;
        }
        else{
            // Ignore the intermediate diagonal on the D-pad.
            int dirs=PadState.Left|PadState.Right|PadState.Up|PadState.Down;
            int d=p.Keys&dirs;
            if((d&(d-1))!=0)rise&=~dirs;
            if(focus>=Cue.Sip&&(rise&PadState.Up)!=0){
                if(!DrinkTiming)Begin(Cue.Sip,false,now,p,false);
                else if(sipDue<0){
                    ClearPair();Cut=true;Play.Cancel("举起葫芦");sipDue=now+700;
                }
            }
            else if(focus>=Cue.Sip&&(rise&PadState.Triangle)!=0)Begin(Cue.Swap,false,now,p,false);
            else if((rise&PadState.Right)!=0)Begin(Cue.Heavy,false,now,p,false);
            else for(int i=2;i<Buttons.Length;i++){
                if((rise&Buttons[i])!=0){Begin((Cue)i,false,now,p,false);break;}
            }
        }
        if(before==Serial){
            if(!NextPart(bank,p,now,focus)&&focus<Cue.Sip)Move(bank,p,now);
        }
        else{ClearMotion();centered=Neutral(p);}
        return Play.Sample(bank,now,p);
    }
}
