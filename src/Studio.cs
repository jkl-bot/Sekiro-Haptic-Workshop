using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Automation;
using Shape = System.Windows.Shapes.Path;

internal sealed partial class Studio
{
    internal readonly Window W;
    readonly string ini;
    readonly Button[] tiles=new Button[FeelBank.Names.Length];
    readonly Border[] keys=new Border[16];
    readonly TextBlock[] badges=new TextBlock[16];
    readonly int[] masks={PadState.R1,PadState.L1,-1,-2,PadState.Cross,PadState.Circle,PadState.Sq,PadState.Triangle,
        PadState.Up,PadState.Left|PadState.Right,PadState.Down,PadState.Touch,PadState.L3,PadState.R3,PadState.Options,PadState.Create};
    readonly ControllerArt art=new ControllerArt();
    readonly SignalGraph chart=new SignalGraph();
    readonly DispatcherTimer render=new DispatcherTimer(),persist=new DispatcherTimer();
    readonly string[] descriptions={"R2 瞬间卸力。掌心一记重推，向指尖加速变轻。","发射后先松绳，再挂住、牵引，身体随绳索来回摆动。",
        "右手向外一甩。游戏中按 ↑ 投掷，R2 配合给出反馈。","右扳机阻力更深，随后传来一记机械撞击。","刀刃触敌，左掌为主。单次冲击，到点即停。","与普攻同强度。出手和命中分开触发。",
        "两侧同时撞击，右手的触感更锐利。","精准弹开攻击，双手同时受到一次更强的冲击。" ,"比普攻略重，也用于追斩命中。","握把左右交替受力，L2 随摆动收紧、放松。",
        "左掌先挨一下重击，随后按所选强度回震。","挡住来袭攻击，短而轻。仅按住防御不会触发。" ,"空中摆荡。左右重心缓慢移动，L2 随弧线轻微收放。","蓄力",
        "左杆轻推。落脚侧先轻点，重心随步伐左右交替。",
        "左杆推深。第一步蹬地更重，接着连续奔跑。推到底切换冲刺步频。",
        "右杆向下。重心慢慢压下，起落轻柔。推到底切换快蹲行。",
        "右杆左右推试换手，向上推试攀上。按创建键感受双手同时抓稳。",
        "按 R3 连试刺入和拔刀。右掌先切入，双掌压实。按触控板只试刺入。",
        "本页按 × 起跳，松手后落地。轻按一次小跳，按得越久模拟的落差越大。",
        "按住 × 再松开，比较不同高度的落地。按触控板再试刚才的力度。",
        "左手撑住，右掌向外抽刀后迅速卸力。按触控板只试拔刀，R3 试完整忍杀。",
        "吞咽时右手先有水波，逐渐荡到左手再回流。游戏里空葫芦和取消饮用不会触发。",
        "义手先解锁，停一下再扣紧。游戏中跟随实际切换动作，按住不会连续震动。"};
    int lastSerial;
        public FeelBank Bank;
    FeelSettings levels;
    SenseSession session;
    Cue selected;
    bool changing,mapping,pending,ever,checking;
    int lastPosition=-1;
    long lastReads=-1;
    string problem="";
    public T Get<T>(string name) where T:class {return (T)W.FindName(name);}
    static Brush B(string s){return Paint.B(s);}
    static TextBlock Label(string s,double size,string color,bool strong)
    {
        return new TextBlock{Text=s,FontSize=size,Foreground=B(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
    }
    StickSettings sticks;
    bool changingSticks;
    void ShowValues(){
        Get<TextBlock>("DeadLLabel").Text=sticks.Left+"%";
        Get<TextBlock>("DeadRLabel").Text=sticks.Right+"%";
    }
    void EditSticks(object sender,RoutedPropertyChangedEventArgs<double> e){
        if(changingSticks)return;
        sticks.Left=(int)Get<Slider>("DeadL").Value;
        sticks.Right=(int)Get<Slider>("DeadR").Value;
        ShowValues();
        MarkDraft();
    }
    void ShowStickTravel(string key,bool ok,int x,int y,int inner,int floor){
        var t=Get<TextBlock>("Travel"+key);
        double raw=StickSettings.Radius(x,y),outgoing=StickSettings.Magnitude(StickSettings.Map(x,y,inner,floor));
        t.Text=ok?String.Format("原始 {0:0.0}%    →    游戏 {1:0.0}%",100*raw,100*outgoing):"原始  —    →    游戏  —";
    }
    internal Studio(string full,bool test):this(full,test,false){}
    internal Studio(string full,bool test,bool offlineEdits)
    {
        checking=test&&!offlineEdits;
        ini=Path.Combine(full,"Rumble.ini");
        shelf=new ProfileShelf(full,!checking);
        var initial=checking?shelf.Active:shelf.Load(shelf.Last(),true);
        number=initial.Slot;name=initial.Name;
        levels=initial.Feel.Copy();sticks=initial.Sticks.Copy();Bank=new FeelBank(ini,levels);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Studio.xaml"))
            W=(Window)XamlReader.Load(stream);
        var area=SystemParameters.WorkArea;
        W.Width=Math.Min(1178,area.Width-30);W.Height=Math.Min(886,area.Height-30);
        if(W.Width<750||W.Height<550){W.MinWidth=360;W.MinHeight=300;W.WindowState=WindowState.Maximized;}
        W.Icon=AppIcon();
        Get<Grid>("PadArt").Children.Add(art);
        Get<Grid>("Curve").Children.Add(chart);
        foreach(int j in HandTest.Order)MakeTile(j);
        foreach(int j in HandTest.MovementOrder)MakeTile(j);
        MakeTile((int)Cue.Sip);MakeTile((int)Cue.Swap);
        Get<Button>("TabUtility").Click+=delegate{Select(Cue.Sip);};
        InitProfiles();
        var left=Get<Slider>("DeadL");var right=Get<Slider>("DeadR");
        left.Value=sticks.Left;right.Value=sticks.Right;ShowValues();
        left.ValueChanged+=EditSticks;right.ValueChanged+=EditSticks;
        Get<Button>("ResetSticks").Click+=delegate{
            changingSticks=true;left.Value=right.Value=1;changingSticks=false;
            EditSticks(null,null);
        };
        Get<Button>("TabBattle").Click+=delegate{Select(Cue.Star);};
        Get<Button>("TabMotion").Click+=delegate{Select(Cue.Walk);};
        for(int j=0;j<8;j++)MakeParameter(j);
        MakeKeys();
        var b=Get<Slider>("Body");var f=Get<Slider>("Force");
        b.Value=levels.Body;f.Value=levels.Force;
        b.ValueChanged+=Change;f.ValueChanged+=Change;
        Get<Button>("Stop").Click+=delegate {Halt("已停止并复位");};
        Get<Button>("Undo").Click+=delegate {
            levels.Curves[(int)selected]=new Tuning();
            if(selected==Cue.Star){levels.FingerPower=levels.Flight==3?2:3;levels.FingerDelay=levels.Flight==3?22:48;}
            Apply();
        };
        Get<Slider>("TipDelay").ValueChanged+=delegate{if(!writing){levels.FingerDelay=(int)Get<Slider>("TipDelay").Value;Apply();}};
        Get<Slider>("TipPower").ValueChanged+=delegate{if(!writing){levels.FingerPower=(int)Get<Slider>("TipPower").Value;Apply();}};
        Get<Button>("Reset").Click+=delegate{
            changing=true;b.Value=100;f.Value=6;changing=false;Apply();
        };
        for(int j=0;j<4;j++){
            int style=j;
            Get<Button>("Feel"+j).Click+=delegate{SetVariation(style);};
        }
        Get<Button>("Map").Click+=delegate{ToggleMap();};
        W.PreviewKeyDown+=delegate(object o,KeyEventArgs e){
            if(e.Key==Key.Escape){e.Handled=true;if(modal)Dismiss();Halt("已停止并复位");}
            if(e.Key==Key.S&&Keyboard.Modifiers==ModifierKeys.Control&&!modal){e.Handled=true;FlushEntry();CommitProfile();}
            if(e.Key==Key.Space&&e.IsRepeat)e.Handled=true;
        };
        W.Activated+=delegate{SyncListen();};
        W.Deactivated+=delegate{if(session!=null)session.Listen(false,"窗口在后台，已复位");};
        W.Closed+=delegate{render.Stop();persist.Stop();if(session!=null)session.Dispose();Save();};
        render.Interval=TimeSpan.FromMilliseconds(24);
        render.Tick+=delegate{if(session!=null){Display(session.View);ProfileState();}};
        persist.Interval=TimeSpan.FromMilliseconds(350);
        persist.Tick+=delegate{persist.Stop();Save();};
        SetNumbers();Select(Cue.Star);
        if(!test)
        {
            session=new SenseSession(Bank,full);
            Display(session.View);
            render.Start();
        }
    }
    internal static BitmapSource AppIcon()
    {
        var drawing=new DrawingVisual();
        using(var d=drawing.RenderOpen()){
            d.DrawRoundedRectangle(B("#15191D"),null,new Rect(0,0,64,64),14,14);
            d.DrawGeometry(B("#F8B977"),null,Paint.Geo("F0 M29 4 L40 22 60 29 42 40 35 60 24 42 4 35 22 24 Z M32 20 L20 32 32 44 44 32 Z M32 27 L37 32 32 37 27 32 Z"));
        }
        var icon=new RenderTargetBitmap(64,64,96,96,PixelFormats.Pbgra32);
        icon.Render(drawing);icon.Freeze();return icon;
    }
    void MakeTile(int i)
    {
        var button=new Button{Style=(Style)W.FindResource("Flat"),Margin=new Thickness(0,2,0,2),Tag=i};
        var content=new Grid{Width=218,Height=33};
        var icon=new Shape{Data=Paint.Geo(Paint.Icons[i]),Stroke=B(i==1||i==9||i==12?"#7CDBCC":"#EDBE89"),StrokeThickness=1.65,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            Stretch=Stretch.Uniform,Width=21,Height=21,HorizontalAlignment=HorizontalAlignment.Left};
        content.Children.Add(icon);
        var label=Label(FeelBank.Names[i],14.5,"#F3F1EE",true);
        label.Margin=new Thickness(33,0,0,0);content.Children.Add(label);
        var flag=Label(HandTest.Keys[i],i>=14?12:i==0||i==1||i==4||i==6||i==12?12.5:17,i==10?"#FFACAA":i==3?"#76DBCD":i==5?"#EBC2F0":i==8?"#ABC9FB":"#CAD5DC",true);
        flag.TextAlignment=TextAlignment.Center;
        content.Children.Add(new Border{Background=B("#10161B"),CornerRadius=new CornerRadius(5),
            BorderBrush=B("#40505C"),BorderThickness=new Thickness(0.75),Child=flag,Width=i>=14?67:35,Height=25,
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center});
        button.Content=content;
        button.ToolTip="只编辑参数。按手柄 "+HandTest.Keys[i]+" 测试"+FeelBank.Names[i]+"。";
        AutomationProperties.SetName(button,FeelBank.Names[i]+"  "+HandTest.Keys[i]);
        button.Click+=delegate{Select((Cue)i);};
        tiles[i]=button;
        Get<Panel>(i>=(int)Cue.Sip?"ItemCards":i>=14?"MotionCards":"Cards").Children.Add(button);
    }
    void MakeKeys()
    {
        string[] ps={"R1","L1","R2","L2","×","○","□","△","↑","← →","↓","触控板","L3","R3","选项","创建"};
        string[] what={"攻击 / 忍杀","弹开 / 防御","使用义手","钩爪","跳跃","垫步 / 冲刺","互动 / 拾取","切换义手",
            "使用道具","切换道具","窃听 / 残影","残影菜单","蹲伏","锁定 / 重置","暂停菜单","残影菜单"};
        for(int j=0;j<keys.Length;j++){
            var row=new Grid{Margin=new Thickness(11,0,11,0)};
            var txt=Label(ps[j],j>=4&&j<8?20:14,"#F3BC83",true);txt.HorizontalAlignment=HorizontalAlignment.Left;
            badges[j]=txt;row.Children.Add(txt);
            var action=Label(what[j],13.5,"#E8E9E6",false);action.Margin=new Thickness(62,0,4,0);row.Children.Add(action);
            var key=new Border{CornerRadius=new CornerRadius(7),Margin=new Thickness(4),BorderThickness=new Thickness(1),Child=row,
                Background=B("#1B2025"),BorderBrush=B("#303840")};
            keys[j]=key;Get<Panel>("KeyList").Children.Add(key);
        }
    }
    internal void ToggleMap()
    {
        mapping=!mapping;
        SyncListen();
        Get<Grid>("ActionGrid").Visibility=mapping?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("EditShell").Visibility=mapping?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("KeyPane").Visibility=mapping?Visibility.Visible:Visibility.Collapsed;
        Get<TextBlock>("MapText").Text=mapping?"返回调节":"游戏键位";
        Get<TextBlock>("Direct").Text=mapping?"键位检测":"手柄直测";
        Get<TextBlock>("Instructions").Text=mapping?"按键时查看游戏内映射":"按手柄键体验，点列表调参数";
        art.Keys=mapping;art.InvalidateVisual();
        Get<TextBlock>("Footer").Text=mapping?"在《只狼》属性中禁用 Steam 输入。按下触控板或创建键可打开残影菜单。":"测试快捷键只在工坊前台生效。按 OPTIONS 或 Esc 停止，切出窗口自动复位。";
        Select(selected);
        if(session!=null)Display(session.View);
    }
    internal void SetVariation(int choice)
    {
        if(mapping||choice<0||choice>(selected==Cue.Star?3:2))return;
        if(selected==Cue.Star)levels.Flight=new int[]{3,0,1,2}[choice];
        else if(selected==Cue.Hurt)levels.Echo=choice;
        else if(selected==Cue.Reel)levels.Swing=choice;
        else if(selected==Cue.Swing)levels.Sway=choice;
        else return;
        Apply();
    }
    void Variations(Cue k)
    {
        bool star=k==Cue.Star,hurt=k==Cue.Hurt;
        bool show=(star||hurt||k==Cue.Reel||k==Cue.Swing);
        Get<Grid>("Variations").Visibility=show?Visibility.Visible:Visibility.Collapsed;
        Get<TextBlock>("FixedTitle").Visibility=show?Visibility.Collapsed:Visibility.Visible;
        if(!show)return;
        string[] names=star?new[]{"魔杖轻挥","掌心推出","向右飞","向左飞"}:hurt?new[]{"硬停","短回震","深回震"}:
            k==Cue.Reel?new[]{"短收","收紧","长牵引"}:new[]{"小幅","摆荡","大回摆"};
        Get<Grid>("Variations").ColumnDefinitions[4].Width=star?new GridLength(1,GridUnitType.Star):new GridLength(0);
        Get<Button>("Feel3").Visibility=star?Visibility.Visible:Visibility.Collapsed;
        Get<TextBlock>("FeelName").Text=star?"脱手轨迹":hurt?"余震":k==Cue.Reel?"拉力":"摆幅";
        for(int j=0;j<names.Length;j++){
            var b=Get<Button>("Feel"+j);b.Content=names[j];bool yes=levels.Shape(k)==(star?new int[]{3,0,1,2}[j]:j);
            b.Background=B(yes?"#1E3D39":"#1C2126");b.BorderBrush=B(yes?"#5BC9B9":"#384149");
            b.Foreground=B(yes?"#8EF3DF":"#CED5DC");
            b.ToolTip="仅选择"+names[j]+"。按手柄键体验。";
        }
    }
    internal void Select(Cue k)
    {
        if(k==Cue.Parry)k=Cue.Heavy;
        bool items=k>=Cue.Sip;
        bool moves=MotionProfile.New(k)&&!items;
        if(k!=selected)chart.Variant=0;
        Get<Panel>("Cards").Visibility=moves||items?Visibility.Collapsed:Visibility.Visible;
        Get<Grid>("ItemPane").Visibility=items?Visibility.Visible:Visibility.Collapsed;
        Get<Grid>("MotionPane").Visibility=moves?Visibility.Visible:Visibility.Collapsed;
        foreach(string tab in new[]{"TabBattle","TabMotion","TabUtility"}){
            var bt=Get<Button>(tab);bool on=tab==(items?"TabUtility":moves?"TabMotion":"TabBattle");
            bt.Background=B(on?"#1B3936":"#1A2025");bt.BorderBrush=B(on?"#4D9E91":"#364149");
            bt.Foreground=B(on?"#90EAD8":"#ADBBC3");
        }
        selected=k;
        if(session!=null)session.FocusCue(k);
        Variations(k);
        for(int j=0;j<tiles.Length;j++){
            if(tiles[j]==null)continue;
            bool on=j==(int)k;
            tiles[j].Background=B(on?"#342B24":"#1C2126");
            tiles[j].BorderBrush=B(on?"#D6A36F":"#323A41");
        }
        art.CueID=k;art.InvalidateVisual();chart.Kind=k;chart.Bank=Bank;chart.InvalidateVisual();
        Get<TextBlock>("Selected").Text=FeelBank.Names[(int)k];
        Get<TextBlock>("Badge").Text=HandTest.Keys[(int)k];
        string hint=descriptions[(int)k];
        if(k==Cue.Star)hint=new[]{"掌根向 R2 指腹传递。扣下后指腹轻贴扳机约半秒，体验力量从后向前传递。","左掌先蓄力，越过 R2 阻力点后向右掠过。","右掌先蓄力，越过 R2 阻力点后向左掠过。","只用右手。轻扣 R2 蓄力，越过阻力后右握把起势，指腹轻扫，随后渐弱。"}[levels.Flight];
        if(k==Cue.Hook)hint="L2 只测发射。按 ↓ 试收绳，按下左摇杆 L3 单独试摆荡。";
        if(k==Cue.Tool||k==Cue.Throw)hint="直接按 "+HandTest.Keys[(int)k]+" 试出手。按触控板体验含预紧的完整扳机过程。";
        if(levels.SnapGates){
            if(k==Cue.Star)hint="R2 前段留空，越过卡点立刻卸力。按住只触发一次，松回空行程后可再扣。";
            if(k==Cue.Hook)hint="L2 过卡点才发射。按 ↓ 测收紧，按 L3 测空中摆荡。";
            if(k==Cue.Tool||k==Cue.Throw)hint="按 "+HandTest.Keys[(int)k]+" 试握把反馈。游戏内义手共用「手里剑出手」的 R2 卡点。";
            if(k==Cue.Reel||k==Cue.Swing)hint=k==Cue.Reel?"握把交替收紧。L2 保持卸力，不再顶住手指。":"双手感受摆荡。L2 不额外施力。";
        }
        Get<TextBlock>("Hint").Text=hint;
        Get<FrameworkElement>("PlotShell").Visibility=mapping?Visibility.Hidden:Visibility.Visible;
        bool tip=!levels.SnapGates&&!mapping&&k==Cue.Star&&(levels.Flight==0||levels.Flight==3);
        Get<StackPanel>("Guide").Visibility=mapping||tip?Visibility.Hidden:Visibility.Visible;
        Get<Grid>("TipPanel").Visibility=tip?Visibility.Visible:Visibility.Collapsed;
        writing=true;
        Get<Slider>("TipDelay").Value=levels.FingerDelay;
        Get<Slider>("TipPower").Value=levels.FingerPower;
        writing=false;
        Get<TextBlock>("DelayText").Text=levels.FingerDelay+" ms";
        Get<TextBlock>("TipText").Text=levels.FingerPower==0?"关闭":levels.FingerPower+" / 6";
        Get<TextBlock>("TipHint").Text=Bank.Power(Cue.Star)==0||levels.FingerPower==0?"指尖反馈已关闭":levels.FingerDelay>=Bank.Ms(Cue.Star)?"延时已超出出手时长，请减小延时":levels.Flight==3?"右手轻挥  ·  右握把与 R2，左侧静默":"掌根 → R2 指腹  ·  扣下后让手指轻贴扳机";
        Get<Grid>("StickRow").Visibility=mapping?Visibility.Visible:Visibility.Collapsed;
        Get<TextBlock>("Shortcut").Text=moves?"按触控板单独重放当前动作。\n点「保存并应用」同步到游戏。":"按 "+HandTest.Keys[(int)k]+" 测试"+FeelBank.Names[(int)k]+"，按触控板重放当前动作。\n手输数值后回车，点「保存并应用」。";
        Populate(k);
    }
    void Halt(string reason)
    {
        if(session!=null)session.Halt(reason);
    }
    void SetNumbers(){
        Get<TextBlock>("BodyValue").Text=levels.Body+"%";
        Get<TextBlock>("ForceValue").Text=levels.Force==0?"关闭":levels.Force+" / 8";
    }
    void Change(object sender,RoutedPropertyChangedEventArgs<double> e){if(!changing)Apply();}
    void Apply()
    {
        levels.Body=(int)Get<Slider>("Body").Value;
        levels.Force=(int)Get<Slider>("Force").Value;
        SetNumbers();
        Bank=new FeelBank(ini,levels);
        if(session!=null)session.Set(Bank);
        Select(selected);MarkDraft();
    }
    void StickXY(string name, int rawX, int rawY, bool connected)
    {
        double x=connected?(rawX-127.5)/127.5:0,y=connected?(rawY-127.5)/127.5:0;
        double r=Math.Max(1,Math.Sqrt(x*x+y*y));
        var tr=Get<TranslateTransform>("Stick"+name);
        tr.X=34*x/r;tr.Y=34*y/r;
        Get<TextBlock>("XY"+name).Text=connected?String.Format("X {0}%      Y {1}%",(int)Math.Round(x*100),(int)Math.Round(-y*100)):"—";
    }
    internal void Display(SessionView v)
    {
        if(v.Serial!=lastSerial&&v.Serial>0){
            lastSerial=v.Serial;
            if(!mapping){
                if(v.Selected!=selected)Select(v.Selected);
                chart.Variant=v.Variant;chart.InvalidateVisual();
            }
            Get<TextBlock>("Last").Text="最近一次   "+MotionProfile.Label(v.Selected,v.Variant==0?1:v.Variant)+"    ·    第 "+v.Serial+" 次";
        }
        var link=Get<TextBlock>("Link");
        link.Text=v.Ready?v.Status+(session!=null&&session.Linked?" · 游戏通道":" 已连接"):v.Status;link.ToolTip=v.Status;
        Get<System.Windows.Shapes.Ellipse>("LinkDot").Fill=B(v.Ready?"#70DFC0":v.Fault?"#EC9076":"#9DABB4");
        var state=Get<TextBlock>("State");
        state.Text=!v.Ready?(session!=null&&session.Linked?"切到工坊可试手感":"接入 DualSense 后可体验"):mapping?"实时检测":String.IsNullOrEmpty(v.Notice)?"按键即测":v.Notice;
        Get<System.Windows.Shapes.Ellipse>("PulseDot").Fill=B(v.Playing?"#F3B879":v.Ready?"#6CD0B6":"#A0ABB2");
        if(mapping)for(int i=0;i<keys.Length;i++){
            bool down=v.Ready&&(masks[i]==-1?v.Input.R2>=12:masks[i]==-2?v.Input.L2>=12:v.Input.Held(masks[i]));
            keys[i].Background=B(down?"#1F433D":"#1B2025");keys[i].BorderBrush=B(down?"#64D9BD":"#303840");
            badges[i].Foreground=B(down?"#9CF8DF":"#F3BC83");
        }
        PadState p=v.Input;
        if(!mapping&&selected>=Cue.Sip){
            ShowStickTravel("L",v.Ready,p.LX,p.LY,sticks.Left,sticks.LeftFloor);
            ShowStickTravel("R",v.Ready,p.RX,p.RY,sticks.Right,sticks.RightFloor);
        }
        if(mapping){StickXY("L",p.LX,p.LY,v.Ready);StickXY("R",p.RX,p.RY,v.Ready);}
        int l=(p.L2*100+127)/255,r=(p.R2*100+127)/255;
        Get<TextBlock>("LeftPct").Text=l+"%";Get<TextBlock>("RightPct").Text=r+"%";
        Get<Border>("LBar").Width=85*l/100.0;Get<Border>("RBar").Width=85*r/100.0;
        bool update=art.Live!=v.Playing||art.Ready!=v.Ready||art.Pad.Keys!=p.Keys||art.Pad.L2!=p.L2||art.Pad.R2!=p.R2||
            Math.Abs(art.Pad.LX-p.LX)>2||Math.Abs(art.Pad.RX-p.RX)>2||Math.Abs(art.Pad.LY-p.LY)>2||Math.Abs(art.Pad.RY-p.RY)>2||lastPosition!=v.Position;
        if(update)
        {
            art.Pad=p;art.Ready=v.Ready;art.Live=v.Playing;lastPosition=v.Position;
            art.Pulse=v.Playing&&!v.Armed?(MotionProfile.New(v.Selected)?Bank.Release(v.Selected,v.Position,v.Variant):Bank.Preview(v.Selected,v.Position)):new SenseFrame();
            art.InvalidateVisual();
            chart.Live=v.Playing;chart.Progress=v.Position/(double)Math.Max(1,Bank.Length(v.Selected));chart.InvalidateVisual();
        }
        if(v.Ready&&!ever){ever=true;problem="";}
        if(lastReads!=v.Reads||v.Status!=problem)
        {
            lastReads=v.Reads;problem=v.Status;
            link.ToolTip=v.Status+"  ·  输入报告 "+v.Reads+"  ·  成功写入 "+v.Writes;
        }
    }
    [STAThread] static int Main(string[] args)
    {
        try
        {
            bool first;
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Sekiro_DualSense_Studio_Show",out first)){
                if(!first){show.Set();return 0;}
                var app=new Application();
                var ui=new Studio(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Full"),false);
                if(Array.IndexOf(args,"--motion")>=0)ui.Select(Cue.Land);
                if(Array.IndexOf(args,"--items")>=0)ui.Select(Cue.Sip);
                var signal=ThreadPool.RegisterWaitForSingleObject(show,delegate(object ignored,bool timed){
                    ui.W.Dispatcher.BeginInvoke(new Action(delegate{
                        if(ui.W.WindowState==WindowState.Minimized)ui.W.WindowState=WindowState.Normal;
                        ui.W.Activate();
                    }));
                },null,Timeout.Infinite,false);
                try {return app.Run(ui.W);}
                finally {signal.Unregister(null);if(ui.session!=null)ui.session.Dispose();}
            }
        }
        catch(Exception ex)
        {
            MessageBox.Show(ex.GetBaseException().Message,"触感工坊启动失败",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }
}
