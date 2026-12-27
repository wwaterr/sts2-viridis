#!/usr/bin/env python3
"""Interactive local web server for Viridis Card Review & Set 2 Card Art Studio.

Usage:
  python tools/card_studio/server.py --port 8765 [--open]
"""

from __future__ import annotations

import argparse
import base64
import getpass
import io
import json
import mimetypes
import os
import re
import shutil
import subprocess
import sys
import threading
import traceback
import urllib.parse
import webbrowser
from datetime import datetime
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any

from PIL import Image

STUDIO_DIR = Path(__file__).resolve().parent
WEB_DIR = STUDIO_DIR / "web"
if str(STUDIO_DIR) not in sys.path:
    sys.path.insert(0, str(STUDIO_DIR))

from apply_batch import (  # noqa: E402
    INDEX_PATH,
    SUBMISSIONS_DIR,
    infer_batch_mode,
    load_index,
    sync_index_entry,
)
import catalog  # noqa: E402
from catalog import (  # noqa: E402
    ANCIENT_ART_SIZE,
    NORMAL_ART_SIZE,
    REPO_ROOT,
    STUDIO_DATA_DIR,
    SUPPORTED_SFX_EXTS,
    decode_ctex_to_webp_bytes,
    export_catalog_snapshot,
    install_card_art,
    install_card_sfx,
    load_cards_catalog,
    mode_label,
    normalize_mode,
    now_iso,
    remove_card_art,
    remove_card_sfx,
    render_image_to_target,
    set_card_annotation,
    set_card_pool_membership,
)

MAX_SFX_BYTES = 10 * 1024 * 1024

_CATALOG_LOCK = threading.Lock()
_DRAFTS_LOCK = threading.Lock()
_ART_CACHE_LOCK = threading.Lock()

_CATALOG_CACHE: dict[str, Any] = {
    "cards": [],
    "by_class": {},
    "cards_lite": [],
    "fingerprint": None,
}
_ART_BYTES_CACHE: dict[str, tuple[int, int, bytes]] = {}
_DEFAULT_AUTHOR_CACHE: str | None = None
_CLIENT_DISCONNECT_ERRORS = (ConnectionAbortedError, ConnectionResetError, BrokenPipeError)


def _safe_stat_sig(p: Path) -> tuple[int, int]:
    try:
        st = p.stat()
        return (st.st_mtime_ns, st.st_size)
    except OSError:
        return (0, 0)


def _compute_catalog_fingerprint() -> tuple[Any, ...]:
    """Fast (<1ms) filesystem fingerprint to detect external repo updates."""
    cs_max_mtime = 0
    cs_count = 0
    try:
        for entry in os.scandir(catalog.CARDS_DIR):
            if entry.is_file() and entry.name.endswith(".cs"):
                cs_count += 1
                mt = entry.stat().st_mtime_ns
                if mt > cs_max_mtime:
                    cs_max_mtime = mt
    except OSError:
        pass
    return (
        catalog.current_mode(),
        _safe_stat_sig(catalog.LOC_ZHS_CARDS),
        _safe_stat_sig(catalog.LOC_ENG_CARDS),
        _safe_stat_sig(catalog.SFX_META_PATH),
        _safe_stat_sig(catalog.CARD_POOLS_PATH),
        _safe_stat_sig(catalog.CARD_ANNOTATIONS_PATH),
        _safe_stat_sig(catalog.CARDS_DIR)[0],
        _safe_stat_sig(catalog.ASSETS_CARDS_SET1)[0],
        _safe_stat_sig(catalog.ASSETS_CARDS_SET2)[0],
        _safe_stat_sig(catalog.ART_SOURCE_SET2)[0],
        _safe_stat_sig(catalog.ASSETS_AUDIO_CARDS)[0],
        cs_count,
        cs_max_mtime,
    )


def get_catalog(
    force_refresh: bool = False, check_mtime: bool = False
) -> tuple[list[dict[str, Any]], dict[str, dict[str, Any]], list[dict[str, Any]]]:
    """Return cached (cards, by_class, cards_lite) without redundant C# reparsing."""
    if not force_refresh and _CATALOG_CACHE["cards"]:
        if not check_mtime:
            return (
                _CATALOG_CACHE["cards"],
                _CATALOG_CACHE["by_class"],
                _CATALOG_CACHE["cards_lite"],
            )
        fp = _compute_catalog_fingerprint()
        if fp == _CATALOG_CACHE["fingerprint"]:
            return (
                _CATALOG_CACHE["cards"],
                _CATALOG_CACHE["by_class"],
                _CATALOG_CACHE["cards_lite"],
            )

    with _CATALOG_LOCK:
        fp = _compute_catalog_fingerprint()
        if not force_refresh and _CATALOG_CACHE["cards"] and (not check_mtime or fp == _CATALOG_CACHE["fingerprint"]):
            return (
                _CATALOG_CACHE["cards"],
                _CATALOG_CACHE["by_class"],
                _CATALOG_CACHE["cards_lite"],
            )
        cards = load_cards_catalog()
        by_class = {c["class_name"]: c for c in cards}
        cards_lite = [{k: v for k, v in c.items() if k != "source_code"} for c in cards]
        _CATALOG_CACHE["cards"] = cards
        _CATALOG_CACHE["by_class"] = by_class
        _CATALOG_CACHE["cards_lite"] = cards_lite
        _CATALOG_CACHE["fingerprint"] = fp
        return cards, by_class, cards_lite


def _get_cached_art_bytes(path: Path, is_ctex: bool = False) -> bytes | None:
    """Read and cache card art bytes (or decoded .ctex WebP) in memory keyed by mtime/size."""
    try:
        st = path.stat()
    except OSError:
        return None
    key = str(path)
    with _ART_CACHE_LOCK:
        cached = _ART_BYTES_CACHE.get(key)
        if cached and cached[0] == st.st_mtime_ns and cached[1] == st.st_size:
            return cached[2]
    data = decode_ctex_to_webp_bytes(path) if is_ctex else path.read_bytes()
    with _ART_CACHE_LOCK:
        _ART_BYTES_CACHE[key] = (st.st_mtime_ns, st.st_size, data)
    return data

SFX_CONTENT_TYPES = {
    ".ogg": "audio/ogg",
    ".mp3": "audio/mpeg",
    ".wav": "audio/wav",
}


def _find_staged_sfx(snake: str, mode: str | None = None) -> Path | None:
    sdir = catalog.staging_sfx_dir_for_mode(mode)
    for ext in SUPPORTED_SFX_EXTS:
        p = sdir / f"{snake}{ext}"
        if p.is_file():
            return p
    return None


def _clear_staged_sfx(snake: str, mode: str | None = None) -> None:
    sdir = catalog.staging_sfx_dir_for_mode(mode)
    for ext in SUPPORTED_SFX_EXTS:
        p = sdir / f"{snake}{ext}"
        if p.is_file():
            p.unlink()


def _detect_audio_ext(filename: str, data_url: str) -> str:
    ext = Path(filename or "").suffix.lower()
    if ext in SUPPORTED_SFX_EXTS:
        return ext
    head = (data_url[:64] if data_url else "").lower()
    if "audio/ogg" in head or "application/ogg" in head:
        return ".ogg"
    if "audio/mpeg" in head or "audio/mp3" in head:
        return ".mp3"
    if "audio/wav" in head or "audio/x-wav" in head or "audio/wave" in head:
        return ".wav"
    raise ValueError("仅支持 .ogg、.mp3 或 .wav 格式音频文件。")


def detect_default_author() -> str:
    """Detect collaborator name from git user.name (fallback to OS username), cached in memory."""
    global _DEFAULT_AUTHOR_CACHE
    if _DEFAULT_AUTHOR_CACHE is not None:
        return _DEFAULT_AUTHOR_CACHE
    result = ""
    try:
        res = subprocess.run(
            ["git", "config", "user.name"],
            cwd=str(REPO_ROOT),
            capture_output=True,
            text=True,
            timeout=2,
            check=False,
        )
        name = (res.stdout or "").strip()
        if name:
            result = name
    except Exception:
        pass
    if not result:
        try:
            result = getpass.getuser()
        except Exception:
            result = ""
    _DEFAULT_AUTHOR_CACHE = result
    return result


def sanitize_author_slug(author: str) -> str:
    slug = re.sub(r"[^a-zA-Z0-9_-]+", "-", author.strip().lower()).strip("-_")
    return slug[:20]


def _load_drafts_store(mode: str | None = None) -> dict[str, Any]:
    dpath = catalog.drafts_path_for_mode(mode)
    if not dpath.is_file():
        return {"updated_at": now_iso(), "drafts": {}, "new_cards": {}}
    try:
        data = json.loads(dpath.read_text(encoding="utf-8"))
        if not isinstance(data, dict):
            return {"updated_at": now_iso(), "drafts": {}, "new_cards": {}}
        return {
            "updated_at": data.get("updated_at", now_iso()),
            "drafts": data.get("drafts", {}) if isinstance(data.get("drafts"), dict) else {},
            "new_cards": data.get("new_cards", {}) if isinstance(data.get("new_cards"), dict) else {},
        }
    except Exception:
        return {"updated_at": now_iso(), "drafts": {}, "new_cards": {}}


