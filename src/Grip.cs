using System;
using System.IO;

// Finite, charge-balanced strokes for the two physical voice coils. Each
// stroke has zero net impulse and first moment, independently for each grip.
// The last quarter of each stroke actively arrests travel. No ringing tail.
internal static class Grip
{
    static void Stroke(float[] dst,int channel,int at,int width,int peak)
    {
        if(channel<2||channel>3||width<4||at<0||4*(at+width)>dst.Length)throw new ArgumentException("Invalid actuator stroke");
        int q=width/4,edge=Math.Min(q/2,30);
        for(int i=0;i<q;i++)
        {
            float shoulder=Math.Min(1f,(float)Math.Min(i,q-i-1)/edge);
            float f=peak*shoulder*(2-shoulder)/264f;
            dst[(at+i)*4+channel]=f;
            dst[(at+q+i)*4+channel]=-f;
            dst[(at+2*q+i)*4+channel]=-f;
            dst[(at+3*q+i)*4+channel]=f;
        }
    }
    static void Travel(float[] dst,int ch,int start,int end,params int[] forces)
    {
        int cursor=start*48;
        for(int n=0;n<forces.Length;n++)
        {
            int next=start*48+((end-start)*12*(n+1)/forces.Length)*4;
            Stroke(dst,ch,cursor,next-cursor,forces[n]);cursor=next;
        }
    }
    // Smoothly shift the work toward the outer grip as a projectile leaves.
    // Shortening individual strokes changes the texture, not just the level.
    static void Sweep(float[] b,Cue k,int shape,int ch,int firstMs,int lastMs,int direction)
    {
        int end=b.Length/4;
        for(int pos=0;pos<end;){
            int width=48*firstMs+48*(lastMs-firstMs)*pos/end;
            width=Math.Min(width-(width%4),end-pos);
            if(end-pos-width<192)width=end-pos;
            var pressure=FeelBank.Envelope(k,shape,(pos+width/4)/48);
            int drive=ch==2?pressure.Low:pressure.High;
            Stroke(b,ch,pos,width,direction*drive);
            pos+=width;
        }
    }
    static void Custom(float[] target,Cue k,int shape,Tuning tune,int channel)
    {
        bool right=channel==3;
        int first=right?8:12,last=first,sign=1;
        switch(k){
            case Cue.Draw:first=shape==3?16:19;last=shape==3?11:15;break;
            case Cue.Star:if(shape==3){first=13;last=5;break;}bool outer=right!=(shape==2);first=outer?(shape==0?13:15):(shape==0?20:18);last=outer?6:9;break;
            case Cue.Hook:first=right?6:11;last=right?8:9;sign=right?-1:1;break;
            case Cue.Swing:first=right?14:18;last=right?17:19;break;
            case Cue.Reel:first=right?12:14;last=right?14:16;break;
            case Cue.Hurt:first=right?9:12;last=right?10:15;sign=-1;break;
            case Cue.Parry:case Cue.Light:case Cue.Heavy:first=last=right?6:10;sign=right?-1:1;break;
            case Cue.Throw:first=last=right?8:12;sign=right?-1:1;break;
            case Cue.Cut:case Cue.StarHit:first=last=right?7:10;break;
        }
        if(MotionProfile.New(k))MotionProfile.Texture(k,shape,right,out first,out last,out sign);
        int len=tune.Length(k,shape)*48,delay=tune.Offset(k,right)*48;
        for(int pos=0;pos<len;){
            int size=(48*first+48*(last-first)*pos/len)*100/tune.Speed;
            size=Math.Min(size-size%4,len-pos);
            if(len-pos-size<144)size=len-pos;
            int value=tune.Strength(k,shape,(delay+pos+size/4)/48,right);
            Stroke(target,channel,delay+pos,size,sign*value);
            pos+=size;
        }
    }
    public static float[] Render(Cue k,int gain,int shape,Tuning tune)
    {
        if(tune==null||tune.Flat)return Render(k,gain,shape);
        if(gain<0||gain>100)throw new ArgumentException();
        float[] result=new float[192*tune.Total(k,shape)];
        if(tune.Speed==100&&tune.Fade==0&&(tune.Duration==0||tune.Duration==FeelBank.Span(k,shape)||k==Cue.Draw)){
            var baseClip=Render(k,100,shape);
            for(int c=2;c<=3;c++){
                int d=tune.Offset(k,c==3)*192;
                float multiplier=(c==2?tune.Left:tune.Right)/100f;
                for(int j=c;j<baseClip.Length;j+=4)result[j+d]=Math.Min(0.98f,Math.Max(-0.98f,baseClip[j]*multiplier));
            }
        }else{
            Custom(result,k,shape,tune,2);Custom(result,k,shape,tune,3);
        }
        if(gain<100)for(int i=0;i<result.Length;i++)result[i]*=gain/100f;
        return result;
    }
    public static float[] Render(Cue k,int gain,int shape=1)
    {
        if(gain<0||gain>100)throw new ArgumentException();
        var b=new float[48*4*FeelBank.Span(k,shape)];
        switch(k)
        {
            case Cue.Draw:
                if(shape==3)Sweep(b,k,shape,3,16,11,1);
                else{Sweep(b,k,shape,2,19,15,1);Sweep(b,k,shape,3,19,15,1);}
                break;
            case Cue.Star:
                if(shape==3){Sweep(b,k,shape,3,13,5,1);break;}
                bool reverse=shape==2;
                Sweep(b,k,shape,reverse?3:2,shape==0?20:18,9,1);
                Sweep(b,k,shape,reverse?2:3,shape==0?13:15,6,1);break;
            case Cue.Throw:Travel(b,2,0,22,198,128);Travel(b,3,9,32,-140,-221,-196);break;
            case Cue.Tool:Travel(b,2,0,40,246,240,175);Travel(b,3,0,32,175,212,168,109);break;
            case Cue.Hook:Sweep(b,k,shape,2,11,9,1);Sweep(b,k,shape,3,6,8,-1);break;
            case Cue.Swing:Sweep(b,k,shape,2,18,19,1);Sweep(b,k,shape,3,14,17,1);break;
            case Cue.Reel:Sweep(b,k,shape,2,14,16,1);Sweep(b,k,shape,3,12,14,1);break;
            case Cue.Cut:case Cue.StarHit:Travel(b,2,0,20,187,167);Travel(b,3,0,20,159,177,155);break;
            case Cue.ToolHit:Travel(b,2,0,24,219,203);Travel(b,3,0,24,202,198,165);break;
            case Cue.Light:Travel(b,2,0,16,158,139);Travel(b,3,0,16,-253,-249,-214);break;
            case Cue.Parry:Travel(b,2,0,22,239,218);Travel(b,3,0,22,-253,-255,-247,-228);break;
            case Cue.Heavy:Travel(b,2,0,30,255,255,240);Travel(b,3,0,30,-255,-255,-251,-246);break;
            case Cue.Hurt:Sweep(b,k,shape,2,12,15,-1);Sweep(b,k,shape,3,9,10,-1);break;
            case Cue.Walk:case Cue.Run:case Cue.Sneak:case Cue.Climb:case Cue.Finish:
            case Cue.Takeoff:case Cue.Land:case Cue.Withdraw:case Cue.Sip:case Cue.Swap:
                var t=new Tuning();Custom(b,k,shape,t,2);Custom(b,k,shape,t,3);break;
            default:throw new ArgumentException();
        }
        if(gain<100)for(int i=0;i<b.Length;i++)b[i]*=gain/100f;
        return b;
    }
}

