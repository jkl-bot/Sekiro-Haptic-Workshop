using System;
using System.Globalization;
using System.IO;
using System.Text;

// DualSense profile, local to this game. The live compensations are in
// hundredths of a percent and stay separate from the physical dead zones.
internal sealed class StickSettings
{
    public const string FileName="DualSenseSticks.ini";
    public int Left=1,Right=1,LeftFloor,RightFloor;
    public static readonly StickSettings Default=new StickSettings();
    static int Clamp(int v,int hi){return Math.Max(0,Math.Min(v,hi));}
    public static StickSettings Load(string path)
    {
        return File.Exists(path)?Parse(File.ReadAllText(path)):new StickSettings();
    }
    public StickSettings Copy(){return (StickSettings)MemberwiseClone();}
    public static StickSettings Parse(string text){
        var x=new StickSettings();
        foreach(string s in text.Replace("\r","").Split('\n')){
            string[] parts=s.Split('=');int n;
            if(parts.Length!=2||!Int32.TryParse(parts[1],out n))continue;
            switch(parts[0].Trim()){
                case "LeftInnerPercent":x.Left=Clamp(n,25);break;
                case "RightInnerPercent":x.Right=Clamp(n,25);break;
                case "LeftFloorBps":x.LeftFloor=Clamp(n,4500);break;
                case "RightFloorBps":x.RightFloor=Clamp(n,4500);break;
            }
        }
        return x;
    }
    public string Encode(){
        string[] lines={"[DualSenseSticks]","; Physical inner radius in percent. Shared by the game input and workshop meter.",
            "LeftInnerPercent="+Left,"RightInnerPercent="+Right,
            "; Optional compensation for the PC engine after the physical dead zone (100 basis points = 1%).",
            "LeftFloorBps="+LeftFloor,"RightFloorBps="+RightFloor};
        return String.Join("\r\n",lines)+"\r\n";
    }
    public void Save(string path){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,Encode(),new UTF8Encoding(false));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
    public string Describe(){
        return String.Format(CultureInfo.InvariantCulture,
            "左右杆内死区 {0}% / {1}%　游戏阈值补偿 {2:0.##}% / {3:0.##}%",Left,Right,LeftFloor/100.0,RightFloor/100.0);
    }
    static double Axis(int raw){
        // 127 and 128 are the two central readings on this 8-bit controller.
        // Do not turn their half-count difference into persistent rotation.
        return raw==127||raw==128?0:(Clamp(raw,255)-127.5)/127.5;
    }
    static int ToShort(double v){
        return (int)Math.Round(v*(v<0?32768:32767),MidpointRounding.AwayFromZero);
    }
    public static double Radius(int x,int y){
        double u=Axis(x),v=Axis(y);
        return Math.Min(1,Math.Sqrt(u*u+v*v));
    }
    public static int Map(int x,int y,int inner,int floor)
    {
        double u=Axis(x),v=-Axis(y),r=Math.Sqrt(u*u+v*v),d=inner*.01;
        if(r<=d)return 0;
        // Keep polar angle, full-scale range and both signed endpoints.
        // At one unit or greater the original square corners are untouched.
        if(r<1){
            double min=floor*.0001;
            double ratio=(min+(1-min)*(r-d)/(1-d))/r;
            u*=ratio;v*=ratio;
        }
        return (ToShort(u)&65535)|(ToShort(v)<<16);
    }
    public static double Magnitude(int packed){
        int x=(short)packed,y=(short)(packed>>16);
        return Math.Min(1,Math.Sqrt((double)x*x+(double)y*y)/32767);
    }
}
