"""Classify Sekiro 1.06 AtkParam_Pc rows from the public CSV export and SDT names.

python classify.py path/to/params/src path/to/Paramdex/SDT/Names -o classification.csv
python classify.py -o classification.csv      # fetch pinned public sources in memory

Only the output CSV is written. For candidate rows, origin cites a shortest
observed route and the number of further routes. The result describes references,
not runtime activation, actual controller output or actor ownership.
"""

import argparse
import csv
import io
import sys
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from urllib.request import urlopen


CSV_URL = ("https://raw.githubusercontent.com/sekiro-online/params/"
           "37ae0f3120721e7a8661dc676f3db136684f85f9/src/")
NAMES_URL = ("https://raw.githubusercontent.com/soulsmods/Paramdex/"
             "ff7245e524329bc3eab00036723d2bd53384cedf/SDT/Names/")
TABLES = {
    "AtkParam_Pc": ("ID", "opposeTarget", "RumbleId0", "RumbleId1", "RumbleId2", "RumbleId3"),
    "BehaviorParam_PC": ("ID", "refType", "refId"),
    "Bullet": ("ID", "atkBullet_Id", "hitBulletId", "bulletEmitter_bulletId"),
    "EquipParamGoods": ("ID", "refCategory", "refId1"),
}


def read_source(root, filename):
    is_csv = filename.endswith(".csv")
    if root is not None:
        for directory in (root, root / "src") if is_csv else (root, root / "Names", root / "SDT" / "Names"):
            path = directory / filename
            if path.is_file():
                return path.read_text(encoding="utf-8-sig")
        raise FileNotFoundError(f"{root} 下缺少 {filename}")
    url = (CSV_URL if is_csv else NAMES_URL) + filename
    with urlopen(url, timeout=40) as response:
        return response.read().decode("utf-8-sig")


def parse_table(text, table):
    reader = csv.reader(io.StringIO(text))
    header = next(reader)
    if header[0].startswith("#"):
        header = next(reader)
    # The export stores headers as "display name - field - data type".
    names = [s.split(" - ")[1].strip() if " - " in s else s.strip() for s in header]
    keys = TABLES[table]
    indexes = [names.index(k) for k in keys]
    result = {}
    for row in reader:
        if not row:
            continue
        item = {key: int(row[i]) for key, i in zip(keys, indexes)}
        if item["ID"] in result:
            raise ValueError(f"{table} ID 重复 {item['ID']}")
        result[item["ID"]] = item
    return result


def load_sources(csv_dir=None, names_dir=None):
    def table(name):
        return parse_table(read_source(csv_dir, name + ".csv"), name)

    with ThreadPoolExecutor(max_workers=5) as pool:
        pending = {name: pool.submit(table, name) for name in TABLES}
        names = {}
        for line in read_source(names_dir, "AtkParam_Pc.txt").splitlines():
            if line.strip():
                key, label = line.split(maxsplit=1)
                # Keep Paramdex's original Japanese labels for unambiguous lookup.
                names[int(key)] = label.split(" -- ")[-1].strip()
        tables = {key: job.result() for key, job in pending.items()}
    if len(names) != 443 or names.keys() != tables["AtkParam_Pc"].keys():
        raise ValueError("只支持 1.06 的 443 行 AtkParam_Pc 和对应的 SDT 名称表。")
    return tables, names


def trace_origins(tables):
    routes = defaultdict(set)
    bullets = tables["Bullet"]
    attacks = tables["AtkParam_Pc"]

    def follow(bid, prefix, seen=frozenset()):
        if bid <= 0 or bid in seen or bid not in bullets:
            return
        bullet = bullets[bid]
        route = prefix + f"Bullet[{bid}]"
        target = bullet["atkBullet_Id"]
        if target in attacks:
            routes[target].add(route + ".atkBullet_Id")
        # The collision child and the periodic emitter may be different bullets.
        for field in ("hitBulletId", "bulletEmitter_bulletId"):
            follow(bullet[field], route + "." + field + " → ", seen | {bid})

    for bid, row in tables["BehaviorParam_PC"].items():
        ref, kind = row["refId"], row["refType"]
        base = f"BehaviorParam_PC[{bid}] refType={kind} refId={ref}"
        if kind == 0 and ref in attacks:
            routes[ref].add(base)
        elif kind == 1:
            follow(ref, base + " → ")
        # Type 2 denotes a special effect, not an attack or bullet.
    for gid, row in tables["EquipParamGoods"].items():
        if row["refCategory"] == 1:
            follow(row["refId1"], f"EquipParamGoods[{gid}] refCategory=1 refId1 → ")
    return routes


