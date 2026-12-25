"""Add player-only contact cues to the local DualSense overlay.
Keep extraction, the original game, and the Xbox overlay untouched.
"""
import csv, re
from collections import Counter, defaultdict
from build import FIRST, add_events, animation_headers, get, decoded, s

LABELS = ['走路左脚','走路右脚','起跑左脚','起跑右脚','跑步左脚','跑步右脚',
          '蹲行左脚','蹲行右脚','换抓左手','换抓右手','双手抓稳','攀上边缘',
          '贴墙向左','贴墙向右','忍杀刺入','忍杀衔接','冲刺左脚','冲刺右脚']
AIR_LABELS=['起跳','离地追踪','着地','翻上站稳','重落地','钩爪着地']
PULL_LABELS=['忍杀拔刀']
UTILITY=['喝药葫芦','切换忍具']
END = FIRST+18+len(LABELS)+len(AIR_LABELS)+len(PULL_LABELS)+len(UTILITY)

def airborne(g,k,ev):
    # Player movement only. A jump input / a landing *preparation* has no
    # contact. Use the first actual foot pair in the landing action, including
    # transitions directly into a walk/run and the alternate weapon sheet.
    if g not in (0,10):return []
    if g==0:
        if k in (217500,217600):
            if k==217500:
                at=min(u for t,u,v in ev if t==112 and v[1] in (5,6) and u>=500)
                return [(39,at,'112/foot')]
            at=max(u for t,u,v in ev if t==128 and v[:2]==(8,2001))
            return [(39,at,'128/2001')]
        if k in (200000,200010,200100,200110,201030,201050,201055,217520,217620,
                 192400,192410,201430,226120,202045):
            at=[u for t,u,v in ev if t==155 and v[0] in (11,19)]
            if at:return [(37,min(at),'155/air')]
        if 201010<=k<=201987 or 213110<=k<=213115 or k in (226110,226111):
            kicks=sorted((u,v[0]) for t,u,v in ev if t==920)
            if kicks:return [(36,kicks[0][0],f'920/{kicks[0][1]}')]
    walk=k//10 in (11,12,41,42,511,541) and k%10<=3
    heavy=k in (200021,200121,192420,201440)
    if not (walk or heavy or k in (200020,200120,201040,201045,201640,202035,226130)
            or 201140<=k<=201147):return []
    touch=[u for t,u,v in ev if t==307 and v[1:3]==(4,211)]
    assert touch==[0],(g,k,touch)
    feet=[u for t,u,v in ev if t==792 and v[0] in (21,31) and v[1] in (5,6)]
    # Crouch blends and the ageing animation use an explicit ground switch
    # but no dedicated foot particle. Do not wait for the *next* walking step.
    return [(41 if k==202035 else 40 if heavy else 38,min(feet) if feet else 0,
             '792/landing' if feet else '307/211')]

def steps(k, ev):
    # 112 and 792 carry the left/right contact dummy. Drop simultaneous
    # free-fall landing pairs and any pre-roll before the first valid footfall.
    cover=21102<=k<=21603 or k in (218111,218112)
    walk=100<=k<=303 or k in (23200,23300)
    run=400<=k<=603
    sprint=1151<=k<=1514 or 24100<=k<=24300
    crouch=5100<=k<=5603
    if not (cover or walk or run or sprint or crouch):return []
    steps=sorted((ms,t,v[1]) for t,ms,v in ev if t in (112,792) and v[1] in (5,6) and ms>=0)
    times=Counter(ms for ms,_,_ in steps)
    result=[]
    for ms,kind,foot in steps:
        if times[ms]!=1 or (kind==792 and any(t==792 and m==ms and x[0] in (21,31) for t,m,x in ev)):continue
        if k//10 in (11,12,41,42,511,541) and ms<=108:continue
        if result and ms-result[-1][1]<105:continue
        family=30 if cover else 24 if crouch else 18 if walk else 34 if sprint else 22
        if not result and (400<=k<=403 or 1151<=k<=1154 or k==24100):family=20
        result.append((family+foot-5,ms,f"{kind}/foot {foot}"))
    return result

