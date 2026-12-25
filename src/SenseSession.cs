using System;
using System.Threading;
using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;

// The preview has no game launch or game-memory code. A single worker owns the
// device. UI ticks only consume snapshots, never scheduling individual pulses.
internal sealed class SenseSession : IDisposable
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    readonly object gate=new object();
    readonly Thread thread;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly AutoResetEvent wake=new AutoResetEvent(false);
    volatile bool exit;
    volatile SessionView view = new SessionView();
    FeelBank latest;
    int job=-1;
    string stopText="";
    bool listening,mapOnly,drinkTiming;
    readonly WorkshopLink bridge;
    public volatile string Applied="";
    public volatile bool Linked;
    public void Timing(bool yes){lock(gate){drinkTiming=yes;job=-2;stopText="";}wake.Set();}
    Cue focus;
    public void FocusCue(Cue c){lock(gate)focus=c;}
    public void Listen(bool yes,string why,bool showMap=false)
    {
        lock(gate){listening=yes;mapOnly=showMap;job=-2;stopText=why;}
        wake.Set();
    }
    public SessionView View {get{return view;}}
    public SenseSession(FeelBank bank,string full)
    {
        latest=bank;
        bridge=new WorkshopLink(full);
        thread=new Thread(Work){IsBackground=true,Name="DualSense preview"};
        thread.Start();
    }
    public void Set(FeelBank bank)
    {lock(gate){latest=bank;job=-2;stopText="已应用新参数";}wake.Set();}
    public void Halt(string text)
    {lock(gate){job=-3;stopText=text;}wake.Set();}
    static bool GameRunning()
    {
        bool yes=false;
        foreach(var p in Process.GetProcessesByName("sekiro"))using(p){yes=true;}
        return yes;
    }
    void Work()
    {
        SensePad pad=null;
        TouchDriver output=null;
        var keys=new HandTest();var play=keys.Play;
        long nextScan=0,nextUI=0,nextGame=0;
        bool game=false,failed=false,precise=false;
        long lastRemote=-10000;int commandForGame=-2;int priorSerial=0,remoteSerial=-1;
        string msg="正在查找手柄";
        try
        {
            while(!exit)
            {
                long now=clock.ElapsedMilliseconds;
                try
                {
                    if(now>=nextGame){game=GameRunning();nextGame=now+350;}
                    if(game||Linked)
                    {
                        if(output!=null)output.Dispose();
                        if(pad!=null)pad.Dispose();
                        pad=null;output=null;
                        if(precise){timeEndPeriod(1);precise=false;}
                        if(!Linked){keys.Reset("");priorSerial=keys.Serial;remoteSerial=-1;}
                        msg="等待游戏连接";failed=false;
                        lock(gate){
                            if(job!=-1)commandForGame=job;
                            job=-1;
                            bridge.Offer(latest,listening,mapOnly,focus,drinkTiming,commandForGame);
                            commandForGame=-1;
                        }
                        var remote=bridge.Receive();
                        if(remote!=null){
                            lastRemote=now;Applied=bridge.Applied;Linked=true;
                            if(bridge.InControl){
                                if(remoteSerial>=0&&remote.Serial!=remoteSerial)priorSerial++;
                                remoteSerial=remote.Serial;remote.Serial=priorSerial;
                                keys.Serial=priorSerial;
                                view=remote;
                            }else view=new SessionView{Status="已连接游戏",Notice="切到工坊可试手感",Serial=0};
                        }else if(now-lastRemote>380){
                            Linked=false;Applied="";view=new SessionView{Status=game?"游戏未连接工坊":"正在查找手柄"};
                            if(!game){bridge.DropOffer();nextScan=0;commandForGame=-2;keys.Reset("");}
                        }
                        wake.WaitOne(9);continue;
                    }
                    if(!game&&pad==null&&now>=nextScan)
                    {
                        pad=SensePad.Open(out msg);nextScan=now+800;
                        if(pad!=null){output=new TouchDriver(pad);msg=output.Label;failed=false;keys.Reset("");}
                    }
                    if(pad!=null)pad.Poll();
                    int command;
                    bool allow;Cue selected;
                    string why;
                    FeelBank bank;
                    lock(gate){keys.DrinkTiming=drinkTiming;command=job;allow=listening;selected=focus;why=stopText;job=-1;bank=latest;}
                    if(command!=-1)
                    {
                        if(output!=null)output.Stop();
                        keys.Reset(why);if(command==-3)keys.Stop();
                    }
                    if(play.Playing && !precise)precise=timeBeginPeriod(1)==0;
                    if(!play.Playing&&precise){timeEndPeriod(1);precise=false;}
                    if(output!=null&&pad!=null){
                        var v=keys.Sample(bank,pad.State,now,allow&&pad.ReadCount>0,selected);
                        if(keys.Cut){if(bank.Levels.SnapGates)output.StopGrip();else output.Stop();}
                        output.Flush(v,now,false);
                    }
                    if(now>=nextUI||command!=-1)
                    {
                        view=new SessionView{Ready=pad!=null&&pad.ReadCount>0&&!game,Fault=failed,Status=output==null?msg:output.Label,
                            Input=pad==null?new PadState():pad.State,Notice=play.Notice,Playing=play.Playing,
                            Armed=play.Armed,Position=play.Position,Selected=play.Current,Serial=keys.Serial,Variant=play.Variant,
                            Reads=pad==null?0:pad.ReadCount,Writes=pad==null?0:pad.Writes+output.Events};
                        nextUI=now+14;
                    }
                }
                catch(Exception ex)
                {
                    string error=ex.Message;
                    try{if(output!=null)output.Dispose();}catch{error="请重连手柄以复位扳机";}
                    if(pad!=null)pad.Dispose();
                    pad=null;output=null;keys.Reset("连接中断，已取消播放");
                    lock(gate)job=-1;
                    failed=true;msg=error;
                    view=new SessionView{Status=msg,Fault=true,Notice=play.Notice};
                    nextScan=now+1500;
                }
                wake.WaitOne(play.Playing?2:pad!=null?4:85);
            }
        }
        finally
        {
            bridge.DropOffer();bridge.Dispose();
            try{if(output!=null)output.Dispose();}catch{}
            if(pad!=null)pad.Dispose();
            if(precise)timeEndPeriod(1);
        }
    }
    public void Dispose()
    {
        if(exit)return;
        exit=true;wake.Set();
        if(thread.Join(1800))wake.Dispose();
    }
}
