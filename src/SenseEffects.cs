using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Globalization;

internal enum Cue { Star, Hook, Throw, Tool, Cut, StarHit, Parry, Heavy, ToolHit, Reel, Hurt, Light, Swing, Draw, Walk, Run, Sneak, Climb, Finish, Takeoff, Land, Withdraw, Sip, Swap }
internal sealed class FeelSettings
{
    public int Body=100,Force=6,Flight=3,Echo=1,Swing=1,TipDelay=48,TipPower=3;
    public int Sway=1,WandDelay=22,WandPower=2;
    public int FingerDelay{get{return Flight==3?WandDelay:TipDelay;}set{if(Flight==3)WandDelay=value;else TipDelay=value;}}
    public int FingerPower{get{return Flight==3?WandPower:TipPower;}set{if(Flight==3)WandPower=value;else TipPower=value;}}
    public int Shape(Cue c){return c==Cue.Star||c==Cue.Draw?Flight:c==Cue.Hurt?Echo:c==Cue.Reel?Swing:c==Cue.Swing?Sway:1;}
    public bool Enabled=true,SnapGates;
    public Tuning[] Curves=new Tuning[(int)Cue.Swap+1];
    public FeelSettings(){for(int i=0;i<Curves.Length;i++)Curves[i]=new Tuning();}
    public Tuning For(Cue k){return Curves[k==Cue.Draw?0:(int)k];}
    public FeelSettings Copy(){
        var r=(FeelSettings)MemberwiseClone();r.Curves=(Tuning[])Curves.Clone();
        for(int i=0;i<Curves.Length;i++)r.Curves[i]=Curves[i].Copy();
        return r;
    }
    public static int Bound(int x,int min,int max){return Math.Max(min,Math.Min(x,max));}
    public static FeelSettings Read(string path)
    {
        return File.Exists(path)?Parse(File.ReadAllText(path)):new FeelSettings();
    }
    public static FeelSettings Parse(string text)
    {
        var result=new FeelSettings();
        foreach(string line in text.Replace("\r","").Split('\n'))
        {
            var item=line.Split('=');
            int val;
            if(item.Length!=2)continue;
            if(item[0].Trim().StartsWith("Tune",StringComparison.OrdinalIgnoreCase)){
                for(int j=0;j<result.Curves.Length;j++)if(item[0].Trim().Equals(Tuning.Name((Cue)j),StringComparison.OrdinalIgnoreCase)){
                    result.Curves[j]=Tuning.Parse(item[1]);break;
                }
                continue;
            }
            if(!Int32.TryParse(item[1],out val))continue;
            switch(item[0].Trim().ToLowerInvariant()){
                case "body":result.Body=Bound(val,0,100);break;
                case "force":result.Force=Bound(val,0,8);break;
                case "tipdelay":result.TipDelay=Bound(val,12,120);break;
                case "tippower":result.TipPower=Bound(val,0,6);break;
                case "flight":result.Flight=Bound(val,0,3);break;
                case "sway":result.Sway=Bound(val,0,2);break;
                case "wanddelay":result.WandDelay=Bound(val,12,120);break;
                case "wandpower":result.WandPower=Bound(val,0,6);break;
                case "echo":result.Echo=Bound(val,0,2);break;
                case "swing":result.Swing=Bound(val,0,2);break;
                case "snapgates":result.SnapGates=val!=0;break;
                case "enabled":result.Enabled=val!=0;break;
            }
        }
        return result;
    }
    public string Encode()
    {
        string ini="[DualSense]\r\n; 0 = use original Xbox mode at next launch. 1 = auto-detect DualSense.\r\nEnabled="+(Enabled?1:0)+"\r\nSnapGates="+(SnapGates?1:0)+
            "\r\n; Grip multiplier 0-100 and adaptive trigger force 0-8.\r\nBody="+Body+"\r\nForce="+Force+"\r\n; Flight 0/1/2/3 = palm/right/left/wand. Swing = reel, Sway = airborne swing.\r\nFlight="+Flight+"\r\nEcho="+Echo+"\r\nSwing="+Swing+"\r\nTipDelay="+TipDelay+"\r\nTipPower="+TipPower+"\r\nSway="+Sway+"\r\nWandDelay="+WandDelay+"\r\nWandPower="+WandPower+"\r\n";
        ini+="\r\n[Actions]\r\n; left%, right%, duration ms (0=preset), delay ms (+right), fade%, speed%, trigger (-1=auto), break zone (0=auto)\r\n";
        for(int j=0;j<Curves.Length;j++)if(!Curves[j].Original)
            ini+=Tuning.Name((Cue)j)+"="+Curves[j].Serialize()+"\r\n";
        return ini;
    }
    public void Save(string path)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,Encode(),new UTF8Encoding(false));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
}