def anchors(g,k,ev):
    if g in (0,10):
        if (20102<=k<=20433 or 217100<=k<=217232):
            points=sorted((u,v[2]) for t,u,v in ev if t==307 and v[1]==4 and v[2] in (285,286))
            out=[]
            # Hand IK and attachment events. In normal left traversals 286
            # leads, and in right traversals 285 leads. Merge simultaneous
            # two-hand catches so one hand cannot truncate the other.
            while points:
                u,side=points.pop(0)
                if points and points[0][1]!=side and points[0][0]-u<=45:
                    points.pop(0);out.append((28,u,"307/285+286"))
                else:out.append((26 if side==286 else 27,u,f"307/{side}"))
            return out
        if k in (217500,217600):
            return [(29,u,f"128/{v[1]}") for t,u,v in ev if t==128 and v[0]==1 and v[1] in (6501,6504)]
        if k in (201300,201301,201302,201303,201304,201305,201350):
            wall=sorted(u for t,u,v in ev if t==307 and v[1]==4 and v[2] in (280,281))
            if wall:return [(28,wall[0],"307/wall 280-281")]
        return steps(k,ev)
    if g>=200 and 510000<=k<520000:
        # Player-side paired attacks. Exclude throw attempts (50xxxx),
        # enemy grabs and death/revival (60xxxx, 61xxxx). Paired contact
        # 992 and effect 9240 frequently coincide: emit exactly one at that time.
        strikes={u for t,u,v in ev if t==1 and v[0]==0 and v[2]==992}
        finals={u for t,u,v in ev if t==67 and v[0]==9240}
        if not strikes and not finals:return []
        assert len(finals)<=1 and (not finals or not strikes or finals<=strikes)
        main=next(iter(finals)) if finals else max(strikes)
        return [(32 if u==main else 33,u,"67/9240" if u in finals else "1/992")
                for u in sorted(strikes|finals) if u==main or abs(u-main)>240]
    return []