SKIP = {
    5000090: "刀防御",
    7600100: "机关伞防御",
    7303140: "琉璃斧消幻判定，保留独立冲击波",
    7503150: "锈丸持续毒雾，原版已用 0 号震动",
    7900100: "指哨吸引敌人的 AI 声音判定",
    9500000: "钩绳附着",
    9500001: "钩绳拉拽",
}


def pick(key, row, paths):
    if key in SKIP:
        return "exclude", SKIP[key]
    if not row["opposeTarget"]:
        return "exclude", "不以敌人为目标的中间判定"
    if key in (3530, 3531):
        return "throw", "鸣种消幻或近距离命中" + ("（兼容预留，无直接引用）" if not paths else "")
    if key in (3500, 3511, 3520):
        category, reason = "throw", {3500: "陶片", 3511: "灰烬团", 3520: "油"}[key]
    elif 5000000 <= key < 5000090:
        category, reason = "normal", "楔丸普通攻击及移动、反击、蓄力变体"
    elif 5000153 <= key <= 5000157 or 5000180 <= key <= 5000193:
        return "exclude", "附魔额外判定，避免同一刀重复反馈"
    elif 5000100 <= key <= 5000170:
        category, reason = "tool", "义手联动刀招"
    elif 7000000 <= key < 8000000:
        category, reason = "tool", "义手忍具命中"
    elif 5000280 <= key <= 5000281:
        return "exclude", "雷返"
    elif 5001200 <= key < 6000000:
        return "exclude", "流派招式"
    elif 300 <= key <= 844 or 5000600 <= key <= 5000800:
        return "exclude", "忍杀、忍术或复生演出"
    elif key in (900, 901, 903):
        return "exclude", "踩踏或踢击"
    else:
        return "exclude", "系统、场景、特效或测试用途"
    if not paths:
        return "exclude", reason + "，未从行为或道具表追到攻击引用"
    if any(row[f"RumbleId{i}"] != -1 for i in range(4)):
        return "exclude", "保留已有震动配置"
    return category, reason


def classify(tables, names):
    routes = trace_origins(tables)
    for key, row in sorted(tables["AtkParam_Pc"].items()):
        paths = routes[key]
        category, reason = pick(key, row, paths)
        if paths:
            sample = min(paths, key=lambda p: (p.count("→"), len(p), p))
            reason += "。来源举例 " + sample + f" → AtkParam_Pc[{key}]"
            if len(paths) > 1:
                reason += f"（共 {len(paths)} 条引用路径）"
        yield {"id": key, "category": category, "name": names[key], "origin": reason}


def main():
    parser = argparse.ArgumentParser(description="按 1.06 玩家攻击表、行为、子弹、消耗品追踪命中记录。")
    parser.add_argument("csv_dir", type=Path, nargs="?", help="sekiro-online/params 的 src 目录")
    parser.add_argument("names_dir", type=Path, nargs="?", help="Paramdex 的 SDT/Names 目录")
    parser.add_argument("-o", "--output", type=Path, default=Path("classification.csv"))
    args = parser.parse_args()
    if (args.csv_dir is None) != (args.names_dir is None):
        parser.error("需同时给出两个目录，或都省略以从固定版本的公共仓库读取。")
    rows = list(classify(*load_sources(args.csv_dir, args.names_dir)))
    with args.output.open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=("id", "category", "name", "origin"))
        writer.writeheader()
        writer.writerows(rows)
    print(dict(Counter(r["category"] for r in rows)), file=sys.stderr)


if __name__ == "__main__":
    main()
