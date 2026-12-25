using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;

// Run in a private staging directory. The official UXM selective unpack
// operation is restricted to five entries. Its patch operation is never used.
// The game is not launched. No file is installed in the game directory.
internal static class PrepareAssets
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateHardLink(string link,string file,IntPtr reserved);
    static readonly string Local=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string[] dirs={"chr",@"param\gameparam",@"menu\hi",@"menu\low","other"};
    static void LinkOrCopy(string original,string to){
        if(CreateHardLink(to,original,IntPtr.Zero))return;
        if(new DriveInfo(Path.GetPathRoot(to)).AvailableFreeSpace<new FileInfo(original).Length+200000000)
            throw new IOException("游戏磁盘不支持硬链接，临时空间不足。请在 NTFS 磁盘上安装。");
        File.Copy(original,to,false);
    }
    static void Stage(string game,string dir,List<FileStream> held){
        // FileShare.Read explicitly denies write access for the entire import.
        var names=new List<string>{"sekiro.exe",PackInfo.Oodle};
        for(int i=1;i<=5;i++){names.Add("Data"+i+".bhd");names.Add("Data"+i+".bdt");}
        foreach(var name in names){
            string src=Path.Combine(game,name);
            var lockFile=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read);held.Add(lockFile);
            LinkOrCopy(src,Path.Combine(dir,name));
        }
    }
    static Type ReadOriginals(string temp){
        string tool=Path.Combine(Local,PackInfo.Tool);
        PackInfo.Require(tool,PackInfo.ToolSha);
        PackInfo.Require(Path.Combine(Local,@"res\SekiroDictionary.txt"),"AA89021B1B9DF099742E3D623F44189D6C73B735650293D7A3F0B8A01D5B545F");
        PackInfo.Require(Path.Combine(Local,@"res\SekiroGameInfo.xml"),"CCB663923A14283FF958DEF47917E05C627FE7477030D13F9007062DF07B3FE3");
        var lib=Assembly.LoadFrom(tool);
        var selected=(List<string>)lib.GetType("UXM.FormFileView",true).GetField("SelectedFiles").GetValue(null);
        SynchronizationContext.SetSynchronizationContext(null);
        selected.Clear();foreach(var rel in PackInfo.Rel)selected.Add("/"+rel.Replace('\\','/'));
        var unpack=lib.GetType("UXM.ArchiveUnpacker",true);
        unpack.GetMethod("SetSkip").Invoke(null,new object[]{true});
        if(selected.Count!=5||!(bool)unpack.GetProperty("Skip").GetValue(null,null))throw new IOException("未能限定生成范围。");
        var call=unpack.GetMethod("Unpack");
        Type reportType=call.GetParameters()[1].ParameterType.GetGenericArguments()[0];
        var progress=Activator.CreateInstance(typeof(Progress<>).MakeGenericType(reportType));
        string message=(string)call.Invoke(null,new object[]{Path.Combine(temp,"sekiro.exe"),progress,CancellationToken.None});
        if(!String.IsNullOrWhiteSpace(message))throw new InvalidDataException(message);
        foreach(var file in PackInfo.Rel)if(!File.Exists(Path.Combine(temp,file)))throw new FileNotFoundException("未能读取游戏资源 "+file);
        return lib.GetType("UXM.Util").GetMethod("GetBHD5Game").ReturnType.Assembly.GetType("SoulsFormats.DCX",true);
    }
    static byte[] Transform(BinaryReader rd,byte[] source,int length){
        if(length<=0||length>16000000)throw new InvalidDataException("输出长度错误。");
        byte[] result=new byte[length];int pos=0;
        for(;;){
            int n=rd.ReadInt32();if(n==0)break;
            if(n>0){
                int src=rd.ReadInt32();
                if(src<0||src>source.Length-n||pos>length-n)throw new InvalidDataException("来源范围有误。");
                Buffer.BlockCopy(source,src,result,pos,n);pos+=n;
            }else{
                if(n< -1024||pos>length+n)throw new InvalidDataException("改动长度错误。");
                byte[] data=rd.ReadBytes(-n);if(data.Length!=-n)throw new EndOfStreamException();
                Buffer.BlockCopy(data,0,result,pos,-n);pos-=n;
            }
        }
        if(pos!=length)throw new InvalidDataException("生成数据不完整。");
        return result;
    }
    static void Build(Type dcx,string original,string stage,string patch){
        var type=dcx.GetNestedType("Type");var codec=Enum.Parse(type,"DCX_KRAK");
        var decode=dcx.GetMethod("Decompress",new[]{typeof(string)});
        var encode=dcx.GetMethod("Compress",new[]{typeof(byte[]),type,typeof(string)});
        using(var input=new BinaryReader(new GZipStream(File.OpenRead(patch),CompressionMode.Decompress))){
            if(input.ReadInt32()!=0x34505753||input.ReadInt32()!=7)throw new InvalidDataException("包版本错误。");
            for(int i=0;i<7;i++){
                var src=Path.Combine(original,PackInfo.Rel[i%5]);var dest=Path.Combine(stage,PackInfo.Output(i));
                PackInfo.Require(src,PackInfo.Hex(input.ReadBytes(32)));
                if(PackInfo.Hex(input.ReadBytes(32))!=PackInfo.Expected[i])throw new InvalidDataException("目标版本错误。");
                int size=input.ReadInt32(),wanted=input.ReadInt32();
                byte[] baseBytes=(byte[])decode.Invoke(null,new object[]{src});
                if(baseBytes.Length!=size)throw new InvalidDataException("本机游戏数据不匹配。");
                byte[] result=Transform(input,baseBytes,wanted);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                encode.Invoke(null,new object[]{result,codec,dest});
                PackInfo.Require(dest,PackInfo.Expected[i]);
                Console.WriteLine("OK "+(i+1)+"/7  "+PackInfo.Output(i));
            }
        }
    }
    [STAThread]static int Main(string[] args){
        if(args.Length!=1)return 2;
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        string game=Path.GetFullPath(args[0]).TrimEnd('\\');
        string parent=Path.GetDirectoryName(game);
        string temp=null;
        var held=new List<FileStream>();
        try{
            Directory.SetCurrentDirectory(Local);
            string patch=Path.Combine(Local,"actions.sw4");
            PackInfo.Require(patch,PackInfo.PatchSha);
            PackInfo.CheckGame(game);
            string name="SekiroWorkshop-temp-"+Guid.NewGuid().ToString("N");
            if(String.Equals(Path.GetPathRoot(Local),Path.GetPathRoot(game),StringComparison.OrdinalIgnoreCase))
                parent=Local;
            try{temp=Directory.CreateDirectory(Path.Combine(parent,name)).FullName;}
            catch(UnauthorizedAccessException){parent=Local;temp=Directory.CreateDirectory(Path.Combine(parent,name)).FullName;}
            Stage(game,temp,held);
            File.Copy(Path.Combine(game,PackInfo.Oodle),Path.Combine(Local,PackInfo.Oodle),false);
            PackInfo.Require(Path.Combine(Local,PackInfo.Oodle),PackInfo.OodleSha);
            Console.WriteLine("正在读取本机游戏的 5 项素材");
            var format=ReadOriginals(temp);
            Console.WriteLine("正在生成触感文件");
            Build(format,temp,Path.Combine(Local,"generated"),patch);
            return 0;
        }catch(Exception e){Console.WriteLine("ERROR "+e.GetBaseException().Message);return 1;}
        finally{
            foreach(var h in held)h.Dispose();
            try{if(temp!=null)PackInfo.Clean(temp,parent,"SekiroWorkshop-temp-");}
            catch(Exception e){Console.WriteLine("WARN 临时目录清理失败 "+temp+" "+e.Message);}
        }
    }
}
