using System;
using System.IO;
using System.Diagnostics;
using System.Threading;

// Edge-triggered action reader for the DualSense package only. Inputs can
// prepare a trigger but cannot cause a throw, a hit, or a grappling impulse.
internal sealed class SenseCombat
{
    const int Fire=1,Hook=2,Reel=4,Throw=8,Tool=16,PrepThrow=32,PrepStar=64,
              PrepHook=128,PrepTool=256,Draw=512,Travel=1024,EndRope=2048;
    FeelBank bank;
    public bool Idle(long t){return t-onset>=bank.Ms(body)&&t-last[(int)Cue.Star]>=bank.Ms(Cue.Star)&&travelDue<0;}
    public void Configure(FeelBank next){bank=next;onset=kickR=kickL=-10000;}
    long actor;
    int prior,priorMotion,priorExtra;
    public readonly LandingTracker Height=new LandingTracker();
    long mainThrust;
    bool pullPending;
    long lastFoot,lastHand,lastBlade;
    public int Variant{get;private set;}
    long readyR,readyL,pressR,pressL,kickR,kickL,onset,damage,lockR,lockL;
    long[] last=new long[(int)Cue.Swap+1];
    long canTravel,travelDue;
    Cue right=Cue.Star,left=Cue.Hook,body=Cue.Cut;
    bool highR,highL;
    public bool Cancelled,Fresh,SameFrameThrow;
    public Cue Current{get{return body;}}
    public bool Shield(long t){return t>=damage&&t-damage<360;}
    public SenseCombat(FeelBank b){bank=b;Reset();}
    public void Reset()
    {
        canTravel=travelDue=-1;
        lastFoot=lastHand=lastBlade=-10000;
        Height.Reset();mainThrust=-10000;pullPending=false;
        prior=priorMotion=priorExtra=Variant=0;actor=0;Fresh=SameFrameThrow=false;Cancelled=true;
        highL=highR=false;
        readyR=readyL=pressR=pressL=lockR=lockL=0;
        onset=kickR=kickL=damage=-10000;
        for(int j=0;j<last.Length;j++)last[j]=-10000;
    }
    bool Unique(Cue cue,long t,int window)
    {
        if(t-last[(int)cue]<window)return false;
        last[(int)cue]=t;return true;
    }
    void Start(Cue k,long now,int variant=0){body=k;onset=now;Variant=variant;Fresh=true;}
    void ContactMotion(int edges,long t,int contact)
    {
        if(edges==0||contact==-2)return;
        int shape;
        var cue=MotionProfile.Decode(edges,out shape);
        if(cue==Cue.Finish){
            if(t-lastBlade<(shape==2?188:118)||contact==2||contact==3||t-damage<85)return;
            if(shape==1){mainThrust=t;pullPending=true;}
            lastBlade=t;SameFrameThrow=false;canTravel=travelDue=-1;
            Start(cue,t,shape);return;
        }
        // A footfall must never replace a sword hit, a deflection, a flying
        // shuriken on the other grip, or an impending cable transition.
        if(Fresh||contact>=0||t-lastBlade<260||t-damage<130||travelDue>=0||
           t-last[(int)Cue.Star]<bank.Ms(Cue.Star))return;
        if(!MotionProfile.Travel(body)&&t-onset<bank.Ms(body)+24)return;
        if(cue==Cue.Climb){
            if(t-lastHand<53)return;
            lastHand=t;
        }else{
            if(t-lastFoot<122||t-lastHand<135)return;
            lastFoot=t;
        }
        Start(cue,t,shape);
    }
    void ActionContact(long t,int air,int extra,int contact)
    {
        if((extra&LandingTracker.Out)!=0&&pullPending){
            pullPending=false;
            if(t-mainThrust>=125&&t-mainThrust<=6000&&t-lastBlade>=95&&
               !Fresh&&contact<0&&t-damage>100&&t-last[(int)Cue.Star]>=bank.Ms(Cue.Star)&&
               (MotionProfile.New(body)||t-onset>bank.Ms(body))){
                lastBlade=t;Start(Cue.Withdraw,t);return;
            }
        }
        if(air==0||contact>=0||Fresh||t-lastBlade<230||t-damage<120||
            t-last[(int)Cue.Star]<bank.Ms(Cue.Star))return;
        // An actual ground contact ends an active cable sequence. Airborne
        // hand and foot effects must never truncate the reel in mid-flight.
        if(air==LandingTracker.Ground&&FeelBank.Left(body))EndCable(t);
        if(travelDue>=0||(!MotionProfile.Travel(body)&&body!=Cue.Takeoff&&
           t-onset<bank.Ms(body)+12))return;
        if(air==LandingTracker.Ground){
            lastFoot=t;Start(Cue.Land,t,Height.Level);
        }else{
            lastFoot=t;Start(Cue.Takeoff,t);
        }
    }
    void UseItem(long t,int extra,int contact)
    {
        const int Drink=128,Change=256;
        if((extra&(Drink|Change))==0||Fresh||contact!=-1||t-damage<125||t-lastBlade<235||
           t-last[(int)Cue.Star]<bank.Ms(Cue.Star)||travelDue>=0)return;
        // A queue request or a button edge never makes a click. Both events
        // come from the active player animation and must yield to combat.
        if(!MotionProfile.Travel(body)&&body!=Cue.Sip&&body!=Cue.Swap&&
           t-onset<bank.Ms(body))return;
        Cue cue=(extra&Drink)!=0?Cue.Sip:Cue.Swap;
        if(!Unique(cue,t,cue==Cue.Sip?230:78))return;
        Start(cue,t);
    }
    void EndCable(long now)
    {
        canTravel=travelDue=-1;
        readyL=pressL=0;kickL=-10000;
        if(FeelBank.Left(body)&&onset>=0&&now-onset<bank.Ms(body)){
            onset=-10000;Cancelled=true;
        }
    }
    void Shoot(Cue c,long now)
    {
        if(!Unique(c,now,c==Cue.Reel?300:66))return;
        if(c==Cue.Reel){canTravel=now+1900;travelDue=-1;}
        else if(c!=Cue.Swing){canTravel=travelDue=-1;}
        if(FeelBank.Left(c)){
            readyL=pressL=0;left=c;kickL=now;lockL=now+75;
        }else{
            readyR=pressR=0;right=c;kickR=now;lockR=now+75;
        }
        Start(c,now);
    }
    public SenseFrame Tick(long now)
    {
        long age=now-onset;
        var f=age>=0&&age<bank.Ms(body)?bank.Release(body,(int)age,Variant):new SenseFrame();
        // Hands remain independent while a hit replaces the current body pulse.
        f.R2=now<readyR ? bank.Prime(right) : now<pressR ? bank.Prime(Cue.Star)
              : now>=kickR&&now-kickR<bank.Ms(right)?bank.Release(right,(int)(now-kickR)).R2:Gate.Off;
        f.L2=now<readyL||now<pressL ? bank.Prime(Cue.Hook)
              : now>=kickL&&now-kickL<bank.Ms(left)?bank.Release(left,(int)(now-kickL)).L2:Gate.Off;
        return f;
    }
    public SenseFrame Step(long t,Frame f,PadState p,int contact)
    {
        Fresh=Cancelled=SameFrameThrow=false;
        if(f.Actor==0||actor!=f.Actor){
            Reset();actor=f.Actor;prior=f.Actions;priorMotion=f.Movement;priorExtra=f.Extra;highR=p.R2>6;highL=p.L2>6;return new SenseFrame();
        }
        int bits=f.Actions&~prior;prior=f.Actions;
        int moves=f.Movement&~priorMotion;priorMotion=f.Movement;
        int extra=f.Extra&~priorExtra;priorExtra=f.Extra;
        if(f.Hp<=0||contact==-2){Height.Reset();pullPending=false;}
        if(contact==-2)
        {
            EndCable(t);
            pressR=pressL=readyL=readyR=0;kickL=kickR=-10000;
            lockL=lockR=t+85;
            if(Unique(Cue.Hurt,t,80)){Start(Cue.Hurt,t);damage=t;}
            return Tick(t);
        }
        if(f.Hp==0){
            if(t-damage<bank.Ms(Cue.Hurt))return Tick(t);
            if(onset>=0||pressR>0||pressL>0||readyR>0||readyL>0){
                Reset();actor=f.Actor;prior=f.Actions;priorMotion=f.Movement;priorExtra=f.Extra;
            }
            return new SenseFrame();
        }
        if((bits&(EndRope|PrepHook))!=0)EndCable(t);
        if(p.R2<5){highR=false;pressR=0;}
        if(p.L2<5){highL=false;pressL=0;}
        // An early detent before game confirmation. If there is no actual
        // action animation, neither the grips nor the release fire.
        if(!highR&&p.R2>=8){highR=true;if(t>=lockR&&t>=readyR)pressR=t+260;}
        if(!highL&&p.L2>=8){highL=true;if(t>=lockL&&t>=readyL)pressL=t+250;}
        if((bits&PrepThrow)!=0){right=Cue.Throw;readyR=t+670;kickR=-10000;}
        if((bits&PrepStar)!=0){right=Cue.Star;readyR=t+980;kickR=-10000;}
        if((bits&PrepTool)!=0){right=Cue.Tool;readyR=t+2080;kickR=-10000;}
        if((bits&PrepHook)!=0){left=Cue.Hook;readyL=t+620;kickL=-10000;}
        if((bits&Draw)!=0&&Unique(Cue.Draw,t,68)){
            right=Cue.Star;readyR=t+220;
            // 30500 is exactly 100 ms before release on these 17 tracks.
            // Align the 80 ms palm ramp in the editor and the action timeline.
            Start(Cue.Draw,t+20);
        }
        if((bits&Fire)!=0)Shoot(Cue.Star,t);
        else if((bits&Throw)!=0)Shoot(Cue.Throw,t);
        else if((bits&Tool)!=0)Shoot(Cue.Tool,t);
        if((bits&Hook)!=0)Shoot(Cue.Hook,t);
        if((bits&Reel)!=0)Shoot(Cue.Reel,t);
        if((bits&Travel)!=0&&canTravel>=t&&travelDue<0&&body==Cue.Reel){
            // Long reels finish normally. A short jump that has already
            // landed must never synthesize an airborne sway afterwards.
            travelDue=Math.Max(t,last[(int)Cue.Reel]+bank.Ms(Cue.Reel));
        }
        if(contact>=0&&contact<5){
            SameFrameThrow=contact==4&&Fresh&&body==Cue.Star&&kickR==t&&bank.Levels.Flight==3;
            if(FeelBank.Left(body))EndCable(t);
            canTravel=travelDue=-1;
            Cue c=contact==2 ? Cue.Light : contact==3 ? Cue.Heavy : FeelBank.ContactMap[contact];
            Start(c,t);
        }
        if(travelDue>=0&&t>=travelDue){
            if(canTravel>=t&&body==Cue.Reel)Shoot(Cue.Swing,t);
            canTravel=travelDue=-1;
        }
        if(f.Hp>0){
            int air=Height.Watch(t,f,extra,moves,(bits&Travel)!=0);
            if((moves&49152)!=0)ContactMotion(moves,t,contact);
            else{
                ActionContact(t,air,extra,contact);
                if(!Fresh)UseItem(t,extra,contact);
                if(!Fresh)ContactMotion(moves,t,contact);
            }
        }
        return Tick(t);
    }
}

