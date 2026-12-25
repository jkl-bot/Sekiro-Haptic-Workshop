using System;

// A marker confirms that a foot actually landed. Height can only change
// its intensity, never cause a contact by itself. Only relative spans live
// past the sample. Missing data, a warp or a scene cut discard the old peak.
internal sealed class LandingTracker
{
    internal const int Jump=1,Drop=2,Foot=4,Top=8,Hard=16,Wire=32,Out=64;
    internal const int Ground=Foot|Top|Hard|Wire;
    bool have,active,known,fromJump,mantle;
    long previous,started,lastLand,lastJump;
    double lastY,origin,peak;
    int frames;
    public double Rise,Descent;
    public bool Measured;
    public int Level;
    public string Kind="";
    public void Reset(){
        previous=started=lastJump=lastLand=-10000;
        have=active=known=mantle=fromJump=Measured=false;
        Level=frames=0;Rise=Descent=0;Kind="";
    }
    void Begin(double y,long t,bool valid,bool launch,bool ledge){
        active=true;fromJump=launch;mantle=ledge;started=t;known=valid;
        origin=valid&&have?lastY:y;
        peak=Math.Max(y,origin);frames=valid?1:0;
    }
    public int Watch(long now,Frame f,int edges,int moves,bool rope){
        bool valid=f.HeightValid&&f.Y>-100000&&f.Y<100000;
        double y=valid?f.Y:0;
        long gap=now-previous;
        if(gap<0||gap>175||now-started>7600||
           (valid&&have&&Math.Abs(y-lastY)>Math.Max(3.0,gap*.095+1.0))){
            active=have=known=false;
        }
        if((moves&(768|1024))!=0)active=false; // caught wall or ledge
        bool jump=(edges&Jump)!=0&&now-lastJump>=135;
        if(jump){
            lastJump=now;Begin(y,now,valid,true,false);
        }else if((moves&2048)!=0){
            Begin(y,now,valid,false,true);
        }else if(rope||((edges&Drop)!=0&&!active)){
            Begin(y,now,valid,false,false);
        }else if(active&&valid){
            if(!known){origin=peak=y;known=true;}
            peak=Math.Max(peak,y);frames++;
        }
        previous=now;have=valid;lastY=y;
        if((edges&Ground)==0)return jump?Jump:0;
        bool top=(edges&Top)!=0,wire=(edges&Wire)!=0,hard=(edges&Hard)!=0;
        bool measure=active&&known&&valid&&frames>=3&&now-started>=35;
        active=false;
        if(now-lastLand<180)return 0; // e.g. land -> locomotion blend
        lastLand=now;
        Rise=measure&&!mantle&&fromJump?Math.Max(0,peak-origin):0;
        Descent=measure?Math.Max(0,peak-y):0;
        // A stationary Y for a full jump is not a valid height observation.
        Measured=measure&&(top||wire||Descent>.025||Rise>.08);
        Kind=top?"攀上":wire?"钩爪":hard?"重落":fromJump&&measure?"跳跃":"下落";
        Level=Measured?MotionProfile.Landing(Rise,Descent):top?35:wire?46:hard?84:MotionProfile.LandPercent(1);
        if(top)Level=Math.Min(55,Math.Max(33,Level));
        if(wire)Level=Math.Max(38,Level);
        if(hard)Level=Math.Max(78,Level);
        return Ground;
    }
    public string Description(){
        return Kind+(Measured?String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "　上升={0:F2}　落差={1:F2}",Rise,Descent):"　动作保底");
    }
}