// USB forces and the HID fallback both use these time boundaries. Stronger
// contacts have a wider first push, never an extra delayed bump.
internal sealed class FeelBank
{
    public readonly FeelSettings Levels;
    public static readonly Cue[] ContactMap={Cue.Cut,Cue.ToolHit,Cue.Parry,Cue.Heavy,Cue.StarHit};
    public static readonly string[] Names={"手里剑出手","钩爪发射","投掷道具","义手发动","普攻命中","手里剑命中","完美招架","完美招架","道具命中","钩绳收紧","受击","非完美招架","空中摆荡","蓄力","正常走路","起跑与奔跑","蹲行","攀爬横移","忍杀刺入","轻蹬起跳","落地承重","忍杀拔刀","喝药葫芦","切换忍具"};
    public static readonly int[] LeadMs={390,430,420,440,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0};
    // Sustained apparent motion rather than a simultaneous impact. The outer
    // grip enters about 85 ms later. No second collision is synthesized.
    static readonly int[][] star={
        new[]{0,111,67, 11,148,86, 24,140,94, 37,102,100, 51,62,86, 68,26,68,
              84,0,48, 105,0,24, 128,0,0},
        new[]{0,148,0, 16,243,0, 40,255,0, 70,228,0, 84,211,0, 96,182,81, 113,128,168,
              128,68,199, 152,0,182, 178,0,144, 211,0,91, 237,0,43, 260,0,0},
        new[]{0,0,148, 16,0,243, 40,0,255, 70,0,228, 84,0,211, 96,81,182, 113,168,128,
              128,199,68, 152,182,0, 178,144,0, 211,91,0, 237,43,0, 260,0,0},
        new[]{0,0,55, 9,0,103, 19,0,157, 29,0,143, 46,0,102, 73,0,64, 99,0,38, 129,0,15, 144,0,0}};
    static readonly int[][] draw={
        new[]{0,0,0, 30,26,20, 58,54,38, 79,82,57, 90,0,0},
        new[]{0,0,0, 32,49,0, 63,109,0, 79,135,0, 90,0,0},
        new[]{0,0,0, 32,0,49, 63,0,109, 79,0,135, 90,0,0},
        new[]{0,0,0, 40,0,24, 65,0,53, 80,0,64, 90,0,0}};
    static readonly int[] hook={0,242,172, 6,235,149, 13,203,86, 18,0,0};
    // The travel phase starts only on a separate movement event. Low,
    // broad changes across the grips avoid a second latch transient.
    static readonly int[][] airborne={
        new[]{0,20,9, 48,91,26, 122,42,94, 220,17,65, 314,45,19, 385,0,0},
        new[]{0,19,10, 62,106,24, 121,115,46, 230,42,126, 315,13,138, 404,30,91,
              528,93,23, 589,69,15, 681,15,37, 724,7,21, 744,0,0},
        new[]{0,27,13, 86,137,26, 157,153,39, 263,51,145, 334,12,178, 451,31,104,
              566,112,24, 658,75,17, 728,18,61, 780,0,0}};
    static readonly int[][] reel={
        new[]{0,147,61, 23,241,81, 70,144,150, 113,62,169, 166,115,68, 230,0,0},
        new[]{0,159,45, 24,246,97, 71,197,121, 122,83,187, 161,37,202, 213,64,129,
              266,147,62, 301,171,35, 361,92,61, 409,39,108, 458,29,64, 506,0,0},
        new[]{0,175,52, 28,253,91, 73,216,118, 146,100,194, 205,38,229, 272,69,164,
              352,191,67, 408,192,32, 479,114,85, 548,39,151, 603,47,92, 679,83,52, 762,0,0}};
    static readonly int[] thrown={0,199,40, 8,177,95, 18,47,219, 27,0,208, 32,0,0};
    static readonly int[] tool={0,242,138, 13,245,207, 24,214,160, 34,142,37, 40,0,0};
    static readonly int[] blade={0,177,147, 8,184,171, 16,147,138, 20,0,0};
    static readonly int[] gadget={0,206,189, 11,218,191, 19,179,132, 24,0,0};
    static readonly int[] light={0,151,246, 9,142,253, 13,126,211, 16,0,0};
    static readonly int[] parry={0,227,254, 12,238,255, 18,208,233, 22,0,0};
    static readonly int[] heavy={0,255,254, 15,255,255, 26,238,237, 30,0,0};
    static readonly int[][] hurt={
        new[]{0,254,189, 13,255,217, 24,235,137, 32,212,90, 36,0,0},
        new[]{0,255,213, 13,251,188, 23,218,132, 33,86,60, 38,33,17, 48,88,42, 63,52,23, 80,0,0},
        new[]{0,255,214, 15,255,199, 29,209,114, 38,62,32, 53,116,66, 78,63,32, 115,0,0}};

