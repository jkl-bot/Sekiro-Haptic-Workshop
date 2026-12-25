using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

// Steam 1.06. Only reads player effects, animation, vitality and (DualSense only) altitude.
// See borgCode/SekiroTool (Offsets.cs) and ElaDiDu/Sekiro-Practice-CT (Current Animation, Active Effects).
internal sealed class Wolf : IDisposable
{
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern IntPtr OpenProcess(uint rights, bool inherit, int pid);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")]
    static extern bool ReadProcessMemory(IntPtr handle, IntPtr at, byte[] data, IntPtr size, out IntPtr read);
    readonly byte[] buf = new byte[120];
    readonly long[] seen = new long[160];
    readonly long world;
    readonly IntPtr handle;
    readonly bool trackY;
    public Wolf(Process game,bool dual)
    {
        trackY=dual;
        ProcessModule exe = game.MainModule;
        if (game.ProcessName != "sekiro" || !Program.Supported(exe.FileName))
            throw new InvalidOperationException("未识别的游戏版本。已停止读取。");
        world = exe.BaseAddress.ToInt64() + 0x3D7A1E0;
        handle = OpenProcess(0x10, false, game.Id); // PROCESS_VM_READ only
        if (handle == IntPtr.Zero) throw new InvalidOperationException("没有读取游戏状态的权限。请让游戏与本程序使用相同的普通用户权限。");
    }
    static bool Valid(long addr) { return addr >= 65536 && addr < 0x00007FFFFFFFF000L; }
    bool Read(long at, int size)
    {
        IntPtr count;
        return Valid(at) && ReadProcessMemory(handle,new IntPtr(at),buf,new IntPtr(size),out count)
               && count.ToInt64() == size;
    }
    long Pointer(long at)
    {
        if (!Read(at,8)) return 0;
        long p = BitConverter.ToInt64(buf,0);
        return Valid(p) ? p : 0;
    }
    public bool Sample(out Frame frame)
    {
        frame = new Frame();
        long mgr = Pointer(world);
        if (mgr == 0) return false;
        long wolf = Pointer(mgr+0x88);
        if (wolf == 0) return false;
        long effects = Pointer(wolf+0x11D0);
        if (effects == 0) return false;
        frame.Actor = wolf;
        frame.Hp = -1;
        long modules = Pointer(wolf+0x1ff8);
        long anim = modules==0 ? 0 : Pointer(modules+0x10);
        if (anim!=0 && Read(anim+0x20,8))
        {
            frame.Anim=BitConverter.ToInt32(buf,0);
            frame.Played=BitConverter.ToSingle(buf,4);
        }
        if(trackY && modules!=0)
        {
            // ChrPhysicsModule::Y, sampled independently of camera and world origin.
            // No horizontal position, absolute coordinates or addresses are logged.
            long phys=Pointer(modules+0x68);
            if(phys!=0 && Read(phys+0x84,4)){
                float y=BitConverter.ToSingle(buf,0);
                if(y>-100000 && y<100000){frame.Y=y;frame.HeightValid=true;}
            }
        }
        long stats = modules==0 ? 0 : Pointer(modules+0x18);
        if (stats!=0 && Read(stats+0x130,8))
        {
            int hp=BitConverter.ToInt32(buf,0), max=BitConverter.ToInt32(buf,4);
            if (max>0 && max<1000000 && hp>=0 && hp<=max) frame.Hp=hp;
        }
        long first = Pointer(effects+8), node = first;
        if (first==0) return false;
        int used=0;
        while (node!=0 && used<seen.Length)
        {
            for(int i=0;i<used;i++) if(seen[i]==node) return false;
            seen[used++]=node;
            if (!Read(node,120)) return false;
            frame.Mark(BitConverter.ToInt32(buf,0x58));
            node=BitConverter.ToInt64(buf,0x70);
        }
        frame.Effects=used;
        return node==0 && Pointer(effects+8)==first && Pointer(mgr+0x88)==wolf;
    }
    public void Dispose() { CloseHandle(handle); }
}

