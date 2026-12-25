"""Build data overlays for a local Steam Sekiro 1.06 install. Input: extracted BND4s."""
import csv
import hashlib
import struct as s
from pathlib import Path
from collections import Counter

ROOT = Path(__file__).resolve().parent
FIRST = 3999700
SWORD = FIRST
ITEM = FIRST + 1
DEFLECT = FIRST + 2
HEAVY = FIRST + 3
SHURIKEN = FIRST + 4
MARKERS = (SWORD, ITEM, DEFLECT, HEAVY, SHURIKEN)
DEFLECTS = {
    "a50.tae": {130000, 130100, 130101, 130102, 130200, 130201, 130202,
                130300, 130301, 130302, 130700, 132000, 132101, 132102,
                132301, 132302, 132700, 132900, 132910, 133100, 133300,
                134100, 134300, 139900, 139910, 139920, 139930},
    "a76.tae": {405300, 421300},
}
HEAVIES = {130300, 130301, 130302, 130700, 132301, 132302, 132700, 132900,
           132910, 133300, 134300, 139900, 139910, 139920, 139930}

def get(b, fmt, offset):
    return s.unpack_from("<" + fmt, b, offset)

def put(b, fmt, offset, *values):
    s.pack_into("<" + fmt, b, offset, *values)

def binder(path, expected):
    b = Path(path).read_bytes()
    assert hashlib.sha256(b).hexdigest() == expected
    assert b[:4] == b"BND4" and b[32] == 36
    files = {}
    for i in range(get(b, "I", 12)[0]):
        size, raw, pos, _, name = get(b, "QQIiI", 72 + 36*i)
        assert size == raw and pos + size <= len(b)
        filename = b[name:name+640].decode("utf-16-le", "replace").split(chr(0))[0].split(chr(92))[-1]
        files[filename] = b[pos:pos+size]
    return files

def records(b, width):
    n, = get(b, "H", 10)
    data, = get(b, "Q", 48)
    assert data == 64 + n * 24
    result = {}
    for j in range(n):
        key, p = get(b, "i4xQ", 64 + j*24)
        assert p == data + j*width and key not in result
        result[key] = p
    return result

def effects(b, extra_ids=()):
    # Tutorial markers 380010 and 380020 have no gameplay effects.
    # Use just the target flags of the stock on-hit effect, never its payload.
    width = 1088
    offset = records(b, width)
    assert len(offset) == 3096 and max(offset) < FIRST
    row = lambda k: b[offset[k]:offset[k]+width]
    base = row(380010)
    assert base == row(380020)
    assert [j for j,(x,y) in enumerate(zip(base,row(8105))) if x != y] == [359,360]
    assert base[359:361] == bytes(2) and row(8105)[359:361] == bytes((0x69,2))
    assert get(base, "f", 8) == (0.0,)
    extra = []
    all_ids = MARKERS + tuple(extra_ids)
    assert all_ids == tuple(range(FIRST, FIRST + len(all_ids)))
    for marker_id in all_ids:
        marker = bytearray(base)
        put(marker, "f", 8, 0.055)
        if marker_id in (SWORD, ITEM, SHURIKEN):
            marker[359:361] = row(8105)[359:361]
        extra.append(marker)
    old_start, = get(b, "Q", 48)
    end = old_start + len(offset)*width
    assert get(b, "Q", 16)[0] == end
    delta = (width+24)*len(extra)
    header_delta = 24*len(extra)
    out = bytearray(b[:old_start]) + bytearray(header_delta) + b[old_start:end] + b"".join(extra) + b[end:]
    put(out, "H", 10, len(offset)+len(extra))
    put(out, "I", 0, get(b,"I",0)[0]+delta)
    put(out, "Q", 16, end+delta)
    put(out, "Q", 48, old_start+header_delta)
    for j in range(len(offset)):
        p = 64 + j*24
        d, name = get(b,"QQ",p+8)
        put(out, "QQ", p+8, d+header_delta, name+delta if name else 0)
    empty = get(out,"Q",80)[0]
    assert out[empty:empty+2] == bytes(2)
    for j, marker_id in enumerate(all_ids):
        put(out, "iiQQ", old_start+j*24, marker_id, 0, end+header_delta+j*width, empty)
    after = records(out, width)
    for key, p in after.items():
        assert out[p:p+width] == (row(key) if key in offset else extra[key-FIRST])
    return out

