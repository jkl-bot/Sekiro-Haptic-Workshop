using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Threading;

internal static class ProfileCheck
{
    static void Need(bool cond,string msg){if(!cond)throw new InvalidDataException(msg);}
    static void Click(Studio s,string name){s.Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void Equal(FeelBank a,FeelBank b,Cue c){
        var va=a.Release(c,0);var vb=b.Release(c,0);
        Need(Grip.Render(c,va.Gain,va.Shape,va.Tune).SequenceEqual(Grip.Render(c,vb.Gain,vb.Shape,vb.Tune)),"mismatch "+c);
    }
    static void Ui(string root){
        var app=new Application();
        var s=new Studio(root,true,true);
        var shelf=new ProfileShelf(root,true);
        var original=s.Snapshot();Need(shelf.Items().Count()==3,"seed profiles");
        s.Select(Cue.Sip);
        s.fields[0].Text="131";s.Commit(0);s.bars[2].Value=519;s.bars[3].Value=-24;
        s.Get<Slider>("DeadL").Value=4;s.Get<Slider>("DeadR").Value=2;
        var draft=s.Snapshot();
        Click(s,"CopyProfile");s.Get<TextBox>("NewName").Text="水波 · 实测";Click(s,"DoName");
        Need(s.Snapshot().Slot==4&&s.Snapshot().Name=="水波 · 实测"&&shelf.HasDraft(1),"copy & draft");
        Need(FeelProfile.Current(root).Key==original.Key,"draft leaked");
        s.bars[1].Value=72;Click(s,"CommitProfile");
        var snapshot=FeelProfile.Current(root);
        Need(snapshot.Slot==4&&snapshot.Feel.For(Cue.Sip).Right==72&&snapshot.Feel.For(Cue.Sip).Left==131&&snapshot.Sticks.Left==4&&snapshot.Sticks.Right==2,"apply edited values");
        Need(!shelf.HasDraft(4)&&shelf.HasDraft(1)&&shelf.Load(1,true).Key==draft.Key,"independent draft");
        s.bars[0].Value=155;Click(s,"RevertProfile");Need(s.Snapshot().Key==snapshot.Key,"revert to last apply");
        Click(s,"RenameProfile");s.Get<TextBox>("NewName").Text="喝一口";Click(s,"DoName");
        Need(s.Snapshot().Name=="喝一口"&&FeelProfile.Current(root).Name=="喝一口","rename");
        s.SwitchProfile(shelf.Load(1,true),true);Need(s.Snapshot().Key==draft.Key,"draft recovery");
        Click(s,"RevertProfile");Need(s.Snapshot().Key==original.Key,"revert original");
        s.SwitchProfile(shelf.Load(2,true),true);Need(s.Snapshot().Feel.Body==70,"gentle");
        Click(s,"CommitProfile");
        var check=new Studio(root,true,true);
        Need(check.Snapshot().Key==s.Snapshot().Key,"restart active");
        s.SwitchProfile(original,true);Click(s,"CommitProfile");
        Need(FeelProfile.Current(root).Key==original.Key,"restore snapshot");
        Need(shelf.Items().Count()==4,"slot count");
        bool failed=false;try{FeelProfile.Parse(original.Document().Replace("Body=100","Body=0"));}catch(InvalidDataException){failed=true;}
        Need(failed,"tampered document");
        var exposed=original.Rename(1,"分享配置");
        var other=new ProfileShelf(Path.Combine(root,"receiver"),true);var imported=other.Add(exposed,exposed.Name);
        Need(other.Active.Slot!=imported.Slot,"import should not apply");
        other.Apply(imported);
        foreach(Cue c in Enum.GetValues(typeof(Cue)))Equal(new FeelBank(null,original.Feel),new FeelBank(null,FeelProfile.Current(other.Root).Feel),c);
        s.W.Close();check.W.Close();
        Console.WriteLine("PASS editor interactions: first migration, copy, duplicate drafts, switch, rename, commit, reset, restart, independent import and 24 original fixtures.");
    }
    static void Runtime(string root){
        var shelf=new ProfileShelf(root,true);
        string path=Path.Combine(root,"DualSense.ini");
        var original=FeelProfile.Current(root);
        using(var game=new SenseGame(path,delegate(string s){}))
        using(var client=new WorkshopLink(root)){
            game.PollProfile(0,null,false);game.Preview(0,false);
            Need(client.Receive()!=null&&client.Alive&&client.Applied==original.Key,"initial ack");
            var next=shelf.Load(4,false);shelf.Apply(next);
            Need(client.Receive()!=null&&client.Applied==original.Key,"premature ack");
            game.PollProfile(240,null,false);game.Preview(240,false);
            Need(client.Receive()!=null&&client.Applied==next.Key&&game.Current.Sticks.Left==4,"new ack");
            Need(game.Current.Feel.For(Cue.Sip).Duration==519,"wrong drink version");
            var g=new FeelBank(null,game.Current.Feel);Equal(g,new FeelBank(null,next.Feel),Cue.Sip);
            var changed=next.Feel.Copy();changed.For(Cue.Star).Point=5;changed.For(Cue.Hook).Point=4;
            var updated=new FeelProfile(changed,next.Sticks,4,"换挡");
            shelf.Apply(updated);game.PollProfile(500,null,false);
            Need(game.Triggers.R.Threshold==132&&game.Triggers.L.Threshold==106,"trigger reload");
            var held=new PadState{R2=180,L2=255};
            Need(game.Triggers.Filter(held,true,540).R2==0,"no shot on apply");
            game.Triggers.Filter(new PadState(),true,580);Need(game.Triggers.Filter(held,true,600).R2==255,"shot after rearm");
            FeelProfile.Atomic(path,updated.Document().Replace("Force=6","Force=7"));
            game.PollProfile(720,null,false);Need(game.Current.Key==updated.Key,"damaged file");
            shelf.Apply(original);game.PollProfile(1500,null,false);game.Preview(1500,false);
            Need(client.Receive()!=null&&client.Applied==original.Key,"recovery");
        }
        using(var empty=new WorkshopLink(root))Need(empty.Receive()==null,"no stale confirmation");
        Console.WriteLine("PASS running host: commit acknowledged only after read, stick + trigger hot swap, held-trigger protection, invalid file rejected, recovery and stale reply.");
    }
    static void Relay(string root){
        var b=new FeelBank(null,FeelProfile.Current(root).Feel);
        var p=new PadState{LX=127,LY=128,RX=128,RY=127};
        using(var a=new WorkshopLink(root))
        using(var h=new WorkshopLink(root)){
            a.Offer(b,true,false,Cue.Sip,true,-2);Need(!h.Request(id=>false),"focus check");
            Need(h.Request(id=>true)&&h.Listen&&h.Delay&&h.Focus==Cue.Sip&&h.Command==-2,"focus grant");
            Need(h.Request(id=>true)&&h.Command==-1,"one command only");
            var keys=new HandTest{DrinkTiming=h.Delay};
            keys.Sample(h.TestBank,p,10,true,h.Focus);p.Keys=PadState.Up;
            Need(keys.Sample(h.TestBank,p,20,true,h.Focus).Burst==0,"no premature gulp");
            p.Keys=0;Need(keys.Sample(h.TestBank,p,719,true,h.Focus).Burst==0,"ripple too early");
            var frame=keys.Sample(h.TestBank,p,720,true,h.Focus);
            Need(frame.Burst==(int)Cue.Sip+1&&keys.Serial==1,"ripple onset");
            var g=new SenseCombat(b);g.Step(2,new Frame{Actor=1,Hp=600},p,-1);
            var sample=new Frame{Actor=1,Hp=650};sample.Mark(3999743);
            var inGame=g.Step(720,sample,p,-1);
            Need(Grip.Render(Cue.Sip,frame.Gain,frame.Shape,frame.Tune).SequenceEqual(Grip.Render(Cue.Sip,inGame.Gain,inGame.Shape,inGame.Tune)),"delayed tactile parity");
            h.Reply("example",new SessionView{Input=p,Ready=true,Selected=Cue.Sip,Serial=1,Playing=true,Notice="吞咽",Status="测试"},true);
            var v=a.Receive();Need(v.Playing&&v.Selected==Cue.Sip&&v.Notice=="吞咽"&&v.Input.RY==127&&a.InControl,"preview feedback");
            a.Offer(b,true,false,Cue.Swap,false,-3);Need(h.Request(id=>true)&&h.Command==-3&&!h.Delay,"stop");
            a.DropOffer();Need(!h.Request(id=>true),"closed preview");
            h.CloseHost();Need(a.Receive()==null,"closed server");
        }
        Console.WriteLine("PASS foreground-only preview mailbox, 700 ms drinking option, in-game marker sample parity, stop and disconnect.");
    }
    [STAThread]static int Main(string[] args){
        string root=Path.Combine(args[0],"test-profiles-"+Guid.NewGuid().ToString("N"));
        try{
            Directory.CreateDirectory(root);File.Copy(args[1],Path.Combine(root,"DualSense.ini"));File.Copy(args[2],Path.Combine(root,StickSettings.FileName));
            Ui(root);Runtime(root);Relay(root);
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
