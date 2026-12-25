using System;
using System.Diagnostics;
using System.Threading;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

// Read-only timing check. Sample only the adaptive trigger status and the
// corresponding two public trigger bytes while the game is in the foreground.
internal class SnapReadback
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint id);
    sealed class Channel
    {
        int lastMode=-1,submitted,last,peak;
        public void Read(string label,int raw,int mode,int zone,int state,int point,int reset){
            bool crossing=last<point&&raw>=point;
            bool shallow=raw<8&&peak>=26&&peak<point;
            if(mode!=lastMode||submitted!=state||crossing||shallow||last>reset&&raw<=reset){
                Console.WriteLine("{0:HH:mm:ss.fff}  {1} raw={2} mode={3} zone={4} game={5}{6}",DateTime.Now,label,raw,mode,zone,state,shallow?" shallow="+peak:"");
                Console.Out.Flush();
            }
            lastMode=mode;submitted=state;last=raw;peak=raw<8?0:Math.Max(raw,peak);
        }
    }
    static int Main(string[] args){
        var ps=Process.GetProcessesByName("sekiro");if(ps.Length!=1)return 1;
        var proc=ps[0];
        var b=new FeelBank(null,FeelSettings.Read(args[0]));
        if(!b.Levels.SnapGates)return 2;
        var snap=new SnapPair(b);
        var a=new Channel();var l=new Channel();
        string status;
        using(var f=MemoryMappedFile.OpenExisting(@"Local\SekiroPS5_v1_"+proc.Id,MemoryMappedFileRights.Read))
        using(var s=f.CreateViewAccessor(0,64,MemoryMappedFileAccess.Read))
        using(var p=SensePad.OpenInput(out status)){
            if(p==null||p.Bluetooth)return 3;
            var sw=Stopwatch.StartNew();
            while(!proc.HasExited&&sw.ElapsedMilliseconds<110000){
                Thread.Sleep(2);p.Poll();
                uint id;GetWindowThreadProcessId(GetForegroundWindow(),out id);
                if(id!=proc.Id||p.ReadCount==0)continue;
                int seq=s.ReadInt32(0);if((seq&1)!=0)continue;
                int state=s.ReadUInt16(22);
                if(seq!=s.ReadInt32(0))continue;
                var q=p.State;
                a.Read("R2",q.R2,q.R2Mode,q.R2Zone,state>>8,snap.R.Threshold,snap.R.ResetAt);
                l.Read("L2",q.L2,q.L2Mode,q.L2Zone,state&255,snap.L.Threshold,snap.L.ResetAt);
            }
        }
        return 0;
    }
}