// Reopen only the four-channel actuator endpoint whose physical USB
// container matches the HID controller. Never follow the default speakers.
internal sealed class GripRoute:IDisposable
{
    readonly Func<IGripPort> open;
    IGripPort port;
    long due;
    bool closed;
    public int Recovered;
    public string LastError="";
    public bool Connected{get{return port!=null;}}
    public GripRoute(Func<IGripPort> factory){open=factory;Attempt(0);}
    void Release()
    {
        if(port==null)return;
        try{port.Dispose();}catch{}
        port=null;
    }
    void Attempt(long now)
    {
        if(closed||open==null||port!=null)return;
        due=now+1200;
        try{port=open();if(port!=null)LastError="";}
        catch(Exception ex){LastError=ex.Message;}
    }
    public void Refresh(long now)
    {
        if(closed||open==null||now<due)return;
        due=now+1200;
        if(port!=null){
            try{port.Check();return;}
            catch(Exception ex){LastError=ex.Message;Release();}
        }
        Attempt(now);
        if(port!=null)Recovered++;
    }
    public bool Push(long now,float[] data)
    {
        if(port==null)return false;
        try{port.Push(data);return true;}
        catch(Exception ex){LastError=ex.Message;Release();}
        Attempt(now);
        if(port==null)return false;
        try{port.Push(data);Recovered++;return true;}
        catch(Exception ex){LastError=ex.Message;Release();return false;}
    }
    public void Stop()
    {
        if(port!=null)try{port.Clear();}catch(Exception ex){LastError=ex.Message;Release();due=0;}
    }
    public void Dispose(){closed=true;Release();}
}