    public static bool IsAction(Cue k){return (int)k<4;}
    public static bool Left(Cue k){return k==Cue.Hook||k==Cue.Reel||k==Cue.Swing;}
    public FeelBank(string unused,FeelSettings settings){Levels=settings.Copy();}
    public int Length(Cue k)
    {
        return LeadMs[(int)k]+Ms(k);
    }
    public int Ms(Cue k){return Levels.For(k).Total(k,Levels.Shape(k));}
    public static int Span(Cue k,int shape=1){int[] p=Curve(k,shape);return p[p.Length-3];}
    public static SenseFrame Envelope(Cue k,int shape,int ms){
        var f=At(Curve(k,shape),ms);
        if(k==Cue.Land){
            int size=MotionProfile.LandPercent(shape);
            f.Low=(f.Low*size+50)/100;f.High=(f.High*size+50)/100;
        }
        if(shape<0){int x=f.Low;f.Low=f.High;f.High=x;}
        return f;
    }
    static int[] Curve(Cue k,int shape)
    {
        if(MotionProfile.New(k))return MotionProfile.Curve(k,shape);
        switch(k){
            case Cue.Star:return star[shape];case Cue.Draw:return draw[shape];case Cue.Hook:return hook;case Cue.Swing:return airborne[shape];case Cue.Throw:return thrown;
            case Cue.Tool:return tool;case Cue.Reel:return reel[shape];case Cue.Cut:case Cue.StarHit:return blade;
            case Cue.Parry:return parry;case Cue.Heavy:return heavy;case Cue.Light:return light;
            case Cue.Hurt:return hurt[shape];case Cue.ToolHit:return gadget;
            default:throw new ArgumentOutOfRangeException();
        }
    }
    static SenseFrame At(int[] values,int ms)
    {
        if(ms<0)return new SenseFrame();
        for(int i=3;i<values.Length;i+=3)
        {
            if(ms>=values[i])continue;
            int den=values[i]-values[i-3],n=ms-values[i-3];
            return new SenseFrame{
                Low=(values[i-2]*(den-n)+values[i+1]*n)/den,
                High=(values[i-1]*(den-n)+values[i+2]*n)/den};
        }
        return new SenseFrame();
    }
    public int Baseline(Cue k){return k==Cue.Star?(Levels.Flight==3?-2:-1):k==Cue.Swing?-3:k==Cue.Throw?-2:k==Cue.Tool||k==Cue.Reel?1:0;}
    public int Power(Cue k)
    {
        int setting=Levels.For(k).Power;
        if(Levels.Force==0)return 0;
        return setting>=0?setting:FeelSettings.Bound(Levels.Force+Baseline(k),1,8);
    }
    int Force(Cue k,int offset){
        int val=Levels.For(k).Power;
        if(Levels.Force<=0||val==0)return 0;
        return FeelSettings.Bound((val<0?Levels.Force:val-Baseline(k))+offset,1,8);
    }
    public static int StandardPoint(Cue k){return k==Cue.Star?5:k==Cue.Tool?7:6;}
    public int Point(Cue k){int i=Levels.For(k).Point;return i==0?StandardPoint(k):Math.Max(Levels.SnapGates?3:4,i);}
    static readonly int[] legacyPoint={0,0,0,0,101,126,158,184,208};
    public int Threshold(Cue k){
        // The shortest wall uses exactly a third of the ADC range.
        int n=Point(k);
        return Levels.SnapGates?(n==3?85:(n*255+9)/10+4):legacyPoint[n];
    }
    public Gate Prime(Cue k)
    {
        if(Levels.SnapGates){
            if(k!=Cue.Star&&k!=Cue.Hook)return Gate.Off;
            return Gate.Break(Point(k)-1,Point(k),Power(k));
        }
        switch(k)
        {
            case Cue.Star:return Gate.Break(2,Point(k),Power(k));
            case Cue.Throw:return Gate.Break(2,Point(k),Force(k,-2));
            case Cue.Tool:return Gate.Break(3,Point(k),Force(k,1));
            case Cue.Hook:return Gate.Resistance(Point(k)-4,Force(k,0),4,0);
            default:return Gate.Off;
        }
    }
    public SenseFrame Release(Cue k,int t){return Release(k,t,0);}
    public SenseFrame Release(Cue k,int t,int variant)
    {
        if(t<0||t>=Ms(k))return new SenseFrame();
        int shape=variant!=0&&MotionProfile.New(k)?variant:Levels.Shape(k);
        var tuning=Levels.For(k);
        var v=tuning.Flat?Envelope(k,shape,t):new SenseFrame{Low=tuning.Strength(k,shape,t,false),High=tuning.Strength(k,shape,t,true)};
        if(!Levels.SnapGates)switch(k)
        {
            case Cue.Star:
                // Let the detent fall completely away, then hand the motion
                // from the rear actuators to the front contact on R2 only.
                int d=t-Levels.FingerDelay;
                bool wand=shape==3;
                if((shape==0||wand)&&d>=0&&d<(wand?44:63)&&Levels.FingerPower>0&&Power(k)>0){
                    int p=Math.Min(Power(k),Levels.FingerPower);
                    int part=wand?23:34;
                    v.R2=Gate.Resistance(1,d<part?p:Math.Max(1,p-1),0,wand?(d<part?49:67):(d<part?33:47));
                }
                break;
            case Cue.Draw:v.R2=Prime(Cue.Star);break;
            case Cue.Throw:if(t<12)v.R2=Gate.Resistance(2,Force(k,-3),0,0);break;
            case Cue.Tool:if(t<21)v.R2=Gate.Resistance(3,Force(k,-1),1,0);break;
            case Cue.Hook:break; // sharp mechanical release, no secondary buzz
            case Cue.Swing:
                int arc=t*100/Ms(k);
                if(arc>=8&&arc<87){
                    int load=arc<25?-4:arc<52?-3:arc<68?-4:-5;
                    v.L2=Gate.Resistance(2,Force(k,load),2,0);
                }
                break;
            case Cue.Reel:
                int stage=t*100/Ms(k);
                if(stage<94){
                    int bias=stage<13?1:stage<20?0:stage<27?-2:stage<38?-4:stage<46?-3:
                        stage<53?-1:stage<63?0:stage<71?-1:stage<79?-3:-4;
                    v.L2=Gate.Resistance(1,Force(k,bias),3,0);
                }
                break;
        }
        int gain=(k==Cue.Star||k==Cue.Draw)&&(shape==1||shape==2)?(Levels.Body*63+50)/100:Levels.Body;
        v.Low=(v.Low*gain+50)/100;
        v.High=(v.High*gain+50)/100;
        if(Levels.Body>0&&(tuning.Left>0||tuning.Right>0)){
            v.Burst=(int)k+1;v.Age=t;v.Gain=gain;v.Shape=shape;v.Tune=tuning;
        }
        return v;
    }
    public SenseFrame Preview(Cue k,int t)
    {
        if(t<0)return new SenseFrame();
        int lead=LeadMs[(int)k];
        if(t>=lead)
        {
            return Release(k,t-lead);
        }
        if(k==Cue.Star&&t>=lead-80)return Release(Cue.Draw,t-(lead-80));
        return Left(k)?new SenseFrame{L2=Prime(k)}:new SenseFrame{R2=Prime(k)};
    }
}