internal sealed partial class SenseGame : IDisposable
{
    readonly Action<string> log;
    readonly SenseCombat combat;
    public SnapPair Triggers{get;private set;}
    bool alive,reportedReady;
    int countR,countL,shallowR,shallowL;
    FeelBank bank;
    SensePad pad;
    TouchDriver output;
    long search;
    string status="";
    bool active;
    int events,lost,restored;
    readonly int[] totals=new int[(int)Cue.Swap-(int)Cue.Walk+1];
    long history;
    public bool Busy;
    public string Summary{get{return "DualSense 事件 "+events+"　已提交音圈波形 "+(history+(output==null?0:output.Events))+"　连接中断 "+lost+"　R2 过点 "+Triggers.R.Count+"　L2 过点 "+Triggers.L.Count+"　浅压拦截 "+(Triggers.R.Shallow+Triggers.L.Shallow)+"　走路/跑步/蹲行/攀爬/忍杀/起跳/落地/拔刀/喝药/换忍具 "+String.Join("/",totals);}}
    public SenseGame(string path,Action<string> logger)
    {
        log=logger;
        rootDir=Path.GetDirectoryName(Path.GetFullPath(path));profilePath=path;
        Current=FeelProfile.Current(rootDir);
        bank=new FeelBank(null,Current.Feel);
        link=new WorkshopLink(rootDir);
        log(Current.Sticks.Describe());log("已载入配置 "+Current.Name+"  "+Current.Key.Substring(0,10));
        combat=new SenseCombat(bank);
        Triggers=new SnapPair(bank);
        var l=bank.Levels;
        log("非完美招架 "+bank.Ms(Cue.Light)+"ms　完美招架 "+bank.Ms(Cue.Heavy)+"ms");
        log("喝药葫芦 "+bank.Ms(Cue.Sip)+"ms　切换忍具 "+bank.Ms(Cue.Swap)+"ms");
        log("触感 4.0　起跳 "+bank.Ms(Cue.Takeoff)+"ms　落地 "+bank.Ms(Cue.Land)+"ms　拔刀 "+bank.Ms(Cue.Withdraw)+"ms　走路倍率 "+l.For(Cue.Walk).Left+"%　起跑/跑步/冲刺倍率 "+l.For(Cue.Run).Left+"%");
        log("落脚、攀爬与忍杀已启用。走路 "+bank.Ms(Cue.Walk)+"ms　跑步 "+bank.Ms(Cue.Run)+"ms　蹲行 "+bank.Ms(Cue.Sneak)+"ms　换手 "+bank.Ms(Cue.Climb)+"ms　忍杀 "+bank.Ms(Cue.Finish)+"ms");
        if(Triggers.Enabled)log("单段卡点　R2 "+Triggers.R.Threshold+"/255　L2 "+Triggers.L.Threshold+"/255　复位 "+Triggers.R.ResetAt+" / "+Triggers.L.ResetAt+"　强度 "+bank.Power(Cue.Star)+" / "+bank.Power(Cue.Hook));
        log("DualSense 设置　握把 "+l.Body+"%　扳机 "+l.Force+"/8　飞离 "+l.Flight+"　回震 "+l.Echo+"　收绳 "+l.Swing+"　摆荡 "+l.Sway);
    }
    public static bool Detect(string file,Action<string> note)
    {
        if(!FeelSettings.Read(file).Enabled){note("DualSense 已在配置中关闭。");return false;}
        try{
            string s;
            using(var p=SensePad.Open(out s)){
                if(p!=null){note(s+" 已识别，将加载 PS 键位与触感包。");return true;}
                note(s+"，沿用 XInput。");
            }
        }catch(Exception e){note("手柄检测失败，沿用 XInput。"+e.Message);}
        return false;
    }
    void State(string s){if(s!=status){status=s;log(s);}}
    void Close()
    {
        if(output!=null){
            history+=output.Events;
            try{output.Dispose();}catch(Exception e){log("手柄复位未确认，请重连。"+e.Message);}
            output=null;restored=0;
        }
        if(pad!=null){pad.Dispose();pad=null;}
        combat.Reset();Triggers.World=alive=false;active=Busy=false;reportedReady=false;
    }
    public void MenuReady()
    {
        try{
            string msg;
            if(pad==null)pad=SensePad.Open(out msg);
            if(pad==null){State("等待 DualSense 连接。");return;}
            if(output==null)output=new TouchDriver(pad,true);
            var wait=Stopwatch.StartNew();
            do{pad.Poll();if(pad.ReadCount==0)Thread.Sleep(3);}while(pad.ReadCount==0&&wait.ElapsedMilliseconds<550);
            if(pad.ReadCount==0)throw new IOException("没有收到实体手柄输入。");
            State(output.Label+" 已连接，已收到手柄输入，尚未输出震动。"+(output.Separate?"手里剑出手、命中可同时反馈。":""));
        }catch(Exception ex){Close();State("暂时无法连接手柄。"+ex.Message);}
    }
    void CheckRoute(long now)
    {
        if(output==null)return;
        output.Refresh(now);
        if(restored!=output.Recovered){
            restored=output.Recovered;
            log("已重新绑定同一个手柄的双音圈。恢复次数="+restored);
        }
    }
    public void MenuPoll(long now)
    {
        if(pad==null){if(now>=search){search=now+1000;MenuReady();}return;}
        try{pad.Poll();CheckRoute(now);}catch{Close();State("手柄已断开，等待重连。");}
    }
    public void Pause()
    {
        if(!active)return;
        active=Busy=false;combat.Reset();Triggers.World=alive=false;reportedReady=false;
        try{if(output!=null)output.Stop();}catch{Close();}
    }
    void Trace(string key,SnapPair.Axis a,ref int count,ref int shallow)
    {
        int n=a.Count;
        if(n!=count){
            count=n;
            if(n<=32)log(key+" 过点 #"+n+"　"+a.LastRaw+"/255　按下=255　卡点模式="+a.LastMode);
        }
        int m=a.Shallow;
        if(m!=shallow){
            shallow=m;
            if(m<=12)log(key+" 浅压 #"+m+"　峰值="+a.LastShallow+"/255　按下=0");
        }
    }
    public void Update(long now,Frame frame,int contact,bool sampled)
    {
        try{
            if(pad==null){
                if(now<search||!sampled)return;
                string s;
                pad=SensePad.Open(out s);search=now+960;
                if(pad==null){State(s+"，等待重连。");return;}
                output=new TouchDriver(pad,true);combat.Reset();
            }
            pad.Poll();
            if(pad.ReadCount==0)return;
            if(!sampled&&!active)return;
            var v=sampled?combat.Step(now,frame,pad.State,contact):combat.Tick(now);
            if(sampled){
                Triggers.World=alive=frame.Actor!=0&&frame.Hp>0;
                if(!alive)reportedReady=false;
                if(combat.Cancelled){if(Triggers.Enabled&&alive)output.StopGrip();else output.Stop();}
            }
            var physical=pad.State;
            v=Triggers.Apply(v,alive);
            if(Triggers.Enabled&&alive){
                if(!pad.Bluetooth&&!reportedReady&&physical.R2Mode==2&&physical.L2Mode==2&&physical.R2Zone<=bank.Point(Cue.Star)&&physical.L2Zone<=bank.Point(Cue.Hook)&&v.R2.On&&v.L2.On){
                    reportedReady=true;
                    log("手柄回报 R2 / L2 卡点均就位　位置="+physical.R2Zone+" / "+physical.L2Zone);
                }
                Trace("R2",Triggers.R,ref countR,ref shallowR);
                Trace("L2",Triggers.L,ref countL,ref shallowL);
                if(sampled&&combat.Fresh&&(combat.Current==Cue.Star||combat.SameFrameThrow||combat.Current==Cue.Hook)){
                    bool r=combat.Current!=Cue.Hook;
                    log((r?"出手 R2":"发射 L2")+" 行程="+(r?physical.R2:physical.L2)+"/255　设备模式="+(r?physical.R2Mode:physical.L2Mode));
                }
            }
            int layers=output.Layers;
            if(sampled&&combat.SameFrameThrow&&output.Separate){
                var launch=bank.Release(Cue.Star,0);launch.R2=v.R2;launch.L2=v.L2;
                output.Flush(launch,now,combat.Shield(now));
                events++;
                log("触感 手里剑出手 #"+events+"  "+bank.Ms(Cue.Star)+"ms　动作="+frame.Anim+"　标记="+frame.Actions+"　音圈累计="+(history+output.Events));
            }
            output.Flush(v,now,combat.Shield(now));
            if(output.Layers!=layers)log("手里剑近距离命中，保留右握把出手。并行命中 #"+output.Layers);
            CheckRoute(now);
            active=true;Busy=Triggers.Enabled?v.Motors:v.Hot;
            string current=output.Label+(output.Native?"":"　"+output.Note);
            State(current);
            if(sampled&&combat.Fresh)
            {
                events++;
                Cue cue=combat.Current;
                string name=MotionProfile.Label(cue,combat.Variant);
                if(cue==Cue.Sip||cue==Cue.Swap)
                    log(name+"　配置="+Current.Key.Substring(0,10)+"　参数="+bank.Levels.For(cue).Serialize()+"　握把="+bank.Levels.Body+"%　"+output.Label);
                if(MotionProfile.New(cue)){
                    int n=++totals[(int)cue-(int)Cue.Walk];
                    if(cue<Cue.Finish&&n>150&&n%50!=0)return;
                    if(cue==Cue.Land)name+=" "+combat.Height.Description();
                }
                log("触感 "+name+" #"+events+"  "+bank.Ms(cue)+"ms　动作="+frame.Anim+"　标记="+(cue>=Cue.Takeoff?frame.Extra:MotionProfile.New(cue)?frame.Movement:frame.Actions)+"　音圈累计="+(history+output.Events));
            }
        }catch(Exception e){
            ++lost;Close();State("手柄连接中断，已停止本次反馈。"+e.Message);search=now+1000;
        }
    }
    public void Dispose(){try{Close();}finally{link.CloseHost();link.Dispose();}}
}
