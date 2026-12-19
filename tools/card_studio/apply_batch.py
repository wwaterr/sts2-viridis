#!/usr/bin/env python3
"""Agent-facing CLI to inspect, apply Set 2 art, and complete Card Studio submission batches.

Usage:
  python tools/card_studio/apply_batch.py --list
  python tools/card_studio/apply_batch.py --show <batch_id|latest>
  python tools/card_studio/apply_batch.py --claim <batch_id> --agent "Antigravity"
  python tools/card_studio/apply_batch.py --apply-art <batch_id>
  python tools/card_studio/apply_batch.py --complete <batch_id> --agent "Antigravity" --summary "..."
  python tools/card_studio/apply_batch.py --export-catalog
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path
from typing import Any

STUDIO_DIR = Path(__file__).resolve().parent
if str(STUDIO_DIR) not in sys.path:
    sys.path.insert(0, str(STUDIO_DIR))

import catalog
from PIL import Image
from catalog import (  # noqa: E402
    REPO_ROOT,
    STUDIO_DATA_DIR,
    export_catalog_snapshot,
    install_card_art,
    install_card_sfx,
    load_cards_catalog,
    now_iso,
    remove_card_art,
    remove_card_sfx,
)

SUBMISSIONS_DIR = STUDIO_DATA_DIR / "submissions"
INDEX_PATH = SUBMISSIONS_DIR / "index.json"


def _summarize_batch(batch: dict[str, Any]) -> dict[str, Any]:
    set1_art_count = sum(1 for it in batch.get("items", []) if it.get("art_set1_action") in ("set", "remove"))
    set2_art_count = sum(1 for it in batch.get("items", []) if it.get("art_action") in ("set", "remove"))
    sfx_count = sum(1 for it in batch.get("items", []) if it.get("sfx_action") in ("set", "remove"))
    new_cards = batch.get("new_cards", []) or []
    new_art_count = sum(
        (1 if nc.get("art_set1_file") else 0) + (1 if nc.get("art_set2_file") else 0)
        for nc in new_cards
    )
    return {
        "batch_id": batch["batch_id"],
        "mode": batch.get("mode"),
        "title": batch.get("title", ""),
        "author": batch.get("author", ""),
        "status": batch.get("status", "pending"),
        "created_at": batch.get("created_at"),
        "updated_at": batch.get("applied_at") or batch.get("claimed_at") or batch.get("created_at") or now_iso(),
        "item_count": len(batch.get("items", [])),
        "new_card_count": len(new_cards),
        "art_count": set1_art_count + set2_art_count + new_art_count,
        "set1_art_count": set1_art_count,
        "set2_art_count": set2_art_count,
        "sfx_count": sfx_count,
        "applied_by": batch.get("applied_by"),
        "applied_at": batch.get("applied_at"),
        "agent_summary": batch.get("agent_summary", ""),
        "json_path": f"studio_data/submissions/{batch['batch_id']}.json",
        "md_path": f"studio_data/submissions/{batch['batch_id']}.md",
    }


def load_index() -> dict[str, Any]:
    """Dynamically build batch index from all studio_data/submissions/batch_*.json files.

    Avoids Git merge conflicts across collaborators since index.json is gitignored.
    """
    batches: list[dict[str, Any]] = []
    if SUBMISSIONS_DIR.is_dir():
        for jpath in sorted(SUBMISSIONS_DIR.glob("batch_*.json")):
            try:
                batch = json.loads(jpath.read_text(encoding="utf-8"))
                if isinstance(batch, dict) and batch.get("batch_id"):
                    batches.append(_summarize_batch(batch))
            except Exception:
                continue
    batches.sort(key=lambda b: (b.get("created_at") or "", b.get("batch_id") or ""))
    return {"updated_at": now_iso(), "batches": batches}


def save_index(index: dict[str, Any]) -> None:
    SUBMISSIONS_DIR.mkdir(parents=True, exist_ok=True)
    index["updated_at"] = now_iso()
    INDEX_PATH.write_text(json.dumps(index, ensure_ascii=False, indent=2), encoding="utf-8")


def resolve_batch_id(raw_id: str) -> str:
    if raw_id != "latest":
        return raw_id
    index = load_index()
    index["batches"] = [b for b in index["batches"] if b["mode"] == catalog.current_mode()]
    for b in reversed(index.get("batches", [])):
        if b.get("status") in ("pending", "in_progress"):
            return b["batch_id"]
    if index.get("batches"):
        return index["batches"][-1]["batch_id"]
    raise SystemExit("没有任何已提交的批次。")


def load_batch(batch_id: str) -> tuple[Path, dict[str, Any]]:
    path = SUBMISSIONS_DIR / f"{batch_id}.json"
    if not path.is_file():
        raise SystemExit(f"找不到批次文件: {path}")
    return path, json.loads(path.read_text(encoding="utf-8"))


def save_batch(path: Path, batch: dict[str, Any]) -> None:
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(batch, ensure_ascii=False, indent=2), encoding="utf-8")
    tmp.replace(path)


def sync_index_entry(batch: dict[str, Any]) -> None:
    save_index(load_index())


def cmd_list() -> int:
    index = load_index()
    batches = index.get("batches", [])
    if not batches:
        print("暂无提交批次（studio_data/submissions/ 下尚无 batch_*.json）。")
        return 0
    for b in batches:
        author = f" 提交者={b['author']}" if b.get("author") else ""
        nc = f" 新卡={b.get('new_card_count', 0)}" if b.get("new_card_count") else ""
        print(
            f"- {b['batch_id']} [{b.get('status', 'pending')}]{author} "
            f"改卡={b.get('item_count', 0)}{nc} 卡绘={b.get('art_count', 0)} "
            f"标题={b.get('title') or '(无标题)'} 创建={b.get('created_at')}"
        )
    return 0


def cmd_show(raw_id: str) -> int:
    batch_id = resolve_batch_id(raw_id)
    _, batch = load_batch(batch_id)
    print(json.dumps(batch, ensure_ascii=False, indent=2))
    return 0


def cmd_claim(raw_id: str, agent: str) -> int:
    batch_id = resolve_batch_id(raw_id)
    path, batch = load_batch(batch_id)
    require_mode(batch)
    batch["status"] = "in_progress"
    batch["claimed_by"] = agent
    batch["claimed_at"] = now_iso()
    save_batch(path, batch)
    sync_index_entry(batch)
    print(f"已认领批次 {batch_id}（执行者：{agent}）。")
    return 0


def require_mode(batch: dict[str, Any]) -> None:
    if batch.get("mode") != catalog.current_mode():
        raise ValueError("批次版本缺失或与当前版本不符。请核对来源，切换到目标版本后再执行。")



def validate_batch(batch: dict[str, Any], cards: dict[str, dict]) -> dict | None:
    require_mode(batch)

    def check_file(rel: str | None, image: bool = True) -> None:
        path = REPO_ROOT / (rel or "")
        if not path.is_file() or not path.stat().st_size:
            raise ValueError(f"缺失批次素材：{rel}")
        if image:
            with Image.open(path) as im:
                im.load()
        elif path.suffix.lower() not in catalog.SUPPORTED_SFX_EXTS:
            raise ValueError(f"不支持的音频：{rel}")

    items = batch.get("items", [])
    for it in items:
        card = cards.get(it["class_name"])
        if not card or card["source_file"] != it.get("source_file") or card["snake_name"] != it.get("snake_name"):
            raise ValueError(f"卡牌来源已变化，请重新核对：{it['class_name']}")
        if it.get("pool2_target") is not None and card["pool"] != "ViridisCardPool":
            raise ValueError("不能通过角色池配置修改衍生牌")
        for field in ("art_set1", "art", "sfx"):
            action = it.get(field + "_action", "keep")
            if action not in ("keep", "set", "remove"):
                raise ValueError(f"未知操作：{action}")
            if action == "set":
                check_file(it.get(field + "_file"), field != "sfx")
    for nc in batch.get("new_cards", []):
        for slot in ("set1", "set2"):
            if nc.get("has_art_" + slot):
                check_file(nc.get(f"art_{slot}_file"))
    return catalog.plan_pool_changes(items)


def apply_resources(path: Path, batch: dict[str, Any]) -> list[dict]:
    catalog_by_class = {c["class_name"]: c for c in load_cards_catalog()}
    pool = validate_batch(batch, catalog_by_class)
    results = []
    for item in batch.get("items", []):
        class_name = item["class_name"]
        card = catalog_by_class.get(class_name)
        snake_name = item.get("snake_name") or (card["snake_name"] if card else None)
        if not snake_name:
            continue
        set1_stem = (card["art"].get("set1_stem") if card else None) or item.get("set1_stem") or snake_name
        is_ancient = bool(card["art"]["is_ancient_aspect"]) if card else bool(item.get("is_ancient_aspect", False))

        # 1. Set 1 (Default) art changes
        action1 = item.get("art_set1_action", "keep")
        if action1 == "set":
            staged_rel = item.get("art_set1_file")
            if not staged_rel:
                raise ValueError(f"{class_name}: art_set1_action=set 但缺少 art_set1_file")
            else:
                staged_path = REPO_ROOT / staged_rel
                if not staged_path.is_file():
                    raise ValueError(f"{class_name}: 找不到第一套暂存图片 {staged_path}")
                else:
                    crop = item.get("art_set1_crop") or {}
                    res = install_card_art(
                        staged_path,
                        stem_name=set1_stem,
                        art_set="set1",
                        is_ancient=is_ancient,
                        fit_mode=crop.get("fit_mode", "cover"),
                        focus_x=float(crop.get("focus_x", 0.5)),
                        focus_y=float(crop.get("focus_y", 0.5)),
                        zoom=float(crop.get("zoom", 1.0)),
                    )
                    item["art_set1_applied"] = res
                    print(f"[已接入第一套卡绘] {class_name} -> {res['ctex_path']} ({res['width']}x{res['height']})")
        elif action1 == "remove":
            res = remove_card_art(set1_stem, art_set="set1")
            item["art_set1_applied"] = res
            print(f"[已移除第一套卡绘] {class_name} -> {res['removed']}")

        # 2. Set 2 (Alternate) art changes
        action2 = item.get("art_action", "keep")
        if action2 == "set":
            staged_rel = item.get("art_file")
            if not staged_rel:
                raise ValueError(f"{class_name}: art_action=set 但缺少 art_file")
            else:
                staged_path = REPO_ROOT / staged_rel
                if not staged_path.is_file():
                    raise ValueError(f"{class_name}: 找不到第二套暂存图片 {staged_path}")
                else:
                    crop = item.get("art_crop") or {}
                    res = install_card_art(
                        staged_path,
                        stem_name=snake_name,
                        art_set="set2",
                        is_ancient=is_ancient,
                        fit_mode=crop.get("fit_mode", "cover"),
                        focus_x=float(crop.get("focus_x", 0.5)),
                        focus_y=float(crop.get("focus_y", 0.5)),
                        zoom=float(crop.get("zoom", 1.0)),
                    )
                    item["art_applied"] = res
                    print(f"[已接入第二套卡绘] {class_name} -> {res['ctex_path']} ({res['width']}x{res['height']})")
        elif action2 == "remove":
            res = remove_card_art(snake_name, art_set="set2")
            item["art_applied"] = res
            print(f"[已移除第二套卡绘] {class_name} -> {res['removed']}")

        # 3. Play SFX changes
        sfx_action = item.get("sfx_action", "keep")
        if sfx_action == "set":
            sfx_rel = item.get("sfx_file")
            if not sfx_rel:
                raise ValueError(f"{class_name}: sfx_action=set 但缺少 sfx_file")
            else:
                sfx_path = REPO_ROOT / sfx_rel
                if not sfx_path.is_file():
                    raise ValueError(f"{class_name}: 找不到暂存音效 {sfx_path}")
                else:
                    res = install_card_sfx(
                        sfx_path,
                        snake_name=snake_name,
                        volume_db=float(item.get("sfx_volume_db", 0.0)),
                    )
                    item["sfx_applied"] = res
                    print(f"[已接入出牌音效] {class_name} -> {res['asset_path']} (gain={res['volume_db']:+.1f}dB)")
        elif sfx_action == "remove":
            res = remove_card_sfx(snake_name)
            item["sfx_applied"] = res
            print(f"[已移除出牌音效] {class_name} -> {res['removed']}")

        for key in ("art_set1_applied", "art_applied", "sfx_applied"):
            if key in item:
                results.append(item[key])

    if pool is not None:
        catalog.save_pool_changes(pool)
        for item in batch["items"]:
            if item.get("pool2_target") is not None:
                result = {"class_name": item["class_name"], "in_pool2": item["pool2_target"]}
                item["pools_applied"] = result
                results.append(result)
    save_batch(path, batch)
    export_catalog_snapshot()
    return results


def cmd_apply_art(raw_id: str) -> int:
    path, batch = load_batch(resolve_batch_id(raw_id))
    results = apply_resources(path, batch)
    print(f"已处理 {len(results)} 项资源与牌池操作。")
    return 0


def cmd_complete(raw_id: str, agent: str, summary: str, card_notes: list[str], status: str) -> int:
    batch_id = resolve_batch_id(raw_id)
    path, batch = load_batch(batch_id)

    require_mode(batch)
    if status == "applied":
        for it in batch.get("items", []):
            pending = [field for field in ("art_set1", "art", "sfx")
                       if it.get(field + "_action") in ("set", "remove") and not it.get(field + "_applied")]
            if pending or (it.get("pool2_target") is not None and not it.get("pools_applied")):
                raise ValueError(f"{it['class_name']} 尚有未应用的操作，不能标记完成。")

    notes_map: dict[str, str] = {}
    for raw in card_notes:
        if "=" in raw:
            k, v = raw.split("=", 1)
            notes_map[k.strip()] = v.strip()

    ts = now_iso()
    batch["status"] = status
    batch["applied_by"] = agent
    batch["applied_at"] = ts
    batch["agent_summary"] = summary

    for item in batch.get("items", []):
        cls = item["class_name"]
        item["status"] = status
        item["applied_at"] = ts
        item["applied_by"] = agent
        if cls in notes_map:
            item["agent_note"] = notes_map[cls]

    for nc in batch.get("new_cards", []):
        tid = nc.get("temp_id", "")
        nc["status"] = status
        nc["applied_at"] = ts
        nc["applied_by"] = agent
        if tid in notes_map:
            nc["agent_note"] = notes_map[tid]
        elif nc.get("title_zhs") in notes_map:
            nc["agent_note"] = notes_map[nc["title_zhs"]]

    save_batch(path, batch)
    sync_index_entry(batch)
    snap = export_catalog_snapshot()
    print(f"批次 {batch_id} 已标记为 {status}（执行者：{agent}），已刷新页面目录快照：{snap.relative_to(REPO_ROOT).as_posix()}")
    return 0


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    parser = argparse.ArgumentParser(description="Viridis Card Studio Agent Batch CLI")
    parser.add_argument("--list", action="store_true", help="列出所有已提交批次")
    parser.add_argument("--show", metavar="BATCH_ID", help="查看批次详情（支持 latest）")
    parser.add_argument("--claim", metavar="BATCH_ID", help="认领批次并标记为 in_progress")
    parser.add_argument("--apply-art", "--apply-assets", dest="apply_art", metavar="BATCH_ID", help="批量转换并接入批次中的卡绘与出牌音效")
    parser.add_argument("--complete", metavar="BATCH_ID", help="标记批次已完成并刷新交互页面快照")
    parser.add_argument("--status", default="applied", choices=["applied", "partial", "rejected"], help="配合 --complete 使用的状态")
    parser.add_argument("--agent", default="Antigravity", help="执行智能体名称")
    parser.add_argument("--summary", default="", help="本次批次执行摘要")
    parser.add_argument("--card-note", action="append", default=[], help="单卡执行回执，格式 ClassName=说明，可重复")
    parser.add_argument("--export-catalog", action="store_true", help="重新扫描源码并导出 studio_data/local/<mode>/catalog_snapshot.json")
    args = parser.parse_args()

    if args.export_catalog:
        snap = export_catalog_snapshot()
        print(f"已刷新目录快照: {snap}")
        return 0
    if args.list:
        return cmd_list()
    if args.show:
        return cmd_show(args.show)
    try:
        if args.claim:
            return cmd_claim(args.claim, args.agent)
        if args.apply_art:
            return cmd_apply_art(args.apply_art)
        if args.complete:
            return cmd_complete(args.complete, args.agent, args.summary, args.card_note, args.status)
    except (OSError, ValueError) as exc:
        print(f"批次操作失败：{exc}", file=sys.stderr)
        return 1

    parser.print_help()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
