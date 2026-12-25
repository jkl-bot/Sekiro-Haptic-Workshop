"""Generate isolated DualSense action markers from local Sekiro 1.06 data.
Run after build.py in the same workspace. No game process or save is used.
"""
import csv
import sys
from MoveBuild import mark_motion, END
from pathlib import Path
from collections import Counter
from build import (binder, get, s, records, effects, animation_headers, decoded,
                   add_events, DEFLECTS, FIRST)

TAGS={5:"手里剑出手",6:"钩爪发射",7:"钩绳收紧",8:"投掷道具",9:"义手发动",
      10:"道具起手",11:"手里剑起手",12:"钩爪起手",13:"义手起手",14:"非完美招架",15:"手里剑蓄力",16:"空中摆荡",17:"钩索离开"}
# Only reaction animations. Exclude block posture, wind-ups, falls, landings,
# looping reactions and guard breaks. A normal hit and a well timed deflection
# use distinct families even if the incoming attack has the same strength.
GUARDS={"a50.tae":{i-10000 for i in DEFLECTS["a50.tae"]}|{120103,120104,120105,120203,120204,120205},
        "a76.tae":{405200,405210,405230,405231,421200,421210}}

def defenses(name,clean,track):
    weak,perfect=GUARDS[name],DEFLECTS[name]
    assert not weak & perfect
    both=weak|perfect
    original=animation_headers(clean)
    modified=add_events(clean,both,guards=weak)
    assert animation_headers(modified)==original
    for k in sorted(both):
        h=original[k]
        tag=FIRST+14 if k in weak else FIRST+3
        old=list(events(clean,h))
        ev=list(events(modified,h))
        assert ev[:-1]==old and ev[-1][0]==67 and ev[-1][1]==0 and ev[-1][2][0]==tag
        if k in weak: assert not any(t==67 and v[0]==380010 for t,ms,v in old)
        track.append((name,k,"非完美招架" if k in weak else "完美招架",0,"guard" if k in weak else "deflect",tag))
    return modified



