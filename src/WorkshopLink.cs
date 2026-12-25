using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text;

internal sealed class SessionView
{
    public bool Ready,Playing,Armed,Fault=false;
    public long Reads,Writes;
    public int Position,Serial,Variant;
    public Cue Selected;
    public PadState Input;
    public string Status="正在查找手柄",Notice="";
}

// Bidirectional, session-local mailbox. Only haptic settings and DS5 status
// cross this boundary. There is no command to write input into the game.
internal sealed class WorkshopLink:IDisposable
{
    const int Output=16384,Size=18432,Magic=0x34575344;
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor a;
    readonly int pid;
    int seq,priorCommand,lastCommand,priorClient;
    FeelBank written,cached;
    public string Applied="",Status="";
    public bool Alive,InControl;
    public int Owner,Control,Command;
    public bool Listen,Delay,IsMap;
    public Cue Focus;
    public FeelBank TestBank{get{return cached;}}
    public WorkshopLink(string dir){
        string id=FeelProfile.Hash(Path.GetFullPath(dir).TrimEnd('\\','/').ToUpperInvariant());
        map=MemoryMappedFile.CreateOrOpen(@"Local\Sekiro_HapticStudio4_"+id,Size);
        a=map.CreateViewAccessor(0,Size);
        using(var proc=Process.GetCurrentProcess())pid=proc.Id;
        seq=(Environment.TickCount&0x7ffffffe);
    }
    void Open(int origin){
        seq=unchecked(seq+2);
        a.Write(origin,seq-1);Thread.MemoryBarrier();
        a.Write(origin+4,Magic);a.Write(origin+8,pid);a.Write(origin+12,Environment.TickCount);
    }
    void Close(int origin){Thread.MemoryBarrier();a.Write(origin,seq);}
    int Start(int origin){
        int s=a.ReadInt32(origin);
        Thread.MemoryBarrier();
        if(s==0||(s&1)!=0||a.ReadInt32(origin+4)!=Magic)return 0;
        int age=unchecked(Environment.TickCount-a.ReadInt32(origin+12));
        return age>=0&&age<360?s:0;
    }
    bool Valid(int origin,int s){Thread.MemoryBarrier();return s==a.ReadInt32(origin);}
    void Put(int at,string s,int limit){
        var bytes=Encoding.UTF8.GetBytes(s??"");
        if(bytes.Length>limit)throw new InvalidDataException("工坊数据超长");
        a.Write(at,bytes.Length);a.WriteArray(at+4,bytes,0,bytes.Length);
    }
    string Take(int at,int limit){
        int n=a.ReadInt32(at);if(n<0||n>limit)return "";
        byte[] data=new byte[n];a.ReadArray(at+4,data,0,n);return Encoding.UTF8.GetString(data);
    }
    public void Offer(FeelBank b,bool allow,bool mapOnly,Cue focus,bool delay,int command){
        Open(0);
        if(command!=-1||b!=written){
            priorCommand=unchecked(priorCommand+1);
            a.Write(24,command==-3?-3:-2);
            Put(64,b.Levels.Encode(),12000);written=b;
        }
        a.Write(16,priorCommand);a.Write(20,(int)focus);a.Write(28,allow?1:mapOnly?2:0);a.Write(32,delay?1:0);
        Close(0);
    }
    public void DropOffer(){if(a.ReadInt32(8)==pid)a.Write(4,0);}
    public bool Request(Func<int,bool> isFront){
        for(int i=0;i<3;i++){
            int s=Start(0);if(s==0){Thread.Yield();continue;}
            int who=a.ReadInt32(8),c=a.ReadInt32(16),f=a.ReadInt32(20),job=a.ReadInt32(24),allow=a.ReadInt32(28),d=a.ReadInt32(32);
            if(allow==0||f<0||f>(int)Cue.Swap||!isFront(who))return false;
            bool change=c!=lastCommand||who!=priorClient||cached==null;
            string ini=change?Take(64,12000):null;
            if(!Valid(0,s))continue;
            if(change){
                if(String.IsNullOrEmpty(ini))return false;
                var fresh=FeelSettings.Parse(ini);if(fresh.Encode()!=ini)return false;
                cached=new FeelBank(null,fresh);
            }
            priorClient=Owner=who;lastCommand=c;Control=allow;Delay=d!=0;Focus=(Cue)f;
            Listen=allow==1;IsMap=allow==2;Command=change?job:-1;
            return true;
        }
        return false;
    }
    public void Reply(string key,SessionView v,bool usingDesk){
        Open(Output);
        int o=Output;
        a.Write(o+16,usingDesk?Owner:0);a.Write(o+20,v.Ready?1:0);a.Write(o+24,v.Playing?1:0);
        a.Write(o+28,v.Armed?1:0);a.Write(o+32,v.Position);a.Write(o+36,v.Serial);a.Write(o+40,v.Variant);a.Write(o+44,(int)v.Selected);
        a.Write(o+48,v.Reads);a.Write(o+56,v.Writes);
        var p=v.Input;
        a.Write(o+64,p.Keys);a.Write(o+68,p.LX);a.Write(o+72,p.LY);a.Write(o+76,p.RX);a.Write(o+80,p.RY);
        a.Write(o+84,p.L2);a.Write(o+88,p.R2);
        Put(o+96,key,80);Put(o+192,v.Status,480);Put(o+704,v.Notice,480);
        Close(Output);
    }
    public SessionView Receive(){
        int o=Output;
        for(int i=0;i<3;i++){
            int s=Start(o);if(s==0){Thread.Yield();continue;}
            var p=new PadState{Keys=a.ReadInt32(o+64),LX=a.ReadInt32(o+68),LY=a.ReadInt32(o+72),RX=a.ReadInt32(o+76),
                RY=a.ReadInt32(o+80),L2=a.ReadInt32(o+84),R2=a.ReadInt32(o+88)};
            var v=new SessionView{Input=p,Ready=a.ReadInt32(o+20)!=0,Playing=a.ReadInt32(o+24)!=0,
                Armed=a.ReadInt32(o+28)!=0,Position=a.ReadInt32(o+32),Serial=a.ReadInt32(o+36),Variant=a.ReadInt32(o+40),
                Selected=(Cue)a.ReadInt32(o+44),Reads=a.ReadInt64(o+48),Writes=a.ReadInt64(o+56),
                Status=Take(o+192,480),Notice=Take(o+704,480)};
            string key=Take(o+96,80);int client=a.ReadInt32(o+16);
            if(!Valid(o,s)||v.Selected<0||v.Selected>Cue.Swap)continue;
            Applied=key;Alive=true;InControl=client==pid;Status=v.Status;
            return v;
        }
        Applied="";Alive=InControl=false;return null;
    }
    public void CloseHost(){if(a.ReadInt32(Output+8)==pid)a.Write(Output+4,0);}
    public void Dispose(){a.Dispose();map.Dispose();}
}