// The two grips are independent. A negative shape mirrors the contact side.
// All variants of the same cue keep its length and share the user's sliders.
internal static class MotionProfile
{
    public static bool New(Cue k){return k>=Cue.Walk;}
    public static bool Travel(Cue k){return k>=Cue.Walk&&k<=Cue.Climb;}
    // ms, leading grip, trailing grip. Each envelope has a finite stop.
    static readonly int[] walk={0,20,2, 5,74,10, 13,62,22, 21,40,21, 32,25,10, 41,10,4, 46,0,0};
    static readonly int[] run={0,46,10, 4,116,25, 11,101,53, 16,92,46, 24,48,22, 31,26,11, 38,0,0};
    static readonly int[] start={0,62,10, 4,143,36, 11,155,67, 20,107,70, 28,74,41, 35,25,8, 38,0,0};
    static readonly int[] sprint={0,60,11, 5,133,29, 11,119,57, 17,86,40, 26,39,16, 33,0,0, 38,0,0};
    static readonly int[] sneak={0,2,0, 9,21,2, 18,39,8, 25,44,11, 36,28,9, 47,14,5, 58,0,0};
    static readonly int[] grasp={0,10,3, 5,47,5, 14,31,9, 20,56,15, 28,109,25, 35,88,38, 49,48,27, 57,28,11, 66,0,0};
    static readonly int[] catchBoth={0,54,49, 6,130,117, 16,111,126, 26,81,99, 40,56,48, 53,29,22, 66,0,0};
    static readonly int[] pull={0,19,14, 11,52,26, 20,89,45, 32,111,87, 41,95,118, 53,46,68, 66,0,0};
    static readonly int[] cover={0,6,3, 7,36,6, 14,26,10, 20,47,15, 33,51,18, 41,34,17, 56,15,5, 66,0,0};
    // Blade in the right palm, then a low, deeper arrest across both sides.
    static readonly int[] fatal={0,65,181, 6,142,255, 14,164,243, 21,114,133, 27,141,119,
        36,248,194, 46,247,222, 54,211,210, 69,133,152, 84,94,89, 100,33,38, 116,0,0};
    static readonly int[] follow={0,34,93, 6,93,168, 15,122,147, 27,111,82,
        37,61,40, 52,22,9, 63,0,0, 116,0,0};
    // A small launch rolls off the leading foot. On landing, the other hand
    // joins after the initial contact. A taller drop has more low-end weight.
    static readonly int[] jump={0,4,2, 5,26,12, 12,58,32, 18,70,55, 24,32,41, 30,12,19, 34,0,0};
    static readonly int[] land={0,118,62, 5,214,158, 12,227,216, 19,203,201, 31,146,155,
        43,82,92, 58,38,43, 68,13,15, 76,0,0};
    // The grip braces and then loses load suddenly. The leading actuator
    // reverses polarity relative to the thrust and the wrist releases last.
    static readonly int[] drawOut={0,32,11, 9,83,42, 16,119,98, 23,111,181, 29,83,237,
        35,44,202, 43,17,127, 54,2,62, 61,0,22, 66,0,0};
    // One radius expands to the other grip, then shorter ripples travel
    // back in diminishing arcs. No vibration is sent to either trigger.
    static readonly int[] ripple={0,0,0, 18,16,30, 45,30,65, 74,53,76, 111,86,46,
        142,97,21, 171,73,14, 210,31,37, 245,14,65, 263,11,70, 284,16,54,
        320,37,23, 352,54,9, 380,43,8, 422,16,23, 448,8,37, 469,7,32,
        504,19,13, 527,25,6, 555,16,4, 590,4,12, 618,2,6, 644,0,0};
    // A lightly sprung left pawl followed by a smaller locking click.
    // Two bounded actuator impulses with a silent middle and a clean stop.
    static readonly int[] latch={0,75,19, 3,107,38, 8,84,28, 10,51,15, 12,0,0,
        33,0,0, 36,58,29, 39,85,48, 44,48,25, 48,0,0};
    public const int DrawGap=467;
    public static int LandPercent(int shape){return shape<=1?Landing(1.65,1.65):Math.Max(24,Math.Min(100,shape));}
    public static int Landing(double rise,double drop){
        // Relative physical units. Response follows the square root of
        // actual descent, with a small contribution from the launch.
        double h=Math.Min(12.0,Math.Max(0,drop));
        double climb=Math.Max(0,Math.Min(2.8,rise));
        return Math.Min(100,Math.Max(26,(int)Math.Round(26+22*Math.Sqrt(h)+2.6*climb)));
    }
    public static int SimulatedLanding(long held){
        if(held<=185)return Landing(.42,.42);
        if(held>=1150)return Landing(1.7,10.5);
        double x=(held-185)/965.0;
        double h=.42+10.08*x*x;
        return Landing(Math.Min(1.7,h),h);
    }
    public static int[] Curve(Cue k,int shape)
    {
        int n=Math.Abs(shape);
        switch(k){
            case Cue.Walk:return walk;
            case Cue.Run:return n==2?start:n==3?sprint:run;
            case Cue.Sneak:return sneak;
            case Cue.Climb:return n==2?catchBoth:n==3?pull:n==4?cover:grasp;
            case Cue.Finish:return n==2?follow:fatal;
            case Cue.Takeoff:return jump;
            case Cue.Land:return land;
            case Cue.Withdraw:return drawOut;
            case Cue.Sip:return ripple;
            case Cue.Swap:return latch;
            default:throw new ArgumentOutOfRangeException();
        }
    }
    public static void Texture(Cue k,int shape,bool right,out int first,out int last,out int sign)
    {
        bool lead=right==(shape<0);
        int type=Math.Abs(shape);
        sign=1;
        switch(k){
            case Cue.Walk:first=lead?11:14;last=lead?16:13;break;
            case Cue.Run:first=type==2?13:type==3?8:10;last=lead?8:12;break;
            case Cue.Sneak:first=16;last=lead?17:19;break;
            case Cue.Climb:first=type==2?11:type==3?15:6;last=type==4?9:14;break;
            case Cue.Takeoff:first=right?11:13;last=right?7:8;break;
            case Cue.Land:first=right?9:12;last=right?16:19;sign=-1;break;
            case Cue.Sip:first=right?14:17;last=right?11:13;break;
            case Cue.Swap:first=last=right?6:8;sign=right?-1:1;break;
            case Cue.Withdraw:first=right?12:15;last=right?5:9;sign=right?1:-1;break;
            case Cue.Finish:first=right?6:11;last=right?14:16;sign=right?-1:1;break;
            default:throw new ArgumentOutOfRangeException();
        }
    }
    // Movement flags have their own field and do not overlap hit detection.
    public static Cue Decode(int edges,out int shape)
    {
        if((edges&(1<<14))!=0){shape=1;return Cue.Finish;}
        if((edges&(1<<15))!=0){shape=2;return Cue.Finish;}
        if((edges&(1<<11))!=0){shape=3;return Cue.Climb;}
        if((edges&(1<<10))!=0||(edges&768)==768){shape=2;return Cue.Climb;}
        if((edges&768)!=0){shape=(edges&256)!=0?1:-1;return Cue.Climb;}
        if((edges&12288)!=0){shape=(edges&4096)!=0?4:-4;return Cue.Climb;}
        if((edges&192)!=0){shape=(edges&64)!=0?1:-1;return Cue.Sneak;}
        if((edges&12)!=0){shape=(edges&4)!=0?2:-2;return Cue.Run;}
        if((edges&196608)!=0){shape=(edges&65536)!=0?3:-3;return Cue.Run;}
        if((edges&48)!=0){shape=(edges&16)!=0?1:-1;return Cue.Run;}
        shape=(edges&1)!=0?1:-1;return Cue.Walk;
    }
    public static string Label(Cue k,int shape)
    {
        switch(k){
            case Cue.Walk:return "走路"+(shape<0?"右脚":"左脚");
            case Cue.Run:return (Math.Abs(shape)==2?"起跑":Math.Abs(shape)==3?"冲刺":"跑步")+(shape<0?"右脚":"左脚");
            case Cue.Sneak:return "蹲行"+(shape<0?"右脚":"左脚");
            case Cue.Climb:return Math.Abs(shape)==4?(shape<0?"贴墙向右":"贴墙向左"):
                shape==3?"攀上边缘":shape==2?"双手抓稳":shape<0?"换抓右手":"换抓左手";
            case Cue.Land:return "落地承重 "+LandPercent(shape)+"%";
            case Cue.Finish:return shape==2?"忍杀衔接":"忍杀刺入";
            default:return k==Cue.Draw?"手里剑蓄力":FeelBank.Names[(int)k];
        }
    }
}

