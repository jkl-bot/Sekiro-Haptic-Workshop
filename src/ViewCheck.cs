
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
class ViewCheck
{
 [STAThread]static void Main(string[] argv){
  try{
   var app=new Application();
   var q=new Studio(argv[0],true);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Studio.AppIcon()));
   using(var data=new MemoryStream()){
      png.Save(data);using(var b=new BinaryWriter(File.Create(Path.Combine(argv[1],"studio.ico")))){
        b.Write((ushort)0);b.Write((ushort)1);b.Write((ushort)1);b.Write((byte)64);b.Write((byte)64);b.Write((ushort)0);b.Write((ushort)1);b.Write((ushort)32);b.Write((int)data.Length);b.Write(22);b.Write(data.ToArray());
      }
   }
   var view=new SessionView{Ready=true,Status="DualSense · USB · 双音圈",Reads=50,Input=new PadState {LX=128,LY=128,RX=128,RY=128}};
   if(argv.Length>2){
    var demo=new Studio(argv[2],true);
    foreach(var cue in new[]{Cue.Star,Cue.Sip}){
     demo.Select(cue);demo.Display(view);
     var panel=(FrameworkElement)demo.W.Content;
     panel.Measure(new Size(1160,842));panel.Arrange(new Rect(0,0,1160,842));panel.UpdateLayout();
     var image=new RenderTargetBitmap(1160,842,96,96,PixelFormats.Pbgra32);image.Render(panel);
     var screen=new PngBitmapEncoder();screen.Frames.Add(BitmapFrame.Create(image));
     using(var o=File.Create(Path.Combine(argv[1],"Preview-"+cue+".png")))screen.Save(o);
    }
   }
   q.Display(view);
   var g=(FrameworkElement)q.W.Content;
   foreach(int k in HandTest.Order){q.Select((Cue)k);q.Display(view);g.Measure(new Size(1160,842));g.Arrange(new Rect(0,0,1160,842));g.UpdateLayout();}
   q.Get<Slider>("Force").Value=3;q.Get<Slider>("Body").Value=52;
   if(q.Bank.Levels.Force!=3 || q.Bank.Levels.Body!=52)throw new Exception("slider");
   q.Get<Slider>("Force").Value=6;q.Get<Slider>("Body").Value=100;
   q.Select(Cue.Star);
   int existing=q.Bank.Levels.Flight;q.SetVariation(0);q.SetVariation(2);q.SetVariation(existing==3?0:existing+1);
   if(q.Bank.Levels.Flight!=existing)throw new Exception("style");
   q.fields[3].Text="-33";q.Commit(3);
   if(q.Bank.Levels.For(Cue.Star).Delay!=-33||q.Bank.Levels.For(Cue.Cut).Delay!=0)throw new Exception("independent controls");
   q.fields[3].Text="0";q.Commit(3);
   for(int n=0;n<19;n++){
    if(n==17)q.ShowProfiles();
    if(n==18)q.Share();
    if(n>=7&&n<17){q.Select((Cue)(n+7));view.Input=new PadState{LX=128,LY=128,RX=128,RY=128};}
    if(n==15){
        q.Get<Slider>("DeadL").Value=5;
        if(q.Get<TextBlock>("DeadLLabel").Text!="5%"||q.Get<TextBlock>("DeadRLabel").Text!="1%")throw new Exception("stick values");
        q.Get<Slider>("DeadL").Value=1;
        view.Input.LX=132;
    }
    if(n==3){view.Ready=true;view.Status="DualSense · USB · 双音圈";q.Select(Cue.Hook);}if(n==4)q.Select(Cue.Hurt);if(n==5){q.Select(Cue.Star);q.SetVariation(0);}if(n==6)q.Select(Cue.Swing);
    if(n==1){q.ToggleMap();view.Input.Keys=PadState.Up|PadState.Sq|PadState.R1;view.Input.L2=194;view.Input.R2=33;}
    if(n==2){q.ToggleMap();q.Select(Cue.Heavy);view.Ready=false;view.Status="未连接 DualSense";view.Input=new PadState();}
    q.Display(view);g.Measure(new Size(1160,842));g.Arrange(new Rect(0,0,1160,842));g.UpdateLayout();
    var b=new RenderTargetBitmap(1160,842,96,96,PixelFormats.Pbgra32);
    b.Render(g);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));
    using(var o=File.Create(Path.Combine(argv[1],"Test"+n+".png")))enc.Save(o);
   }
   Console.WriteLine("All 4.0 layouts, keys, disconnected state, force/body slider values: OK. No hardware invoked.");
  }catch(Exception e){Console.WriteLine(e.ToString());Environment.ExitCode=1;}
 }
}
