#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""生成 HUD 图标索引（建筑 cameo + 英雄清单）。

可复现步骤（在工程根目录运行）：
    python SpectatorResearch/notes/reports/HUD-字段验证工具包/_build/gen_icons_index.py

输入：
  mo_extract/mo3399_art.ini        CameoPCX= / Cameo= / AltCameoPCX=
  mo_extract/mo3399_rules.ini      [BuildingTypes] 注册表、每段的 Image=、Hero=yes
  SpectatorResearch/.../icons/     已解出的 cameo PNG（60x48）
  MO 安装目录 expandmo95..99.mix   仅当某个 cameo PNG 缺失时回退提取

输出：
  icons/byid/<TypeID>.png                    建筑图标（按 TechnoType ID 命名）
  icons/byid/_unique_icons.json              内容去重分组（不额外复制 PNG）
  mo_extract/unit_cameo_map.json             合并 class=building 条目（原条目不动）
  .../icons_manifest.json                    补齐建筑条目（png/alt_png/form_of）
  前端开发/Demo/icons-live.js                合并 base 条目（字母序，原条目不动）
  前端开发/Demo/heroes.js                    window.HERO_UNITS
  .../heroes.json                            英雄清单核对用
  .../_build/art_cameo_sections.json         全部 art 段的 cameo 映射
  .../_build/buildings_resolved.json         建筑 ID -> cameo/来源/Image 链
  .../_build/last_build.json                 本次构建统计与缺失清单