// Two render clients on the same physical pad. For a nearby target the
// launched shuriken is still moving through the right grip. Keep those
// samples intact and put the simultaneous contact on the available left grip.
internal sealed class GripPair:IDisposable
{
    readonly GripRoute main,contact;
    long flyingUntil=-1;
    public int Layers;
    public bool Connected{get{return main.Connected;}}
    public bool Separate{get{return contact!=null&&contact.Connected;}}
    public int Recovered{get{return main.Recovered+(contact==null?0:contact.Recovered);}}
    public string LastError{get{return main.LastError;}}
    public GripPair(Func<IGripPort> open,Func<IGripPort> second)
    {
        main=new GripRoute(open);
        if(second!=null)contact=new GripRoute(second);
    }
    public void Refresh(long now){main.Refresh(now);if(contact!=null)contact.Refresh(now);}
    public bool Push(long now,Cue cue,int shape,float[] data)
    {
        if(cue==Cue.StarHit&&now<flyingUntil&&Separate){
            var left=new float[data.Length];bool moved=false;
            for(int j=2;j<left.Length;j+=4){left[j]=data[j];moved|=data[j]!=0;}
            if(moved&&contact.Push(now,left)){Layers++;return true;}
        }
        if(contact!=null)contact.Stop();
        flyingUntil=-1;
        if(!main.Push(now,data))return false;
        if(cue==Cue.Star&&shape==3)flyingUntil=now+data.Length/192;
        return true;
    }
    public void Stop(){flyingUntil=-1;main.Stop();if(contact!=null)contact.Stop();}
    public void Dispose(){main.Dispose();if(contact!=null)contact.Dispose();}
}

// One writer per controller. No legacy two-motor commands while using
// the independent USB coils. HID continues to control the adaptive triggers.
internal sealed class TouchDriver : IDisposable
{
    readonly SensePad pad;
    readonly GripPair route;
    readonly SenseOutput hid;
    string explanation="";
    public string Note{get{return String.IsNullOrEmpty(explanation)?route.LastError:explanation;}}
    public long Events;
    public int Recovered{get{return route.Recovered;}}
    public int Layers{get{return route.Layers;}}
    public bool Separate{get{return route.Separate;}}
    public bool Native {get{return route.Connected;}}
    public string Label {get{return pad.Label+(Native?" · 双音圈":" · 兼容");}}
    public long Count {get{return hid.Count+Events;}}
    int previous;
    long started=-10000,lastRoute=-10000;
    IGripPort Connect(){return VoiceCoils.TryOpen(pad,out explanation);}
    IGripPort ConnectContact(){string reason;return VoiceCoils.TryOpen(pad,out reason);}
    public TouchDriver(SensePad p,bool inGame=false)
    {
        pad=p;
        hid=new SenseOutput(pad.Send,pad.Bluetooth);
        if(pad.Bluetooth)explanation="蓝牙兼容模式";
        route=new GripPair(pad.Bluetooth?null:new Func<IGripPort>(Connect),
            pad.Bluetooth||!inGame?null:new Func<IGripPort>(ConnectContact));
    }
    public void Refresh(long now){route.Refresh(now);}
    public void Flush(SenseFrame f,long now,bool gateNative)
    {
        Refresh(now);
        bool fresh=f.Burst!=0&&(f.Burst!=previous||now-f.Age!=started);
        if(f.Burst==0)previous=0;
        if(Native)
        {
            var g=f;g.Low=g.High=0;
            hid.Flush(g,now);
            if(fresh||((f.Motors||gateNative)&&now-lastRoute>=7)){
                pad.Send(new SenseFrame());lastRoute=now;
            }
            if(fresh){
                var data=Grip.Render((Cue)(f.Burst-1),f.Gain,f.Shape,f.Tune);
                if(route.Push(now,(Cue)(f.Burst-1),f.Shape,data))Events++;
                else hid.Flush(f,now);
            }
        }
        else hid.Flush(f,now);
        // A late reconnection must not replay an old gesture.
        if(fresh){previous=f.Burst;started=now-f.Age;}
    }
    public void StopGrip()
    {
        previous=0;started=-10000;lastRoute=-10000;route.Stop();
    }
    public void Stop()
    {
        previous=0;started=-10000;lastRoute=-10000;
        try{hid.Stop();}finally{route.Stop();}
    }
    public void Dispose(){try{Stop();}finally{route.Dispose();}}
}
