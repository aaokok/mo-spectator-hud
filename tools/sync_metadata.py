#!/usr/bin/env python3
"""将历史静态 JS 字典转换为 V2 标准纯 JSON 词典。

输出：
  assets/data/unit_catalog.json   -> { base, alt, sync, cats, heroes }
  assets/data/super_catalog.json  -> { items: [...], cond: { id: [cost, needsPower] } }
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DATA_DIR = ROOT / "assets" / "data"


def extract_js_object(text: str, marker: str) -> dict:
    idx = text.find(marker)
    if idx < 0:
        raise ValueError(f"Marker not found: {marker}")
    start = text.index("{", idx)
    end = text.rindex("}")
    raw = text[start : end + 1]
    # 移除单行/多行注释
    raw = re.sub(r"/\*.*?\*/", "", raw, flags=re.S)
    # 给未加引号的顶层对象属性补引号（如 base: / alt: / sync: / cats: / dir:）
    raw = re.sub(r"(?m)^(\s*)([A-Za-z_][A-Za-z0-9_]*)\s*:", r'\1"\2":', raw)
    # 替换 LIVE_ICON_BASE 变量占位
    raw = raw.replace('"dir": LIVE_ICON_BASE,', '"dir": "/icons/",')
    # 移除尾随逗号
    raw = re.sub(r",(\s*[}\]])", r"\1", raw)
    return json.loads(raw)


def extract_js_array(text: str, marker: str) -> list:
    idx = text.find(marker)
    if idx < 0:
        raise ValueError(f"Marker not found: {marker}")
    start = text.index("[", idx)
    end = text.rindex("]")
    raw = text[start : end + 1]
    raw = re.sub(r"/\*.*?\*/", "", raw, flags=re.S)
    raw = re.sub(r",(\s*[}\]])", r"\1", raw)
    return json.loads(raw)


def main() -> int:
    src_repo = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT.parent / "MO-HUD-Dev" / "repo"
    icons_live_path = src_repo / "src" / "overlay" / "icons-live.js"
    sw_manifest_path = src_repo / "src" / "console" / "sw-manifest.js"
    sw_cond_path = src_repo / "src" / "overlay" / "assets" / "sw-cond.js"
    heroes_path = DATA_DIR / "heroes.json"

    icons_live = extract_js_object(icons_live_path.read_text(encoding="utf-8"), "window.LIVE_ICON_SET")
    heroes_data = json.loads(heroes_path.read_text(encoding="utf-8"))

    unit_catalog = {
        "base": icons_live.get("base", {}),
        "alt": icons_live.get("alt", {}),
        "sync": icons_live.get("sync", {}),
        "cats": icons_live.get("cats", {}),
        "heroes": heroes_data.get("ids", []),
    }
    (DATA_DIR / "unit_catalog.json").write_text(
        json.dumps(unit_catalog, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )

    sw_items = extract_js_array(sw_manifest_path.read_text(encoding="utf-8"), "window.SW_INDEX")
    sw_cond = extract_js_object(sw_cond_path.read_text(encoding="utf-8"), "window.SW_COND")

    super_catalog = {
        "items": sw_items,
        "cond": sw_cond,
    }
    (DATA_DIR / "super_catalog.json").write_text(
        json.dumps(super_catalog, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )

    print(
        f"OK: unit_catalog ({len(unit_catalog['base'])} base, {len(unit_catalog['alt'])} alt, "
        f"{len(unit_catalog['heroes'])} heroes) & super_catalog ({len(sw_items)} items)"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