internal struct Frame
{
    public int Mask,Hp,Anim,Effects,Actions,Movement,Extra;
    public float Played,Y;
    public bool HeightValid;
    public long Actor;
    public void Mark(int id)
    {
        if(id>=3999700 && id<=3999703) Mask |= 1 << (id-3999700);
        else if(id==3999704) Mask |= 64; // projectile hit, never the follow-up sword attack
        else if(id>=3999705 && id<=3999713) Actions |= 1 << (id-3999705);
        else if(id==3999714) Mask |= 512; // confirmed non-perfect block (DualSense profile)
        else if(id==3999715) Actions |= 512; // 100 ms before an actual shuriken release
        else if(id==3999716) Actions |= 1024; // actual wire travel, never a timer from launch
        else if(id==3999717) Actions |= 2048; // land or prepare to fall
        else if(id>=3999718 && id<=3999735) Movement |= 1 << (id-3999718);
        else if(id>=3999736 && id<=3999744) Extra |= 1 << (id-3999736);
        else if(id==380010) Mask |= 16; // stock just-guard tutorial tag
        else if(id==380000) Mask |= 32; // diagnostic only, never produces a pulse
        else if(id==30500) Mask |= 128; // prosthetic action, never itself a contact
        else if(id==110200) Mask |= 256; // chasing slice
    }
}

internal sealed class Contacts
{
    Frame last;
    readonly int damageGrace;
    readonly bool playStation;
    public Contacts(bool dual=false){playStation=dual;damageGrace=dual?45:185;}
    long nextHit, nextDeflect, hurtUntil;
    public void Reset() { last = new Frame(); nextHit=nextDeflect=hurtUntil=0; }
    public int Update(Frame current, long time)
    {
        Frame prev=last;
        last=current;
        if(prev.Actor==0 || current.Actor!=prev.Actor)
        {
            nextHit=nextDeflect=hurtUntil=0;
            return -1;
        }
        int edges=current.Mask & ~prev.Mask;
        // The same block can also inflict minor chip damage. The animation
        // result takes priority if the player survived. No button timing guess.
        if(playStation&&current.Hp!=0&&(edges&(28|512))!=0&&time>=nextDeflect)
        {
            nextDeflect=time+48;
            return (edges&28)!=0?3:2;
        }
        if(prev.Hp>0 && current.Hp>=0 && current.Hp<prev.Hp)
        {
            hurtUntil=time+damageGrace;
            return -2;
        }
        if(current.Hp==0 || time<hurtUntil) return -1;
        if(!playStation&&(edges & 28)!=0 && time>=nextDeflect)
        {
            nextDeflect=time+48;
            return (current.Mask&8)!=0 ? 3 : 2;
        }
        if((edges & 67)!=0 && time>=nextHit)
        {
            nextHit=time+40;
            return (edges&64)!=0 ? 4 : (edges&2)!=0 ? 1 : 0;
        }
        return -1;
    }
}

