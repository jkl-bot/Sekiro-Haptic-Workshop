using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;

// Developer-only. Match against the installed game's own unpacked container.
// A positive instruction copies source bytes, a negative instruction supplies
// new bytes. No complete game file is used as an installation fallback.
static class MakePatch
{
    const int Mask=(1<<21)-1;
    static int Bucket(byte[] b,int p){
        return (int)((BitConverter.ToUInt32(b,p)*2654435761U^BitConverter.ToUInt32(b,p+4)*2246822519U)>>11)&Mask;
    }
    static int Length(byte[] a,int x,byte[] b,int y,int best){
        int n=Math.Min(a.Length-x,b.Length-y);
        if(x<0||n<=best||a[x]!=b[y]||a[x+best]!=b[y+best])return 0;
        int i=0;while(i+8<=n&&BitConverter.ToInt64(a,x+i)==BitConverter.ToInt64(b,y+i))i+=8;
        while(i<n&&a[x+i]==b[y+i])i++;return i;
    }
    static void Generate(byte[] a,byte[] b,BinaryWriter w){
        int[] first=new int[Mask+1],next=new int[a.Length];
        for(int x=a.Length-8;x>=0;--x){
            int h=Bucket(a,x);next[x]=first[h];first[h]=x+1;
        }
        int start=0,y=0,delta=0,literal=0,max=0,copied=0;
        while(y<b.Length){
            int source=y+delta,best=Length(a,source,b,y,0);
            if(best<256&&y+8<=b.Length){
                int steps=0;
                for(int k=first[Bucket(b,y)]-1;k>=0&&steps++<54;k=next[k]-1){
                    int count=Length(a,k,b,y,best);
                    if(count>best){best=count;source=k;if(best>=512)break;}
                }
            }
            if(best<5){y++;continue;}
            if(y>start){literal+=y-start;max=Math.Max(max,y-start);w.Write(start-y);w.Write(b,start,y-start);}
            w.Write(best);w.Write(source);copied+=best;delta=source-y;y+=best;start=y;
        }
        if(y>start){literal+=y-start;max=Math.Max(max,y-start);w.Write(start-y);w.Write(b,start,y-start);}
        w.Write(0);
        Console.WriteLine("source={0} target={1} copied={2} literal={3} longest={4}",a.Length,b.Length,copied,literal,max);
        if(copied+literal!=b.Length||literal>b.Length/15||max>1024)throw new InvalidDataException("unexpected delta size");
    }
    static byte[] Hex(string hex){return Enumerable.Range(0,32).Select(i=>Convert.ToByte(hex.Substring(i*2,2),16)).ToArray();}
    static int Main(string[] args){
        using(var output=new BinaryWriter(new GZipStream(File.Create(args[1]),CompressionLevel.Optimal))){
            output.Write(0x34505753);output.Write(7);
            for(int i=0;i<7;i++){
                string prefix=Path.Combine(args[0],i.ToString());
                string[] words=File.ReadAllText(prefix+".spec").Split('|');
                if(words[3]!="DCX_KRAK")throw new InvalidDataException();
                byte[] a=File.ReadAllBytes(prefix+".raw"),b=File.ReadAllBytes(prefix+".edit");
                output.Write(Hex(words[1]));output.Write(Hex(words[2]));output.Write(a.Length);output.Write(b.Length);
                Generate(a,b,output);
            }
        }
        return 0;
    }
}
