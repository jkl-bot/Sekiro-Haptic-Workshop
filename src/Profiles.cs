using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Globalization;

// One bounded UTF-8 snapshot. The active file is the commit point for all
// vibration settings and both sticks. The separate legacy stick file remains
// readable by 3.9 and for migration. No external paths are accepted in data.
internal sealed class FeelProfile
{
    public readonly FeelSettings Feel;
    public readonly StickSettings Sticks;
    public readonly int Slot;
    public readonly string Name,Key;
    public const int MaxSlots=32;
    public FeelProfile(FeelSettings f,StickSettings s,int slot,string name){
        if(slot<1||slot>MaxSlots)throw new ArgumentException("配置编号超出范围");
        name=(name??"").Trim();
        if(name.Length==0||name.Length>18||name.Any(c=>Char.IsControl(c)||c=='='||c=='['||c==']'||Char.GetUnicodeCategory(c)==UnicodeCategory.Format))
            throw new ArgumentException("配置名需为 1 至 18 个字符，不含等号和方括号。");
        Slot=slot;Name=name;Feel=f.Copy();Sticks=s.Copy();
        Key=Hash(Body());
    }
    public FeelProfile Rename(int n,string text){return new FeelProfile(Feel,Sticks,n,text);}
    public static string Hash(string text){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");
    }
    string Body(){return Feel.Encode()+"\r\n"+Sticks.Encode()+"\r\n[Workshop4]\r\nSlot="+Slot+"\r\nName="+Name+"\r\n";}
    public string Document(){return Body()+"Revision="+Key+"\r\n";}
    public static FeelProfile Parse(string text){
        if(text==null||text.Length>12288)throw new InvalidDataException("配置文件太长。");
        var lines=text.Replace("\r","").Split('\n');
        int slot=0;string name=null,hash=null;
        foreach(var s in lines){
            if(s.StartsWith("Slot=",StringComparison.Ordinal))int.TryParse(s.Substring(5),out slot);
            if(s.StartsWith("Name=",StringComparison.Ordinal))name=s.Substring(5);
            if(s.StartsWith("Revision=",StringComparison.Ordinal))hash=s.Substring(9);
        }
        var result=new FeelProfile(FeelSettings.Parse(text),StickSettings.Parse(text),slot,name);
        if(hash!=result.Key||result.Document().Replace("\r","")!=text.Replace("\r",""))
            throw new InvalidDataException("配置不完整或已变更，请重新导出配置。");
        return result;
    }
    public static string ReadText(string file){
        using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            if(f.Length>16384)throw new InvalidDataException("配置文件过大。");
            using(var sr=new StreamReader(f,new UTF8Encoding(false,true)))return sr.ReadToEnd();
        }
    }
    public static FeelProfile Read(string file){return Parse(ReadText(file));}
    public static FeelProfile Current(string dir){
        string active=Path.Combine(dir,"DualSense.ini");
        string text=File.Exists(active)?ReadText(active):"";
        if(text.Contains("[Workshop4]"))return Parse(text);
        var f=FeelSettings.Parse(text);
        if(text.Length==0){f.SnapGates=true;f.For(Cue.Star).Point=f.For(Cue.Hook).Point=3;f.For(Cue.Star).Power=f.For(Cue.Hook).Power=7;}
        return new FeelProfile(f,StickSettings.Load(Path.Combine(dir,StickSettings.FileName)),1,"我的手感");
    }
    public static void Atomic(string path,string text,string backup=null){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var b=new UTF8Encoding(false,true).GetBytes(text);
                file.Write(b,0,b.Length);file.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,backup);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public void Save(string path){Atomic(path,Document());}
}

internal sealed class ProfileShelf
{
    public readonly string Root,Dir;
    public FeelProfile Active{get;private set;}
    public ProfileShelf(string root,bool create){
        Root=root;Dir=Path.Combine(root,"profiles");
        Active=FeelProfile.Current(root);
        if(!create)return;
        Directory.CreateDirectory(Dir);
        if(!File.Exists(PathFor(Active.Slot,false)))Active.Save(PathFor(Active.Slot,false));
        if(!File.Exists(Path.Combine(Dir,"initialized.v4"))){
            if(!File.Exists(PathFor(2,false))){
                var gentle=Active.Feel.Copy();gentle.Body=(gentle.Body*70+50)/100;
                new FeelProfile(gentle,Active.Sticks,2,"轻柔模式").Save(PathFor(2,false));
            }
            if(!File.Exists(PathFor(3,false)))Active.Rename(3,"调校备份").Save(PathFor(3,false));
            FeelProfile.Atomic(Path.Combine(Dir,"initialized.v4"),"4");
        }
    }
    public string PathFor(int id,bool draft){
        if(id<1||id>FeelProfile.MaxSlots)throw new ArgumentOutOfRangeException("id");
        return Path.Combine(Dir,id.ToString("00",CultureInfo.InvariantCulture)+(draft?".draft":".ini"));
    }
    public IEnumerable<FeelProfile> Items(){
        for(int j=1;j<=FeelProfile.MaxSlots;j++)if(File.Exists(PathFor(j,false)))yield return Load(j,false);
    }
    public bool HasDraft(int id){return File.Exists(PathFor(id,true));}
    public FeelProfile Load(int id,bool draft){
        var p=FeelProfile.Read(PathFor(id,draft&&HasDraft(id)));
        if(p.Slot!=id)throw new InvalidDataException("配置编号与文件不匹配。");
        return p;
    }
    public int Last(){
        string path=Path.Combine(Dir,"editing.txt");int id;
        if(File.Exists(path)&&int.TryParse(FeelProfile.ReadText(path),out id)&&id>=1&&id<=FeelProfile.MaxSlots&&File.Exists(PathFor(id,false)))return id;
        return Active.Slot;
    }
    public void Remember(int id){FeelProfile.Atomic(Path.Combine(Dir,"editing.txt"),id.ToString(CultureInfo.InvariantCulture));}
    public void Draft(FeelProfile p){
        if(Load(p.Slot,false).Key==p.Key)Discard(p.Slot);else p.Save(PathFor(p.Slot,true));
    }
    public void Discard(int id){string path=PathFor(id,true);if(File.Exists(path))File.Delete(path);}
    public FeelProfile Add(FeelProfile p,string name){
        if(Items().Any(v=>String.Equals(v.Name,name.Trim(),StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("已有同名配置，请换个名字。");
        for(int n=1;n<=FeelProfile.MaxSlots;n++){
            if(File.Exists(PathFor(n,false)))continue;
            var next=p.Rename(n,name);next.Save(PathFor(n,false));return next;
        }
        throw new InvalidOperationException("最多保存 32 套配置。");
    }
    public void Apply(FeelProfile p){
        string file=Path.Combine(Root,"DualSense.ini");
        string before=Path.Combine(Dir,"previous.ini");
        string slot=PathFor(p.Slot,false);
        string draft=p.Document();
        FeelProfile.Parse(draft);
        // No half-written live profile even when a write is interrupted.
        FeelProfile.Atomic(slot,draft);
        FeelProfile.Atomic(file,draft,before);
        Active=p;
        Discard(p.Slot);
        Remember(p.Slot);
        p.Sticks.Save(Path.Combine(Root,StickSettings.FileName));
    }
}
