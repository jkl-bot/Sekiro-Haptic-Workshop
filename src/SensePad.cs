using System;
using System.IO;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// No drivers, virtual devices, keyboard emulation or vendor DLLs. Open the
// Sony gamepad top-level collection shared with Steam, not the audio device.
internal struct PadState
{
    public int L2,R2,LX,LY,RX,RY;
    public int Keys;
    public int R2Mode,R2Zone,L2Mode,L2Zone;
    public bool Held(int mask) {return (Keys&mask)!=0;}
    public const int Sq=1,Cross=2,Circle=4,Triangle=8,L1=16,R1=32,
        Create=64,Options=128,L3=256,R3=512,Touch=1024,Up=2048,Right=4096,Down=8192,Left=16384;
    public static bool Decode(byte[] b,bool wireless,out PadState s)
    {
        s=new PadState();
        if(b==null || b.Length<10) return false;
        bool simple=wireless && b[0]==1;
        if(!simple && (b.Length<12 || b[0]!=(wireless?0x31:0x01))) return false;
        int p=wireless&&!simple ? 2 : 1;
        // USB 0x01 input report on the paired DualSense. Track the device's
        // own adaptive-trigger status independently from the written command.
        if(!wireless&&b.Length>=49){s.R2Mode=b[48]&15;s.R2Zone=b[42]&15;s.L2Mode=(b[48]>>4)&15;s.L2Zone=b[43]&15;}
        s.LX=b[p];s.LY=b[p+1];s.RX=b[p+2];s.RY=b[p+3];
        s.L2=b[p+(simple?7:4)];s.R2=b[p+(simple?8:5)];
        int a=p+(simple?4:7),hat=b[a]&15,m=b[a+1];
        s.Keys=(b[a]>>4)|((m&3)<<4)|((m&240)<<2)|((b[a+2]&2)!=0?Touch:0);
        if(hat==7||hat==0||hat==1)s.Keys|=Up;
        if(hat>=1&&hat<=3)s.Keys|=Right;
        if(hat>=3&&hat<=5)s.Keys|=Down;
        if(hat>=5&&hat<=7)s.Keys|=Left;
        return true;
    }
}
internal sealed class SensePad : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct InterfaceInfo {public int Size; public Guid Guid; public int Flags; public IntPtr Reserved;}
    [StructLayout(LayoutKind.Sequential)]
    struct Attributes { public int Size; public ushort Vendor,Product,Version; }
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid id);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr SetupDiGetClassDevs(ref Guid id,IntPtr enumerator,IntPtr parent,int flags);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr list,IntPtr info,ref Guid id,int index,ref InterfaceInfo di);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr list,ref InterfaceInfo di,IntPtr detail,int max,out int required,IntPtr info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string path,uint rights,int share,IntPtr security,int disposition,uint flags,IntPtr template);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h,ref Attributes a);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h,out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p,[Out]ushort[] caps);
    [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h,[In,Out]byte[] buffer,int length);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool ReadFile(SafeFileHandle h,IntPtr buffer,int length,out int read,IntPtr ov);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool WriteFile(SafeFileHandle h,IntPtr buffer,int length,out int sent,IntPtr ov);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle h,IntPtr ov,out int transferred,bool wait);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CancelIoEx(SafeFileHandle h,IntPtr ov);
    sealed class Transfer:IDisposable
    {
        readonly EventWaitHandle done = new EventWaitHandle(false, EventResetMode.ManualReset);
        readonly IntPtr data,ov;
        readonly SafeFileHandle handle;
        public readonly byte[] Bytes;
        bool waiting;
        public Transfer(SafeFileHandle h,int len)
        {
            handle=h;Bytes=new byte[len];data=Marshal.AllocHGlobal(len);
            ov=Marshal.AllocHGlobal(32);
            for(int i=0;i<32;i+=8) Marshal.WriteInt64(ov,i,0L);
            Marshal.WriteIntPtr(ov,IntPtr.Size*2+8,done.SafeWaitHandle.DangerousGetHandle());
        }
        public bool Exchange(bool writing)
        {
            int size;
            if(!waiting)
            {
                done.Reset();
                if(writing)Marshal.Copy(Bytes,0,data,Bytes.Length);
                bool now=writing ? WriteFile(handle,data,Bytes.Length,out size,ov) : ReadFile(handle,data,Bytes.Length,out size,ov);
                if(!now)
                {
                    int err=Marshal.GetLastWin32Error();
                    if(err!=997) throw new Win32Exception(err);
                    waiting=true;
                }
            }
            if(waiting)
            {
                if(!done.WaitOne(writing?75:0))
                {
                    if(!writing)return false;
                    Finish();
                    throw new TimeoutException("手柄写入超时");
                }
                waiting=false;
            }
            if(!GetOverlappedResult(handle,ov,out size,false))throw new Win32Exception(Marshal.GetLastWin32Error());
            if(size!=Bytes.Length)throw new IOException("手柄数据长度不匹配");
            if(!writing)Marshal.Copy(data,Bytes,0,size);
            return true;
        }
        void Finish()
        {
            if(!waiting)return;
            CancelIoEx(handle,ov);
            int bytes;
            GetOverlappedResult(handle,ov,out bytes,true);
            waiting=false;
        }
        public void Dispose(){Finish();Marshal.FreeHGlobal(data);Marshal.FreeHGlobal(ov);done.Dispose();}
    }

    readonly SafeFileHandle file;
    readonly Transfer input,output;
    public readonly bool Bluetooth,Improved,Edge;
    public readonly string Instance;
    public readonly int InSize,OutSize,Firmware;
    public string Label {get{return (Edge?"DualSense Edge":"DualSense")+(Bluetooth?" · 蓝牙":" · USB");}}
    public PadState State;
    public long ReadCount,Writes;
    public bool Closed;
    int sequence;
    readonly Stopwatch incoming=Stopwatch.StartNew();
    SensePad(SafeFileHandle h,ushort[] caps,bool edge,string instance)
    {
        Instance=instance;
        file=h; InSize=caps[2];OutSize=caps[3];Bluetooth=InSize==78;Edge=edge;
        // Reading feature 0x20 on Bluetooth can change input mode. Leave the
        // connection mode untouched until the user requests an effect.
        if(!Bluetooth && caps[4]>=46 && caps[4]<=1024)
        {
            byte[] f=new byte[caps[4]];f[0]=0x20;
            if(HidD_GetFeature(h,f,f.Length))Firmware=f[44]+256*f[45];
        }
        Improved=Edge || Firmware==0 || Firmware>=0x0224;
        input=new Transfer(h,InSize);output=new Transfer(h,OutSize);
    }
    public static SensePad Open(out string status){return Open(out status,false);}
    public static SensePad OpenInput(out string status){return Open(out status,true);}
    static SensePad Open(out string status,bool readOnly)
    {
        status="未连接 DualSense";
        Guid g;HidD_GetHidGuid(out g);
        IntPtr list=SetupDiGetClassDevs(ref g,IntPtr.Zero,IntPtr.Zero,18);
        if(list==new IntPtr(-1)){status="无法枚举手柄";return null;}
        try
        {
            for(int pass=0;pass<2;pass++)
            for(int j=0;j<2048;j++)
            {
                InterfaceInfo di=new InterfaceInfo();di.Size=Marshal.SizeOf(typeof(InterfaceInfo));
                if(!SetupDiEnumDeviceInterfaces(list,IntPtr.Zero,ref g,j,ref di))break;
                int need;
                SetupDiGetDeviceInterfaceDetail(list,ref di,IntPtr.Zero,0,out need,IntPtr.Zero);
                if(need<8||need>16384)continue;
                string path;
                IntPtr detail=Marshal.AllocHGlobal(need);
                try{
                    Marshal.WriteInt32(detail,IntPtr.Size==8?8:6);
                    if(!SetupDiGetDeviceInterfaceDetail(list,ref di,detail,need,out need,IntPtr.Zero))continue;
                    path=Marshal.PtrToStringUni(IntPtr.Add(detail,4));
                }finally{Marshal.FreeHGlobal(detail);}
                string id=path.ToLowerInvariant();
                if(!(id.Contains("vid_054c")||id.Contains("vid&0002054c")||id.Contains("vid&054c")))continue;
                if(!id.Contains("0ce6")&&!id.Contains("0df2"))continue;
                if((pass==1)!=id.Contains("vid&"))continue;
                SafeFileHandle h=CreateFile(path,readOnly?0x80000000u:0xC0000000u,3,IntPtr.Zero,3,0x40000000u,IntPtr.Zero);
                try
                {
                    if(h.IsInvalid){status="手柄被占用或无法访问 ("+Marshal.GetLastWin32Error()+")";continue;}
                    Attributes a=new Attributes();a.Size=Marshal.SizeOf(typeof(Attributes));IntPtr ptr;
                    if(!HidD_GetAttributes(h,ref a)||a.Vendor!=0x054c||(a.Product!=0x0ce6&&a.Product!=0x0df2)||!HidD_GetPreparsedData(h,out ptr))continue;
                    ushort[] caps=new ushort[32];
                    try { if(HidP_GetCaps(ptr,caps)!=0x110000)continue; }finally{HidD_FreePreparsedData(ptr);}
                    if(caps[0]!=5 || caps[1]!=1)continue;
                    if(!((caps[2]==64&&(caps[3]==48||caps[3]==64))||(caps[2]==78&&caps[3]==78)))
                    {status="不支持的手柄报告大小 "+caps[2]+"/"+caps[3];continue;}
                    string[] parts=path.Split('#');
                    string instance=parts.Length>=3 ? @"HID\"+parts[1]+@"\"+parts[2] : "";
                    var pad=new SensePad(h,caps,a.Product==0x0df2,instance);
                    h=null;status=pad.Label;return pad;
                }
                finally{if(h!=null)h.Dispose();}
            }
        }finally{SetupDiDestroyDeviceInfoList(list);}
        return null;
    }
    public void Poll()
    {
        for(int n=0;n<40&&input.Exchange(false);n++)
        {
            PadState state;
            if(PadState.Decode(input.Bytes,Bluetooth,out state))
            { State=state;ReadCount++;incoming.Restart(); }
        }
        if(incoming.ElapsedMilliseconds>2400)throw new IOException("手柄输入已中断");
    }
    public void Send(SenseFrame state)
    {
        SenseWire.Fill(output.Bytes,Bluetooth,Improved,sequence++,state);
        output.Exchange(true);Writes++;
    }
    public void Dispose()
    {
        if(Closed)return;
        Closed=true;
        try{input.Dispose();output.Dispose();}finally{file.Dispose();}
    }
}