def events(b, head):
    ev,_=decoded(b,head)
    for kind,flags,start,end,payload in ev:
        yield (kind,round(s.unpack("<f",start)[0]*1000),
               get(payload,str(len(payload)//4)+"i",0))


def plan(group,anim,ev):
    # Each variant of a projectile shares one start time. Emit once even when
    # the engine has multiple level- or unlock-dependent behavior references.
    if group==70:
        shots={t for kind,t,vals in ev if kind in (2,4) and len(vals)>=3 and
               vals[0]==2 and 100<=vals[2]<=174}
        if shots:
            assert len(shots)==1 and anim not in (400900,400950,403900,410000)
            when=shots.pop()
            assert any(e==67 and v[0]==30500 and 98<=when-t<=102 for e,t,v in ev)
            pre=[t for e,t,v in ev if e==67 and v[0]==30500 and 98<=when-t<=102]
            assert len(pre)==1
            return [(11,0,"start"),(15,pre[0],"67/30500"),(5,when,"2/4")]
    if 71<=group<=79:
        for kind,t,v in ev:
            if kind==67 and v[0]==30500:
                return ([(13,0,"start")] if t else [])+[(9,t,"67/30500")]
    if group==0 and 202000<=anim<203000:
        if anim==202020:
            assert any(e==155 and t==0 and v[0]==19 for e,t,v in ev)
            return [(16,0,"Wire Move")]
        if anim in (202035,202045):
            return [(17,0,"end of travel")]
        for kind,t,v in ev:
            if kind==900:return [(12,0,"start"),(6,t,"900")]
            if kind==901:
                # Separate the pull from the airborne part of the same track.
                # 920/1100 is co-located with the change of 155 state to 18
                # or follows that change on the upper-slope variant.
                transit=[u for a,u,x in ev if a==920 and x[0]==1100]
                assert len(transit)==1 and 150<=transit[0]-t<=680
                assert any(e==155 and u<=transit[0] and x[0]==18 for e,u,x in ev)
                return [(7,t,"901"),(16,transit[0],"920/1100 + 155/18")]
    if group==0 and anim//100 in (2514,2522,2518):
        for kind,t,v in ev:
            if kind==65:return [(10,0,"start"),(8,t,"65")]
    return []


def main(out):
    if not __debug__:raise RuntimeError("Assertions required")
    out.mkdir(exist_ok=True,parents=True)
    src=Path("patched")
    prm=binder("game/param/gameparam/gameparam.parambnd","612104fb65b5cce5603378dcd4fc78beb227f7f4985c8aed824979b977a913a0")
    ani=binder("game/chr/c0000.anibnd","aeae48f5220adda9680ca3c54e77dbc1d34c6ef0a3fcd40ee3073692e8c99974")
    old=(src/"SpEffectParam.param").read_bytes()
    new=effects(prm["SpEffectParam.param"],range(FIRST+5,END))
    before,after=records(old,1088),records(new,1088)
    assert len(after)==3096+END-FIRST and len(before)==3101
    for key,p in before.items():
        assert old[p:p+1088]==new[after[key]:after[key]+1088]
    for key in range(5,END-FIRST):
        pos=after[FIRST+key]
        assert new[pos:pos+1088]==new[after[FIRST+2]:after[FIRST+2]+1088]
    (out/"SpEffectParam.param").write_bytes(new)
    for name in ("AtkParam_Pc.param","Bullet.param","a50.tae"):
        (out/name).write_bytes((src/name).read_bytes())
    track=[]
    (out/"a50.tae").write_bytes(defenses("a50.tae",ani["a50.tae"],track))
    changes=[]
    for g in [0]+list(range(70,80)):
        name=f"a{g:02d}.tae"
        b=ani[name]
        if name in DEFLECTS:
            assert add_events(b,DEFLECTS[name])==(src/name).read_bytes()
            b=defenses(name,b,track)
        heads=animation_headers(b)
        times=[{},{},{}]
        for anim,head in heads.items():
            plan_for_anim=plan(g,anim,list(events(b,head)))
            _,_,t,_,_,_,nt=get(b,"4Q3I",head)
            values=[round(x*1000) for x in get(b,f"{nt}f",t)]
            for idx,(tag,ms,anchor) in enumerate(plan_for_anim):
                assert values.count(ms)==1
                times[idx][anim]=(FIRST+tag,values.index(ms))
                changes.append((name,anim,TAGS[tag],ms,anchor,FIRST+tag))
        mod=b
        for markers in times:
            if markers:mod=add_events(mod,set(markers),markers)
        assert heads==animation_headers(mod)
        for anim,head in heads.items():
            base,tr=decoded(b,head)
            now,tr2=decoded(mod,head)
            extra=[a[anim] for a in times if anim in a]
            assert now[:len(base)]==base and tr2[:len(tr)]==tr
            assert len(now)==len(base)+len(extra)
            assert len(tr2)==len(tr)+len(extra)
            for i,(tag,idx) in enumerate(extra):
                e=now[len(base)+i]
                assert e[0]==67 and get(e[-1],"i",0)[0]==tag
                assert tr2[len(tr)+i][1]==[len(base)+i]
        (out/name).write_bytes(mod)
    assert Counter(row[4] for row in track)=={"guard":39,"deflect":29}
    print("Verified guard and deflect markers:",len(track))
    counts=Counter(row[-1]-FIRST for row in changes)
    assert counts=={5:17,6:6,7:9,8:13,9:66,10:13,11:17,12:6,13:61,15:17,16:10,17:2}, counts
    print("Verified new TAE events:",len(changes),dict(sorted(counts.items())))
    with (out/"ActionMap.csv").open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.writer(f)
        w.writerow(["TAE","动作编号","触觉事件","相对时间(毫秒)","原始事件","标记ID"])
        w.writerows(changes)
        w.writerows(track)
    mark_motion(ani,out)

if __name__=="__main__":
    main(Path(sys.argv[1]))