def timeline(b,head):
    ev,tr=decoded(b,head)
    rows=[(kind,round(s.unpack("<f",start)[0]*1000),get(p,str(len(p)//4)+"i",0)) for kind,flags,start,end,p in ev]
    return rows

def blade_out(b,head,ev,plan):
    # 417x is an action cue, not a guarantee that every paired animation has
    # a separate draw. Use the later sword trail where available. For short
    # or unusual branches choose an existing sample near the normal 14-frame
    # recovery. Keeping this in the action means a cancelled branch stays quiet.
    main=next((u for i,u,_ in plan if i==32),None)
    if main is None:return []
    _,_,t,_,_,_,nt=get(b,'4Q3I',head)
    times=[round(v*1000) for v in get(b,f'{nt}f',t)][:-1]
    def clear(u):
        return u>=main+200 and all(abs(u-a)>=200 for _,a,_ in plan)
    times=set(u for u in times if clear(u))
    hits=[]
    for kind,u,v in ev:
        if u not in times or u>main+2900:continue
        if kind==128 and v[0]==1 and 4170<=v[1]<=4177:
            hits.append((u,0,f'128/{v[1]}'))
        if kind==117 and v[0]==15:
            hits.append((u,1,'117/15'))
        if kind==936 and v[0]==15:
            hits.append((u,2,'936/15'))
    if hits:
        # Motion effects can start a few frames before the matching contact.
        first=min(hits)[0]
        u,index,name=min((x for x in hits if x[0]-first<250),key=lambda x:(x[1],x[0]))
        return [(42,u,name)]
    near=min((u for u in times if u<=main+830),key=lambda u:(abs(u-main-467),u))
    return [(42,near,'recovery frame')]

def utility(g,k,ev):
    if g!=0:return []
    if k in (250000,250001,250010,250011,250030,250031,250040,250041):
        # 65 consumes the item; the corresponding gourd use event is 114.
        # Empty/failed, wind-up, powder, rice, pellets and buffs don't qualify.
        take=[u for t,u,v in ev if t==65 and v[0]==2]
        effect=[u for t,u,v in ev if t==114 and v[1]==131072 and v[2] in (2,4)]
        assert take==effect==[300 if k%10 else 700], (g,k,take,effect)
        return [(43,take[0],'65/2 + 114/gourd')]
    if k==412090:
        # One successful sub-weapon change animation. Do not use 299029
        # (request input) or the shared dive expand effect 100359 alone.
        latch=[u for t,u,v in ev if t==33]
        assert latch==[0] and any(t==67 and v[0]==100359 for t,u,v in ev)
        return [(44,latch[0],'33/swap + 67/100359')]
    return []

def mark_motion(ani,out):
    rows=[];stats=Counter()
    for name,original in sorted(ani.items()):
        if not re.fullmatch(r"a[0-9]+\.tae",name):continue
        g=int(name[1:-4])
        if g not in (0,10) and not 200<=g<=250:continue
        b=(out/name).read_bytes() if g==0 else original
        h=animation_headers(b)
        todo={}
        for k,p in h.items():
            ev=timeline(b,p)
            base=anchors(g,k,ev)
            todo[k]=base+airborne(g,k,ev)+blade_out(b,p,ev,base)+utility(g,k,ev)
        todo={k:r for k,r in todo.items() if r}
        if not todo:continue
        # All new start times are existing time samples. Recompute their
        # indices on each pass as an earlier marker may add one endpoint.
        mod=b
        for turn in range(max(map(len,todo.values()))):
            active={}
            for k,plan in todo.items():
                if len(plan)<=turn:continue
                tag,ms,source=plan[turn]
                _,_,t,_,_,_,nt=get(mod,"4Q3I",h[k])
                vals=[round(x*1000) for x in get(mod,f"{nt}f",t)]
                assert vals.count(ms)==1 and ms!=vals[-1] and ms>=0,(name,k,tag,ms,vals)
                active[k]=(FIRST+tag,vals.index(ms))
                rows.append((name,k,(LABELS+AIR_LABELS+PULL_LABELS+UTILITY)[tag-18],ms,source,FIRST+tag))
                stats[tag]+=1
            mod=add_events(mod,set(active),active)
        assert animation_headers(mod)==h
        for k,p in h.items():
            base,tracks=decoded(b,p);after,tr=decoded(mod,p)
            assert after[:len(base)]==base and tr[:len(tracks)]==tracks
            delta=todo.get(k,[])
            assert len(after)==len(base)+len(delta) and len(tr)==len(tracks)+len(delta)
            for j,(tag,ms,_) in enumerate(delta):
                event=after[len(base)+j]
                assert event[0]==67 and get(event[-1],"i",0)[0]==FIRST+tag
                a,z=[s.unpack("<f",v)[0] for v in event[2:4]]
                assert round(a*1000)==ms and 0<z-a<=0.061
                assert tr[len(tracks)+j][1]==[len(base)+j]
        (out/name).write_bytes(mod)
    assert all(stats[i]>0 for i in range(18,END-FIRST)),stats
    for file,lower,upper in [('MotionMap.csv',18,36),('AirMap.csv',36,42),('BladeMap.csv',42,43),('UtilityMap.csv',43,END-FIRST)]:
        part=[r for r in rows if lower<=r[-1]-FIRST<upper]
        with (out/file).open("w",encoding="utf-8-sig",newline="") as f:
            writer=csv.writer(f)
            writer.writerow(["TAE","动作编号","触觉事件","相对时间(毫秒)","原始事件","标记ID"])
            writer.writerows(sorted(part,key=lambda r:(r[0],r[1],r[3])))
        print("Verified",file,len(part),len(set(r[:2] for r in part)),[(i,stats[i]) for i in range(lower,upper)])
