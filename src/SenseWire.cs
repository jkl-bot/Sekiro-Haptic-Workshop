using System;

// 11 bytes per trigger. Leave volumes, indicators, lightbar, microphone and
// player assignment completely out of the valid-field masks.
internal struct Gate
{
    public int Mode,Mask,Rate;
    public uint Values;
    public bool On {get{return Mode!=0;}}
    public static Gate Off {get{return new Gate();}}
    public static Gate Break(int a,int b,int amount)
    {
        if(amount<=0)return Off;
        if(a<2||a>7||b<=a||b>8||amount>8)throw new ArgumentOutOfRangeException();
        return new Gate{Mode=0x25, Mask=(1<<a)|(1<<b),Values=(uint)(amount-1)};
    }
    public static Gate Resistance(int start,int strength,int rise,int hz)
    {
        if(strength<=0)return Off;
        if(start<0||start>9||strength>8||hz<0||hz>255)throw new ArgumentOutOfRangeException();
        var g=new Gate{Mode=hz==0?0x21:0x26,Rate=hz};
        for(int i=start;i<10;i++)
        {
            int n=Math.Max(1,Math.Min(8,strength-(9-i)*rise/Math.Max(1,9-start)));
            g.Mask|=1<<i;g.Values|=(uint)(n-1)<<(i*3);
        }
        return g;
    }
    public void Pack(byte[] b,int offset)
    {
        b[offset]=(byte)(On?Mode:5);
        b[offset+1]=(byte)Mask;b[offset+2]=(byte)(Mask>>8);
        for(int j=0;j<4;j++)b[offset+3+j]=(byte)(Values>>(8*j));
        b[offset+9]=(byte)Rate;
    }
    public bool Same(Gate a){return Mode==a.Mode&&Mask==a.Mask&&Rate==a.Rate&&Values==a.Values;}
}
internal struct SenseFrame
{
    public Gate L2,R2;
    public int Low,High;
    public int Burst,Age,Gain,Shape;
    public Tuning Tune;
    public bool SendMotors,SendL2,SendR2;
    public bool Hot {get{return L2.On||R2.On||Low>0||High>0;}}
    public bool Motors {get{return Low>0||High>0;}}
    public bool Same(SenseFrame f)
    {return Low==f.Low&&High==f.High&&L2.Same(f.L2)&&R2.Same(f.R2);}
}
internal static class SenseWire
{
    static uint Step(uint value,byte data)
    {
        value^=data;
        for(int j=0;j<8;j++)value=(value>>1)^((value&1)==1?0xedb88320u:0u);
        return value;
    }
    public static void Fill(byte[] bytes,bool wireless,bool better,int seq,SenseFrame f)
    {
        if(wireless?bytes.Length!=78:(bytes.Length!=48&&bytes.Length!=64))
            throw new ArgumentException("Invalid DualSense report length");
        if(f.Low<0||f.High<0||f.Low>255||f.High>255)throw new ArgumentOutOfRangeException();
        Array.Clear(bytes,0,bytes.Length);
        int ofs=wireless?3:1;
        if(wireless){bytes[0]=0x31;bytes[1]=(byte)((seq&15)<<4);bytes[2]=0x10;}
        else bytes[0]=2;
        if(f.SendMotors||f.Motors)
        {
            bytes[ofs]=(byte)(better?2:3);
            if(better)bytes[ofs+38]=4;
            bytes[ofs+2]=(byte)f.High;bytes[ofs+3]=(byte)f.Low;
        }
        if(f.R2.On||f.SendR2){bytes[ofs]|=4;f.R2.Pack(bytes,ofs+10);}
        if(f.L2.On||f.SendL2){bytes[ofs]|=8;f.L2.Pack(bytes,ofs+21);}
        if(wireless)
        {
            uint c=Step(0xffffffffu,0xa2);
            for(int j=0;j<74;j++) c=Step(c,bytes[j]);
            c=~c;
            for(int j=0;j<4;j++)bytes[74+j]=(byte)(c>>(8*j));
        }
    }
}