internal static class Program
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint value);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint value);
    static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Ini=Path.Combine(Dir,"Rumble.ini");
    static readonly string SenseIni=Path.Combine(Dir,"DualSense.ini");
    static readonly string[] Labels={"普通命中","道具或义手命中","弹开","重弹开","手里剑弹丸命中"};
    static StreamWriter output;
    static volatile bool quit;
    static void Log(string message)
    {
        string line=DateTime.Now.ToString("HH:mm:ss.fff")+"  "+message;
        try { if(output!=null) output.WriteLine(line); } catch(IOException) { }
        try { Console.WriteLine(line); } catch(IOException) { }
    }
    public static bool Supported(string path)
    {
        if(!Path.GetFileName(path).Equals("sekiro.exe",StringComparison.OrdinalIgnoreCase)) return false;
        using(FileStream stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(SHA256 sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")==
                "637ACA527538C0EC6E1F136C8ED66046E95DFBDBB1F51926E134D9916398B856";
    }
    internal static bool Focus(int pid)
    {
        uint front;
        GetWindowThreadProcessId(GetForegroundWindow(),out front);
        return pid==front;
    }
    static string Profile(bool dual)
    {
        string profile=dual?"dualsense.me3":"full.me3";
        string root=dual?"dualsense":"data";
        string[] files=dual?new string[]{@"chr\c0000.anibnd.dcx",@"param\gameparam\gameparam.parambnd.dcx",
            @"menu\hi\01_common.sblytbnd.dcx",@"menu\low\01_common.sblytbnd.dcx",@"other\default.rumblebnd.dcx"}
            :new string[]{@"chr\c0000.anibnd.dcx",@"param\gameparam\gameparam.parambnd.dcx"};
        foreach(string file in files)
        {
            string name=Path.Combine(Dir,root,file);
            if(!File.Exists(name)||new FileInfo(name).Length==0)throw new FileNotFoundException("缺少 "+name);
        }
        if(dual&&!File.Exists(Path.Combine(Dir,"SekiroPS5.dll")))throw new FileNotFoundException("缺少 SekiroPS5.dll");
        if(!File.Exists(Path.Combine(Dir,profile)))throw new FileNotFoundException("缺少 "+profile);
        return profile;
    }
    static Process Launch(bool dual)
    {
        if(Process.GetProcessesByName("sekiro").Length!=0) throw new Exception("请先完全退出已运行的只狼，再启动完整版。");
        if(Process.GetProcessesByName("steam").Length==0) throw new Exception("请先打开 Steam 并登录。");
        string exe=Path.GetFullPath(Path.Combine(Dir,@"..\runtime\me3-v0.14.0\bin\me3.exe"));
        string profile=Profile(dual);
        if(dual){
            var config=File.ReadAllText(Path.Combine(Dir,profile));
            if(config.IndexOf("SekiroPS5.dll",StringComparison.OrdinalIgnoreCase)<0)throw new IOException("DualSense 配置未包含 PS 输入组件。");
        }
        Log("正在用 me3 启动 "+profile+"，请保留本窗口。");
        ProcessStartInfo psi=new ProcessStartInfo(exe,"--crash-reporting false launch -g sekiro -p "+profile+" --no-boot-boost");
        psi.WorkingDirectory=Dir;
        psi.UseShellExecute=false;
        using(Process me3=Process.Start(psi))
        {
            Stopwatch timer=Stopwatch.StartNew();
            while(!quit && timer.ElapsedMilliseconds<90000)
            {
                Process[] games=Process.GetProcessesByName("sekiro");
                if(games.Length==1) return games[0];
                foreach(Process p in games) p.Dispose();
                if(me3.HasExited && me3.ExitCode!=0) throw new Exception("me3 启动失败，退出码 "+me3.ExitCode);
                Thread.Sleep(400);
            }
        }
        throw new Exception("等待只狼启动超时或已取消。");
    }
    static Process Resume()
    {
        Process[] games=Process.GetProcessesByName("sekiro");
        if(games.Length!=1) throw new Exception("需要一份正在运行的只狼完整版。");
        return games[0];
    }
    static void Watch(Process game, Motors motors, bool legacy,SenseGame ds)
    {
        using(var input=ds==null?null:new PadLink(game.Id,Log,ds.Triggers,ds.Current.Sticks))
        {
            // ME3 can briefly expose a suspended process before its main module is ready.
            try { game.WaitForInputIdle(15000); } catch(InvalidOperationException) { }
            if(game.HasExited) throw new Exception("游戏在启动时退出。");
            using(Wolf reader = new Wolf(game,ds!=null))
            {
                Stopwatch clock=Stopwatch.StartNew();
                var detector=new Contacts(ds!=null);
                int[] stats=new int[Labels.Length];
                bool playing=false, inFront=false;
                int lastFlags=0, damage=0, swings=0;
                long lastGood=-1000, chaseUntil=-1;
                if(legacy) Log("本局仍加载旧参数，除追斩外的道具共用手里剑波形。下次启动自动分开。");
                Log("已识别 Steam 1.06，等待载入角色。切到桌面时暂停反馈。");
                if(ds!=null)ds.MenuReady();
                while(!quit && !game.HasExited)
                {
                    long now=clock.ElapsedMilliseconds;
                    if(input!=null)input.Inspect(now);
                    Frame f;
                    bool focused=Focus(game.Id);
                    if(ds!=null)ds.PollProfile(now,input,focused);
                    if (focused!=inFront)
                    {
                        inFront=focused;
                        Log(focused ? "游戏在前台。" : "游戏在后台，暂停反馈。");
                    }
                    if(focused && reader.Sample(out f))
                    {
                        if(!playing)
                        {
                            Log("角色已就绪。效果数="+f.Effects+" 生命值读取="+(f.Hp>=0?"正常":"未知")+" 动作="+f.Anim);
                            lastFlags=f.Mask;
                        }
                        playing=true;
                        lastGood=now;
                        int rising=f.Mask & ~lastFlags;
                        lastFlags=f.Mask;
                        if((f.Mask&256)!=0 || f.Anim==70410000) chaseUntil=now+150;
                        int kind=detector.Update(f,now);
                        if(ds!=null)ds.Update(now,f,kind,true);
                        if(kind==-2)
                        {
                            damage++;
                            if(ds==null){motors.Suppress(185);Log("狼掉血，暂让原版震动 #"+damage);}
                            else Log("生命值下降 #"+damage+"　HP="+f.Hp);
                        }
                        if(kind>=0)
                        {
                            bool merged=legacy && kind==1 && now>chaseUntil;
                            if(ds==null)motors.Pulse(merged ? 4 : kind);
                            stats[kind]++;
                            Log((ds!=null&&kind==2?"非完美招架":ds!=null&&kind==3?"完美招架":Labels[kind])+" #"+stats[kind]+"  flags="+f.Mask+" 动作="+f.Anim+"  "+(ds==null?motors.LastPulse:"DualSense")+(merged?" 旧包手里剑波形":""));
                        }
                        else if ((rising & 95)!=0) Log("保护期或重复标记，跳过 flags="+f.Mask+" 动作="+f.Anim);
                        if (ds==null && (rising & 128)!=0) Log("义手动作 30500，仅诊断。");
                        if ((rising & 32)!=0 && ++swings<=8) Log("观察到原版 380000，动作="+f.Anim+"，仅诊断。");
                    }
                    else if(!focused || now-lastGood>(ds==null?100:38))
                    {
                        if(ds!=null&&!playing)ds.MenuPoll(now);
                        if(playing){
                            if(ds!=null)ds.Pause();else motors.Stop();
                            detector.Reset();playing=false;chaseUntil=-1;
                        }
                    }
                    else if(ds!=null&&playing)ds.Update(now,new Frame(),-1,false);
                    if(ds!=null)ds.Preview(now,focused);
                    if(ds==null)motors.Tick();
                    Thread.Sleep(!playing?(ds!=null&&ds.Previewing?3:32):(ds==null?motors.Playing:ds.Busy)?2:4);
                }
                Log(String.Format(ds!=null?"本次识别　普攻 {0}　道具 {1}　非完美招架 {2}　完美招架 {3}　手里剑 {4}　{5}　掉血 {6}":"本次识别　普攻 {0}　道具 {1}　弹开 {2}　重弹 {3}　手里剑 {4}　{5}　掉血 {6}",stats[0],stats[1],stats[2],stats[3],stats[4],ds==null?"XInput 驱动接收 "+motors.Accepted:ds.Summary,damage));
            }
        }
    }
    static void Check(bool test,string description)
    {
        if(!test) throw new Exception("Self-test failed: "+description);
    }
    static void Tests()
    {
        var d=new Contacts();
        Frame f=new Frame {Actor=42,Hp=100};
        Check(d.Update(f,0)==-1,"attach");
        f.Mark(380000); f.Mark(105010); Check(d.Update(f,15)==-1,"swing / window");
        for(int i=0;i<4;i++)
        {
            long t=100+i*150;
            f.Mark(3999700+i);
            if(i==3) f.Mark(380010);
            Check(d.Update(f,t)==i,"event "+i);
            Check(d.Update(f,t+20)==-1,"no repeat");
            f.Mask=0; d.Update(f,t+65);
        }
        f.Mark(380010); Check(d.Update(f,750)==2,"fallback");
        f.Mark(3999702); Check(d.Update(f,760)==-1,"double tag");
        f.Mask=0;d.Update(f,800);
        f.Mark(3999700);f.Mark(3999701);Check(d.Update(f,850)==1,"tool priority");
        f.Hp=50;Check(d.Update(f,860)==-2,"hurt");
        f.Mark(3999703);Check(d.Update(f,880)==-1,"protect vanilla");
        f.Actor=43;Check(d.Update(f,1200)==-1,"actor change");
        f.Mask=0;f.Mark(30500);Check(d.Update(f,1220)==-1,"no motor on release");
        f.Mark(3999704);Check(d.Update(f,1475)==4,"shuriken projectile");
        Check(d.Update(f,1500)==-1,"shuriken no repeat");
        f.Mark(3999701);Check(d.Update(f,1540)==1,"follow-up is distinct");
        long ms=0;
        ushort lo=0,hi=0,prevLo=0,prevHi=0;
        using(var m=new Motors(null,null,true,delegate {return ms;},null,delegate(int index,ushort l,ushort r){lo=l;hi=r;return 0u;}))
        {
            for(int i=0;i<5;i++)
            {
                m.Pulse(i);
                Check(lo>0 && hi>0,"motor output");
                Check(m.LastPulse.Contains("SetState=0 ") && m.Accepted==i+1,"acknowledgement");
                if(i==1) Check(lo>prevLo && hi>prevHi,"item stronger than sword");
                if(i>=2) Check(hi>=prevHi,"deflect accent");
                prevLo=lo;prevHi=hi;
                int end=new int[]{180,215,185,280,260}[i];
                for(int j=1;j<=end;j++)
                {
                    ms++; m.Tick();
                    if(j==50) Check(lo==prevLo && hi==prevHi,"sustain");
                    if(j==165) Check(lo>0 && lo<prevLo && hi>0 && hi<prevHi,"decay");
                    if(j<end) Check(lo!=0 || hi!=0,"early stop");
                }
                Check(lo==0 && hi==0,"stop");
            }
        }
        Log("模拟测试通过，未访问游戏或手柄。");
    }
    static void Preview(Motors m)
    {
        Log("手柄预览　1 普攻　2 道具　3 弹开　4 重弹开　5 手里剑　Esc 退出");
        while(!quit)
        {
            m.Tick();
            if(Console.KeyAvailable)
            {
                ConsoleKeyInfo key=Console.ReadKey(true);
                if(key.Key==ConsoleKey.Escape) break;
                int k=key.KeyChar-'1';
                if(k>=0 && k<Labels.Length) { m.Pulse(k); Log(Labels[k]+"  "+m.LastPulse); }
            }
            Thread.Sleep(5);
        }
    }
    internal static int DesktopWatch(Process game)
    {
        string logPath=Path.Combine(Dir,"latest.log");
        bool timer=timeBeginPeriod(1)==0;
        try{
            output=new StreamWriter(logPath,true,new UTF8Encoding(true));output.AutoFlush=true;
            Log("桌面触感通道已接管物理手柄。游戏 PID="+game.Id);
            using(var ds=new SenseGame(SenseIni,Log))Watch(game,null,false,ds);
            return 0;
        }catch(Exception e){Log("桌面手柄通道错误 "+e.Message);return 1;}
        finally{if(timer)timeEndPeriod(1);if(output!=null)output.Dispose();output=null;}
    }
    [STAThread] static int Main(string[] args)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        Console.CancelKeyPress+=delegate(object sender,ConsoleCancelEventArgs e){ e.Cancel=true; quit=true; };
        try
        {
            if(args.Length==1 && args[0]=="--test") { Tests(); return 0; }
            if(args.Length==1 && args[0]=="--levels")
            {
                using(var probe=new Motors(Log,Ini,true)) { }
                return 0;
            }
            if(args.Length==1&&args[0]=="--check-desktop"){
                using(var host=PadHost.Start(Log)){
                    if(host==null)return 1;
                    if(!host.CancelTest())return 2;
                    Log("手柄程序已按预期结束，未启动游戏，无震动指令。");return 0;
                }
            }
            if(args.Length==1 && args[0]=="--check-device")
            {
                Log("自检只检查文件与设备，不启动游戏或发送震动。");
                Log("已核对 "+Profile(false)+" 和 "+Profile(true));
                bool detected=SenseGame.Detect(SenseIni,Log);
                Log("当前选择 "+Profile(detected));
                if(detected){
                    string message,why;
                    using(var pad=SensePad.Open(out message)){
                        if(pad==null)throw new IOException(message);
                        using(var coils=VoiceCoils.TryOpen(pad,out why)){
                            Log(coils==null?"兼容模式 "+why:"USB 音圈通道已配对，周期 "+coils.PeriodMs+"ms");
                            Log("HID 输出 "+pad.Writes+" 次。");
                        }
                    }
                }
                return 0;
            }
            bool legacy=args.Length==1 && args[0]=="--resume-v12";
            if(args.Length!=1 || (args[0]!="--launch" && args[0]!="--preview" && args[0]!="--resume" && !legacy))
            {
                Console.WriteLine("Rumble.exe --launch / --preview / --test / --levels / --resume");
                return 2;
            }
            bool launch=args[0]=="--launch";
            bool resume=args[0]=="--resume" || legacy;
            string path=Path.Combine(Dir,launch||resume?"latest.log":"preview.log");
            if (launch && File.Exists(path))
            {
                if (Process.GetProcessesByName("sekiro").Length!=0)
                    throw new Exception("请先完全退出已运行的只狼。");
                File.Copy(path,Path.Combine(Dir,"previous.log"),true);
            }
            output=new StreamWriter(path,resume,new UTF8Encoding(true));
            output.AutoFlush=true;
            Log("只狼手柄震动 4.0  "+(resume?"继续当前游戏":launch?"完整版":"XInput 预览"));
            bool timer=timeBeginPeriod(1)==0;
            try
            {
                if(args[0]=="--preview"){using(var m=new Motors(Log,Ini))Preview(m);}
                else{
                    bool want=!legacy&&FeelSettings.Read(SenseIni).Enabled;
                    bool steam=Environment.GetEnvironmentVariable("SteamAppId")=="814380";
                    using(var host=want&&(launch||steam)?PadHost.Start(Log):null){
                        bool dual=host!=null||(want&&SenseGame.Detect(SenseIni,Log));
                        if(!dual)Log("本局使用 XInput 与 Xbox 资源包。");
                        using(Process game=resume ? Resume() : Launch(dual)){
                            if(host!=null){
                                Log("按键由 PS5 输入组件处理，触感直连 DualSense。");
                                output.Dispose();output=null;
                                host.Attach(game);
                            }else{
                                using(var m=dual?null:new Motors(Log,Ini))
                                using(var ds=dual?new SenseGame(SenseIni,Log):null)
                                    Watch(game,m,legacy,ds);
                            }
                        }
                    }
                }
            }
            finally { if(timer) timeEndPeriod(1); }
            return 0;
        }
        catch(Exception e) { Log(e.Message); return 1; }
        finally { if(output!=null) output.Dispose(); }
    }
}
