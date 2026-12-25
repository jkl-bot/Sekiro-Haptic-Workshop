using System;
using System.IO;
using System.Diagnostics;

// Only the desktop host owns the USB stream during a game. A foreground
// workshop can borrow its renderer while game inputs are held at zero.
internal sealed partial class SenseGame
{
    readonly string rootDir,profilePath;
    readonly WorkshopLink link;
    readonly HandTest audition=new HandTest();
    public FeelProfile Current{get;private set;}
    public bool Previewing{get;private set;}
    long nextRead,nextReply;
    DateTime stamp;
    long length=-1;
    bool invalidNotice,previewLogged;
    string lastReview="";
    int priorOwner;
    void StopAudition(){
        if(!Previewing)return;
        Previewing=false;
        audition.Reset("");nextReply=0;
        try{if(output!=null)output.Stop();}catch{Close();}
    }
    static void CopyCounts(SnapPair.Axis before,SnapPair.Axis after){
        after.Count=before.Count;after.Shallow=before.Shallow;
    }
    public void PollProfile(long now,PadLink input,bool focused){
        if(focused)StopAudition();
        if(now<nextRead)return;
        nextRead=now+180;
        try{
            var info=new FileInfo(profilePath);
            if(!info.Exists||(info.LastWriteTimeUtc==stamp&&info.Length==length))return;
            if(focused&&active&&!combat.Idle(now)){nextRead=now+34;return;}
            var candidate=FeelProfile.Current(rootDir);
            if(candidate.Key!=Current.Key){
                var b=new FeelBank(null,candidate.Feel);
                var t=new SnapPair(b);
                if(Triggers.Enabled!=t.Enabled||Triggers.R.Threshold!=t.R.Threshold||Triggers.L.Threshold!=t.L.Threshold||
                   !Triggers.R.Wall.Same(t.R.Wall)||!Triggers.L.Wall.Same(t.L.Wall)){
                    CopyCounts(Triggers.L,t.L);CopyCounts(Triggers.R,t.R);t.World=alive;
                    Triggers=t;reportedReady=false;
                }
                if(input!=null)input.Configure(Triggers,candidate.Sticks);
                bank=b;combat.Configure(b);Current=candidate;nextReply=0;
                log("游戏已应用 "+candidate.Name+"  "+candidate.Key.Substring(0,10)+"　喝药 "+bank.Ms(Cue.Sip)+"ms　切换忍具 "+bank.Ms(Cue.Swap)+"ms　握把 "+candidate.Feel.Body+"%");
                log(candidate.Sticks.Describe());
            }
            stamp=info.LastWriteTimeUtc;length=info.Length;invalidNotice=false;
        }catch(Exception ex){
            if(!invalidNotice)log("未应用新配置，保持上一套。"+ex.Message);
            invalidNotice=true;nextRead=now+550;
        }
    }
    public void Preview(long now,bool focused){
        try{
            if(focused||active||pad==null||output==null||!link.Request(Program.Focus)){
                StopAudition();
                if(now>=nextReply){
                    nextReply=now+110;
                    link.Reply(Current.Key,new SessionView{Status=output==null?"等待手柄":output.Label},false);
                }
                return;
            }
            bool first=!Previewing||priorOwner!=link.Owner;
            Previewing=true;priorOwner=link.Owner;
            if(first||link.Command!=-1){
                output.Stop();audition.Reset("");if(link.Command==-3)audition.Stop();
                nextReply=0;
            }
            if(!previewLogged){log("工坊已接入本局的手柄输出，预览时游戏输入归零。");previewLogged=true;}
            audition.DrinkTiming=link.Delay;
            var b=link.TestBank;
            var frame=audition.Sample(b,pad.State,now,link.Listen&&pad.ReadCount!=0,link.Focus);
            if(audition.Cut){if(b.Levels.SnapGates)output.StopGrip();else output.Stop();}
            output.Flush(frame,now,false);
            var play=audition.Play;
            if(audition.Cut&&play.Playing&&(play.Current==Cue.Sip||play.Current==Cue.Swap)){
                string note="工坊 "+FeelBank.Names[(int)play.Current]+"　参数="+b.Levels.For(play.Current).Serialize()+"　握把="+b.Levels.Body+"%　"+output.Label;
                if(note!=lastReview){lastReview=note;log(note);}
            }
            if(now<nextReply)return;
            nextReply=now+13;
            link.Reply(Current.Key,new SessionView{Ready=pad.ReadCount!=0,Status=output.Label,
                Input=pad.State,Notice=play.Notice,Playing=play.Playing,Armed=play.Armed,
                Position=play.Position,Selected=play.Current,Serial=audition.Serial,Variant=play.Variant,
                Reads=pad.ReadCount,Writes=pad.Writes+output.Events},true);
        }catch(Exception e){
            StopAudition();if(!invalidNotice)log("工坊预览已复位。"+e.Message);
            invalidNotice=true;
        }
    }
}
