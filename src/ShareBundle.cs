using System;
using System.IO;
using System.Text;
using System.IO.Compression;
using System.Collections.Generic;
using System.Security.Cryptography;

internal static class ShareBundle
{
    public static readonly string[] Files={
        "只狼触感工坊.exe","安装与启动.exe","先读我.txt",
        "Full/Rumble.exe","Full/SteamRumble.exe","Full/DualSenseHost.exe","Full/SekiroPS5.dll",
        "Full/full.me3","Full/dualsense.me3","分享组件/动作差分.sw4","分享组件/生成组件.exe",
        "runtime/me3-v0.14.0/bin/me3.exe","runtime/me3-v0.14.0/bin/me3-launcher.exe",
        "runtime/me3-v0.14.0/bin/me3_mod_host.dll","runtime/me3-v0.14.0/LICENSE-APACHE","runtime/me3-v0.14.0/LICENSE-MIT"
    };
    // An allowlist, never a recursive folder copy. Even an installation
    // containing saves, logs, other presets or generated archives exports
    // only the binaries, patch instructions and one normalized profile.
    static void Add(ZipArchive z,string rel,byte[] data,StringBuilder checks){
        var item=z.CreateEntry("SekiroWorkshop/"+rel,CompressionLevel.Optimal);
        item.LastWriteTime=new DateTimeOffset(2026,12,25,0,0,0,TimeSpan.Zero);
        using(var stream=item.Open())stream.Write(data,0,data.Length);
        if(checks!=null)using(var sha=SHA256.Create())checks.Append(BitConverter.ToString(sha.ComputeHash(data)).Replace("-","")).Append("  ").Append(rel).Append("\r\n");
    }
    public static void Make(string root,string dest,FeelProfile profile){
        var p=profile.Rename(1,"分享配置");p.Feel.Enabled=true;p=new FeelProfile(p.Feel,p.Sticks,1,p.Name);
        var enc=new UTF8Encoding(false);
        string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        if(Path.GetExtension(dest).ToLowerInvariant()!=".zip")throw new IOException("请选择 .zip 文件。");
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
            using(var z=new ZipArchive(stream,ZipArchiveMode.Create,false,Encoding.UTF8)){
                var checks=new StringBuilder();
                foreach(var rel in Files){
                    string name=Path.Combine(root,rel.Replace('/','\\'));
                    if(!File.Exists(name))throw new FileNotFoundException("未找到分享组件 "+rel);
                    var attr=File.GetAttributes(name);
                    if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("请使用原始文件 "+rel);
                    Add(z,rel,File.ReadAllBytes(name),checks);
                }
                Add(z,"Full/DualSense.ini",enc.GetBytes(p.Document()),checks);
                Add(z,"Full/DualSenseSticks.ini",enc.GetBytes(p.Sticks.Encode()),checks);
                // Fixed Xbox fallback. Personal Xbox settings are never copied.
                Add(z,"Full/Rumble.ini",enc.GetBytes("[Motors]\r\nController=-1\r\nStrength=200\r\nNormalLeft=46\r\nNormalRight=40\r\nNormalHold=78\r\nNormalMs=125\r\nItemLeft=50\r\nItemRight=47\r\nItemHold=96\r\nItemMs=150\r\nDeflectLeft=50\r\nDeflectRight=50\r\nDeflectHold=110\r\nDeflectMs=110\r\nHeavyLeft=50\r\nHeavyRight=50\r\nHeavyHold=168\r\nHeavyMs=168\r\nShurikenLeft=46\r\nShurikenRight=40\r\nShurikenHold=78\r\nShurikenMs=125\r\n"),checks);
                Add(z,"SHA256.txt",enc.GetBytes(checks.ToString()),null);
            }
            if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
internal static class ShareCommand
{
    static int Main(string[] args){
        if(args.Length!=2)return 1;
        ShareBundle.Make(args[0],args[1],FeelProfile.Current(Path.Combine(args[0],"Full")));
        return 0;
    }
}