def _save_drafts_store(
    drafts: dict[str, dict[str, Any]],
    new_cards: dict[str, dict[str, Any]],
    mode: str | None = None,
) -> None:
    dpath = catalog.drafts_path_for_mode(mode)
    dpath.parent.mkdir(parents=True, exist_ok=True)
    payload = {
        "updated_at": now_iso(),
        "mode": normalize_mode(catalog.current_mode() if mode is None else mode),
        "drafts": drafts,
        "new_cards": new_cards,
    }
    raw = json.dumps(payload, ensure_ascii=False, indent=2)
    tmp_path = dpath.with_suffix(".json.tmp")
    tmp_path.write_text(raw, encoding="utf-8")
    os.replace(tmp_path, dpath)


def load_drafts() -> dict[str, dict[str, Any]]:
    return _load_drafts_store()["drafts"]


def save_drafts(drafts: dict[str, dict[str, Any]]) -> None:
    store = _load_drafts_store()
    _save_drafts_store(drafts, store["new_cards"])


def load_new_cards() -> dict[str, dict[str, Any]]:
    return _load_drafts_store()["new_cards"]


def save_new_cards(new_cards: dict[str, dict[str, Any]]) -> None:
    store = _load_drafts_store()
    _save_drafts_store(store["drafts"], new_cards)


def _new_card_staged_paths(temp_id: str, target_set: str, mode: str | None = None) -> tuple[Path, Path]:
    adir = catalog.staging_art_dir_for_mode(mode)
    suffix = "set1" if target_set == "set1" else "set2"
    return (
        adir / f"{temp_id}_{suffix}_raw.png",
        adir / f"{temp_id}_{suffix}.png",
    )


def decode_data_url(data_url: str) -> bytes:
    if "," in data_url:
        _, b64 = data_url.split(",", 1)
    else:
        b64 = data_url
    return base64.b64decode(b64)


def _staged_paths(snake: str, target_set: str, mode: str | None = None) -> tuple[Path, Path]:
    adir = catalog.staging_art_dir_for_mode(mode)
    if target_set == "set1":
        return adir / f"{snake}_set1_raw.png", adir / f"{snake}_set1.png"
    return adir / f"{snake}_raw.png", adir / f"{snake}.png"


def _has_draft_content(d: dict[str, Any]) -> bool:
    has_proposed = any(str(v).strip() for v in (d.get("proposed") or {}).values())
    return (
        bool(str(d.get("notes", "")).strip())
        or bool(d.get("tags"))
        or bool(str(d.get("pool_target", "")).strip())
        or d.get("pool1_target") is not None
        or d.get("pool2_target") is not None
        or d.get("annotation") is not None
        or has_proposed
        or d.get("art_action") in ("set", "remove")
        or d.get("art_set1_action") in ("set", "remove")
        or d.get("sfx_action") in ("set", "remove")
    )


def render_batch_markdown(batch: dict[str, Any]) -> str:
    set1_cnt = sum(1 for it in batch.get("items", []) if it.get("art_set1_action") in ("set", "remove"))
    set2_cnt = sum(1 for it in batch.get("items", []) if it.get("art_action") in ("set", "remove"))
    new_cards = batch.get("new_cards", []) or []
    b_mode = infer_batch_mode(batch)
    b_mode_lbl = mode_label(b_mode)
    lines: list[str] = [
        f"# Viridis Card Studio 阶段性修改提交 `{batch['batch_id']}`",
        "",
        f"- **目标版本**：{b_mode_lbl} (`{b_mode}`)",
        f"- **标题**：{batch.get('title') or '（未命名批次）'}",
        f"- **提交者**：{batch.get('author') or '（未署名）'}",
        f"- **提交时间**：{batch.get('created_at')}",
        f"- **状态**：`{batch.get('status', 'pending')}`",
        f"- **现有卡牌调整**：{len(batch.get('items', []))} 张 · **新增卡牌**：{len(new_cards)} 张",
        f"- **第一套卡绘变更**：{set1_cnt} 张 · **第二套卡绘变更**：{set2_cnt} 张",
        "- **描述规则**：`【升级前】（升级后）《升2级，如果有》`",
        "",
    ]
    if batch.get("global_notes"):
        lines.extend(["## 全局说明", "", batch["global_notes"], ""])

    if batch.get("items"):
        lines.extend(["## 现有卡牌修改清单", ""])
        for idx, item in enumerate(batch.get("items", []), start=1):
            lines.append(
                f"### {idx}. {item.get('title_zhs', item['class_name'])} (`{item['class_name']}`)"
            )
            lines.append(
                f"- **源码定位**：`{item.get('source_file', '')}` · 当前：`{item.get('current_summary', '')}`"
            )
            p1_t = item.get("pool1_target")
            p2_t = item.get("pool2_target")
            if p1_t is not None or p2_t is not None:
                pool_changes: list[str] = []
                if p1_t is True:
                    pool_changes.append("牌池1（主支）：加入")
                elif p1_t is False:
                    pool_changes.append("牌池1（主支）：移出")
                if p2_t is True:
                    pool_changes.append("牌池2（修改支）：加入")
                elif p2_t is False:
                    pool_changes.append("牌池2（修改支）：移出")
                refs = item.get("referenced_by") or []
                will_have_any = (
                    (p1_t if p1_t is not None else item.get("current_in_pool1", False))
                    or (p2_t if p2_t is not None else item.get("current_in_pool2", False))
                )
                ref_note = (
                    "移出后两个牌池均不包含且无其他代码引用"
                    if (not will_have_any and not refs)
                    else (f"仍被以下文件引用：{', '.join(refs)}" if refs else "")
                )
                lines.append(
                    f"- **双牌池调整**：{' · '.join(pool_changes)}"
                    + (f"（{ref_note}）" if ref_note else "")
                )
            else:
                pool_target = item.get("pool_target") or ""
                if pool_target:
                    cur_pool = item.get("current_pool") or ""
                    refs = item.get("referenced_by") or []
                    ref_note = (
                        "无其他代码引用，移入 Token 池后等效停用"
                        if (pool_target == "TokenCardPool" and not refs)
                        else (f"仍被以下文件引用：{', '.join(refs)}" if refs else "")
                    )
                    lines.append(
                        f"- **卡池切换**：`{cur_pool}` → `{pool_target}`"
                        + (f"（{ref_note}）" if ref_note else "")
                    )
            if item.get("tags"):
                lines.append(f"- **分类标签**：{', '.join(item['tags'])}")
            proposed = item.get("proposed") or {}
            non_empty = {k: v for k, v in proposed.items() if str(v).strip()}
            if non_empty:
                lines.append("- **建议字段调整**：")
                for k, v in non_empty.items():
                    lines.append(f"  - `{k}`: {v}")
            if item.get("notes"):
                lines.append(f"- **修改意见**：\n\n> " + item["notes"].replace("\n", "\n> "))
            if item.get("annotation") is not None:
                ann_txt = str(item["annotation"]).strip()
                lines.append(
                    "- **自由注释文本**：\n\n> " + ann_txt.replace("\n", "\n> ")
                    if ann_txt
                    else "- **自由注释文本**：请求清空"
                )
            art1_action = item.get("art_set1_action", "keep")
            if art1_action == "set":
                lines.append(
                    f"- **第一套卡绘**：新增/替换 → `{item.get('art_set1_file')}`"
                    f"（裁切参数：`{json.dumps(item.get('art_set1_crop') or {}, ensure_ascii=False)}`）"
                )
            elif art1_action == "remove":
                lines.append("- **第一套卡绘**：请求移除当前第一套专属卡绘（恢复占位图）")
            art_action = item.get("art_action", "keep")
            if art_action == "set":
                lines.append(
                    f"- **第二套卡绘**：新增/替换 → `{item.get('art_file')}`"
                    f"（裁切参数：`{json.dumps(item.get('art_crop') or {}, ensure_ascii=False)}`）"
                )
            elif art_action == "remove":
                lines.append("- **第二套卡绘**：请求移除当前第二套卡绘（回退至第一套）")
            sfx_action = item.get("sfx_action", "keep")
            if sfx_action == "set":
                vol = float(item.get("sfx_volume_db", 0.0))
                lines.append(
                    f"- **打出音效**：新增/替换 → `{item.get('sfx_file')}`（音量增益：`{vol:+.1f} dB`）"
                )
            elif sfx_action == "remove":
                lines.append("- **打出音效**：请求移除当前自定义打出音效")
            lines.append("")

    if new_cards:
        lines.extend(["## 新增卡牌清单", ""])
        for idx, nc in enumerate(new_cards, start=1):
            cls_hint = f"（建议类名：`{nc['class_name_hint']}`）" if nc.get("class_name_hint") else ""
            eng_hint = f" / {nc['title_eng']}" if nc.get("title_eng") else ""
            lines.append(f"### N{idx}. {nc.get('title_zhs')}{eng_hint}{cls_hint} [`{nc.get('temp_id')}`]")
            lines.append(
                f"- **基础属性**：{nc.get('cost', '1')}费 · {nc.get('rarity', 'Common')} · "
                f"{nc.get('card_type', 'Skill')} · 目标 `{nc.get('target', 'Self')}` · 卡池 `{nc.get('pool', 'ViridisCardPool')}`"
            )
            if nc.get("keywords"):
                lines.append(f"- **关键词/特性**：{', '.join(nc['keywords'])}")
            if nc.get("description"):
                lines.append(f"- **卡牌描述（【升级前】（升级后）《升2级，如果有》）**：\n\n> " + nc["description"].replace("\n", "\n> "))
            if nc.get("annotation"):
                lines.append(f"- **自由注释文本**：\n\n> " + str(nc["annotation"]).replace("\n", "\n> "))
            if nc.get("mechanics_notes"):
                lines.append(f"- **机制与实现补充**：\n\n> " + nc["mechanics_notes"].replace("\n", "\n> "))
            if nc.get("art_set1_file"):
                lines.append(f"- **附带第一套卡绘**：`{nc['art_set1_file']}`")
            if nc.get("art_set2_file"):
                lines.append(f"- **附带第二套卡绘**：`{nc['art_set2_file']}`")
            lines.append("")

    lines.extend(
        [
            "## 智能体执行步骤",
            "",
            f"1. 查看完整 JSON：`python tools/card_studio/apply_batch.py --show {batch['batch_id']}`",
            f"2. 认领批次：`python tools/card_studio/apply_batch.py --claim {batch['batch_id']} --agent <你的名称>`",
            f"3. 自动接入现有卡牌的第一套/第二套卡绘、音效、自由注释与牌池：`python tools/card_studio/apply_batch.py --apply-art {batch['batch_id']}`",
            f"4. 按 `{b_mode_lbl}` 分支完成现有卡牌调整与新增卡牌的 C# 类（`src/Cards/*.cs`）、中英文本地化（`assets/localization/{{zhs,eng}}/cards.json`）及附带卡绘接入",
            "5. 运行 `build.ps1` 编译、打包并执行 `python -B -X utf8 tools/verify_solo.py` 校验资源与双语文本",
            f"6. 回写执行结果并刷新交互页面：`python tools/card_studio/apply_batch.py --complete {batch['batch_id']} --agent <你的名称> --summary \"...\"`",
            "",
        ]
    )
    return "\n".join(lines)