// One writer owns the two switches. The HID output thread consumes only the
// published mask. The game's digital edge and removal of the wall therefore
// come from the same physical sample even when the two readers run out of phase.
internal sealed class SnapPair
{
    internal sealed class Axis
    {
        public readonly int Threshold,ResetAt;
        public readonly Gate Wall;
        bool ready,down;
        int since;
        public bool Edge,Released;
        public volatile int Count,LastRaw,LastMode,Shallow,LastShallow;
        int peak;
        public bool Loaded{get{return ready&&!down;}}
        public Axis(FeelBank b,Cue k){
            Threshold=b.Threshold(k);
            ResetAt=Threshold-46;
            Wall=b.Prime(k);
        }
        public int Step(int raw,int mode,int now,bool valid)
        {
            Edge=Released=false;
            if(!valid){ready=down=false;peak=0;return 0;}
            if(!ready){if(raw<=ResetAt)ready=true;return 0;}
            if(down){
                // Keep a very short tap visible across one 60 Hz game frame.
                // A lost device or window focus always cancels immediately.
                if(raw<=ResetAt&&unchecked(now-since)>=21){
                    down=false;Released=true;peak=0;
                }
            }else if(raw>=Threshold){
                down=true;Edge=true;since=now;peak=0;
                LastRaw=raw;LastMode=mode;Count++;
            }else{
                if(raw>peak)peak=raw;
                if(raw<8&&peak>=26){LastShallow=peak;Shallow++;peak=0;}
            }
            return down?255:0;
        }
    }
    public readonly Axis R,L;
    public readonly bool Enabled;
    public volatile bool World=false;
    bool priorWorld;
    volatile int walls;
    public SnapPair(FeelBank b){
        Enabled=b.Levels.SnapGates;
        R=new Axis(b,Cue.Star);L=new Axis(b,Cue.Hook);
    }
    public PadState Filter(PadState p,bool valid,int now)
    {
        if(!Enabled)return p;
        bool current=World;
        if(current!=priorWorld){
            priorWorld=current;R.Step(0,0,now,false);L.Step(0,0,now,false);
        }
        p.R2=R.Step(p.R2,p.R2Mode,now,valid);
        p.L2=L.Step(p.L2,p.L2Mode,now,valid);
        walls=(R.Loaded?1:0)|(L.Loaded?2:0);
        return p;
    }
    public SenseFrame Apply(SenseFrame f,bool active)
    {
        if(!Enabled)return f;
        int live=active?walls:0;
        f.R2=(live&1)!=0?R.Wall:Gate.Off;
        f.L2=(live&2)!=0?L.Wall:Gate.Off;
        return f;
    }
}