def attacks(b, bullets):
    with (ROOT / "classification.csv").open(encoding="utf-8-sig") as f:
        source = {int(r["id"]):r for r in csv.DictReader(f)}
    table = {k:r["category"] for k,r in source.items()}
    # Follow nonzero bullet attack references, excluding chasing slice (5000100).
    bullet_n, = get(bullets,"H",10)
    throw_ids = set()
    for j in range(bullet_n):
        key, pos = get(bullets,"i4xQ",64+24*j)
        if 700000 <= key < 701000:
            atk, = get(bullets,"i",pos)
            if atk > 0:
                throw_ids.add(atk)
    assert len(throw_ids)==40 and 5000100 not in throw_ids
    assert throw_ids == {k for k,r in source.items() if k>=7000000 and (r["shuriken"] == "1" if "shuriken" in r else r["name"].startswith("手裏剣"))}
    assert all(table[key]=="tool" for key in throw_ids)
    assert Counter(table.values()) == {"normal":35, "throw":5, "tool":180, "exclude":223}
    rows = records(b,464)
    assert rows.keys() == table.keys()
    out = bytearray(b)
    changes = []
    for key,pos in rows.items():
        if table[key] == "exclude":
            continue
        assert not b[pos+134] & 4
        assert get(b, "4i", pos+160) == (-1,)*4
        slots = get(b, "5i", pos+32)
        slot = slots.index(0)
        marker = SHURIKEN if key in throw_ids else SWORD if table[key] == "normal" else ITEM
        p = pos+32+slot*4
        put(out, "i", p, marker)
        changes.append((key,slot,marker,p))
    original = bytearray(out)
    for key,slot,marker,p in changes:
        assert get(out,"i",p)[0] == marker
        put(original, "i", p, 0)
    assert original == b and len(changes)==220
    assert Counter(r[2] for r in changes)=={SWORD:35, ITEM:145, SHURIKEN:40}
    print("Verified 40 projectile attacks independently of the chasing slice.")
    return out

def projectiles(b, pc, npc):
    # Projectiles have their own on-contact effects. Leave spEffectIDForShooter
    # (0x60), hit Bullet chains, all existing effects and every stat untouched.
    references = {}
    for key,pos in records(pc,464).items():
        ids = set(get(pc,"5i",pos+32)) & {SHURIKEN,ITEM}
        if ids:
            assert len(ids)==1
            references[key] = ids.pop()
    npc_ids={get(npc,"i",64+24*i)[0] for i in range(get(npc,"H",10)[0])}
    out=bytearray(b)
    changed=[]
    for key,pos in records(b,256).items():
        attack,=get(b,"i",pos)
        if attack not in references:
            continue
        assert attack not in npc_ids and attack>0
        marker=references[attack]
        assert (700000<=key<701000)==(marker==SHURIKEN)
        ids=get(b,"5i",pos+108)
        j=ids.index(-1)
        put(out,"i",pos+108+j*4,marker)
        changed.append((key,attack,j,marker,pos))
    restored=bytearray(out)
    for key,attack,j,marker,pos in changed:
        assert get(out,"5i",pos+108)[j]==marker
        assert get(out,"3i",pos+96)==get(b,"3i",pos+96)
        put(restored,"i",pos+108+j*4,-1)
    assert restored==b
    assert Counter(row[3] for row in changed)=={SHURIKEN:44,ITEM:35}
    assert len(set(row[1] for row in changed))==66
    with Path("patched/projectiles.csv").open("w",encoding="utf-8-sig",newline="") as f:
        w=csv.writer(f)
        w.writerow(["Bullet","AtkParam_Pc","Slot","Marker"])
        w.writerows(row[:4] for row in changed)
    print("Verified 44 shuriken and 35 additional item/tool bullet rows.")
    return out

