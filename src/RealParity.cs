using System;
using System.IO;
using System.Reflection;
class RealParity {
    static byte[] Samples(Assembly a,string ini,string cue,bool alsoTriggers,int variant=0){
        var settings=a.GetType("FeelSettings");
        var bank=a.GetType("FeelBank");
        var kind=a.GetType("Cue");
        var tag=Enum.Parse(kind,cue);
        var cfg=settings.GetMethod("Read").Invoke(null,new object[]{ini});
        object instance=Activator.CreateInstance(bank,new object[]{null,cfg});
        var v=a.GetType("SenseFrame");
        var rel=bank.GetMethod("Release",variant==0?new Type[]{kind,typeof(int)}:new Type[]{kind,typeof(int),typeof(int)});
        Func<int,object> sample=t=>rel.Invoke(instance,variant==0?new object[]{tag,t}:new object[]{tag,t,variant});
        object frame=sample(0);
        var grip=a.GetType("Grip");
        var render=grip.GetMethod("Render",new Type[]{kind,typeof(int),typeof(int),a.GetType("Tuning")});
        var x=(float[])render.Invoke(null,new object[]{tag,v.GetField("Gain").GetValue(frame),v.GetField("Shape").GetValue(frame),v.GetField("Tune").GetValue(frame)});
        int ms=x.Length/192;
        var result=new byte[x.Length*4+(alsoTriggers?48*ms:0)];
        Buffer.BlockCopy(x,0,result,0,x.Length*4);
        if(alsoTriggers){
            var fill=a.GetType("SenseWire").GetMethod("Fill");
            for(int t=0;t<ms;t++){
                var bytes=new byte[48];
                object slice=sample(t);
                fill.Invoke(null,new object[]{bytes,false,true,0,slice});
                Buffer.BlockCopy(bytes,0,result,x.Length*4+t*48,48);
            }
        }
        return result;
    }
    static int Main(string[] p) {
        if(p.Length!=3)throw new ArgumentException("Studio.exe DualSenseHost.exe DualSense.ini");
        var b=Assembly.LoadFile(p[0]);var c=Assembly.LoadFile(p[1]);
        int all=0,count=0;
        foreach(string k in Enum.GetNames(b.GetType("Cue"))){
            var y=Samples(b,p[2],k,true);
            var z=Samples(c,p[2],k,true);
            if(y.Length!=z.Length)throw new Exception(k+" length");
            for(int j=0;j<y.Length;j++)if(y[j]!=z[j])throw new Exception(k+" sample "+j);
            all++;count+=y.Length;
        }
        if(all!=24)throw new Exception("unexpected cue count");
        Console.WriteLine("PASS editor vs game: {0} base cues, {1} sample and command bytes.",all,count);
        if(Enum.IsDefined(b.GetType("Cue"),"Land")){
            int num=0,total=0;
            foreach(string key in new[]{"Walk","Run","Sneak","Climb","Finish","Land"}){
                int[] shapes=key=="Land"?new int[77]:key=="Run"?new[]{1,-1,2,-2,3,-3}:
                   key=="Climb"?new[]{1,-1,2,3,4,-4}:key=="Finish"?new[]{1,2}:new[]{1,-1};
                if(key=="Land")for(int j=0;j<shapes.Length;j++)shapes[j]=24+j;
                foreach(int form in shapes){
                    var u=Samples(b,p[2],key,true,form);var v=Samples(c,p[2],key,true,form);
                    if(u.Length!=v.Length)throw new Exception("editor / game "+key+" span");
                    for(int j=0;j<u.Length;j++)if(u[j]!=v[j])throw new Exception("editor / game "+key+" sample "+j);
                    total+=u.Length;num++;
                }
            }
            Console.WriteLine("PASS editor vs game: {0} alternate shapes, all landing strengths and motion sides, {1} sample and command bytes.",num,total);
        }
        return 0;
    }
}