// Track the fields we actually drove, so we never silence unrelated game
// feedback merely because the USB device is connected or the preview exists.
internal sealed class SenseOutput
{
    readonly Action<SenseFrame> send;
    readonly int interval;
    SenseFrame old;
    long last=-10000;
    public long Count;
    public bool Active {get{return old.Hot;}}
    public SenseOutput(Action<SenseFrame> writer,bool bluetooth){send=writer;interval=bluetooth?10:5;}
    public void Flush(SenseFrame f,long now)
    {
        bool change=!old.Same(f);
        if(!change&&(!f.Hot||now-last<(f.Motors?interval:70)))return;
        bool urgent=(!old.L2.Same(f.L2)||!old.R2.Same(f.R2)||old.Motors!=f.Motors);
        if(!urgent&&now-last<interval)return;
        f.SendL2=old.L2.On||f.L2.On;f.SendR2=old.R2.On||f.R2.On;
        f.SendMotors=old.Motors||f.Motors;
        if(!f.Hot&&!old.Hot)return;
        try{send(f);Count++;}catch{
            // A timeout can still have delivered a command. Keep stop ownership.
            if(f.L2.On)old.L2=f.L2;if(f.R2.On)old.R2=f.R2;
            if(f.Motors){old.Low=f.Low;old.High=f.High;}
            throw;
        }
        old=f;last=now;
    }
    public void Stop()
    {
        if(!old.Hot)return;
        var zero=new SenseFrame{SendMotors=old.Motors,SendR2=old.R2.On,SendL2=old.L2.On};
        Exception lastError=null;
        for(int j=0;j<3;j++)
        {
            try {send(zero);Count++;old=new SenseFrame();last=-10000;return;}
            catch(Exception ex){lastError=ex;}
        }
        throw new IOException("无法确认手柄复位",lastError);
    }
}

