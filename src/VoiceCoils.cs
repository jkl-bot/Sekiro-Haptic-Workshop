using System;
using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;

// A DualSense USB composite device uses the REAR pair for actuator movement.
// Submit bounded displacements to that pair only. Never choose a system
// default, downmix, request exclusive mode or change volume or microphone.
internal interface IGripPort : IDisposable
{
    void Push(float[] motion);
    void Clear();
    void Check();
}
internal sealed class VoiceCoils : IGripPort
{
    [StructLayout(LayoutKind.Sequential)]
    struct PropKey {public Guid Format; public uint ID;}
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Locate_DevNodeW(out uint device,string id,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_DevNode_PropertyW(uint device,ref PropKey prop,out uint type,out Guid value,ref uint len,uint flags);
    static Guid Container(string id)
    {
        uint d,t,b=16;Guid v;
        var prop=new PropKey{Format=new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"),ID=2};
        if(String.IsNullOrEmpty(id)||CM_Locate_DevNodeW(out d,id,0)!=0||
            CM_Get_DevNode_PropertyW(d,ref prop,out t,out v,ref b,0)!=0||t!=13||b!=16)return Guid.Empty;
        return v;
    }
    static string PairedEndpoint(SensePad pad)
    {
        if(pad.Bluetooth)return null;
        Guid g=Container(pad.Instance);
        if(g==Guid.Empty)return null;
        using(var root=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
        {
            if(root==null)return null;
            foreach(string key in root.GetSubKeyNames())
            using(var e=root.OpenSubKey(key))
            {
                if(e==null||(int)e.GetValue("DeviceState",0)!=1)continue;
                using(var p=e.OpenSubKey("Properties"))
                {
                    if(p==null)continue;
                    string id=Convert.ToString(p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},2"));
                    if(id.IndexOf(@"USB\VID_054C&PID_"+(pad.Edge?"0DF2":"0CE6")+"&",StringComparison.OrdinalIgnoreCase)<0)continue;
                    string name="{0.0.0.00000000}."+key;
                    if(Container(@"SWD\MMDEVAPI\"+name)==g)return name;
                }
            }
        }
        return null;
    }
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceList{}
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    interface Devices
    {
        void Skip0();void Skip1();
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out Endpoint device);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    interface Endpoint
    {
        void Activate(ref Guid iid,int cls,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    interface Client
    {
        void Initialize(int shared,uint flags,long duration,long period,IntPtr format,IntPtr session);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long hns);
        void GetCurrentPadding(out uint padding);
        void Unused();
        void GetMixFormat(out IntPtr fmt);
        void GetDevicePeriod(out long normal,out long min);
        void Start();void Stop();void Reset();void SetEventHandle(IntPtr h);
        void GetService(ref Guid id,[MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    interface Renderer
    {
        void GetBuffer(uint frames,out IntPtr p);
        void ReleaseBuffer(uint frames,uint flags);
    }
    Client client;
    Renderer render;
    uint capacity;
    bool running;
    public int PeriodMs;
    public string Label {get{return "USB · 双音圈";}}
    static void Drop(object it){if(it!=null&&Marshal.IsComObject(it))Marshal.ReleaseComObject(it);}
    void Open(string id)
    {
        Devices list=(Devices)new DeviceList();Endpoint device=null;
        IntPtr format=IntPtr.Zero;
        try{
            list.GetDevice(id,out device);
            object o;Guid cls=typeof(Client).GUID;
            device.Activate(ref cls,1,IntPtr.Zero,out o);client=(Client)o;
            client.GetMixFormat(out format);
            if(!AcceptShape(format))throw new IOException("手柄的四通道格式不可用");
            long d,m;client.GetDevicePeriod(out d,out m);PeriodMs=(int)((d+9999)/10000);
            // Shared, no default-device redirection and no channel conversion.
            client.Initialize(0,0x00080000,9900000,0,format,IntPtr.Zero);
            client.GetBufferSize(out capacity);
            if(capacity<43200)throw new IOException("手柄缓冲区过小");
            cls=typeof(Renderer).GUID;
            client.GetService(ref cls,out o);render=(Renderer)o;
        }finally{
            if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);
            Drop(device);Drop(list);
        }
    }
    public static bool AcceptShape(IntPtr f)
    {
        return f!=IntPtr.Zero && (ushort)Marshal.ReadInt16(f)==65534 &&
            Marshal.ReadInt16(f,2)==4 && Marshal.ReadInt32(f,4)==48000 &&
            Marshal.ReadInt16(f,12)==16 && Marshal.ReadInt16(f,14)==32 &&
            Marshal.ReadInt16(f,16)>=22 && Marshal.ReadInt32(f,20)==0x33 &&
            (Guid)Marshal.PtrToStructure(IntPtr.Add(f,24),typeof(Guid))==new Guid("00000003-0000-0010-8000-00aa00389b71");
    }
    public static VoiceCoils TryOpen(SensePad pad,out string reason)
    {
        reason="";
        if(pad.Bluetooth){reason="蓝牙兼容模式";return null;}
        var v=new VoiceCoils();
        try{
            string id=PairedEndpoint(pad);
            if(id==null)throw new IOException("未找到同一手柄的 USB 音圈接口");
            v.Open(id);return v;
        }catch(Exception ex){reason=ex.Message;v.Dispose();return null;}
    }
    // Each transaction contains a complete finite gesture and then zeros.
    // It cannot run on if the game, UI or timing thread stalls.
    public void Push(float[] motion)
    {
        if(motion==null||motion.Length==0||motion.Length%4!=0||motion.Length/4>capacity)throw new ArgumentException();
        for(int i=0;i<motion.Length;i+=4)
            if(motion[i]!=0||motion[i+1]!=0||!(Math.Abs(motion[i+2])<=1&&Math.Abs(motion[i+3])<=1))throw new ArgumentException();
        // Exactly like a new workshop button press, start a new transaction
        // even after a previous packet has drained on an idle running client.
        if(running)Clear();
        uint size=(uint)(motion.Length/4);
        IntPtr p;render.GetBuffer(size,out p);
        try{Marshal.Copy(motion,0,p,motion.Length);}
        catch{render.ReleaseBuffer(size,2);throw;}
        render.ReleaseBuffer(size,0);
        if(!running){client.Start();running=true;}
    }
    public void Check()
    {
        uint queued;
        client.GetCurrentPadding(out queued);
    }
    public void Clear()
    {
        if(running){client.Stop();running=false;client.Reset();}
    }
    public void Dispose()
    {
        try{Clear();}catch{}
        Drop(render);Drop(client);render=null;client=null;
    }
}