def animation_headers(b):
    assert b[:4] == b"TAE " and get(b,"I",12)[0]==len(b)
    n,idx=get(b,"IQ",84)
    return dict(s.iter_unpack("<QQ",b[idx:idx+n*16]))

def decoded(b, header):
    # Compare event payloads, exact time bits, group kinds and membership.
    pos,groups,times,fileinfo,n,ng,nt=get(b,"4Q3I",header)
    events=[]
    for j in range(n):
        start,end,d=get(b,"3Q",pos+24*j)
        et,flags,payload=get(b,"IIQ",d)
        assert payload in (0,d+16)
        nxt = get(b,"Q",pos+24*(j+1)+16)[0] if j+1<n else groups
        assert nxt>=d+16
        events.append((et,flags,b[start:start+4],b[end:end+4],b[d+16:nxt]))
    tracks=[]
    for j in range(ng):
        count,arr,kind,_=get(b,"4Q",groups+32*j)
        members=get(b,str(count)+"I",arr) if count else []
        assert all(pos<=v<pos+24*n and (v-pos)%24==0 for v in members)
        tracks.append((b[kind:kind+16],[(v-pos)//24 for v in members]))
    return events,tracks

def add_events(b, which, timed=None, guards=None):
    # New events reference existing animation time samples. The 1.3 contact
    # build retains its original zero-time behavior when timed is omitted.
    if timed is not None:
        assert set(timed) == which
    if guards is not None:
        assert timed is None and guards <= which
    heads=animation_headers(b)
    assert which <= heads.keys()
    locs=[get(b,"Q",p+24)[0] for p in heads.values()] + [len(b)]
    out=bytearray(b[:locs[0]])
    for (anim,p),a,limit in zip(heads.items(),locs,locs[1:]):
        pos,g,t,metadata,n,ng,nt=get(b,"4Q3I",p)
        assert a==metadata and a<limit and get(b,"QQ",a+8)==(a+16,a+48)
        diff=len(out)-a
        tag=HEAVY if anim in HEAVIES else DEFLECT
        edit=anim in which
        if edit and guards is not None:
            tag=FIRST+14 if anim in guards else HEAVY
        at = 0
        motion = False
        if edit and timed is not None:
            tag, at = timed[anim]
            motion = tag>=FIRST+18
            assert n and nt>=2 and 0<=at<nt-1
            assert FIRST+5 <= tag <= FIRST+44
        if edit and not n:
            assert (anim==132000 or (guards is not None and anim in (122000,122301))) and not ng and not nt
            out+=b[a:limit]
            tt=len(out)
            out+=s.pack("<ff8x",0,1/30)
            pp=len(out)
            out+=s.pack("<3Q8x",tt,tt+4,pp+32)
            out+=s.pack("<IIQi12x",67,0,pp+48,tag)
            gg=len(out)
            out+=s.pack("<4Q",1,gg+48,gg+32,0)+s.pack("<I12xI12x",67,pp)
            put(out,"4Q3I",p,pp,gg,tt,a+diff,1,1,2)
        elif not n:
            assert not any((pos,g,t,ng,nt))
            out+=b[a:limit]
            put(out,"Q",p+24,a+diff)
        else:
            assert a<t<pos<g<limit and ng>0
            header_end=pos+24*n
            group_end=g+32*ng
            # Three ordinary guard tracks have no short interval at zero.
            # Insert a timestamp, leaving all the original event times intact.
            extra=edit and guards is not None and anim in (120000,405200,421200)
            # Contact markers use the stock frame exactly. In sparse tracks
            # add one short end point instead of stretching the marker to the
            # next sound or state event (which can be seconds away).
            split=motion and get(b,"f",t+4*at+4)[0]-get(b,"f",t+4*at)[0]>0.060
            extra=extra or split
            inc=16 if extra else 0
            pp,tt=pos+diff+inc,t+diff
            delta=32 if edit else 0
            gg=g+diff+2*delta+inc
            if extra:
                index=at+1 if split else 0 if anim==120000 else 1
                instant=get(b,"f",t+4*at)[0]+1/30 if split else 0 if index==0 else 1/30
                at_time=t+4*index
                assert get(b,"f",at_time)[0]>instant
                assert split or not index or get(b,"f",t)[0]==0
                out+=b[a:at_time]+s.pack("<f",instant)+b[at_time:t+4*nt]+bytes(12)+b[t+4*nt:header_end]
            else:
                out+=b[a:header_end]
            out+=bytes(delta)+b[header_end:g]+bytes(delta)
            out+=b[g:group_end]+bytes(delta)+b[group_end:limit]
            put(out,"4Q3I",p,pp,gg,tt,a+diff,n+int(edit),ng+int(edit),nt+int(extra))
            for j in range(n):
                start,end,d=get(b,"3Q",pos+24*j)
                nd=d+diff+delta+inc
                put(out,"3Q",pp+24*j,start+diff+4*int(extra and start>=at_time),end+diff+4*int(extra and end>=at_time),nd)
                if get(b,"Q",d+8)[0]:
                    put(out,"Q",nd+8,nd+16)
            for j in range(ng):
                count,arr,kind,unk=get(b,"4Q",g+j*32)
                assert unk==0 and get(b,"Q",kind+8)[0]==0
                shift=diff+3*delta+inc
                put(out,"QQ",gg+j*32+8,arr+shift if arr else 0,kind+shift)
                for k in range(count):
                    put(out,"I",arr+shift+k*4,get(b,"I",arr+k*4)[0]+diff+inc)
            if edit:
                assert (motion or get(out,"f",tt)[0]==0) and nt>=2
                begin=t+at*4
                # These two state boundaries use the stock first interval.
                # Neither is a hit. State transitions are consumed once per grapple.
                limit_s={(202020,FIRST+16):0.27,(202045,FIRST+17):0.17}.get((anim,tag),
                        0.14 if timed is not None else 0.11)
                assert 0 < get(out,"f",begin+diff+4)[0]-get(out,"f",begin+diff)[0] <= limit_s
                put(out,"3Q",pp+n*24,begin+diff,begin+diff+4,gg-32)
                put(out,"IIQi12x",gg-32,67,0,gg-16,tag)
                kind=len(out)
                put(out,"4Q",gg+32*ng,1,kind+16,kind,0)
                out+=s.pack("<I12xI12x",67,pp+n*24)
        put(out,"QQ",a+diff+8,a+diff+16,a+diff+48)
        ev,tr=decoded(b,p)
        ev2,tr2=decoded(out,p)
        assert ev2[:len(ev)]==ev and tr2[:len(tr)]==tr
        assert len(ev2)==len(ev)+int(edit) and len(tr2)==len(tr)+int(edit)
        if edit:
            assert ev2[-1][0]==67 and get(ev2[-1][-1],"i",0)[0]==tag
            if timed is not None:
                expected_end=s.pack("<f",instant) if split else b[begin+4:begin+8]
                assert ev2[-1][2:4]==(b[begin:begin+4],expected_end)
            assert tr2[-1][1]==[len(ev)]
    put(out,"I",12,len(out))
    assert animation_headers(out)==heads
    return out

def main():
    if not __debug__:
        raise RuntimeError("Build requires assertions")
    prm=binder("game/param/gameparam/gameparam.parambnd","612104fb65b5cce5603378dcd4fc78beb227f7f4985c8aed824979b977a913a0")
    ani=binder("game/chr/c0000.anibnd","aeae48f5220adda9680ca3c54e77dbc1d34c6ef0a3fcd40ee3073692e8c99974")
    Path("patched").mkdir(exist_ok=True)
    out={"AtkParam_Pc.param":attacks(prm["AtkParam_Pc.param"],prm["Bullet.param"]),
         "SpEffectParam.param":effects(prm["SpEffectParam.param"])}
    out["Bullet.param"]=projectiles(prm["Bullet.param"],out["AtkParam_Pc.param"],prm["AtkParam_Npc.param"])
    for name,ids in DEFLECTS.items():
        out[name]=add_events(ani[name],ids)
    for name,data in out.items():
        print(name,len(data),hashlib.sha256(data).hexdigest())
        (Path("patched")/name).write_bytes(data)
    print("Verified",sum(map(len,DEFLECTS.values())),"deflect tracks and 220 contact rows.")

if __name__=="__main__":
    main()