def create_submission_batch(
    title: str,
    global_notes: str,
    selected_classes: list[str] | None = None,
    selected_new_card_ids: list[str] | None = None,
    author: str = "",
) -> dict[str, Any]:
    store = _load_drafts_store()
    drafts = store["drafts"]
    new_cards_map = store["new_cards"]

    if selected_classes is not None:
        target_keys = [c for c in selected_classes if c in drafts]
    else:
        target_keys = list(drafts.keys())

    if selected_new_card_ids is not None:
        target_new_ids = [nid for nid in selected_new_card_ids if nid in new_cards_map]
    else:
        target_new_ids = list(new_cards_map.keys())

    if not target_keys and not target_new_ids:
        raise ValueError("当前没有已保存的修改草稿或新增卡牌可提交。")

    _, catalog_by_class, _ = get_catalog()
    author_clean = author.strip() or detect_default_author()
    slug = sanitize_author_slug(author_clean)
    ts_part = datetime.now().strftime("%Y%m%d_%H%M%S")
    batch_id = f"batch_{ts_part}_{slug}" if slug else f"batch_{ts_part}"
    batch_art_dir = SUBMISSIONS_DIR / batch_id / "art"
    SUBMISSIONS_DIR.mkdir(parents=True, exist_ok=True)

    items: list[dict[str, Any]] = []
    for cls in target_keys:
        draft = drafts[cls]
        card = catalog_by_class.get(cls)
        snake = card["snake_name"] if card else draft.get("snake_name", cls.lower())
        set1_stem = (card["art"].get("set1_stem") if card else None) or snake

        art_set1_action = draft.get("art_set1_action", "keep")
        archived_art1_rel: str | None = None
        if art_set1_action == "set":
            raw_staged1, preview_staged1 = _staged_paths(snake, "set1")
            src1 = raw_staged1 if raw_staged1.is_file() else preview_staged1
            if src1.is_file():
                batch_art_dir.mkdir(parents=True, exist_ok=True)
                dst1 = batch_art_dir / f"{snake}_set1.png"
                shutil.copy2(src1, dst1)
                archived_art1_rel = dst1.relative_to(REPO_ROOT).as_posix()
                if preview_staged1.is_file():
                    shutil.copy2(preview_staged1, batch_art_dir / f"{snake}_set1_preview.png")

        art_action = draft.get("art_action", "keep")
        archived_art_rel: str | None = None
        if art_action == "set":
            raw_staged, preview_staged = _staged_paths(snake, "set2")
            src_to_copy = raw_staged if raw_staged.is_file() else preview_staged
            if src_to_copy.is_file():
                batch_art_dir.mkdir(parents=True, exist_ok=True)
                dst_art = batch_art_dir / f"{snake}.png"
                shutil.copy2(src_to_copy, dst_art)
                archived_art_rel = dst_art.relative_to(REPO_ROOT).as_posix()
                if preview_staged.is_file():
                    shutil.copy2(preview_staged, batch_art_dir / f"{snake}_preview.png")

        sfx_action = draft.get("sfx_action", "keep")
        archived_sfx_rel: str | None = None
        if sfx_action == "set":
            staged_sfx = _find_staged_sfx(snake)
            if staged_sfx is not None:
                batch_sfx_dir = SUBMISSIONS_DIR / batch_id / "sfx"
                batch_sfx_dir.mkdir(parents=True, exist_ok=True)
                dst_sfx = batch_sfx_dir / staged_sfx.name
                shutil.copy2(staged_sfx, dst_sfx)
                archived_sfx_rel = dst_sfx.relative_to(REPO_ROOT).as_posix()

        current_summary = ""
        if card:
            cost_str = f"{card['cost']}费" if card["cost"] == card["upgraded_cost"] else f"{card['cost']}({card['upgraded_cost']})费"
            current_summary = f"{cost_str} / {card['rarity']} / {card['card_type']} / {card['pool']}"

        items.append(
            {
                "class_name": cls,
                "snake_name": snake,
                "set1_stem": set1_stem,
                "loc_key": card["loc_key"] if card else "",
                "title_zhs": card["title_zhs"] if card else cls,
                "title_eng": card["title_eng"] if card else cls,
                "source_file": card["source_file"] if card else "",
                "start_line": card["start_line"] if card else None,
                "is_ancient_aspect": bool(card["art"]["is_ancient_aspect"]) if card else False,
                "current_pool": card["pool"] if card else "",
                "current_in_pool1": bool(card.get("in_pool1", False)) if card else False,
                "current_in_pool2": bool(card.get("in_pool2", False)) if card else False,
                "referenced_by": card.get("referenced_by", []) if card else [],
                "pool1_target": draft.get("pool1_target"),
                "pool2_target": draft.get("pool2_target"),
                "pool_target": draft.get("pool_target", ""),
                "annotation": draft.get("annotation"),
                "current_summary": current_summary,
                "current_snapshot": {
                    "cost": card["cost"],
                    "upgraded_cost": card["upgraded_cost"],
                    "rarity": card["rarity"],
                    "card_type": card["card_type"],
                    "pool": card["pool"],
                    "desc_zhs_raw": card["desc_zhs_raw"],
                    "desc_eng_raw": card["desc_eng_raw"],
                    "keywords": card["keywords"],
                    "upgraded_keywords": card["upgraded_keywords"],
                    "dynamic_vars": card["dynamic_vars"],
                }
                if card
                else {},
                "tags": draft.get("tags", []),
                "notes": draft.get("notes", ""),
                "proposed": draft.get("proposed", {}),
                "art_set1_action": art_set1_action,
                "art_set1_file": archived_art1_rel,
                "art_set1_crop": draft.get("art_set1_crop", {}),
                "art_action": art_action,
                "art_file": archived_art_rel,
                "art_crop": draft.get("art_crop", {}),
                "sfx_action": sfx_action,
                "sfx_file": archived_sfx_rel,
                "sfx_volume_db": float(draft.get("sfx_volume_db", 0.0)),
                "status": "pending",
            }
        )

    new_cards_list: list[dict[str, Any]] = []
    for nid in target_new_ids:
        nc = dict(new_cards_map[nid])
        art1_rel: str | None = None
        art2_rel: str | None = None
        if nc.get("has_art_set1"):
            raw1, prev1 = _new_card_staged_paths(nid, "set1")
            src1 = raw1 if raw1.is_file() else prev1
            if src1.is_file():
                batch_art_dir.mkdir(parents=True, exist_ok=True)
                dst1 = batch_art_dir / f"{nid}_set1.png"
                shutil.copy2(src1, dst1)
                art1_rel = dst1.relative_to(REPO_ROOT).as_posix()
                if prev1.is_file():
                    shutil.copy2(prev1, batch_art_dir / f"{nid}_set1_preview.png")
        if nc.get("has_art_set2"):
            raw2, prev2 = _new_card_staged_paths(nid, "set2")
            src2 = raw2 if raw2.is_file() else prev2
            if src2.is_file():
                batch_art_dir.mkdir(parents=True, exist_ok=True)
                dst2 = batch_art_dir / f"{nid}_set2.png"
                shutil.copy2(src2, dst2)
                art2_rel = dst2.relative_to(REPO_ROOT).as_posix()
                if prev2.is_file():
                    shutil.copy2(prev2, batch_art_dir / f"{nid}_set2_preview.png")
        nc["art_set1_file"] = art1_rel
        nc["art_set2_file"] = art2_rel
        nc["status"] = "pending"
        new_cards_list.append(nc)

    total_cnt = len(items) + len(new_cards_list)
    default_title_parts = []
    if items:
        default_title_parts.append(f"调整 {len(items)} 张")
    if new_cards_list:
        default_title_parts.append(f"新增 {len(new_cards_list)} 张")
    b_mode = catalog.current_mode()
    b_mode_lbl = mode_label(b_mode)
    batch: dict[str, Any] = {
        "schema_version": 4,
        "batch_id": batch_id,
        "mode": b_mode,
        "mode_label": b_mode_lbl,
        "description_notation": "【升级前】（升级后）《升2级，如果有》",
        "title": title.strip() or f"阶段性提交（{b_mode_lbl} · {' / '.join(default_title_parts) or f'{total_cnt} 张'}）",
        "author": author_clean,
        "global_notes": global_notes.strip(),
        "status": "pending",
        "created_at": now_iso(),
        "items": items,
        "new_cards": new_cards_list,
    }

    batch_json_path = SUBMISSIONS_DIR / f"{batch_id}.json"
    batch_md_path = SUBMISSIONS_DIR / f"{batch_id}.md"
    batch_json_path.write_text(json.dumps(batch, ensure_ascii=False, indent=2), encoding="utf-8")
    batch_md_path.write_text(render_batch_markdown(batch), encoding="utf-8")
    sync_index_entry(batch)

    # Clear submitted drafts, new cards, and staging images/SFX
    for cls in target_keys:
        card = catalog_by_class.get(cls)
        snake = card["snake_name"] if card else drafts[cls].get("snake_name", cls.lower())
        drafts.pop(cls, None)
        for p in (*_staged_paths(snake, "set1"), *_staged_paths(snake, "set2")):
            if p.is_file():
                p.unlink()
        _clear_staged_sfx(snake)
    for nid in target_new_ids:
        new_cards_map.pop(nid, None)
        for p in (*_new_card_staged_paths(nid, "set1"), *_new_card_staged_paths(nid, "set2")):
            if p.is_file():
                p.unlink()
    _save_drafts_store(drafts, new_cards_map)

    agent_prompt = (
        f"请读取并执行 Viridis Card Studio 提交的修改批次 `{batch_id}`（目标分支：**{b_mode_lbl}**；"
        f"文件：`studio_data/submissions/{batch_id}.json` / `.md`；描述规则：`【升级前】（升级后）《升2级，如果有》`）。"
        f"请遵循 `tools/card_studio/AGENT_WORKFLOW.md` 完成卡牌调整（含牌池与新增卡牌）、"
        f"运行 `--apply-art {batch_id}` 更新第一套/第二套卡绘、音效与自由注释、"
        f"运行 `build.ps1` 与 `verify_solo.py` 验证构建与打包，并执行 `--complete {batch_id}` 将结果回写刷新到交互页面。"
    )
    return {"batch": batch, "agent_prompt": agent_prompt}


