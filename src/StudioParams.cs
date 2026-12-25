using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;

internal sealed partial class Studio
{
    internal readonly Slider[] bars=new Slider[8];
    internal readonly TextBox[] fields=new TextBox[8];
    readonly Grid[] rows=new Grid[8];
    readonly string[] titles={"左握把","右握把","持续时间","起震时差","额外衰减","音圈速度","扳机阻力","释放位置"};
    readonly int[] minimum={0,0,10,-120,0,60,0,3};
    readonly int[] maximum={160,160,780,120,100,160,8,8};
    readonly string[] units={"%","%","ms","ms","%","%","/ 8","/ 10"};
    readonly string[] notes={
        "当前动作左侧的力度倍率，100% 保留原样。输出会限制在手柄范围内。",
        "当前动作右侧的力度倍率，100% 保留原样。输出会限制在手柄范围内。",
        "握把动作的长度，10 至 780 毫秒。手里剑的蓄力、钩索的牵引分别计时。",
        "正值让右边晚起震，负值让左边晚起震。0 保留预设本身的移动轨迹。",
        "在原曲线上增加从强到弱的变化。0% 保留原来的收尾。",
        "调整音圈每次往返的快慢。仅对 USB 双音圈模式生效。",
        "设置当前动作的实际扳机力度。默认跟随全局，全局为 0 时全部关闭。",
        "改变卡点和实际按下位置。数值越小，越早触发。"
    };
    bool writing;
    void MakeParameter(int n)
    {
        var row=rows[n]=new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(84)});
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(64)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(37)});
        var title=Label(titles[n],13.5,n==0?"#8CE4D5":n==1?"#F4C28D":"#DAE2E6",false);
        row.Children.Add(title);
        var s=bars[n]=new Slider{Minimum=minimum[n],Maximum=maximum[n],TickFrequency=1,SmallChange=1,
            LargeChange=n>=6?1:5,Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center};
        Grid.SetColumn(s,1);row.Children.Add(s);
        var f=fields[n]=new TextBox{Background=B("#10161A"),Foreground=B("#E4E9EA"),CaretBrush=B("#F3B879"),
            BorderBrush=B("#35404A"),BorderThickness=new Thickness(1),Padding=new Thickness(4,1,4,1),Height=27,
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,FontSize=13,FontFamily=new FontFamily("Segoe UI Semibold"),MaxLength=5};
        Grid.SetColumn(f,2);row.Children.Add(f);
        var unit=Label(units[n],12,"#9EACB5",false);unit.Margin=new Thickness(7,0,0,0);
        Grid.SetColumn(unit,3);row.Children.Add(unit);
        row.ToolTip=notes[n];
        AutomationProperties.SetName(f,titles[n]+"数值");AutomationProperties.SetName(s,titles[n]);
        Get<Panel>(n<6?"Params":"Gates").Children.Add(row);
        f.GotKeyboardFocus+=delegate{f.SelectAll();};
        f.LostKeyboardFocus+=delegate{if(!writing)Commit(n);};
        f.PreviewKeyDown+=delegate(object o,KeyEventArgs e){
            if(e.Key==Key.Enter){Commit(n);f.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Up||e.Key==Key.Down){s.Value+=e.Key==Key.Up?1:-1;e.Handled=true;}
        };
        s.ValueChanged+=delegate{
            if(writing)return;
            int v=(int)s.Value;
            f.Text=v.ToString();
            Tuning x=levels.For(selected);
            switch(n){
                case 0:x.Left=v;break;
                case 1:x.Right=v;break;
                case 2:x.Duration=v==FeelBank.Span(selected,levels.Shape(selected))?0:v;break;
                case 3:x.Delay=v;break;
                case 4:x.Fade=v;break;
                case 5:x.Speed=v;break;
                case 6:x.Power=v;break;
                case 7:x.Point=v==FeelBank.StandardPoint(selected)?0:v;break;
            }
            Apply();
        };
        s.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e){
            Tuning x=levels.For(selected);
            switch(n){
                case 0:x.Left=100;break;case 1:x.Right=100;break;
                case 2:x.Duration=0;break;case 3:x.Delay=0;break;
                case 4:x.Fade=0;break;case 5:x.Speed=100;break;
                case 6:x.Power=-1;break;case 7:x.Point=0;break;
            }
            Apply();e.Handled=true;
        };
    }
    internal void Commit(int n)
    {
        int value;
        if(Int32.TryParse(fields[n].Text,out value))bars[n].Value=FeelSettings.Bound(value,minimum[n],maximum[n]);
        fields[n].Text=((int)bars[n].Value).ToString();
    }
    void Populate(Cue k)
    {
        writing=true;
        try{
            bars[7].Minimum=levels.SnapGates?3:4;
            Tuning a=levels.For(k);
            int[] data={a.Left,a.Right,a.Length(k,levels.Shape(k)),a.Delay,a.Fade,a.Speed,
                a.Power<0?Bank.Power(k):a.Power,Bank.Point(k)};
            for(int n=0;n<8;n++){bars[n].Value=data[n];fields[n].Text=data[n].ToString();}
            bool trigger=levels.SnapGates?(k==Cue.Star||k==Cue.Hook):FeelBank.IsAction(k)||k==Cue.Reel||k==Cue.Swing;
            bool wand=k==Cue.Star&&levels.Flight==3;
            rows[0].IsEnabled=!wand;rows[0].Opacity=wand?0.42:1;
            Get<UniformGrid>("Gates").Visibility=trigger?Visibility.Visible:Visibility.Collapsed;
            rows[7].Visibility=k==Cue.Reel||k==Cue.Swing?Visibility.Hidden:Visibility.Visible;
            Get<TextBlock>("TriggerTitle").Text=trigger?(FeelBank.Left(k)?"L2 自适应扳机":"R2 自适应扳机"):"握把反馈";
            Get<TextBlock>("TriggerMode").Text=!trigger?"无扳机阻力":levels.Force==0?"全局已关闭":
                (levels.SnapGates?"过点卸力":a.Power<0?"随全局":"独立阻力")+(k==Cue.Reel||k==Cue.Swing?"  ·  动态牵引":"  ·  约 "+(Bank.Threshold(k)*100+127)/255+"% 行程");
            Get<TextBlock>("NoGates").Visibility=trigger?Visibility.Collapsed:Visibility.Visible;
            Get<TextBlock>("NoGates").Text="此动作只控制左右握把。起震时差为正时右侧更晚，为负时左侧更晚。按触控板可重放这一项。";
            Get<TextBlock>("Duration").Text=(FeelBank.IsAction(k)?"出手  ":"")+Bank.Ms(k)+" ms";
            Get<TextBlock>("Point").Text=FeelBank.IsAction(k)?"虚线为释放点":"";
            Get<TextBlock>("FixedTitle").Text=MotionProfile.New(k)?(k==Cue.Walk?"左脚与右脚交替  ·  轻落地":k==Cue.Run?"蹬地起跑  ·  持续奔跑  ·  冲刺":k==Cue.Sneak?"轻压脚掌  ·  缓慢卸力":k==Cue.Climb?"换手  ·  抓稳  ·  攀上边缘":k==Cue.Takeoff?"轻蹬起跳  ·  离地后卸力":k==Cue.Land?"双脚落稳  ·  落差越大越重":k==Cue.Withdraw?"左掌支撑  ·  右手抽刀":k==Cue.Sip?"波纹从右掌向左散开  ·  逐次平息":k==Cue.Swap?"义手机关  ·  两段轻扣":"右手刺入  ·  双掌承力"):k==Cue.Hook?"独立发射  ·  不自动收绳或摆荡":k==Cue.Tool?"义手机关启动":k==Cue.Throw?"投掷道具":"独立力度和时间参数";
        }finally{writing=false;}
    }
}
