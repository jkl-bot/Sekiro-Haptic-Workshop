using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Net;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using Microsoft.Win32;

internal static class Installer
{
    public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    public static readonly string Full=Path.Combine(Root,"Full");
    public static string Find(){
        string known=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 814380","InstallLocation","") as string;
        if(!String.IsNullOrEmpty(known)&&File.Exists(Path.Combine(known,"sekiro.exe")))return known;
        string steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath","") as string;
        if(String.IsNullOrEmpty(steam))steam=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
        var paths=new List<string>{steam};
        string file=Path.Combine(steam,@"steamapps\libraryfolders.vdf");
        if(File.Exists(file)){
            foreach(Match m in Regex.Matches(File.ReadAllText(file),"\"path\"\\s*\"([^\"]+)\""))
                paths.Add(m.Groups[1].Value.Replace("\\\\","\\"));
        }
        foreach(string library in paths){
            string apps=Path.Combine(library,"steamapps");
            string info=Path.Combine(apps,"appmanifest_814380.acf");
            if(!File.Exists(info))continue;
            var m=Regex.Match(File.ReadAllText(info),"\"installdir\"\\s*\"([^\"]+)\"");
            string g=Path.Combine(apps,"common",m.Success?m.Groups[1].Value:"Sekiro");
            if(File.Exists(Path.Combine(g,"sekiro.exe")))return Path.GetFullPath(g);
        }
        return "";
    }
    public static string DirectoryFor(string value){
        string p=value.Trim().Trim('"').Replace('/','\\').TrimEnd('\\');
        if(p.Length==0)throw new IOException("请先选择 Steam 版只狼的 sekiro.exe。");
        if(Path.GetFileName(p).Equals("sekiro.exe",StringComparison.OrdinalIgnoreCase))p=Path.GetDirectoryName(p);
        if(!Directory.Exists(p))throw new DirectoryNotFoundException("找不到所选游戏目录。");
        return Path.GetFullPath(p).TrimEnd('\\');
    }
    public static string Command{get{return "\""+Path.Combine(Full,"SteamRumble.exe")+"\" %command%";}}
    public static string Arg(string value){return "\""+value.TrimEnd('\\')+"\"";}
    public static void CheckFiles(){
        foreach(var rel in new[]{@"Full\Rumble.exe",@"Full\SteamRumble.exe",@"Full\DualSenseHost.exe",@"Full\SekiroPS5.dll",
          @"Full\Rumble.ini",@"Full\DualSense.ini",@"Full\full.me3",@"Full\dualsense.me3","只狼触感工坊.exe",
          @"runtime\me3-v0.14.0\bin\me3.exe",@"runtime\me3-v0.14.0\bin\me3-launcher.exe",@"runtime\me3-v0.14.0\bin\me3_mod_host.dll",
          @"分享组件\生成组件.exe",@"分享组件\动作差分.sw4"})
            if(!File.Exists(Path.Combine(Root,rel)))throw new FileNotFoundException("请先完整解压到普通文件夹。缺失 "+rel);
        PackInfo.Require(Path.Combine(Root,@"分享组件\动作差分.sw4"),PackInfo.PatchSha);
    }
    static void Tool(string temp,string offline,Action<string> note){
        string path=String.IsNullOrEmpty(offline)?Path.Combine(Root,PackInfo.ToolZip):offline;
        if(!File.Exists(path)&&String.IsNullOrEmpty(offline)){
            note("正在从 UXM 的 GitHub 官方发行页获取 2.4.2，约 3.8 MB…");
            path=Path.Combine(temp,PackInfo.ToolZip);
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            try{
                var req=WebRequest.CreateHttp(PackInfo.ZipUrl);
                req.UserAgent="SekiroWorkshop/4.0";req.Timeout=30000;req.ReadWriteTimeout=30000;
                using(var resp=req.GetResponse())
                using(var src=resp.GetResponseStream())
                using(var sink=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                    if(resp.ResponseUri.Scheme!="https")throw new IOException("不接受未加密下载。");
                    byte[] block=new byte[65536];int n;
                    while((n=src.Read(block,0,block.Length))!=0){
                        if(sink.Length+n>4200000)throw new IOException("下载长度不符。");
                        sink.Write(block,0,n);
                    }
                }
            }catch(Exception e){throw new IOException("获取工具失败，可按「先读我」下载官方 ZIP，再点「选择离线工具包」。"+e.Message);}
        }
        PackInfo.Require(path,PackInfo.ZipSha);
        note("工具校验通过。正在准备临时目录…");
        using(var z=ZipFile.OpenRead(path)){
            foreach(string file in new[]{PackInfo.Tool,"res/SekiroGameInfo.xml","res/SekiroDictionary.txt"}){
                var entry=z.GetEntry("UXM Selective Unpack 2.4.2.0/"+file);
                if(entry==null||entry.Length>18000000)throw new InvalidDataException("工具包不完整。");
                string target=Path.Combine(temp,file.Replace('/','\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));entry.ExtractToFile(target,false);
            }
        }
        PackInfo.Require(Path.Combine(temp,PackInfo.Tool),PackInfo.ToolSha);
    }
    public static void Prepare(string game,string offline,Action<string> note){
        CheckFiles();PackInfo.CheckGame(game);
        if(PackInfo.Complete(Full)){note("文件已就绪。再次打开无需下载或生成。");return;}
        if((Root+"\\").StartsWith(game+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("请把工坊移到游戏目录外再安装。");
        if(Process.GetProcessesByName("sekiro").Length>0)throw new IOException("请先正常退出游戏，再准备文件。");
        if(Root.Length>154)throw new IOException("请将工坊解压到路径较短的普通文件夹。");
        for(int i=0;i<7;i++){
            string dest=Path.Combine(Full,PackInfo.Output(i));
            if(File.Exists(dest))PackInfo.Require(dest,PackInfo.Expected[i]);
        }
        string temp=Path.Combine(Root,"SW4-Staging-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try{
            Tool(temp,offline,note);
            string helper=Path.Combine(temp,"Generator.exe");
            File.Copy(Path.Combine(Root,@"分享组件\生成组件.exe"),helper);
            File.Copy(Path.Combine(Root,@"分享组件\动作差分.sw4"),Path.Combine(temp,"actions.sw4"));
            var ps=new ProcessStartInfo(helper,Arg(game)){WorkingDirectory=temp,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)};
            string last="";
            using(var job=Process.Start(ps)){
                string s;
                while((s=job.StandardOutput.ReadLine())!=null){last=s;note(s);}
                job.WaitForExit();
                if(job.ExitCode!=0)throw new IOException("文件准备失败。"+last);
            }
            string generated=Path.Combine(temp,"generated");
            if(!PackInfo.Complete(generated))throw new InvalidDataException("临时结果未通过校验。");
            for(int i=0;i<7;i++){
                string rel=PackInfo.Output(i),dest=Path.Combine(Full,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                if(!File.Exists(dest))File.Move(Path.Combine(generated,rel),dest);
                PackInfo.Require(dest,PackInfo.Expected[i]);
            }
        }finally{PackInfo.Clean(temp,Root,"SW4-Staging-");}
        note("7 个文件全部校验通过。可以直接启动游戏，或复制启动选项。");
    }
}

internal sealed class Setup
{
    Window win;
    bool busy,ready;
    string zip="";
    T At<T>(string name) where T:class{return (T)win.FindName(name);}
    void Say(string message,bool failed=false){
        var box=At<TextBlock>("Status");box.Text=message;box.ToolTip=message;
        box.Foreground=(Brush)new BrushConverter().ConvertFromString(failed?"#FFB99D":"#94DFCE");
    }
    void Controls(bool waiting){
        busy=waiting;
        foreach(string n in new[]{"Go","Offline","Browse","Copy","Editor"})At<Button>(n).IsEnabled=!waiting;
        At<Button>("Offline").IsEnabled=!waiting&&!ready;
        At<TextBox>("Game").IsEnabled=!waiting;
        At<FrameworkElement>("Busy").Visibility=waiting?Visibility.Visible:Visibility.Collapsed;
        At<Button>("Go").Content=busy?"正在准备…":ready?"启动游戏":"准备游戏文件";
        At<TextBlock>("Tag").Text=ready?"已准备  ·  Steam  1.06":"Windows  ·  Steam  1.06";
    }
    async void Go(){
        if(busy)return;
        try{
            Controls(true);
            string game=Installer.DirectoryFor(At<TextBox>("Game").Text);
            if(ready&&PackInfo.Complete(Installer.Full)){
                Installer.CheckFiles();PackInfo.CheckGame(game);
                if(Process.GetProcessesByName("steam").Length==0)throw new IOException("请先登录 Steam。");
                if(Process.GetProcessesByName("sekiro").Length>0)throw new IOException("游戏已经运行。");
                Process.Start(new ProcessStartInfo(Path.Combine(Installer.Full,"SteamRumble.exe"),Installer.Arg(Path.Combine(game,"sekiro.exe"))){
                    WorkingDirectory=Installer.Full,UseShellExecute=false,CreateNoWindow=true});
                Say("已启动。请保留 Steam 运行。");return;
            }
            Say("正在核对游戏版本…");
            await Task.Run(()=>Installer.Prepare(game,zip,s=>win.Dispatcher.Invoke(new Action(()=>Say(s)))));
            ready=PackInfo.Complete(Installer.Full);
        }catch(Exception e){Say(e.Message,true);}
        finally{Controls(false);}
    }
    Setup(){
        using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("Setup.xaml"))win=(Window)XamlReader.Load(src);
        var area=SystemParameters.WorkArea;win.Width=Math.Min(806,area.Width-24);win.Height=Math.Min(661,area.Height-24);
        var field=At<TextBox>("Game");
        At<TextBox>("Command").Text=Installer.Command;
        At<Button>("Browse").Click+=delegate{
            var dlg=new OpenFileDialog{Title="选择 Steam 版只狼的 sekiro.exe",Filter="只狼|sekiro.exe",CheckFileExists=true};
            if(dlg.ShowDialog(win)==true)field.Text=Path.GetDirectoryName(dlg.FileName);
        };
        At<Button>("Offline").Click+=delegate{
            var dlg=new OpenFileDialog{Title="选择官方 UXM 工具 ZIP",Filter="UXM 2.4.2|*.zip",CheckFileExists=true};
            if(dlg.ShowDialog(win)==true){
                try{PackInfo.Require(dlg.FileName,PackInfo.ZipSha);zip=dlg.FileName;Say("离线工具已校验，点「准备游戏文件」继续。");}
                catch(Exception e){Say(e.Message,true);}
            }
        };
        At<Button>("Go").Click+=delegate{Go();};
        At<Button>("Editor").Click+=delegate{
            try{Process.Start(new ProcessStartInfo(Path.Combine(Installer.Root,"只狼触感工坊.exe")){WorkingDirectory=Installer.Root});}
            catch(Exception e){Say(e.Message,true);}
        };
        At<Button>("Copy").Click+=delegate{
            try{
                if(!ready){Say("请先点「准备游戏文件」，完成后再复制。");return;}
                Clipboard.SetText(Installer.Command);Say("已复制。请粘贴到 Steam → 只狼 → 属性 → 通用 → 启动选项。");
            }catch(Exception e){Say(e.Message,true);}
        };
        win.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(busy){Say("请等待准备完成，临时文件会自行清理。");e.Cancel=true;}
        };
        try{
            string auto=Installer.Find();field.Text=auto;
            Installer.CheckFiles();ready=PackInfo.Complete(Installer.Full);
            Say((String.IsNullOrEmpty(auto)?"请浏览并选择 sekiro.exe。":"已检测到 Steam 版《只狼》。")+(ready?"本机文件已准备完成。":"首次只需准备一次，准备完成后由你启动。"));
        }catch(Exception e){Say(e.Message,true);}
        Controls(false);
    }
    [STAThread]static int Main(string[] args){
        try{
            if(args.Length>0)try{Console.OutputEncoding=new UTF8Encoding(false);}catch(IOException){}
            if(args.Length>0&&args[0]=="--prepare"){
                string game=args.Length<2||args[1]=="auto"?Installer.Find():args[1];
                Installer.Prepare(Installer.DirectoryFor(game),args.Length>2?args[2]:null,Console.WriteLine);
                return PackInfo.Complete(Installer.Full)?0:1;
            }
            if(args.Length==1&&args[0]=="--verify"){
                Installer.CheckFiles();PackInfo.CheckGame(Installer.Find());return PackInfo.Complete(Installer.Full)?0:2;
            }
            var app=new Application();var setup=new Setup();
            if(args.Length==2&&args[0]=="--render"){
                var g=(FrameworkElement)setup.win.Content;
                g.Measure(new Size(784,610));g.Arrange(new Rect(0,0,784,610));g.UpdateLayout();
                var snap=new RenderTargetBitmap(784,610,96,96,PixelFormats.Pbgra32);snap.Render(g);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(snap));
                using(var file=File.Open(args[1],FileMode.CreateNew,FileAccess.Write))png.Save(file);
                return 0;
            }
            if(args.Length>0)return 2;
            bool first;
            using(var once=new Mutex(true,@"Local\SekiroWorkshopSetup4",out first)){
                if(!first){MessageBox.Show("安装器已经打开。");return 0;}
                return app.Run(setup.win);
            }
        }catch(Exception e){
            if(args.Length==0)MessageBox.Show(e.Message,"只狼触感工坊",MessageBoxButton.OK,MessageBoxImage.Warning);
            else Console.Error.WriteLine(e);
            return 1;
        }
    }
}
