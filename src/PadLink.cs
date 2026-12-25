using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Diagnostics;

// PlayStation layout. These bit positions are the PC engine's local
// controller-state ABI. No driver, virtual device or key injection.
internal struct GameButtons
{
    public int Buttons,Left,Right;
    public static GameButtons Translate(PadState p,bool valid)
    {return Translate(p,valid,StickSettings.Default);}
    public static GameButtons Translate(PadState p,bool valid,StickSettings cfg)
    {
        GameButtons s=new GameButtons();
        if(!valid)return s;
        int k=0;
        if(p.Held(PadState.Up))k|=1;
        if(p.Held(PadState.Down))k|=2;
        if(p.Held(PadState.Left))k|=4;
        if(p.Held(PadState.Right))k|=8;
        if(p.Held(PadState.Options))k|=0x10;
        if(p.Held(PadState.Touch|PadState.Create))k|=0x20;
        if(p.Held(PadState.L3))k|=0x40;
        if(p.Held(PadState.R3))k|=0x80;
        if(p.Held(PadState.L1))k|=0x100;
        if(p.Held(PadState.R1))k|=0x200;
        if(p.Held(PadState.Cross))k|=0x1000;    // jump / accept
        if(p.Held(PadState.Circle))k|=0x2000;   // dodge / back
        if(p.Held(PadState.Sq))k|=0x4000;       // interact
        if(p.Held(PadState.Triangle))k|=0x8000; // cycle arm
        s.Buttons=k|((p.L2<5?0:p.L2)<<16)|((p.R2<5?0:p.R2)<<24);
        s.Left=StickSettings.Map(p.LX,p.LY,cfg.Left,cfg.LeftFloor);
        s.Right=StickSettings.Map(p.RX,p.RY,cfg.Right,cfg.RightFloor);
        return s;
    }
    public bool Same(GameButtons other)
    {return Buttons==other.Buttons&&Left==other.Left&&Right==other.Right;}
}