不修改任何 .c 源码，不动 hud_bridge.exe。
"""
import hashlib
import json
import os
import re
import shutil
import struct
import sys
from collections import OrderedDict
from pathlib import Path

HERE = Path(__file__).resolve()
PROJECT = HERE.parents[2]                 # MO-HUD-Dev/
REPO = PROJECT / 'repo'
BUILD = HERE.parent                       # tools/icons/
MO_EXTRACT = BUILD / 'inputs'             # tools/icons/inputs/
MIX_TOOL = BUILD / 'mix'                  # tools/icons/mix/
ICONS = REPO / 'assets' / 'icons'
BYID = ICONS / 'byid'
DEMO = REPO / 'src' / 'overlay'
ART_INI = MO_EXTRACT / 'mo3399_art.ini'
RULES_INI = MO_EXTRACT / 'mo3399_rules.ini'
BASE_ART_INI = MO_EXTRACT / 'artmd.ini'   # 原版 YR art（MO 未覆盖的段会继承其键）
UNIT_MAP = MO_EXTRACT / 'unit_cameo_map.json'
MANIFEST = REPO / 'assets' / 'icons_manifest.json'
ICONS_LIVE = DEMO / 'icons-live.js'
HEROES_JS = DEMO / 'heroes.js'
HEROES_JSON = REPO / 'assets' / 'heroes.json'
REPORT = BUILD / 'last_build.json'
ART_MAP_JSON = BUILD / 'art_cameo_sections.json'
BUILDINGS_JSON = BUILD / 'buildings_resolved.json'

HDR = re.compile(r'^\s*\[([^\]]+)\]')
# MO 3.3.6 的防御建筑用 BuildCat=Combat，一并计入建筑
BUILD_CATS = {'power', 'infantry', 'unit', 'defense', 'combat',
              'tech', 'resource', 'factory'}
CLASS_NAME = 'building'   # 全部建筑统一用 building（含防御建筑），见报告

# 英雄口径修正（2026-10-24 对照 rules/ai 全字段核验 + 用户实测）：
# AIMORA：Hero=yes 但 Prerequisite=NAHAND,NATECHC,AILOCK（AI 专用锁定建筑），
#   ai.ini 仅 AI TaskForce 引用 → 真人对局不出现，排除。
# KRUKOV：未挂 Hero=yes，但 BuildLimit=1 + 英雄星级 Insignia(herostar) +
#   前置 NAHAND,NATECHR（俄阵营科技）+ 专属语音/甲型齐全，用户实测对局存在 → 补入。
#   遗留：该段 TechLevel=11 且无 Owner=（正常英雄 10 + 有阵营），待真机复核获取途径。
# UNDER（Malver）：同 KRUKOV 类情况——未挂 Hero=yes（rules 段名与单位名脱节：
# Image=INTRUDER，art[INTRUDER] 才是他的段），但 BuildLimit=1 + 尤里阵营英雄，
# 用户实测对局存在（2026-10-25 补入，见 05-改动记录 R10）。
HERO_EXTRA = ['KRUKOV', 'UNDER']
HERO_EXCLUDE = ['AIMORA']

# 纳米同步（NanofiberSyncSpecial，SWTypes #40）变体单位：产品 TechnoType 在
# art 里没有任何 CameoPCX/Image=，MIX 里也无成品图标（MO 不可建造、从未进侧栏）。
# 显示策略（2026-10-24 用户裁决·方案B）：变体格用前身主图标 + 前端左上角技能徽标
# （fsncicon.png，即该 SW 的 SidebarPCX，自 expandmo96.mix 提取）。
# 配对证据：rules 装甲组注释 n_plate(KINGS,RAIL,BANE_N)/n_sync2(SYNC_N)、_N 后缀族、
# art Sequence 复用（KINGS=KnightSequence、ZORB_N=ZorbSequence）、两对实测。
# 注意：这不是 Convert.Deploy 形态切换，桥不做归一——变体保持独立 ID 与独立计数。
NANO_SYNC = OrderedDict([
    ('KINGS',  'KNIGHT'),   # Kingsframe  <- Knightframe
    ('RAIL',   'COVE'),     # Railguneer  <- Lancer
    ('BANE_N', 'BANE'),     # Godsbane    <- Giantsbane
    ('ZORB_N', 'ZORB'),     # Zorbfloater <- Zorbtrotter
    ('SYNC_N', 'SYNC'),     # Syncronaut  <- Syncronin
])
NANO_SYNC_ICON = 'fsncicon.png'   # 徽标图（工具包 icons/ 下），demo.js 按 LIVE_ICON_SET.dir 取

# R12 分类表（icons-live.js 的 cats 键）：每个单位 ID 一条 "形态:阵营[:tag...]"。
# 生成期从 rules 单向推导，渲染端只在控制台配置变更时展开一次，渲染每帧零解析。
#   形态 c：Infantry/Vehicle/Aircraft 列表归属；Vehicle 且 Naval=yes -> shi；
#           建筑 BuildCat（MO 3.3.6 防御=Combat，与 BUILD_CATS 同口径）-> def，其余 bld。
#   阵营 s：国家段 Side=（GDI=盟军 Nod=苏军 ThirdSide=厄普西隆 FourthSide=焚风），
#           取 Owner= 国家并集；无 Owner / 国家不认识 -> gen，多阵营 -> multi。
#   tag t：hero / clone / sync / morph / one（BuildLimit=1 限造一个，
#        2026-10-26 复核：16 英雄全部 BuildLimit=1，非英雄限1共 42 个——
#        超武/支援建筑（铁幕 NAIRON、导弹井 NAMISL、气象球 GACSPH）与特种
#        单位（MAD、REZNOV 等），R13 优先显示第二级）。来源 = 本脚本口径表。
SIDE_CODE = {'GDI': 'al', 'Nod': 'sv', 'ThirdSide': 'ep', 'FourthSide': 'fo'}
DEF_BUILDCATS = {'combat', 'defense'}
CLONE_OF = {'LIBRC': 'LIBRA'}   # 与 demo.js 的 CLONE_OF 保持同步（badge 要显示本体 ID）


# ---------------------------------------------------------------- INI 解析
def parse_ini(path):
    """返回 (sections, order)。段头允许 [ID] ; 注释；同名段后者覆盖前者。"""
    sections = OrderedDict()
    order = []
    cur = None
    with open(path, 'r', encoding='latin-1') as f:
        for line in f:
            s = line.strip()
            if not s or s.startswith(';'):
                continue
            m = HDR.match(line)
            if m:
                cur = m.group(1).strip()
                if cur not in sections:
                    sections[cur] = {}
                    order.append(cur)
                continue
            if cur is None or '=' not in s:
                continue
            k, v = s.split('=', 1)
            k = k.strip()
            if not k or k.startswith(';'):
                continue
            sections[cur][k] = v.split(';', 1)[0].strip()
    return sections, order


def key_ci(d, *names):
    """大小写不敏感取值，返回第一个命中的原始值。"""
    low = {k.lower(): v for k, v in d.items()}
    for n in names:
        if n.lower() in low:
            return low[n.lower()]
    return None


# ---------------------------------------------------------------- 图标文件
def png_info(path):
    with open(path, 'rb') as f:
        b = f.read(33)
    ok = b[:8] == b'\x89PNG\r\n\x1a\n'
    if not ok or len(b) < 24:
        return False, None, None
    w, h = struct.unpack('>II', b[16:24])
    return True, w, h


def icon_index():
    """大小写不敏感的 PNG 索引：stem -> 实际路径。"""
    out = {}
    if not ICONS.is_dir():
        return out
    for f in sorted(ICONS.iterdir()):
        if f.is_file() and f.suffix.lower() == '.png':
            out.setdefault(f.stem.lower(), f)
    return out


def find_mix_dir():
    candidates = []
    if os.name == 'nt':
        try:
            import winreg
            for root, sub in ((winreg.HKEY_CURRENT_USER, r'SOFTWARE\Westwood\Mental Omega'),
                              (winreg.HKEY_LOCAL_MACHINE, r'SOFTWARE\WOW6432Node\Westwood\Mental Omega'),
                              (winreg.HKEY_LOCAL_MACHINE, r'SOFTWARE\Westwood\Mental Omega')):
                try:
                    with winreg.OpenKey(root, sub) as k:
                        candidates.append(Path(winreg.QueryValueEx(k, 'InstallPath')[0]))
                except OSError:
                    pass
        except ImportError:
            pass
    candidates += [
        Path(r'C:\Users\Admin\Desktop\Zcode\CTF\MentalOmega336'),
        Path(r'C:\Program Files (x86)\Mental Omega'),
        Path(r'C:\Games\Mental Omega'),
    ]
    for c in candidates:
        if c.is_dir() and any(c.glob('expandmo9*.mix')):
            return c
    return None


def extract_from_mix(names, mix_dir):
    """从 expandmo9x.mix 提取 PCX 并转 PNG。返回 {name: png_path}。"""
    if not mix_dir:
        return {}
    tool = MIX_TOOL
    if str(tool) not in sys.path:
        sys.path.insert(0, str(tool))
    from ts_mix import mixid                      # noqa: E402
    from memmix import search                     # noqa: E402
    from pcx2png import pcx_to_png                # noqa: E402

    targets = {mixid(n): n for n in names}
    found = {}
    # 后加载的补丁优先级更高：99 -> 95
    for mix in sorted(mix_dir.glob('expandmo9*.mix'), key=lambda p: p.name, reverse=True):
        todo = {i: n for i, n in targets.items() if n not in found}
        if not todo:
            break
        blob = mix.read_bytes()
        hit = {}
        search(blob, todo, hit)
        for ident, (trail, data) in hit.items():
            name = todo[ident]
            try:
                png = pcx_to_png(data)
            except Exception as exc:              # noqa: BLE001
                print('  [mix] %s 转换失败: %s' % (name, exc))
                continue
            dest = ICONS / (Path(name).stem + '.png')
            dest.write_bytes(png)
            found[name] = dest
            print('  [mix] %s <- %s %s' % (name, mix.name, trail))
    return found


# ---------------------------------------------------------------- 建筑解析
def resolve_cameo(type_id, art, rules):
    """游戏（FindCameo）解析顺序：rules[ID].Image= **单跳**得到 art 键，
    再取 art[键].CameoPCX / Cameo；不再沿链跳，也不用本 ID 段的 Cameo。

    2026-10-25 修正：旧实现"本 ID art 段有 Cameo 就直接用"与游戏相反，
    导致 INTRUDER(渗透者)被装上马尔翁脸（undricon）、NACLON/SAPC/SBTR/
    ENGINEER 等错装——见 _build/fix_byid_20261025.py 与 05-改动记录 R10。
    返回 (cameo, source_section, chain)。
    """
    key = type_id
    img = key_ci(rules.get(type_id, {}), 'Image')
    if img:
        key = img
    a = art.get(key, {})
    c = key_ci(a, 'CameoPCX', 'Cameo')
    if c:
        return c, key, [type_id, key]
    return None, None, [type_id, key]


# ---------------------------------------------------------------- R12 分类表
def type_ids(rules, section):
    """[InfantryTypes] 等注册表 -> 有序去重 ID 列表（与 BuildingTypes 同口径）。"""
    out = OrderedDict()
    raw = rules.get(section, {})
    for k in sorted(raw, key=lambda x: int(x) if x.isdigit() else 1 << 30):
        v = raw[k].split(';', 1)[0].strip()
        if v:
            out[v] = True
    return list(out)


def build_side_map(rules):
    """国家段（带 Side=/ParentCountry= 的段）-> 阵营码。
    四大阵营（SIDE_CODE）之外的 Civilian/Mutant 等是中立国家，返回 None
    表示"不参与阵营并集"——否则 GAPOWR 这类 Owner= 带 Neutral 的会被误判 multi。"""
    raw = {}
    for sec, d in rules.items():
        side = key_ci(d, 'Side')
        parent = key_ci(d, 'ParentCountry')
        if side is not None or parent is not None:
            raw[sec] = (side, parent)

    def resolve(c):
        depth = 0
        while c in raw and depth < 8:
            side, parent = raw[c]
            if side:
                return SIDE_CODE.get(side)
            if not parent:
                return None
            c = parent
            depth += 1
        return None

    return {c: resolve(c) for c in raw}


def side_of_owners(sec, rules, side_map):
    owners = key_ci(rules.get(sec, {}), 'Owner')
    if not owners:
        return 'gen'
    sides = set()
    for c in owners.split(','):
        s = side_map.get(c.strip())
        if s:
            sides.add(s)
    if not sides:
        return 'gen'
    return next(iter(sides)) if len(sides) == 1 else 'multi'


def build_cats(base, rules, building_ids, buildcat_of, heroes):
    """base 表全部可分类 ID -> 'c:s[:t...]'。未收录 ID 直接省略（渲染端
    只能被 hidden_units 显式命中，安全降级）。"""
    side_map = build_side_map(rules)
    morph_to = set()
    morph_path = MO_EXTRACT / 'morph_units.json'
    if morph_path.exists():
        try:
            mv = json.loads(morph_path.read_text(encoding='utf-8'))
            morph_to = {v['to'] for v in mv.values() if isinstance(v, dict) and v.get('to')}
        except (ValueError, KeyError):
            morph_to = set()

    class_of = {}
    for i in type_ids(rules, 'InfantryTypes'):
        class_of[i] = 'inf'
    for i in type_ids(rules, 'AircraftTypes'):
        class_of[i] = 'air'
    for i in type_ids(rules, 'VehicleTypes'):
        class_of[i] = 'shi' if key_ci(rules.get(i, {}), 'Naval') == 'yes' else 'veh'
    for bid in building_ids:
        cat = (buildcat_of.get(bid) or '').lower()
        class_of[bid] = 'def' if cat in DEF_BUILDCATS else 'bld'

    tag_of = {}
    for h in heroes:
        tag_of.setdefault(h, []).append('hero')
    for c in CLONE_OF:
        tag_of.setdefault(c, []).append('clone')
    for c in NANO_SYNC:
        tag_of.setdefault(c, []).append('sync')
    for c in morph_to:
        tag_of.setdefault(c, []).append('morph')
    for c in (sec for sec, d in rules.items() if key_ci(d, 'BuildLimit') == '1'):
        tag_of.setdefault(c, []).append('one')

    cats = OrderedDict()
    for uid in sorted(base):
        if uid not in class_of:
            continue
        cats[uid] = ':'.join([class_of[uid], side_of_owners(uid, rules, side_map)]
                             + tag_of.get(uid, []))
    return cats, [u for u in sorted(base) if u not in class_of]


def unresolved_reason(type_id, art, rules, base_art=None):
    a = art.get(type_id)
    if a is None:
        return '无 art 段'
    nxt = key_ci(rules.get(type_id, {}), 'Image') or key_ci(a, 'Image')
    tail = ''
    if base_art and type_id in base_art:
        base_cameo = key_ci(base_art[type_id], 'CameoPCX', 'Cameo')
        if base_cameo:
            tail = '；原版 artmd 仅有 Cameo=%s（SHP 版，无 PCX）' % base_cameo
    if nxt and nxt in art:
        return 'Image=%s 的 art 段无 CameoPCX/Cameo%s' % (nxt, tail)
    if nxt:
        return 'Image=%s 无对应 art 段%s' % (nxt, tail)
    return 'art 段无 CameoPCX/Cameo%s' % tail


# ---------------------------------------------------------------- JS 读写
def parse_live_js(text):
    mb = re.search(r'base:\s*\{(.*?)\n  \},', text, re.S)
    ma = re.search(r'alt:\s*\{(.*?)\n  \}', text, re.S)
    if not mb:
        raise SystemExit('icons-live.js: 找不到 base 块')
    base = OrderedDict(re.findall(r'"([^"]+)":\s*"([^"]+)"', mb.group(1)))
    alt = OrderedDict(re.findall(r'"([^"]+)":\s*"([^"]+)"', ma.group(1))) if ma else OrderedDict()
    return base, alt


def render_live_js(text, base, alt, sync, cats, script_rel):
    idx = text.index('window.LIVE_ICON_SET = {')
    header = text[:idx].rstrip('\n')
    if 'gen_icons_index.py' not in header:
        header = header.replace(
            '生成命令见 前端开发/README.md「真实数据接入」。 */',
            '生成脚本：%s */' % script_rel)
    lines = [header, 'window.LIVE_ICON_SET = {',
             '  dir: LIVE_ICON_BASE,  /* 相对 Demo/index.html；由 serve.py 或 window.LIVE_ICON_BASE 覆盖 */',
             '  base: {']
    keys = sorted(base)
    for i, k in enumerate(keys):
        lines.append('    "%s": "%s"%s' % (k, base[k], ',' if i < len(keys) - 1 else ''))
    lines.append('  },')
    lines.append('  alt: {')
    keys = sorted(alt)
    for i, k in enumerate(keys):
        lines.append('    "%s": "%s"%s' % (k, alt[k], ',' if i < len(keys) - 1 else ''))
    lines.append('  },')
    # 纳米同步变体 -> 前身（demo.js 据此加 .synced 徽标类；表每次由常量全量重写）
    lines.append('  sync: {')
    keys = sorted(sync)
    for i, k in enumerate(keys):
        lines.append('    "%s": "%s"%s' % (k, sync[k], ',' if i < len(keys) - 1 else ''))
    lines.append('  },')
    # R12 分类表："形态:阵营[:tag...]"。渲染端只在控制台配置变更时展开一次
    # （demo.js rebuildUnitCustom），渲染每帧零解析；每次构建全量重写。
    lines.append('  cats: {')
    keys = sorted(cats)
    for i, k in enumerate(keys):
        lines.append('    "%s": "%s"%s' % (k, cats[k], ',' if i < len(keys) - 1 else ''))
    lines.append('  }')
    lines.append('};')
    return '\n'.join(lines) + '\n'


# ---------------------------------------------------------------- 主流程
def main():
    art, art_order = parse_ini(ART_INI)
    rules, rules_order = parse_ini(RULES_INI)
    base_art = parse_ini(BASE_ART_INI)[0] if BASE_ART_INI.exists() else {}
    print('[1] art 段 %d，rules 段 %d，基础 artmd 段 %d'
          % (len(art), len(rules), len(base_art)))

    # 1) art 全段 cameo 映射（CameoPCX 或 Cameo）
    section_cameo = OrderedDict()
    cam_alt = {}
    for sec in art_order:
        c = key_ci(art[sec], 'CameoPCX', 'Cameo')
        if c:
            section_cameo[sec] = c
            ac = key_ci(art[sec], 'AltCameoPCX', 'AltCameo')
            if ac:
                cam_alt[sec] = ac
    ART_MAP_JSON.write_text(json.dumps(
        {'count': len(section_cameo), 'cameo': section_cameo, 'alt_cameo': cam_alt},
        ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
    print('[2] art 带 cameo 的段：%d（其中带 AltCameo 的 %d）'
          % (len(section_cameo), len(cam_alt)))

    # 2) [BuildingTypes] 注册表（权威建筑集合）
    bt_raw = rules.get('BuildingTypes', {})
    building_ids = []
    for k in sorted(bt_raw, key=lambda x: int(x) if x.isdigit() else 1 << 30):
        v = bt_raw[k].split(';', 1)[0].strip()
        if v and v not in building_ids:
            building_ids.append(v)
    print('[3] BuildingTypes：%d' % len(building_ids))

    # 3) 每个建筑的 cameo（含 Image= 重定向）
    resolved = OrderedDict()
    alt_cameos = OrderedDict()
    redirects = {}
    buildcat_of = {}
    for bid in building_ids:
        cat = key_ci(rules.get(bid, {}), 'BuildCat')
        buildcat_of[bid] = cat
        cameo, src, chain = resolve_cameo(bid, art, rules)
        if not cameo:
            continue
        resolved[bid] = {'cameo': cameo, 'source': src, 'chain': chain}
        if len(chain) > 1:
            redirects[bid] = chain
        ac = key_ci(art.get(src, {}), 'AltCameoPCX', 'AltCameo')
        if ac:
            alt_cameos[bid] = ac
    BUILDINGS_JSON.write_text(json.dumps(
        {'count': len(resolved), 'class': CLASS_NAME,
         'buildings': {k: dict(v, buildcat=buildcat_of.get(k),
                               alt_cameo=alt_cameos.get(k)) for k, v in resolved.items()}},
        ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
    print('[4] 可解析 cameo 的建筑：%d（直取 %d，Image 重定向 %d）'
          % (len(resolved), len(resolved) - len(redirects), len(redirects)))

    # 4) PNG 存在性检查；缺失时回退 MIX
    pngs = icon_index()
    missing_files = []
    for info in resolved.values():
        if Path(info['cameo']).stem.lower() not in pngs:
            missing_files.append(info['cameo'])
    for ac in alt_cameos.values():
        if Path(ac).stem.lower() not in pngs:
            missing_files.append(ac)
    missing_files = sorted(set(missing_files))
    mix_extracted = {}
    if missing_files:
        print('[5] 缺失 PNG %d 个，回退 MIX 提取…' % len(missing_files))
        mix_dir = find_mix_dir()
        mix_extracted = extract_from_mix(missing_files, mix_dir)
        pngs = icon_index()
    else:
        print('[5] 所有 cameo PNG 均已存在，无需 MIX 提取')

    # 5) 生成 byid/<ID>.png
    BYID.mkdir(parents=True, exist_ok=True)
    created, updated, unchanged = [], [], []
    for bid, info in resolved.items():
        src = pngs.get(Path(info['cameo']).stem.lower())
        if not src:
            continue
        dest = BYID / (bid + '.png')
        if dest.exists():
            if hashlib.sha1(dest.read_bytes()).digest() == hashlib.sha1(src.read_bytes()).digest():
                unchanged.append(bid)
                continue
            shutil.copyfile(src, dest)
            updated.append(bid)
        else:
            shutil.copyfile(src, dest)
            created.append(bid)
    print('[6] byid 新增 %d，更新 %d，未变 %d'
          % (len(created), len(updated), len(unchanged)))

    # 内容去重清单（不额外复制 PNG）
    groups = {}
    for bid in resolved:
        p = BYID / (bid + '.png')
        if p.exists():
            groups.setdefault(hashlib.sha1(p.read_bytes()).hexdigest(), []).append(bid)
    unique = {h: ids for h, ids in sorted(groups.items()) if len(ids) > 1}
    (BYID / '_unique_icons.json').write_text(
        json.dumps({'groups': unique, 'group_count': len(unique),
                    'file_count': len(groups),
                    'note': '同内容 PNG 只存一份，ID 均单列；本文件仅记录分组'},
                   ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
    print('[7] unique_icons：%d 张唯一图标，%d 组重复' % (len(groups), len(unique)))

    # 6) 合并 unit_cameo_map.json（原条目不动）
    umap = json.loads(UNIT_MAP.read_text(encoding='utf-8'))
    units = umap.setdefault('units', {})
    before = len(units)
    added_map, kept_map = [], []
    for bid in sorted(resolved):
        if bid in units:
            kept_map.append(bid)
            continue
        units[bid] = {'class': CLASS_NAME, 'cameo': resolved[bid]['cameo']}
        added_map.append(bid)
    UNIT_MAP.write_text(json.dumps(umap, ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
    print('[8] unit_cameo_map：%d -> %d（新增 %d，已存在 %d）'
          % (before, len(units), len(added_map), len(kept_map)))

    # 7) icons_manifest.json：补齐建筑条目
    manifest = json.loads(MANIFEST.read_text(encoding='utf-8'))
    before_m = len(manifest)
    added_m = 0
    alt_added = 0
    for bid, info in resolved.items():
        src = pngs.get(Path(info['cameo']).stem.lower())
        png_rel = 'icons/' + src.name if src else None
        alt_rel = None
        ac = alt_cameos.get(bid)
        if ac:
            ap = pngs.get(Path(ac).stem.lower())
            if ap:
                alt_rel = 'icons/' + ap.name
                alt_added += 1
        # 建筑的 form_of 一律 null：Image= 重定向只表示共用艺术资源，
        # 与单位 morph 配对语义不同，不臆造。
        entry = {'png': png_rel, 'alt_png': alt_rel, 'form_of': None}
        if bid not in manifest:
            added_m += 1
        manifest[bid] = entry

    # BuildCat 建筑但无 cameo：png=null，保留可追溯
    missing_buildings = []
    null_added = 0
    for bid in building_ids:
        if bid in resolved:
            continue
        cat = buildcat_of.get(bid)
        if not cat or cat.lower() not in BUILD_CATS:
            continue
        reason = unresolved_reason(bid, art, rules, base_art)
        missing_buildings.append({'id': bid, 'cameo': None, 'reason': reason,
                                  'buildcat': cat,
                                  'name': key_ci(rules.get(bid, {}), 'Name')})
        if bid not in manifest:
            manifest[bid] = {'png': None, 'alt_png': None, 'form_of': None}
            null_added += 1
            added_m += 1
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=1), encoding='utf-8')
    print('[9] manifest：%d -> %d（新增 %d，其中无 cameo 占位 %d；带 alt 的建筑 %d）'
          % (before_m, len(manifest), added_m, null_added, alt_added))

    # 8) icons-live.js：合并 base，保留原有条目
    live_text = ICONS_LIVE.read_text(encoding='utf-8')
    base, alt = parse_live_js(live_text)
    before_live = len(base)
    live_added, live_kept = 0, 0
    for bid in sorted(resolved):
        if bid in base:
            live_kept += 1
            continue
        base[bid] = 'byid/%s.png' % bid
        live_added += 1
    for bid, ac in alt_cameos.items():
        ap = pngs.get(Path(ac).stem.lower())
        if bid not in alt and ap:
            alt[bid] = ap.name

    # 8.5) 纳米同步变体（NANO_SYNC 表）：产品无任何 cameo，显示策略 = 前身主图标
    #      + 前端左上角技能徽标（fsncicon）。此处只做资产层：byid 拷贝、manifest
    #      记 sync_of、icons-live base/sync 补条目。桥与计数不动（变体独立计数）。
    if not (ICONS / NANO_SYNC_ICON).exists():
        got = extract_from_mix([NANO_SYNC_ICON.replace('.png', '.pcx')], find_mix_dir())
        if NANO_SYNC_ICON.replace('.png', '.pcx') not in got:
            print('  [nano-sync] 警告：徽标图 %s 提取失败，徽标将不显示' % NANO_SYNC_ICON)
    sync_live = OrderedDict()
    sync_skipped = []
    for prod, src_id in NANO_SYNC.items():
        src_png = BYID / (src_id + '.png')
        if not src_png.exists():
            sync_skipped.append('%s（前身 %s 无 byid 图）' % (prod, src_id))
            continue
        dest = BYID / (prod + '.png')
        if not (dest.exists() and hashlib.sha1(dest.read_bytes()).digest()
                == hashlib.sha1(src_png.read_bytes()).digest()):
            shutil.copyfile(src_png, dest)
        base[prod] = 'byid/%s.png' % prod
        manifest[prod] = {'png': (manifest.get(src_id) or {}).get('png'),
                          'alt_png': None, 'form_of': None, 'sync_of': src_id}
        sync_live[prod] = src_id
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=1), encoding='utf-8')
    if sync_skipped:
        print('[10] 纳米同步变体：补 %d 个，跳过 %s' % (len(sync_live), '; '.join(sync_skipped)))
    else:
        print('[10] 纳米同步变体：补 %d 个（%s）' % (len(sync_live), ','.join(sync_live)))

    # 8.8) 英雄清单提前算（cats 的 hero tag 与 [12] 的 heroes.js 共用同一口径）
    heroes_raw = [sec for sec in rules_order
                  if key_ci(rules[sec], 'Hero') == 'yes']
    heroes = [sec for sec in rules_order
              if sec in HERO_EXTRA
              or (sec not in HERO_EXCLUDE and key_ci(rules[sec], 'Hero') == 'yes')]
    heroes_unique = list(OrderedDict.fromkeys(heroes))

    # 8.9) R12 分类表（cats）：全量重写，覆盖 base 里所有可从 rules 归类的 ID
    cats, cats_unknown = build_cats(base, rules, building_ids, buildcat_of, heroes_unique)
    cat_by_class, cat_by_side = {}, {}
    for v in cats.values():
        parts = v.split(':')
        cat_by_class[parts[0]] = cat_by_class.get(parts[0], 0) + 1
        cat_by_side[parts[1]] = cat_by_side.get(parts[1], 0) + 1
    print('[10.5] cats：%d/%d（未归类 %d）；形态 %s；阵营 %s'
          % (len(cats), len(base), len(cats_unknown),
             json.dumps(cat_by_class), json.dumps(cat_by_side)))

    script_rel = HERE.relative_to(PROJECT).as_posix()
    ICONS_LIVE.write_text(render_live_js(live_text, base, alt, sync_live, cats, script_rel),
                          encoding='utf-8')
    print('[11] icons-live：base %d -> %d（新增 %d，已存在 %d），alt %d，sync %d，cats %d'
          % (before_live, len(base), live_added, live_kept, len(alt), len(sync_live), len(cats)))

    # 9) heroes.js / heroes.json（口径修正见 HERO_EXTRA / HERO_EXCLUDE 注释；清单在 8.8 已算）
    hero_line = 'window.HERO_UNITS = { %s };' % ', '.join('"%s":1' % h for h in heroes_unique)
    HEROES_JS.write_text(
        '/* 自动生成，勿手改。来源：mo3399_rules.ini 的 Hero=yes 段，'
        '含口径修正（gen_icons_index.py 的 HERO_EXTRA/HERO_EXCLUDE） */\n'
        + hero_line + '\n', encoding='utf-8')
    HEROES_JSON.write_text(json.dumps(
        {'source': 'mo_extract/mo3399_rules.ini', 'key': 'Hero=yes',
         'occurrences': len(heroes_raw), 'count': len(heroes_unique), 'ids': heroes_unique,
         'extra': {'KRUKOV': '未挂 Hero=yes，但 BuildLimit=1+英雄星级+NAHAND,NATECHR 前置，实测对局存在',
                   'UNDER': 'Malver。未挂 Hero=yes（Image=INTRUDER，art 段名脱节），BuildLimit=1 尤里英雄，实测对局存在'},
         'excluded': {'AIMORA': 'Prerequisite 含 AILOCK（AI 专用锁定建筑），真人对局不出现'}},
        ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
    print('[12] heroes：%d 个（Hero=yes 段 %d，补入 %s，排除 %s）'
          % (len(heroes_unique), len(heroes_raw), ','.join(HERO_EXTRA), ','.join(HERO_EXCLUDE)))

    # 10) 抽查 + 统计
    samples = ['GAPOWR', 'GAPILE', 'GAWEAP', 'GACNST', 'NAWEAP', 'GADEF']
    sample_check = OrderedDict()
    for sid in samples:
        p = BYID / (sid + '.png')
        if not p.exists():
            in_rules = sid in rules
            in_art = sid in art
            sample_check[sid] = ('ABSENT（rules=%s art=%s，MO 3.3.6 无此段）'
                                 % (in_rules, in_art))
            continue
        ok, w, h = png_info(p)
        sample_check[sid] = 'ok sig=%s %dx%d %d bytes' % (
            ok, w, h, p.stat().st_size)
    # GADEF 不存在时用 GAPILL 作为第 6 个防御建筑抽查
    substitute = None
    if (BYID / 'GADEF.png').exists() is False:
        p = BYID / 'GAPILL.png'
        ok, w, h = png_info(p)
        substitute = ('GAPILL', 'ok sig=%s %dx%d %d bytes' % (ok, w, h, p.stat().st_size))

    missing_png = []
    odd_dims = []
    for bid, info in resolved.items():
        p = BYID / (bid + '.png')
        if not p.exists():
            missing_png.append({'id': bid, 'cameo': info['cameo'], 'reason': 'byid PNG 缺失'})
            continue
        ok, w, h = png_info(p)
        if not ok:
            missing_png.append({'id': bid, 'cameo': info['cameo'], 'reason': 'PNG 签名无效'})
        elif (w, h) != (60, 48):
            odd_dims.append({'id': bid, 'cameo': info['cameo'], 'size': '%dx%d' % (w, h)})
    for m in missing_buildings:
        missing_png.append({'id': m['id'], 'cameo': None, 'reason': m['reason']})

    by_cat = {}
    for bid in resolved:
        by_cat[buildcat_of.get(bid) or '(none)'] = by_cat.get(buildcat_of.get(bid) or '(none)', 0) + 1
    buildcat_total = {}
    for bid in building_ids:
        if buildcat_of.get(bid):
            buildcat_total[buildcat_of[bid]] = buildcat_total.get(buildcat_of[bid], 0) + 1

    report = {
        'art_sections': len(art),
        'art_sections_with_cameo': len(section_cameo),
        'cameo_key_counts': {'CameoPCX': sum(1 for s in art_order
                                             if key_ci(art[s], 'CameoPCX')),
                             'Cameo': sum(1 for s in art_order
                                          if key_ci(art[s], 'Cameo'))},
        'alt_cameo_sections': len(cam_alt),
        'rules_sections': len(rules),
        'building_types': len(building_ids),
        'building_types_with_buildcat': sum(1 for b in building_ids if buildcat_of.get(b)),
        'buildcat_total': buildcat_total,
        'buildings_with_cameo': len(resolved),
        'buildings_with_cameo_by_buildcat': by_cat,
        'buildings_direct': len(resolved) - len(redirects),
        'buildings_via_image_redirect': len(redirects),
        'buildings_with_alt_cameo': alt_added,
        'byid_created': len(created),
        'byid_updated': len(updated),
        'byid_unchanged': len(unchanged),
        'byid_total': len([f for f in BYID.iterdir() if f.suffix.lower() == '.png']),
        'building_map_added': len(added_map),
        'unit_map_total': len(units),
        'manifest_added': added_m,
        'manifest_total': len(manifest),
        'manifest_null_placeholders': null_added,
        'icons_live_base_before': before_live,
        'icons_live_base_after': len(base),
        'icons_live_added': live_added,
        'icons_live_kept': live_kept,
        'unit_cats': {'count': len(cats), 'base_total': len(base),
                      'unclassified': cats_unknown,
                      'by_class': cat_by_class, 'by_side': cat_by_side,
                      'side_map': 'rules 国家段 Side=/ParentCountry=',
                      'def_rule': 'BuildCat in %s' % sorted(DEF_BUILDCATS)},
        'nano_sync': {'pairs': dict(NANO_SYNC), 'added': list(sync_live),
                      'skipped': sync_skipped, 'badge_icon': NANO_SYNC_ICON,
                      'note': '产品无 cameo，显示=前身主图标+fsnc 徽标（方案B/C3, 2026-10-24）'},
        'heroes': heroes_unique,
        'hero_occurrences': len(heroes_raw),
        'hero_extra': HERO_EXTRA,
        'hero_excluded': HERO_EXCLUDE,
        'sample_check': sample_check,
        'sample_substitute': substitute,
        'gadef': {'in_rules': 'GADEF' in rules, 'in_art': 'GADEF' in art,
                  'note': 'MO 3.3.6 的 rules/art 均无 GADEF 段；盟军防御段实际为 '
                          'GAPILL/GAGUN/ATESLA(Image=GAPRIS)/GASTAS 等'},
        'missing': missing_png,
        'missing_building_count': len(missing_buildings),
        'odd_dimensions': odd_dims,
        'class_used': CLASS_NAME,
        'mix_extracted': {k: str(v) for k, v in mix_extracted.items()},
    }
    REPORT.write_text(json.dumps(report, ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
    print('[13] 抽查：%s' % json.dumps(sample_check, ensure_ascii=False))
    print('[14] 缺失/异常 %d 条（其中 BuildCat 无 cameo %d 条）；报告 %s'
          % (len(missing_png), len(missing_buildings), REPORT))


if __name__ == '__main__':
    main()
