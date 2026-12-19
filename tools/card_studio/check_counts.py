"""Verify published counts from registered classes and packaged resources only."""
import json
from pathlib import Path

import catalog


def count(mode):
    catalog._apply_paths(mode)  # In memory only. Do not change the running studio.
    rows = catalog.load_cards_catalog()
    pool = sum(c["pool"] == "ViridisCardPool" for c in rows)
    tokens = sum(c["pool"] == "TokenCardPool" for c in rows)
    first = sum(not c["art"]["set1_is_placeholder"] for c in rows)
    alternate = sum(bool(c["art"]["set2_ctex"]) for c in rows)
    if not rows or len(rows) != pool + tokens:
        raise ValueError(f"{mode}: 请检查注册类型和统计口径")
    for row in rows:
        if not (catalog.REPO_ROOT / row["art"]["set1_ctex"]).is_file():
            raise ValueError(f"{mode}: {row['class_name']} 卡绘路径缺失")
    return len(rows), pool, tokens, first, len(rows) - first, alternate


def expected():
    main, b = count("main"), count("b")
    lines = []
    for label, values in (("主版", main), ("B 版", b)):
        lines.append("| " + " | ".join(map(str, (label, *values))) + " |")
    summary = (f"主版注册 {main[0]} 张（角色池 {main[1]}、衍生池 {main[2]}），"
               f"B 版注册 {b[0]} 张（角色池 {b[1]}、衍生池 {b[2]}）。")
    return lines, summary


if __name__ == "__main__":
    lines, summary = expected()
    repo = catalog.REPO_ROOT
    readme = (repo / "README.md").read_text(encoding="utf-8")
    manifest = json.loads((repo / "mods/Viridis/Viridis.json").read_text(encoding="utf-8"))
    print(*lines, summary, sep=chr(10))
    if not all(line in readme.splitlines() for line in lines) or summary not in manifest["description"]:
        raise SystemExit("请按上述统计更新 README 和 Viridis.json")