def build_card_history_map() -> dict[str, list[dict[str, Any]]]:
    history: dict[str, list[dict[str, Any]]] = {}
    if not SUBMISSIONS_DIR.is_dir():
        return history
    for jpath in sorted(SUBMISSIONS_DIR.glob("batch_*.json"), reverse=True):
        try:
            batch = json.loads(jpath.read_text(encoding="utf-8"))
        except Exception:
            continue
        for it in batch.get("items", []):
            cls = it.get("class_name")
            if not cls:
                continue
            b_mode = infer_batch_mode(batch)
            history.setdefault(cls, []).append(
                {
                    "batch_id": batch.get("batch_id"),
                    "mode": b_mode,
                    "mode_label": mode_label(b_mode),
                    "title": batch.get("title", ""),
                    "status": it.get("status") or batch.get("status", "pending"),
                    "created_at": batch.get("created_at"),
                    "applied_at": it.get("applied_at") or batch.get("applied_at"),
                    "applied_by": it.get("applied_by") or batch.get("applied_by"),
                    "notes": it.get("notes", ""),
                    "art_action": it.get("art_action", "keep"),
                    "agent_note": it.get("agent_note", ""),
                }
            )
    return history


class CardStudioHTTPServer(ThreadingHTTPServer):
    daemon_threads = True
    # On Windows, SO_REUSEADDR permits two processes to bind the same port simultaneously.
    allow_reuse_address = os.name != "nt"


