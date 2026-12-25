using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

// Both the setup window and its staging worker check the retail build.
// All output paths are fixed, never parsed from the patch file.
internal static class PackInfo
{
    public const string GameSha="637ACA527538C0EC6E1F136C8ED66046E95DFBDBB1F51926E134D9916398B856";
    public const string OodleSha="988E8226D129B03011A96F51B476E86D38C0C3E817266375A78A7CF3B85D93C4";
    public const string PatchSha="C8E700678E601749F6016BD9E85489DA1EB802BF58F7A4C4C5E2CADBEFADBD7D";
    public const string ToolSha="B9C7397E3530160A6EDA53E4438B75C1C6D1C47B70A503001FF55CD1175B0764";
    public const string ToolZip="UXM.Selective.Unpack.2.4.2.0.zip";
    public const string ZipSha="F190D4C1C2CC545644D5755F2FD2035F2F0443C0CE51C92EB3777450BC006AB9";
    public const string ZipUrl="https://github.com/Nordgaren/UXM-Selective-Unpack/releases/download/2.4.2/"+ToolZip;
    public const string Tool="UXM Selective Unpack.exe";
    public const string Oodle="oo2core_6_win64.dll";
    public static readonly string[] Rel={@"chr\c0000.anibnd.dcx",@"param\gameparam\gameparam.parambnd.dcx",
        @"menu\hi\01_common.sblytbnd.dcx",@"menu\low\01_common.sblytbnd.dcx",@"other\default.rumblebnd.dcx"};
    public static readonly string[] Expected={
        "D0920EE7D24B73D5E9914B908AB62BC9371F34A4ABCC5DA59BB283D1C5AEE307",
        "CFD09331F62F7B88D0D1EEA3F8D9053E2C65CB642A8B4112DEEE436B088BF7C8",
        "D36D3759A1F1747A4C585EED0C545A7EF35A625EB8D8EF49DD606583B1DF02EF",
        "E194DDEEF5494CE5DD260D2E4259A1F3E74AAC1CA07B880C27FAAE04D220A82A",
        "8657E61A1C81BE916FDA907B27B438B7E0ACE4D22BADA7B85656237B6DD495FE",
        "5FB3932CEADFAD6585AB3AFFEB8ABFC12B7D847B171018FD9C726F4C14C58646",
        "53BA79833FB56025FE2C833B03C6127185DCF0CDC473897360799071BD1D7F00"
    };
    public static string Output(int i){return Path.Combine(i<5?"dualsense":"data",Rel[i%5]);}
    public static string Hex(byte[] data){return BitConverter.ToString(data).Replace("-","");}
    public static string Sha(string file){
        using(var f=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create())return Hex(sha.ComputeHash(f));
    }
    public static void Require(string file,string expected){
        if(!File.Exists(file))throw new FileNotFoundException("缺少 "+Path.GetFileName(file));
        if(!String.Equals(Sha(file),expected,StringComparison.Ordinal))
            throw new InvalidDataException("文件不匹配，请核实版本或重新下载。"+Path.GetFileName(file));
    }
    public static void CheckGame(string game){
        Require(Path.Combine(game,"sekiro.exe"),GameSha);
        Require(Path.Combine(game,Oodle),OodleSha);
        for(int i=1;i<=5;i++)foreach(string ext in new[]{"bdt","bhd"}){
            string f="Data"+i+"."+ext;
            if(!File.Exists(Path.Combine(game,f)))throw new FileNotFoundException("游戏缺少 "+f);
        }
    }
    public static bool Complete(string full){
        for(int i=0;i<7;i++){
            string path=Path.Combine(full,Output(i));
            if(!File.Exists(path)||Sha(path)!=Expected[i])return false;
        }
        return true;
    }
    // Only temporary directories created by this installer are cleaned up.
    // Refuse nested links and any directory outside the expected parent.
    public static void Clean(string owned,string parent,string prefix){
        string child=Path.GetFullPath(owned).TrimEnd('\\');
        string name=Path.GetFileName(child);Guid nonce;
        if(!String.Equals(Path.GetDirectoryName(child).TrimEnd('\\'),Path.GetFullPath(parent).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
           ||!name.StartsWith(prefix,StringComparison.Ordinal)||!Guid.TryParseExact(name.Substring(prefix.Length),"N",out nonce))throw new IOException("临时目录校验失败。");
        if(Directory.Exists(child))RemoveOwned(child,child+"\\");
    }
    static void RemoveOwned(string current,string root){
        if(!Path.GetFullPath(current+"\\").StartsWith(root,StringComparison.OrdinalIgnoreCase)||
           (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new IOException("请检查临时目录。");
        foreach(string file in Directory.GetFiles(current))File.Delete(file);
        foreach(string dir in Directory.GetDirectories(current))RemoveOwned(dir,root);
        Directory.Delete(current,false);
    }
}