// The desktop reader and the game module share one 64-byte snapshot.
// The module acknowledges reads with counters, not a history of keypresses.
internal sealed class PadLink:IDisposable
{
    const int Format=0x35445331;
    readonly MemoryMappedFile file;
    readonly MemoryMappedViewAccessor view;
    readonly int pid;
    readonly Action<string> note;
    readonly Thread worker;
    sealed class Controls{
        public readonly SnapPair Triggers;public readonly StickSettings Settings;
        public Controls(SnapPair t,StickSettings s){Triggers=t;Settings=s.Copy();}
    }
    volatile Controls controls;
    bool managed;
    public void Configure(SnapPair t,StickSettings s){managed=true;controls=new Controls(t,s);}
    readonly ManualResetEvent stop=new ManualResetEvent(false);
    int seq,packet=1,probe;
    readonly string settingsPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,StickSettings.FileName);
    long refresh;
    DateTime lastWrite=DateTime.MinValue;
    void RefreshCurve(long t){
        if(managed||t<refresh)return;
        refresh=t+600;
        try{
            var stamp=File.GetLastWriteTimeUtc(settingsPath);
            if(stamp==lastWrite)return;
            var next=StickSettings.Load(settingsPath);
            controls=new Controls(controls.Triggers,next);lastWrite=stamp;
            note(next.Describe());
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    GameButtons prior;
    volatile bool connected;
    volatile string problem;
    string lastProblem;
    bool seenPad,seenDisconnected,ready,moving,failed,duplicates,idle;
    public PadLink(int processId,Action<string> log,SnapPair pair=null,StickSettings initial=null)
    {
        pid=processId;note=log;controls=new Controls(pair,initial??StickSettings.Default);managed=initial!=null;
        file=MemoryMappedFile.CreateOrOpen(@"Local\SekiroPS5_v1_"+pid,64,MemoryMappedFileAccess.ReadWrite);
        view=file.CreateViewAccessor(0,64);
        RefreshCurve(0);
        Publish(new GameButtons());
        worker=new Thread(Track){Name="DualSense input",IsBackground=true};
        worker.Start();
    }
    void Publish(GameButtons s)
    {
        if(!s.Same(prior)){packet=unchecked(packet+1);prior=s;}
        seq=unchecked(seq+2);
        view.Write(0,seq-1);
        Thread.MemoryBarrier();
        view.Write(4,Format);
        view.Write(8,pid);
        view.Write(12,Environment.TickCount);
        view.Write(16,packet);
        view.Write(20,s.Buttons);
        view.Write(24,s.Left);
        view.Write(28,s.Right);
        Thread.MemoryBarrier();
        view.Write(0,seq);
    }
    void Track()
    {
        try{
            while(!stop.WaitOne(0)){
                try{
                    string status;
                    using(var pad=SensePad.OpenInput(out status)){
                        if(pad==null)throw new IOException(status);
                        long reports=0;
                        Stopwatch age=Stopwatch.StartNew();
                        while(!stop.WaitOne(0)){
                            pad.Poll();
                            if(pad.ReadCount!=reports){reports=pad.ReadCount;age.Restart();}
                            bool valid=reports!=0&&age.ElapsedMilliseconds<=96;
                            connected=valid;
                            if(valid)problem=null;
                            bool enabled=valid&&Program.Focus(pid);
                            var physical=pad.State;
                            var live=controls;
                            if(live.Triggers!=null)physical=live.Triggers.Filter(physical,enabled,Environment.TickCount);
                            Publish(GameButtons.Translate(physical,enabled,live.Settings));
                            if(stop.WaitOne(3))break;
                        }
                    }
                }catch(Exception e){problem=e.Message;}
                var lost=controls.Triggers;if(lost!=null)lost.Filter(new PadState(),false,0);
                connected=false;Publish(new GameButtons());
                if(stop.WaitOne(480))break;
            }
        }finally{connected=false;Publish(new GameButtons());}
    }
    public void Inspect(long t)
    {
        if(t<probe)return;
        probe=(int)t+400;RefreshCurve(t);
        if(connected&&!seenPad){
            note("DS5 实体按键和摇杆已连接。双杆径向处理，扳机独立。");
            seenPad=true;seenDisconnected=false;
        }
        if(!connected&&seenPad&&!seenDisconnected){
            note("DS5 输入中断，已归零。");seenDisconnected=true;seenPad=false;
        }
        string err=problem;
        if(err!=lastProblem&&err!=null)note("等待手柄输入。"+err);
        lastProblem=err;
        int live=view.ReadInt32(32),polls=view.ReadInt32(36),skip=view.ReadInt32(40),active=view.ReadInt32(44);
        if(!ready&&live==1&&polls>0){
            note("游戏已读取 DS5 按键通道。轮询="+polls+"　原始手柄过滤="+skip);
            ready=true;
        }
        if(!duplicates&&skip>0){note("游戏中的重复手柄输入已过滤。数量="+skip);duplicates=true;}
        if(!idle&&connected&&ready&&view.ReadInt32(48)>0&&view.ReadInt32(52)==0){
            note("游戏已读取摇杆回中状态。视角轴 X=0 Y=0。");idle=true;
        }
        if(!moving&&active>0){note("游戏已收到来自实体 DS5 的有效操作。");moving=true;}
        if(!ready&&!failed&&(live<0||t>18000)){
            note("未确认游戏读取 DS5。输入组件状态="+live+"，轮询="+polls);failed=true;
        }
    }
    public void Dispose(){
        stop.Set();worker.Join();
        note("DS5 输入结束。游戏轮询="+view.ReadInt32(36)+"　非空状态="+view.ReadInt32(44)+"　归零保护="+view.ReadInt32(56));
        stop.Dispose();view.Dispose();file.Dispose();
    }
}