class CardStudioHandler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    server_version = "ViridisCardStudio/1.1"

    def log_message(self, format: str, *args: Any) -> None:  # noqa: A002
        # Keep console output tidy
        pass

    def _send_empty(self, status: int) -> None:
        try:
            self.send_response(status)
            self.send_header("Content-Length", "0")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
        except _CLIENT_DISCONNECT_ERRORS:
            pass

    def _send_json(self, payload: Any, status: int = HTTPStatus.OK) -> None:
        raw = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        try:
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(raw)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(raw)
        except _CLIENT_DISCONNECT_ERRORS:
            pass

    def _send_bytes(self, data: bytes, content_type: str, cache: str = "no-store") -> None:
        try:
            self.send_response(HTTPStatus.OK)
            self.send_header("Content-Type", content_type)
            self.send_header("Content-Length", str(len(data)))
            self.send_header("Cache-Control", cache)
            self.end_headers()
            self.wfile.write(data)
        except _CLIENT_DISCONNECT_ERRORS:
            pass

    def _send_audio_bytes(self, data: bytes, content_type: str, cache: str = "no-store") -> None:
        """Serve audio with HTTP Range support so HTML5 <audio> plays and seeks cleanly."""
        total = len(data)
        range_hdr = self.headers.get("Range")
        try:
            if range_hdr and range_hdr.startswith("bytes="):
                spec = range_hdr.removeprefix("bytes=").split(",")[0].strip()
                start_s, _, end_s = spec.partition("-")
                start = int(start_s) if start_s else 0
                end = int(end_s) if end_s else total - 1
                start = max(0, min(start, total - 1)) if total else 0
                end = max(start, min(end, total - 1)) if total else 0
                chunk = data[start : end + 1] if total else b""
                self.send_response(HTTPStatus.PARTIAL_CONTENT)
                self.send_header("Content-Type", content_type)
                self.send_header("Accept-Ranges", "bytes")
                self.send_header("Content-Range", f"bytes {start}-{end}/{total}")
                self.send_header("Content-Length", str(len(chunk)))
                self.send_header("Cache-Control", cache)
                self.end_headers()
                self.wfile.write(chunk)
                return

            self.send_response(HTTPStatus.OK)
            self.send_header("Content-Type", content_type)
            self.send_header("Accept-Ranges", "bytes")
            self.send_header("Content-Length", str(total))
            self.send_header("Cache-Control", cache)
            self.end_headers()
            self.wfile.write(data)
        except _CLIENT_DISCONNECT_ERRORS:
            pass

    def _read_json_body(self) -> dict[str, Any]:
        length = int(self.headers.get("Content-Length", "0"))
        if length <= 0:
            return {}
        raw = self.rfile.read(length)
        return json.loads(raw.decode("utf-8"))

    def do_GET(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        query = urllib.parse.parse_qs(parsed.query)

        try:
            if path == "/api/state":
                force_refresh = (query.get("refresh") or ["0"])[0] in ("1", "true")
                cards, _, cards_lite = get_catalog(force_refresh=force_refresh, check_mtime=True)
                with _DRAFTS_LOCK:
                    store = _load_drafts_store()
                submissions = load_index()
                cur_mode = catalog.current_mode()
                self._send_json(
                    {
                        "server_time": now_iso(),
                        "repo_root": str(REPO_ROOT),
                        "mode": cur_mode,
                        "mode_label": mode_label(cur_mode),
                        "single_mode": True,
                        "has_isolated_cards": any(c.get("is_isolated") for c in cards),
                        "supports_annotations": True,
                        "default_author": detect_default_author(),
                        "total_cards": len(cards),
                        "set2_count": sum(1 for c in cards if c["art"]["has_set2"]),
                        "cards": cards_lite,
                        "drafts": store["drafts"],
                        "new_cards": store["new_cards"],
                        "submissions": submissions.get("batches", []),
                        "card_history": build_card_history_map(),
                    }
                )
                return

            if path.startswith("/api/cards/"):
                class_name = urllib.parse.unquote(path.removeprefix("/api/cards/")).strip("/")
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                if not card:
                    self._send_json({"error": f"Unknown card {class_name}"}, HTTPStatus.NOT_FOUND)
                    return
                self._send_json({"class_name": class_name, "source_code": card.get("source_code", "")})
                return

            if path == "/api/catalog":
                cards, _, _ = get_catalog(force_refresh=True)
                export_catalog_snapshot()
                self._send_json({"generated_at": now_iso(), "cards": cards})
                return

            if path.startswith("/api/submissions/"):
                batch_id = urllib.parse.unquote(path.removeprefix("/api/submissions/")).strip("/")
                if not re.fullmatch(r"[A-Za-z0-9_\-]+", batch_id):
                    self._send_json({"error": "Invalid batch_id"}, HTTPStatus.BAD_REQUEST)
                    return
                jpath = SUBMISSIONS_DIR / f"{batch_id}.json"
                mpath = SUBMISSIONS_DIR / f"{batch_id}.md"
                if not jpath.is_file():
                    self._send_json({"error": "Batch not found"}, HTTPStatus.NOT_FOUND)
                    return
                batch = json.loads(jpath.read_text(encoding="utf-8"))
                b_mode = infer_batch_mode(batch)
                b_mode_lbl = mode_label(b_mode)
                batch.setdefault("mode", b_mode)
                batch.setdefault("mode_label", b_mode_lbl)
                md = mpath.read_text(encoding="utf-8") if mpath.is_file() else ""
                agent_prompt = (
                    f"请读取并执行 Viridis Card Studio 提交的修改批次 `{batch_id}`（目标分支：**{b_mode_lbl}**；"
                    f"文件：`studio_data/submissions/{batch_id}.json` / `.md`；描述规则：`【升级前】（升级后）《升2级，如果有》`）。"
                    f"请遵循 `tools/card_studio/AGENT_WORKFLOW.md` 完成卡牌调整、第一/二套卡绘、打出音效与自由注释更新（`--apply-art {batch_id}`），运行 `build.ps1` 与 `verify_solo.py` 验证构建并执行 `--complete {batch_id}` 回写页面状态。"
                )
                self._send_json({"batch": batch, "markdown": md, "agent_prompt": agent_prompt})
                return

            if path.startswith("/api/art/"):
                self._handle_art_get(path)
                return

            if path.startswith("/api/sfx/"):
                self._handle_sfx_get(path)
                return

            # Static frontend files
            rel = "index.html" if path in ("/", "") else path.lstrip("/")
            if ".." in rel:
                self._send_empty(HTTPStatus.FORBIDDEN)
                return
            file_path = WEB_DIR / rel
            if not file_path.is_file():
                self._send_empty(HTTPStatus.NOT_FOUND)
                return
            ctype, _ = mimetypes.guess_type(str(file_path))
            if file_path.suffix == ".js":
                ctype = "application/javascript; charset=utf-8"
            elif file_path.suffix == ".css":
                ctype = "text/css; charset=utf-8"
            elif file_path.suffix == ".html":
                ctype = "text/html; charset=utf-8"
            self._send_bytes(file_path.read_bytes(), ctype or "application/octet-stream", cache="no-cache")
        except _CLIENT_DISCONNECT_ERRORS:
            return
        except Exception as ex:
            traceback.print_exc(file=sys.stderr)
            self._send_json({"error": str(ex)}, HTTPStatus.INTERNAL_SERVER_ERROR)

    def _handle_art_get(self, path: str) -> None:
        parts = [urllib.parse.unquote(p) for p in path.removeprefix("/api/art/").split("/") if p]
        if len(parts) < 2:
            self._send_empty(HTTPStatus.NOT_FOUND)
            return
        kind = parts[0]

        if kind == "batch" and len(parts) == 3:
            batch_id, fname = parts[1], parts[2]
            if not re.fullmatch(r"[A-Za-z0-9_\-]+", batch_id) or not re.fullmatch(r"[A-Za-z0-9_.\-]+", fname):
                self._send_empty(HTTPStatus.BAD_REQUEST)
                return
            target = SUBMISSIONS_DIR / batch_id / "art" / fname
            data = _get_cached_art_bytes(target, is_ctex=False)
            if data is None:
                self._send_empty(HTTPStatus.NOT_FOUND)
                return
            self._send_bytes(data, "image/png", cache="public, max-age=3600")
            return

        if kind in ("new1", "new2"):
            temp_id = parts[1]
            if not re.fullmatch(r"[A-Za-z0-9_\-]+", temp_id):
                self._send_empty(HTTPStatus.BAD_REQUEST)
                return
            _, staged_png = _new_card_staged_paths(temp_id, "set1" if kind == "new1" else "set2")
            if staged_png.is_file():
                self._send_bytes(staged_png.read_bytes(), "image/png")
                return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        class_name = parts[1]
        _, by_class, _ = get_catalog()
        card = by_class.get(class_name)
        if not card:
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        snake = card["snake_name"]
        if kind == "set1":
            ctex = REPO_ROOT / card["art"]["set1_ctex"]
            data = _get_cached_art_bytes(ctex, is_ctex=True)
            if data is not None:
                self._send_bytes(data, "image/webp", cache="public, max-age=3600")
                return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        if kind == "set2":
            png_path = catalog.ART_SOURCE_SET2 / f"{snake}.png"
            data = _get_cached_art_bytes(png_path, is_ctex=False)
            if data is not None:
                self._send_bytes(data, "image/png", cache="public, max-age=3600")
                return
            ctex_path = catalog.ASSETS_CARDS_SET2 / f"{snake}.ctex"
            data = _get_cached_art_bytes(ctex_path, is_ctex=True)
            if data is not None:
                self._send_bytes(data, "image/webp", cache="public, max-age=3600")
                return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        if kind == "staged1":
            _, staged_png = _staged_paths(snake, "set1")
            if staged_png.is_file():
                self._send_bytes(staged_png.read_bytes(), "image/png")
                return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        if kind in ("staged", "staged2"):
            _, staged_png = _staged_paths(snake, "set2")
            if staged_png.is_file():
                self._send_bytes(staged_png.read_bytes(), "image/png")
                return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        self._send_empty(HTTPStatus.NOT_FOUND)

    def _handle_sfx_get(self, path: str) -> None:
        parts = [urllib.parse.unquote(p) for p in path.removeprefix("/api/sfx/").split("/") if p]
        if len(parts) < 2:
            self._send_empty(HTTPStatus.NOT_FOUND)
            return
        kind = parts[0]

        if kind == "batch" and len(parts) == 3:
            batch_id, fname = parts[1], parts[2]
            if not re.fullmatch(r"[A-Za-z0-9_\-]+", batch_id) or not re.fullmatch(r"[A-Za-z0-9_.\-]+", fname):
                self._send_empty(HTTPStatus.BAD_REQUEST)
                return
            target = SUBMISSIONS_DIR / batch_id / "sfx" / fname
            if not target.is_file():
                self._send_empty(HTTPStatus.NOT_FOUND)
                return
            ctype = SFX_CONTENT_TYPES.get(target.suffix.lower(), "application/octet-stream")
            self._send_audio_bytes(target.read_bytes(), ctype, cache="public, max-age=3600")
            return

        class_name = parts[1]
        _, by_class, _ = get_catalog()
        card = by_class.get(class_name)
        if not card:
            self._send_empty(HTTPStatus.NOT_FOUND)
            return
        snake = card["snake_name"]

        if kind == "staged":
            p = _find_staged_sfx(snake)
            if p is not None:
                self._send_audio_bytes(p.read_bytes(), SFX_CONTENT_TYPES.get(p.suffix.lower(), "application/octet-stream"))
                return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        if kind == "active":
            for ext in SUPPORTED_SFX_EXTS:
                p = catalog.ASSETS_AUDIO_CARDS / f"{snake}{ext}"
                if p.is_file():
                    self._send_audio_bytes(
                        p.read_bytes(),
                        SFX_CONTENT_TYPES.get(ext, "application/octet-stream"),
                        cache="public, max-age=3600",
                    )
                    return
            self._send_empty(HTTPStatus.NOT_FOUND)
            return

        self._send_empty(HTTPStatus.NOT_FOUND)

    def do_PUT(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        try:
            if path.startswith("/api/drafts/"):
                class_name = urllib.parse.unquote(path.removeprefix("/api/drafts/")).strip("/")
                body = self._read_json_body()
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                if not card:
                    self._send_json({"error": f"Unknown card {class_name}"}, HTTPStatus.NOT_FOUND)
                    return

                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    existing = drafts.get(class_name, {})
                    cur_ann = (card.get("annotation") or "").strip()
                    if "annotation" in body:
                        raw_ann = body.get("annotation")
                        if raw_ann is None:
                            next_ann = None
                        else:
                            s_ann = str(raw_ann).strip()
                            next_ann = s_ann if s_ann != cur_ann else None
                    else:
                        next_ann = existing.get("annotation")
                    updated = {
                        "class_name": class_name,
                        "snake_name": card["snake_name"],
                        "title_zhs": card["title_zhs"],
                        "notes": str(body.get("notes", existing.get("notes", ""))),
                        "tags": body.get("tags", existing.get("tags", [])),
                        "pool_target": str(body.get("pool_target", existing.get("pool_target", ""))),
                        "pool1_target": body["pool1_target"] if "pool1_target" in body else existing.get("pool1_target"),
                        "pool2_target": body["pool2_target"] if "pool2_target" in body else existing.get("pool2_target"),
                        "annotation": next_ann,
                        "proposed": body.get("proposed", existing.get("proposed", {})),
                        "art_set1_action": body.get("art_set1_action", existing.get("art_set1_action", "keep")),
                        "art_set1_crop": body.get("art_set1_crop", existing.get("art_set1_crop", {})),
                        "art_set1_filename": body.get("art_set1_filename", existing.get("art_set1_filename", "")),
                        "art_action": body.get("art_action", existing.get("art_action", "keep")),
                        "art_crop": body.get("art_crop", existing.get("art_crop", {})),
                        "art_filename": body.get("art_filename", existing.get("art_filename", "")),
                        "sfx_action": body.get("sfx_action", existing.get("sfx_action", "keep")),
                        "sfx_filename": body.get("sfx_filename", existing.get("sfx_filename", "")),
                        "sfx_ext": body.get("sfx_ext", existing.get("sfx_ext", "")),
                        "sfx_volume_db": float(body.get("sfx_volume_db", existing.get("sfx_volume_db", 0.0))),
                        "updated_at": now_iso(),
                    }

                    if _has_draft_content(updated):
                        drafts[class_name] = updated
                    else:
                        drafts.pop(class_name, None)

                    save_drafts(drafts)
                    result_draft = drafts.get(class_name)
                    draft_count = len(drafts)
                self._send_json({"ok": True, "draft": result_draft, "draft_count": draft_count})
                return

            if path.startswith("/api/new-cards/"):
                temp_id = urllib.parse.unquote(path.removeprefix("/api/new-cards/")).strip("/")
                if not re.fullmatch(r"[A-Za-z0-9_\-]+", temp_id):
                    self._send_json({"error": "Invalid temp_id"}, HTTPStatus.BAD_REQUEST)
                    return
                body = self._read_json_body()
                title_zhs = str(body.get("title_zhs", "")).strip()
                if not title_zhs:
                    self._send_json({"error": "请填写新卡的中文卡名"}, HTTPStatus.BAD_REQUEST)
                    return
                with _DRAFTS_LOCK:
                    new_cards = load_new_cards()
                    existing = new_cards.get(temp_id, {})
                    entry = {
                        "temp_id": temp_id,
                        "title_zhs": title_zhs,
                        "title_eng": str(body.get("title_eng", existing.get("title_eng", ""))).strip(),
                        "class_name_hint": str(body.get("class_name_hint", existing.get("class_name_hint", ""))).strip(),
                        "pool": str(body.get("pool", existing.get("pool", "ViridisCardPool"))).strip() or "ViridisCardPool",
                        "cost": str(body.get("cost", existing.get("cost", "1"))).strip() or "1",
                        "card_type": str(body.get("card_type", existing.get("card_type", "Skill"))).strip() or "Skill",
                        "rarity": str(body.get("rarity", existing.get("rarity", "Common"))).strip() or "Common",
                        "target": str(body.get("target", existing.get("target", "Self"))).strip() or "Self",
                        "keywords": body.get("keywords", existing.get("keywords", [])),
                        "description": str(body.get("description", existing.get("description", ""))).strip(),
                        "annotation": str(body.get("annotation", existing.get("annotation", ""))).strip(),
                        "mechanics_notes": str(body.get("mechanics_notes", existing.get("mechanics_notes", ""))).strip(),
                        "has_art_set1": bool(existing.get("has_art_set1", False)),
                        "has_art_set2": bool(existing.get("has_art_set2", False)),
                        "created_at": existing.get("created_at") or now_iso(),
                        "updated_at": now_iso(),
                    }
                    new_cards[temp_id] = entry
                    save_new_cards(new_cards)
                    new_card_count = len(new_cards)
                self._send_json({"ok": True, "new_card": entry, "new_card_count": new_card_count})
                return

            self._send_json({"error": "Not found"}, HTTPStatus.NOT_FOUND)
        except _CLIENT_DISCONNECT_ERRORS:
            return
        except Exception as ex:
            traceback.print_exc(file=sys.stderr)
            self._send_json({"error": str(ex)}, HTTPStatus.INTERNAL_SERVER_ERROR)

    def do_POST(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        try:
            if path == "/api/mode":
                body = self._read_json_body()
                with _CATALOG_LOCK:
                    mode = catalog.set_mode(str(body.get("mode", "main")))
                    _CATALOG_CACHE["cards"] = []
                    _CATALOG_CACHE["by_class"] = {}
                    _CATALOG_CACHE["cards_lite"] = []
                    _CATALOG_CACHE["fingerprint"] = None
                with _ART_CACHE_LOCK:
                    _ART_BYTES_CACHE.clear()
                self._send_json({"ok": True, "mode": mode, "mode_label": mode_label(mode)})
                return

            # Upload Set 1 or Set 2 art into staging
            m_art = re.fullmatch(r"/api/drafts/([^/]+)/art", path)
            if m_art:
                class_name = urllib.parse.unquote(m_art.group(1))
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                if not card:
                    self._send_json({"error": f"Unknown card {class_name}"}, HTTPStatus.NOT_FOUND)
                    return

                body = self._read_json_body()
                target_set = "set1" if body.get("target_set") == "set1" else "set2"
                raw_bytes = decode_data_url(body["data_url"])
                fit_mode = str(body.get("fit_mode", "cover"))
                focus_x = float(body.get("focus_x", 0.5))
                focus_y = float(body.get("focus_y", 0.5))
                zoom = float(body.get("zoom", 1.0))

                catalog.staging_art_dir_for_mode().mkdir(parents=True, exist_ok=True)
                snake = card["snake_name"]
                raw_path, preview_path = _staged_paths(snake, target_set)

                with Image.open(io.BytesIO(raw_bytes)) as src_im:
                    src_im.save(raw_path, format="PNG")

                target_size = ANCIENT_ART_SIZE if card["art"]["is_ancient_aspect"] else NORMAL_ART_SIZE
                preview_im = render_image_to_target(
                    raw_path,
                    target_size=target_size,
                    fit_mode=fit_mode,
                    focus_x=focus_x,
                    focus_y=focus_y,
                    zoom=zoom,
                )
                preview_im.save(preview_path, format="PNG", optimize=True)

                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    d = drafts.get(
                        class_name,
                        {
                            "class_name": class_name,
                            "snake_name": snake,
                            "title_zhs": card["title_zhs"],
                            "notes": "",
                            "tags": [],
                            "proposed": {},
                        },
                    )
                    crop_obj = {
                        "fit_mode": fit_mode,
                        "focus_x": round(focus_x, 4),
                        "focus_y": round(focus_y, 4),
                        "zoom": round(zoom, 3),
                    }
                    if target_set == "set1":
                        d["art_set1_action"] = "set"
                        d["art_set1_filename"] = str(body.get("filename", f"{snake}.png"))
                        d["art_set1_crop"] = crop_obj
                    else:
                        d["art_action"] = "set"
                        d["art_filename"] = str(body.get("filename", f"{snake}.png"))
                        d["art_crop"] = crop_obj

                    if "卡绘" not in d.get("tags", []):
                        d.setdefault("tags", []).append("卡绘")
                    d["updated_at"] = now_iso()
                    drafts[class_name] = d
                    save_drafts(drafts)
                    draft_count = len(drafts)

                self._send_json(
                    {
                        "ok": True,
                        "target_set": target_set,
                        "width": target_size[0],
                        "height": target_size[1],
                        "draft": d,
                        "draft_count": draft_count,
                    }
                )
                return

            # Re-crop already uploaded staged Set 1 or Set 2 art
            m_recrop = re.fullmatch(r"/api/drafts/([^/]+)/art/recrop", path)
            if m_recrop:
                class_name = urllib.parse.unquote(m_recrop.group(1))
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                if not card:
                    self._send_json({"error": f"Unknown card {class_name}"}, HTTPStatus.NOT_FOUND)
                    return

                body = self._read_json_body()
                target_set = "set1" if body.get("target_set") == "set1" else "set2"
                snake = card["snake_name"]
                raw_path, preview_path = _staged_paths(snake, target_set)
                if not raw_path.is_file():
                    self._send_json({"error": "No staged raw image to recrop"}, HTTPStatus.NOT_FOUND)
                    return

                fit_mode = str(body.get("fit_mode", "cover"))
                focus_x = float(body.get("focus_x", 0.5))
                focus_y = float(body.get("focus_y", 0.5))
                zoom = float(body.get("zoom", 1.0))

                target_size = ANCIENT_ART_SIZE if card["art"]["is_ancient_aspect"] else NORMAL_ART_SIZE
                preview_im = render_image_to_target(
                    raw_path,
                    target_size=target_size,
                    fit_mode=fit_mode,
                    focus_x=focus_x,
                    focus_y=focus_y,
                    zoom=zoom,
                )
                preview_im.save(preview_path, format="PNG", optimize=True)

                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    if class_name in drafts:
                        crop_key = "art_set1_crop" if target_set == "set1" else "art_crop"
                        drafts[class_name][crop_key] = {
                            "fit_mode": fit_mode,
                            "focus_x": round(focus_x, 4),
                            "focus_y": round(focus_y, 4),
                            "zoom": round(zoom, 3),
                        }
                        drafts[class_name]["updated_at"] = now_iso()
                        save_drafts(drafts)
                    result_draft = drafts.get(class_name)

                self._send_json({"ok": True, "target_set": target_set, "draft": result_draft})
                return

            # Upload card play SFX into staging (.ogg / .mp3 / .wav)
            m_sfx = re.fullmatch(r"/api/drafts/([^/]+)/sfx", path)
            if m_sfx:
                class_name = urllib.parse.unquote(m_sfx.group(1))
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                if not card:
                    self._send_json({"error": f"Unknown card {class_name}"}, HTTPStatus.NOT_FOUND)
                    return

                body = self._read_json_body()
                data_url = str(body.get("data_url", ""))
                filename = str(body.get("filename", ""))
                ext = _detect_audio_ext(filename, data_url)
                raw_bytes = decode_data_url(data_url)
                if not raw_bytes:
                    raise ValueError("音频文件为空。")
                if len(raw_bytes) > MAX_SFX_BYTES:
                    raise ValueError(f"音频文件超过 {MAX_SFX_BYTES // (1024 * 1024)} MB 上限。")

                volume_db = round(max(-24.0, min(12.0, float(body.get("volume_db", 0.0)))), 2)
                snake = card["snake_name"]
                sfx_dir = catalog.staging_sfx_dir_for_mode()
                sfx_dir.mkdir(parents=True, exist_ok=True)
                _clear_staged_sfx(snake)
                dst = sfx_dir / f"{snake}{ext}"
                dst.write_bytes(raw_bytes)

                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    d = drafts.get(
                        class_name,
                        {
                            "class_name": class_name,
                            "snake_name": snake,
                            "title_zhs": card["title_zhs"],
                            "notes": "",
                            "tags": [],
                            "proposed": {},
                        },
                    )
                    d["sfx_action"] = "set"
                    d["sfx_filename"] = filename or f"{snake}{ext}"
                    d["sfx_ext"] = ext
                    d["sfx_volume_db"] = volume_db
                    if "音效" not in d.get("tags", []):
                        d.setdefault("tags", []).append("音效")
                    d["updated_at"] = now_iso()
                    drafts[class_name] = d
                    save_drafts(drafts)
                    draft_count = len(drafts)

                self._send_json(
                    {
                        "ok": True,
                        "ext": ext,
                        "size_bytes": len(raw_bytes),
                        "draft": d,
                        "draft_count": draft_count,
                    }
                )
                return

            # Create a new card draft
            if path == "/api/new-cards":
                body = self._read_json_body()
                title_zhs = str(body.get("title_zhs", "")).strip()
                if not title_zhs:
                    self._send_json({"error": "请填写新卡的中文卡名"}, HTTPStatus.BAD_REQUEST)
                    return
                with _DRAFTS_LOCK:
                    new_cards = load_new_cards()
                    temp_id = "new_" + datetime.now().strftime("%Y%m%d_%H%M%S_%f")[:18]
                    entry = {
                        "temp_id": temp_id,
                        "title_zhs": title_zhs,
                        "title_eng": str(body.get("title_eng", "")).strip(),
                        "class_name_hint": str(body.get("class_name_hint", "")).strip(),
                        "pool": str(body.get("pool", "ViridisCardPool")).strip() or "ViridisCardPool",
                        "cost": str(body.get("cost", "1")).strip() or "1",
                        "card_type": str(body.get("card_type", "Skill")).strip() or "Skill",
                        "rarity": str(body.get("rarity", "Common")).strip() or "Common",
                        "target": str(body.get("target", "Self")).strip() or "Self",
                        "keywords": body.get("keywords", []),
                        "description": str(body.get("description", "")).strip(),
                        "annotation": str(body.get("annotation", "")).strip(),
                        "mechanics_notes": str(body.get("mechanics_notes", "")).strip(),
                        "has_art_set1": False,
                        "has_art_set2": False,
                        "created_at": now_iso(),
                        "updated_at": now_iso(),
                    }
                    new_cards[temp_id] = entry
                    save_new_cards(new_cards)
                    new_card_count = len(new_cards)
                self._send_json({"ok": True, "new_card": entry, "new_card_count": new_card_count})
                return

            # Upload optional Set 1 / Set 2 art for a new card draft
            m_nc_art = re.fullmatch(r"/api/new-cards/([^/]+)/art", path)
            if m_nc_art:
                temp_id = urllib.parse.unquote(m_nc_art.group(1))
                with _DRAFTS_LOCK:
                    nc_peek = load_new_cards().get(temp_id)
                if not nc_peek:
                    self._send_json({"error": f"Unknown new card {temp_id}"}, HTTPStatus.NOT_FOUND)
                    return
                body = self._read_json_body()
                target_set = "set1" if body.get("target_set") == "set1" else "set2"
                raw_bytes = decode_data_url(body["data_url"])
                is_ancient = nc_peek.get("rarity") == "Ancient"
                target_size = ANCIENT_ART_SIZE if is_ancient else NORMAL_ART_SIZE
                catalog.staging_art_dir_for_mode().mkdir(parents=True, exist_ok=True)
                raw_path, preview_path = _new_card_staged_paths(temp_id, target_set)
                with Image.open(io.BytesIO(raw_bytes)) as src_im:
                    src_im.save(raw_path, format="PNG")
                preview_im = render_image_to_target(raw_path, target_size=target_size, fit_mode="cover")
                preview_im.save(preview_path, format="PNG", optimize=True)
                with _DRAFTS_LOCK:
                    new_cards = load_new_cards()
                    nc = new_cards.get(temp_id)
                    if not nc:
                        self._send_json({"error": f"Unknown new card {temp_id}"}, HTTPStatus.NOT_FOUND)
                        return
                    if target_set == "set1":
                        nc["has_art_set1"] = True
                    else:
                        nc["has_art_set2"] = True
                    nc["updated_at"] = now_iso()
                    save_new_cards(new_cards)
                self._send_json({"ok": True, "target_set": target_set, "new_card": nc})
                return

            # Submit staged batch
            if path == "/api/submissions":
                body = self._read_json_body()
                with _DRAFTS_LOCK:
                    res = create_submission_batch(
                        title=str(body.get("title", "")),
                        global_notes=str(body.get("global_notes", "")),
                        selected_classes=body.get("class_names"),
                        selected_new_card_ids=body.get("new_card_ids"),
                        author=str(body.get("author", "")),
                    )
                self._send_json({"ok": True, **res})
                return

            # Convenience: directly apply Set 1 & Set 2 art, SFX, pools, and annotations of a batch
            m_apply = re.fullmatch(r"/api/submissions/([^/]+)/apply-art-now", path)
            if m_apply:
                batch_id = urllib.parse.unquote(m_apply.group(1))
                jpath = SUBMISSIONS_DIR / f"{batch_id}.json"
                if not jpath.is_file():
                    self._send_json({"error": "Batch not found"}, HTTPStatus.NOT_FOUND)
                    return
                batch = json.loads(jpath.read_text(encoding="utf-8"))
                target_mode = infer_batch_mode(batch)
                results: list[dict[str, Any]] = []
                with _CATALOG_LOCK:
                    prev_mode = catalog.current_mode()
                    catalog._apply_paths(target_mode)
                    try:
                        catalog_cards = load_cards_catalog()
                        catalog_by_class = {c["class_name"]: c for c in catalog_cards}
                        for item in batch.get("items", []):
                            cls = item["class_name"]
                            card = catalog_by_class.get(cls)
                            snake = item.get("snake_name") or (card["snake_name"] if card else cls.lower())
                            set1_stem = (card["art"].get("set1_stem") if card else None) or item.get("set1_stem") or snake
                            is_ancient = bool(card["art"]["is_ancient_aspect"]) if card else bool(item.get("is_ancient_aspect"))

                            if item.get("art_set1_action") == "set" and item.get("art_set1_file"):
                                src1 = REPO_ROOT / item["art_set1_file"]
                                if src1.is_file():
                                    crop1 = item.get("art_set1_crop") or {}
                                    r1 = install_card_art(
                                        src1,
                                        stem_name=set1_stem,
                                        art_set="set1",
                                        is_ancient=is_ancient,
                                        fit_mode=crop1.get("fit_mode", "cover"),
                                        focus_x=float(crop1.get("focus_x", 0.5)),
                                        focus_y=float(crop1.get("focus_y", 0.5)),
                                        zoom=float(crop1.get("zoom", 1.0)),
                                    )
                                    item["art_set1_applied"] = r1
                                    results.append(r1)
                            elif item.get("art_set1_action") == "remove":
                                r1 = remove_card_art(set1_stem, art_set="set1")
                                item["art_set1_applied"] = r1
                                results.append(r1)

                            if item.get("art_action") == "set" and item.get("art_file"):
                                src = REPO_ROOT / item["art_file"]
                                if src.is_file():
                                    crop = item.get("art_crop") or {}
                                    r = install_card_art(
                                        src,
                                        stem_name=snake,
                                        art_set="set2",
                                        is_ancient=is_ancient,
                                        fit_mode=crop.get("fit_mode", "cover"),
                                        focus_x=float(crop.get("focus_x", 0.5)),
                                        focus_y=float(crop.get("focus_y", 0.5)),
                                        zoom=float(crop.get("zoom", 1.0)),
                                    )
                                    item["art_applied"] = r
                                    results.append(r)
                            elif item.get("art_action") == "remove":
                                r = remove_card_art(snake, art_set="set2")
                                item["art_applied"] = r
                                results.append(r)

                            if item.get("sfx_action") == "set" and item.get("sfx_file"):
                                src_sfx = REPO_ROOT / item["sfx_file"]
                                if src_sfx.is_file():
                                    rs = install_card_sfx(
                                        src_sfx,
                                        snake_name=snake,
                                        volume_db=float(item.get("sfx_volume_db", 0.0)),
                                    )
                                    item["sfx_applied"] = rs
                                    results.append(rs)
                            elif item.get("sfx_action") == "remove":
                                rs = remove_card_sfx(snake)
                                item["sfx_applied"] = rs
                                results.append(rs)

                            p1_t = item.get("pool1_target")
                            p2_t = item.get("pool2_target")
                            if p1_t is not None or p2_t is not None:
                                rp = set_card_pool_membership(cls, pool1_target=p1_t, pool2_target=p2_t)
                                item["pools_applied"] = rp
                                results.append(rp)

                            if item.get("annotation") is not None:
                                ra = set_card_annotation(cls, str(item["annotation"]))
                                item["annotation_applied"] = ra
                                results.append(ra)

                        jpath.write_text(json.dumps(batch, ensure_ascii=False, indent=2), encoding="utf-8")
                        export_catalog_snapshot()
                    finally:
                        catalog._apply_paths(prev_mode)
                        _CATALOG_CACHE["cards"] = []
                        _CATALOG_CACHE["by_class"] = {}
                        _CATALOG_CACHE["cards_lite"] = []
                        _CATALOG_CACHE["fingerprint"] = None
                with _ART_CACHE_LOCK:
                    _ART_BYTES_CACHE.clear()
                get_catalog(force_refresh=True)
                export_catalog_snapshot()
                self._send_json(
                    {
                        "ok": True,
                        "mode": target_mode,
                        "mode_label": mode_label(target_mode),
                        "applied_count": len(results),
                        "results": results,
                    }
                )
                return

            m_ann_now = re.fullmatch(r"/api/cards/([^/]+)/annotation-now", path)
            if m_ann_now:
                class_name = urllib.parse.unquote(m_ann_now.group(1)).strip("/")
                _, by_class, _ = get_catalog()
                if class_name not in by_class:
                    self._send_json({"error": f"Unknown card {class_name}"}, HTTPStatus.NOT_FOUND)
                    return
                body = self._read_json_body()
                text = str(body.get("annotation", ""))
                ra = set_card_annotation(class_name, text)
                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    d = drafts.get(class_name)
                    if d and "annotation" in d:
                        d["annotation"] = None
                        if _has_draft_content(d):
                            drafts[class_name] = d
                        else:
                            drafts.pop(class_name, None)
                        save_drafts(drafts)
                    result_draft = drafts.get(class_name)
                    draft_count = len(drafts)
                get_catalog(force_refresh=True)
                export_catalog_snapshot()
                self._send_json({"ok": True, **ra, "draft": result_draft, "draft_count": draft_count})
                return

            self._send_json({"error": "Not found"}, HTTPStatus.NOT_FOUND)
        except _CLIENT_DISCONNECT_ERRORS:
            return
        except ValueError as ex:
            self._send_json({"error": str(ex)}, HTTPStatus.BAD_REQUEST)
        except Exception as ex:
            traceback.print_exc(file=sys.stderr)
            self._send_json({"error": str(ex)}, HTTPStatus.INTERNAL_SERVER_ERROR)

    def do_DELETE(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        query = urllib.parse.parse_qs(parsed.query)
        try:
            m_art = re.fullmatch(r"/api/drafts/([^/]+)/art", path)
            if m_art:
                class_name = urllib.parse.unquote(m_art.group(1))
                mode = (query.get("mode") or ["clear_staged"])[0]
                target_set = "set1" if (query.get("target_set") or ["set2"])[0] == "set1" else "set2"
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                snake = card["snake_name"] if card else class_name.lower()
                for p in _staged_paths(snake, target_set):
                    if p.is_file():
                        p.unlink()

                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    d = drafts.get(
                        class_name,
                        {
                            "class_name": class_name,
                            "snake_name": snake,
                            "title_zhs": card["title_zhs"] if card else class_name,
                            "notes": "",
                            "tags": [],
                            "proposed": {},
                        },
                    )
                    act_key = "art_set1_action" if target_set == "set1" else "art_action"
                    fn_key = "art_set1_filename" if target_set == "set1" else "art_filename"
                    crop_key = "art_set1_crop" if target_set == "set1" else "art_crop"

                    if mode == "remove_existing":
                        d[act_key] = "remove"
                        d[fn_key] = ""
                        d[crop_key] = {}
                        d["updated_at"] = now_iso()
                        drafts[class_name] = d
                    else:
                        if class_name in drafts:
                            d[act_key] = "keep"
                            d[fn_key] = ""
                            d[crop_key] = {}
                            if not _has_draft_content(d):
                                drafts.pop(class_name, None)
                            else:
                                d["updated_at"] = now_iso()
                                drafts[class_name] = d
                    save_drafts(drafts)
                    result_draft = drafts.get(class_name)
                    draft_count = len(drafts)
                self._send_json({"ok": True, "target_set": target_set, "draft": result_draft, "draft_count": draft_count})
                return

            m_sfx = re.fullmatch(r"/api/drafts/([^/]+)/sfx", path)
            if m_sfx:
                class_name = urllib.parse.unquote(m_sfx.group(1))
                mode = (query.get("mode") or ["clear_staged"])[0]
                _, by_class, _ = get_catalog()
                card = by_class.get(class_name)
                snake = card["snake_name"] if card else class_name.lower()
                _clear_staged_sfx(snake)

                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    d = drafts.get(
                        class_name,
                        {
                            "class_name": class_name,
                            "snake_name": snake,
                            "title_zhs": card["title_zhs"] if card else class_name,
                            "notes": "",
                            "tags": [],
                            "proposed": {},
                        },
                    )
                    if mode == "remove_existing":
                        d["sfx_action"] = "remove"
                        d["sfx_filename"] = ""
                        d["sfx_ext"] = ""
                        d["sfx_volume_db"] = 0.0
                        d["updated_at"] = now_iso()
                        drafts[class_name] = d
                    else:
                        if class_name in drafts:
                            d["sfx_action"] = "keep"
                            d["sfx_filename"] = ""
                            d["sfx_ext"] = ""
                            d["sfx_volume_db"] = 0.0
                            if not _has_draft_content(d):
                                drafts.pop(class_name, None)
                            else:
                                d["updated_at"] = now_iso()
                                drafts[class_name] = d
                    save_drafts(drafts)
                    result_draft = drafts.get(class_name)
                    draft_count = len(drafts)
                self._send_json({"ok": True, "draft": result_draft, "draft_count": draft_count})
                return

            m_draft = re.fullmatch(r"/api/drafts/([^/]+)", path)
            if m_draft:
                class_name = urllib.parse.unquote(m_draft.group(1))
                with _DRAFTS_LOCK:
                    drafts = load_drafts()
                    removed = drafts.pop(class_name, None)
                    if removed:
                        snake = removed.get("snake_name", class_name.lower())
                        for p in (*_staged_paths(snake, "set1"), *_staged_paths(snake, "set2")):
                            if p.is_file():
                                p.unlink()
                        _clear_staged_sfx(snake)
                    save_drafts(drafts)
                    draft_count = len(drafts)
                self._send_json({"ok": True, "draft_count": draft_count})
                return

            m_nc_art = re.fullmatch(r"/api/new-cards/([^/]+)/art", path)
            if m_nc_art:
                temp_id = urllib.parse.unquote(m_nc_art.group(1))
                target_set = "set1" if (query.get("target_set") or ["set2"])[0] == "set1" else "set2"
                for p in _new_card_staged_paths(temp_id, target_set):
                    if p.is_file():
                        p.unlink()
                with _DRAFTS_LOCK:
                    new_cards = load_new_cards()
                    if temp_id in new_cards:
                        if target_set == "set1":
                            new_cards[temp_id]["has_art_set1"] = False
                        else:
                            new_cards[temp_id]["has_art_set2"] = False
                        new_cards[temp_id]["updated_at"] = now_iso()
                        save_new_cards(new_cards)
                    result_nc = new_cards.get(temp_id)
                self._send_json({"ok": True, "new_card": result_nc})
                return

            m_nc = re.fullmatch(r"/api/new-cards/([^/]+)", path)
            if m_nc:
                temp_id = urllib.parse.unquote(m_nc.group(1))
                with _DRAFTS_LOCK:
                    new_cards = load_new_cards()
                    if new_cards.pop(temp_id, None) is not None:
                        for p in (*_new_card_staged_paths(temp_id, "set1"), *_new_card_staged_paths(temp_id, "set2")):
                            if p.is_file():
                                p.unlink()
                        save_new_cards(new_cards)
                    new_card_count = len(new_cards)
                self._send_json({"ok": True, "new_card_count": new_card_count})
                return

            self._send_json({"error": "Not found"}, HTTPStatus.NOT_FOUND)
        except _CLIENT_DISCONNECT_ERRORS:
            return
        except Exception as ex:
            traceback.print_exc(file=sys.stderr)
            self._send_json({"error": str(ex)}, HTTPStatus.INTERNAL_SERVER_ERROR)


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")

    parser = argparse.ArgumentParser(description="Viridis Interactive Card Review & Set 2 Art Studio")
    parser.add_argument("--host", default="127.0.0.1", help="Bind host (default 127.0.0.1)")
    parser.add_argument("--port", type=int, default=8765, help="Bind port (default 8765)")
    parser.add_argument("--open", action="store_true", help="Open browser automatically")
    args = parser.parse_args()

    STUDIO_DATA_DIR.mkdir(parents=True, exist_ok=True)
    catalog.staging_art_dir_for_mode("main").mkdir(parents=True, exist_ok=True)
    catalog.staging_art_dir_for_mode("b").mkdir(parents=True, exist_ok=True)
    catalog.staging_sfx_dir_for_mode("main").mkdir(parents=True, exist_ok=True)
    catalog.staging_sfx_dir_for_mode("b").mkdir(parents=True, exist_ok=True)
    SUBMISSIONS_DIR.mkdir(parents=True, exist_ok=True)
    detect_default_author()
    get_catalog(force_refresh=True)
    export_catalog_snapshot()

    server = CardStudioHTTPServer((args.host, args.port), CardStudioHandler)
    url = f"http://{args.host}:{args.port}/"
    print(f"Viridis Card Studio running at {url}")
    print(f"Repo root: {REPO_ROOT}")
    print("Press Ctrl+C to stop.")
    if args.open:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\nStopping Viridis Card Studio...")
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
