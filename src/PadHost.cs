using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO.MemoryMappedFiles;

// Steam Input is disabled for this game. One session-bound desktop host
// owns physical output, including preview when the editor is foreground.
internal sealed class PadHost : IDisposable
{
    const string Prefix=@"Local\SekiroDualSense_";
    readonly EventWaitHandle ready,run,done;
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor state;
    readonly string id;
    public bool Connected {get{return state.ReadInt32(0)==1;}}
    public int Result {get{return state.ReadInt32(8);}}
    public int Owner {get{return state.ReadInt32(16);}}
    public string Label {get{return state.ReadInt32(12)==1?"USB 双音圈":state.ReadInt32(12)==2?"USB 兼容":"蓝牙兼容";}}
    PadHost(Guid g,bool create)
    {
        id=Prefix+g.ToString("N");
        if(create){
            ready=new EventWaitHandle(false,EventResetMode.ManualReset,id+"_ready");
            run=new EventWaitHandle(false,EventResetMode.ManualReset,id+"_start");
            done=new EventWaitHandle(false,EventResetMode.ManualReset,id+"_done");
            map=MemoryMappedFile.CreateNew(id+"_state",64);
        }else{
            ready=EventWaitHandle.OpenExisting(id+"_ready");
            run=EventWaitHandle.OpenExisting(id+"_start");
            done=EventWaitHandle.OpenExisting(id+"_done");
            map=MemoryMappedFile.OpenExisting(id+"_state");
        }
        state=map.CreateViewAccessor(0,64);
    }
    static void OpenAccessory(string target,string args)
    {
        // Ask the user's desktop shell to open the installed controller
        // accessory in its own app context. The path is fixed, local and
        // adjacent to Rumble.exe. No console, credentials or elevated rights.
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
        dynamic windows=shell.Windows();
        object here=0,root=0;int handle=0;
        dynamic desktop=windows.FindWindowSW(ref here,ref root,8,out handle,1);
        if(desktop==null||handle==0)throw new IOException("Windows 桌面不可用。");
        dynamic desktopShell=desktop.Document.Application;
        desktopShell.ShellExecute(target,args,Path.GetDirectoryName(target),"open",0);
    }
    public static PadHost Start(Action<string> log)
    {
        var g=Guid.NewGuid();
        var app=new PadHost(g,true);
        try{
            string target=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"DualSenseHost.exe");
            if(!File.Exists(target))throw new FileNotFoundException("DualSenseHost.exe 不存在");
            OpenAccessory(target,g.ToString("N")+" "+Process.GetCurrentProcess().Id);
            if(!app.ready.WaitOne(6500))throw new IOException("桌面手柄通道没有及时响应。");
            if(!app.Connected){
                log("桌面通道未发现可用的 DualSense。状态 "+app.Result);
                app.Dispose();return null;
            }
            log("桌面程序已连接 DualSense · "+app.Label+"，PID="+app.Owner);
            return app;
        }catch(Exception e){
            app.Dispose();log("桌面手柄通道未就绪。"+e.Message);return null;
        }
    }
    public void Attach(Process game)
    {
        state.Write(4,game.Id);
        state.Flush();run.Set();
        using(var worker=Process.GetProcessById(Owner)){
            while(!done.WaitOne(500)){
                if(game.HasExited){done.WaitOne(3500);break;}
                if(worker.HasExited&&!done.WaitOne(0))throw new IOException("桌面手柄程序提前退出。");
            }
        }
        if(Result!=0&&!game.HasExited)throw new Exception("DualSense 桌面通道提前退出。请查看 latest.log。");
    }
    public bool CancelTest(){state.Write(4,-1);run.Set();return done.WaitOne(3000)&&Result==0;}
    public void Dispose(){
        if(state.ReadInt32(4)==0){state.Write(4,-1);run.Set();}
        state.Dispose();map.Dispose();ready.Dispose();run.Dispose();done.Dispose();
    }
    // Windows-subsystem entry point for the paired, session-only worker.
    [STAThread] static int Main(string[] args)
    {
        Guid token;int parentId;
        if(args.Length!=2||!Guid.TryParseExact(args[0],"N",out token)||!Int32.TryParse(args[1],out parentId))return 2;
        try{
            using(var owner=Process.GetProcessById(parentId))
            using(var session=new PadHost(token,false)){
                if(!String.Equals(owner.MainModule.FileName,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Rumble.exe"),StringComparison.OrdinalIgnoreCase))return 3;
                try{
                    session.state.Write(8,4);session.state.Write(16,Process.GetCurrentProcess().Id);
                    string message,why;
                    using(var pad=SensePad.Open(out message)){
                        if(pad==null){session.state.Write(8,0);return 0;}
                        var timer=Stopwatch.StartNew();
                        do {pad.Poll();if(pad.ReadCount==0)Thread.Sleep(4);}while(pad.ReadCount==0&&timer.ElapsedMilliseconds<550);
                        if(pad.ReadCount==0){session.state.Write(8,5);return 5;}
                        using(var channel=VoiceCoils.TryOpen(pad,out why))
                            session.state.Write(12,channel!=null?1:pad.Bluetooth?3:2);
                    }
                    session.state.Write(0,1);session.state.Flush();session.ready.Set();
                    Stopwatch pending=Stopwatch.StartNew();
                    while(!session.run.WaitOne(200))if(owner.HasExited||pending.ElapsedMilliseconds>105000)return 6;
                    int gameId=session.state.ReadInt32(4);
                    if(gameId<0){session.state.Write(8,0);return 0;}
                    using(var game=Process.GetProcessById(gameId)){
                        if(game.ProcessName!="sekiro"||owner.HasExited)return 7;
                        int r=Program.DesktopWatch(game);
                        session.state.Write(8,r);return r;
                    }
                }finally{session.ready.Set();session.done.Set();}
            }
        }catch{return 8;}
    }
}