internal sealed class Trial
{
    public Cue Current;
    public int Variant;
    public bool Playing,Armed;
    public int Position;
    public string Notice="";
    bool waitForUp;
    long start,unlockAt,drawAt;
    public void Start(Cue k,bool arm,long now,PadState pad)
    {
        Current=k;Variant=0;start=now;drawAt=-1;Position=0;Armed=arm&&FeelBank.IsAction(k);
        waitForUp=Armed && (FeelBank.Left(k)?pad.L2:pad.R2)>40;
        Playing=true;unlockAt=now+9000;
        Notice=Armed?(waitForUp?"先完全松开扳机":"缓慢扣动 "+(FeelBank.Left(k)?"L2":"R2")):"正在播放";
    }
    public void Cancel(string message){Playing=false;Armed=false;Position=0;Notice=message;}
    public SenseFrame Sample(FeelBank bank,long now,PadState pad)
    {
        if(!Playing)return new SenseFrame();
        if(Armed)
        {
            if(now>=unlockAt){Cancel("等待超时，已解除扳机");return new SenseFrame();}
            bool left=FeelBank.Left(Current);
            int pull=left?pad.L2:pad.R2;
            if(waitForUp)
            {
                if(pull>30)return new SenseFrame();
                waitForUp=false;
                Notice=left?"缓慢扣动 L2":"缓慢扣动 R2";
            }
            int point=bank.Threshold(Current);
            if(pull<point)
            {
                Position=pull*FeelBank.LeadMs[(int)Current]/point;
                if(Current==Cue.Star&&!bank.Levels.SnapGates){
                    if(pull<22)drawAt=-1;
                    if(pull>=59&&drawAt<0)drawAt=now;
                    if(drawAt>=0&&now-drawAt<90)return bank.Release(Cue.Draw,(int)(now-drawAt));
                }
                return left ? new SenseFrame{L2=bank.Prime(Current)}:new SenseFrame{R2=bank.Prime(Current)};
            }
            start=now-FeelBank.LeadMs[(int)Current];Armed=false;Notice="已越过释放点";
        }
        Position=(int)(now-start);
        if(Position>=bank.Length(Current))
        {
            Playing=false;Position=bank.Length(Current);Notice=Position==0?"此档已关闭":"播放完成";
            return new SenseFrame();
        }
        return Variant==0?bank.Preview(Current,Position):bank.Release(Current,Position,Variant);
    }
}
