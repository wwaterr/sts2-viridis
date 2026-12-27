"""Parse Viridis cards, localization, and Set 1 / Set 2 card art from the live repo.

Also provides GST2 .ctex decoding and Set 2 PNG -> .ctex conversion helpers.
"""

from __future__ import annotations

import io
import json
import re
import struct
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from PIL import Image, ImageOps

REPO_ROOT = Path(__file__).resolve().parents[2]
STUDIO_DATA_DIR = REPO_ROOT / "studio_data"
STUDIO_MODE_PATH = STUDIO_DATA_DIR / "studio_mode.json"
DEFAULT_MODE = "merryxmas"
SINGLE_MODE = True


def normalize_mode(value: str | None) -> str:
    return DEFAULT_MODE


def mode_label(mode: str | None = None) -> str:
    try:
        meta = json.loads((REPO_ROOT / "Viridis.json").read_text(encoding="utf-8-sig"))
        ver = str(meta.get("version") or "0.7.3").strip()
        return f"{ver}-merryXmas"
    except Exception:
        return "0.7.3-merryXmas"


def _read_mode() -> str:
    return DEFAULT_MODE


MODE = _read_mode()


def drafts_path_for_mode(mode: str | None = None) -> Path:
    return STUDIO_DATA_DIR / "drafts.json"


def staging_art_dir_for_mode(mode: str | None = None) -> Path:
    return STUDIO_DATA_DIR / "staging_art"


def staging_sfx_dir_for_mode(mode: str | None = None) -> Path:
    return STUDIO_DATA_DIR / "staging_sfx"


def catalog_snapshot_path_for_mode(mode: str | None = None) -> Path:
    return STUDIO_DATA_DIR / "catalog_snapshot.json"


def _mode_paths(mode: str) -> dict[str, Path]:
    return {
        "code": REPO_ROOT / "src",
        "assets": REPO_ROOT / "assets",
        "art_source": REPO_ROOT / "art_source",
    }


def _apply_paths(mode: str) -> None:
    global MODE, CODE_DIR, ASSETS_DIR, ART_SOURCE_DIR
    global MOD_DIR, CARDS_DIR, LOC_ZHS_CARDS, LOC_ENG_CARDS
    global ASSETS_CARDS_SET1, ASSETS_CARDS_SET2, ART_SOURCE_SET1, ART_SOURCE_SET2
    global ASSETS_AUDIO_CARDS, ART_SOURCE_AUDIO_CARDS, SFX_META_PATH, CARD_POOLS_PATH, CARD_ANNOTATIONS_PATH
    MODE = normalize_mode(mode)
    paths = _mode_paths(MODE)
    CODE_DIR = paths["code"]
    ASSETS_DIR = paths["assets"]
    ART_SOURCE_DIR = paths["art_source"]
    MOD_DIR = CODE_DIR
    CARDS_DIR = CODE_DIR / "Cards"
    LOC_ZHS_CARDS = ASSETS_DIR / "localization" / "zhs" / "cards.json"
    LOC_ENG_CARDS = ASSETS_DIR / "localization" / "eng" / "cards.json"
    ASSETS_CARDS_SET1 = ASSETS_DIR / "images" / "cards"
    ASSETS_CARDS_SET2 = ASSETS_DIR / "images" / "cards_alt"
    ART_SOURCE_SET1 = ART_SOURCE_DIR / "cards"
    ART_SOURCE_SET2 = ART_SOURCE_DIR / "cards_alt"
    ASSETS_AUDIO_CARDS = ASSETS_DIR / "audio" / "cards"
    ART_SOURCE_AUDIO_CARDS = ART_SOURCE_DIR / "audio" / "cards"
    SFX_META_PATH = ASSETS_AUDIO_CARDS / "sfx_meta.json"
    CARD_POOLS_PATH = ASSETS_DIR / "data" / "card_pools.json"
    CARD_ANNOTATIONS_PATH = ASSETS_DIR / "data" / "card_annotations.json"


def set_mode(mode: str) -> str:
    value = normalize_mode(mode)
    _apply_paths(value)
    try:
        STUDIO_MODE_PATH.parent.mkdir(parents=True, exist_ok=True)
        STUDIO_MODE_PATH.write_text(json.dumps({"mode": value}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    except Exception:
        pass
    return value


def current_mode() -> str:
    return MODE


_apply_paths(MODE)

# Allow importing tools/png_to_ctex.py
TOOLS_DIR = REPO_ROOT / "tools"
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))
from png_to_ctex import png_to_ctex  # noqa: E402

SUPPORTED_SFX_EXTS = (".ogg", ".mp3", ".wav")

NORMAL_ART_SIZE = (500, 380)
ANCIENT_ART_SIZE = (832, 1248)


def to_snake_lower(name: str) -> str:
    """Match System.Text.Json.JsonNamingPolicy.SnakeCaseLower for PascalCase C# class names."""
    s1 = re.sub(r"(.)([A-Z][a-z]+)", r"\1_\2", name)
    return re.sub(r"([a-z0-9])([A-Z])", r"\1_\2", s1).lower()


def to_upper_snake(name: str) -> str:
    """Match tools/check_loc.py snake(name) -> UPPER_SNAKE."""
    return re.sub(r"(?<!^)(?=[A-Z])", "_", name).upper()


def now_iso() -> str:
    return datetime.now(timezone.utc).astimezone().isoformat(timespec="seconds")


def strip_cs_comments(src: str) -> str:
    src = re.sub(r"/\*.*?\*/", lambda m: "\n" * m.group(0).count("\n"), src, flags=re.S)
    return re.sub(r"(?m)//.*$", "", src)


def extract_brace_block(src: str, open_brace_idx: int) -> int:
    """Return index of the matching closing brace '}' starting at open_brace_idx."""
    depth = 0
    in_str = False
    in_char = False
    in_verbatim = False
    escaped = False
    i = open_brace_idx
    n = len(src)
    while i < n:
        ch = src[i]
        if in_str:
            if in_verbatim:
                if ch == '"':
                    if i + 1 < n and src[i + 1] == '"':
                        i += 2
                        continue
                    in_str = False
                    in_verbatim = False
            else:
                if escaped:
                    escaped = False
                elif ch == "\\":
                    escaped = True
                elif ch == '"':
                    in_str = False
        elif in_char:
            if escaped:
                escaped = False
            elif ch == "\\":
                escaped = True
            elif ch == "'":
                in_char = False
        else:
            if ch == "@" and i + 1 < n and src[i + 1] == '"':
                in_str = True
                in_verbatim = True
                i += 2
                continue
            if ch == '"':
                in_str = True
            elif ch == "'":
                in_char = True
            elif ch == "{":
                depth += 1
            elif ch == "}":
                depth -= 1
                if depth == 0:
                    return i
        i += 1
    return n - 1


def extract_on_upgrade_body(body: str) -> str:
    """Return the method body (block or expression-bodied) of OnUpgrade()."""
    up_m = re.search(r"protected\s+override\s+void\s+OnUpgrade\s*\(\s*\)", body)
    if not up_m:
        return ""
    rest = body[up_m.end() :].lstrip()
    if rest.startswith("=>"):
        semi = rest.find(";")
        return rest[: semi + 1] if semi != -1 else rest[:200]
    brace_idx = body.find("{", up_m.end())
    if brace_idx != -1:
        return body[brace_idx : extract_brace_block(body, brace_idx) + 1]
    return ""


def _parse_num_expr(expr: str) -> int | float | None:
    """Parse numeric literal or simple upgrade expression like '3m + CurrentUpgradeLevel' (at level 1)."""
    s = expr.strip()
    s = re.sub(r"\bCurrentUpgradeLevel\b", "1", s)
    s = re.sub(r"(\d+(?:\.\d+)?)m\b", r"\1", s)
    if not re.fullmatch(r"[\d.+\-*/()\s]+", s):
        return None
    try:
        val = float(eval(s, {"__builtins__": {}}, {}))  # noqa: S307
    except Exception:
        return None
    return int(val) if val.is_integer() else val


def parse_dynamic_vars(body: str) -> dict[str, dict[str, Any]]:
    """Extract CanonicalVars base values and OnUpgrade deltas."""
    vars_map: dict[str, dict[str, Any]] = {}

    def put_var(key: str, raw_num: str) -> None:
        val = _parse_num_expr(raw_num)
        if val is None:
            return
        vars_map[key] = {"base": val, "upgrade_delta": 0}

    # Standard typed vars (also support optional custom string name as first arg)
    typed_patterns = [
        (r"new\s+DamageVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "Damage"),
        (r"new\s+BlockVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "Block"),
        (r"new\s+CardsVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "Cards"),
        (r"new\s+EnergyVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "Energy"),
        (r"new\s+HealVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "Heal"),
        (r"new\s+RepeatVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "Repeat"),
        (r"new\s+CalculationBaseVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "CalculationBase"),
        (r"new\s+CalculationExtraVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "CalculationExtra"),
        (r"new\s+ExtraDamageVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", "ExtraDamage"),
    ]
    for pat, default_key in typed_patterns:
        for m in re.finditer(pat, body):
            key = m.group(1) or default_key
            put_var(key, m.group(2))

    # Named PowerVar<FooPower>(3m) or new PowerVar<FooPower>("CustomName", 3m)
    for m in re.finditer(r"new\s+PowerVar<(\w+)>\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", body):
        ptype, custom_name, val_s = m.group(1), m.group(2), m.group(3)
        put_var(custom_name or ptype, val_s)

    # Polarity-aware hype gain vars (merryXmas)
    for m in re.finditer(r"new\s+KaoziGainVar\s*\(\s*([-+]?\d+(?:\.\d+)?)m?", body):
        put_var("FusionKaoziPower", m.group(1))
    for m in re.finditer(r"new\s+AntiStompGainVar\s*\(\s*([-+]?\d+(?:\.\d+)?)m?", body):
        put_var("FusionAntiStompPower", m.group(1))
    for m in re.finditer(r"new\s+KaoziGainIntVar\s*\(\s*([-+]?\d+(?:\.\d+)?)m?", body):
        put_var("KaoziGain", m.group(1))
    for m in re.finditer(r"new\s+AntiStompGainIntVar\s*\(\s*(?:\"([^\"]+)\"\s*,\s*)?([-+]?\d+(?:\.\d+)?)m?", body):
        put_var(m.group(1) or "AntiStomp", m.group(2))

    # Generic DynamicVar("Name", 3m) AND IntVar("Name", 3m)
    for m in re.finditer(r"new\s+(?:DynamicVar|IntVar)\s*\(\s*\"([^\"]+)\"\s*,\s*([-+]?\d+(?:\.\d+)?)m?", body):
        put_var(m.group(1), m.group(2))

    # CalculatedDamageVar / CalculatedBlockVar base fallback
    for pat, key in [
        (r"new\s+CalculatedDamageVar\s*\(\s*([-+]?\d+(?:\.\d+)?)m?", "CalculatedDamage"),
        (r"new\s+CalculatedBlockVar\s*\(\s*([-+]?\d+(?:\.\d+)?)m?", "CalculatedBlock"),
    ]:
        m = re.search(pat, body)
        if m:
            put_var(key, m.group(1))

    # Parse OnUpgrade() body for UpgradeValueBy deltas
    up_body = extract_on_upgrade_body(body)
    if up_body:
        def apply_delta(key: str, delta_expr: str) -> None:
            delta_v = _parse_num_expr(delta_expr)
            if delta_v is None:
                return
            if key in vars_map:
                vars_map[key]["upgrade_delta"] = vars_map[key].get("upgrade_delta", 0) + delta_v
            else:
                vars_map[key] = {"base": 0, "upgrade_delta": delta_v}

        for m in re.finditer(r"DynamicVars\.(\w+)\.UpgradeValueBy\(\s*([^)]+?)\s*\)", up_body):
            apply_delta(m.group(1), m.group(2))
        for m in re.finditer(r'DynamicVars\["([^"]+)"\]\.UpgradeValueBy\(\s*([^)]+?)\s*\)', up_body):
            apply_delta(m.group(1), m.group(2))
        for m in re.finditer(r"DynamicVars\.Power<(\w+)>\(\)\.UpgradeValueBy\(\s*([^)]+?)\s*\)", up_body):
            apply_delta(m.group(1), m.group(2))

    for key, info in vars_map.items():
        base_v = info["base"]
        delta_v = info["upgrade_delta"]
        up_v = base_v + delta_v
        if isinstance(up_v, float) and up_v.is_integer():
            up_v = int(up_v)
        info["upgraded"] = up_v

    return vars_map


def parse_keywords(body: str) -> tuple[list[str], list[str]]:
    """Return (base_keywords, upgraded_keywords)."""
    base_kw: list[str] = []

    def add_unique(lst: list[str], kw: str) -> None:
        if kw not in lst:
            lst.append(kw)

    # CanonicalKeywords block
    ck_m = re.search(r"CanonicalKeywords\s*(?:=>|\{)", body)
    if ck_m:
        snippet = body[ck_m.start() : ck_m.start() + 450]
        if "{" in snippet and not snippet.lstrip().startswith("CanonicalKeywords =>"):
            b = body.find("{", ck_m.start())
            if b != -1:
                snippet = body[b : extract_brace_block(body, b) + 1]
        for km in re.finditer(r"CardKeyword\.(\w+)", snippet):
            add_unique(base_kw, km.group(1))
        for kw_cls, kw_name in [
            ("PermanentCultivateKeyword", "PermanentCultivate"),
            ("GymnospermKeyword", "Gymnosperm"),
            ("ConsumableKeyword", "Consumable"),
            ("WitherKeyword", "Wither"),
            ("CultivateKeyword", "Cultivate"),
            ("GrowKeyword", "Grow"),
            ("ViewerCountKeyword", "Viewer"),
            ("KaoziKeyword", "Kaozi"),
            ("AntiStompKeyword", "AntiStomp"),
            ("ChuanziKeyword", "Chuanzi"),
            ("FarmerFormKeyword", "FarmerForm"),
        ]:
            if kw_cls in snippet:
                add_unique(base_kw, kw_name)

    if re.search(r"ShowsCultivateKeyword\s*=>\s*true", body):
        add_unique(base_kw, "Cultivate")
    if re.search(r"ShowsGrowKeyword\s*=>\s*true", body):
        add_unique(base_kw, "Grow")
    if re.search(r"CultivatesPermanently\s*=>\s*true", body):
        add_unique(base_kw, "PermanentCultivate")
    if re.search(r"TargetedHarvestCardId\s*=>\s*ModelDb\.Card<(\w+)>", body):
        add_unique(base_kw, "TargetedHarvest")

    up_kw = list(base_kw)
    up_body = extract_on_upgrade_body(body)
    if up_body:
        for km in re.finditer(r"AddKeyword\(\s*CardKeyword\.(\w+)\s*\)", up_body):
            add_unique(up_kw, km.group(1))
        for km in re.finditer(r"RemoveKeyword\(\s*CardKeyword\.(\w+)\s*\)", up_body):
            if km.group(1) in up_kw:
                up_kw.remove(km.group(1))

    return base_kw, up_kw


def render_smart_description(template: str, vars_map: dict[str, dict[str, Any]], upgraded: bool) -> str:
    """Evaluate STS2 SmartFormat placeholders for preview rendering."""
    if not template:
        return ""
    text = template

    # Evaluate {IfUpgraded:show:upgraded_text|base_text} or {IfUpgraded:show:upgraded_text}
    def repl_if_upgraded(m: re.Match[str]) -> str:
        inner = m.group(1)
        if "|" in inner:
            up_part, base_part = inner.split("|", 1)
            return up_part if upgraded else base_part
        return inner if upgraded else ""

    text = re.sub(r"\{IfUpgraded:show:([^{}]*)\}", repl_if_upgraded, text)

    # {Energy:energyIcons()} / {Energy:energyIcons(1)}
    def repl_energy(m: re.Match[str]) -> str:
        var_name = m.group(1)
        fixed = m.group(2)
        if fixed:
            cnt = int(fixed)
        else:
            info = vars_map.get(var_name) or vars_map.get("Energy")
            cnt = int(info["upgraded"] if upgraded else info["base"]) if info else 1
        return "[energy]" * max(1, cnt) if cnt <= 4 else f"{cnt}[energy]"

    text = re.sub(r"\{(\w+):energyIcons\((\d*)\)\}", repl_energy, text)

    # {Var:plural:singular|plural}
    def repl_plural(m: re.Match[str]) -> str:
        var_name, sing, plur = m.group(1), m.group(2), m.group(3)
        info = vars_map.get(var_name)
        val = (info["upgraded"] if upgraded else info["base"]) if info else 2
        return sing if val == 1 else plur

    text = re.sub(r"\{(\w+):plural:([^|{}]*)\|([^{}]*)\}", repl_plural, text)

    # {Var:diff()} or {Var}
    def repl_var(m: re.Match[str]) -> str:
        var_name = m.group(1)
        fmt = m.group(2) or ""
        info = vars_map.get(var_name)
        if info is None:
            # Fallback for CalculatedDamage -> CalculationBase or Damage
            if var_name == "CalculatedDamage":
                info = vars_map.get("CalculationBase") or vars_map.get("Damage")
            elif var_name == "CalculatedBlock":
                info = vars_map.get("CalculationBase") or vars_map.get("Block")
        if info is None:
            return m.group(0)
        val = info["upgraded"] if upgraded else info["base"]
        if upgraded and info.get("upgrade_delta", 0) != 0 and "diff" in fmt:
            return f"[green]{val}[/green]"
        return str(val)

    text = re.sub(r"\{(\w+)(:[^{}]*)?\}", repl_var, text)
    return text


def resolve_set1_art(class_name: str, base_class: str, body: str) -> tuple[str, bool, str]:
    """Return (relative_ctex_path_from_repo, is_placeholder, stem_name_for_set1)."""
    snake = to_snake_lower(class_name)
    set1_rel_dir = ASSETS_CARDS_SET1.relative_to(REPO_ROOT).as_posix()

    # Check explicit AssetProfile override inside class body
    m = re.search(r'AssetProfile\s*=>\s*new\([^)]*images/cards/([^"\s)]+\.ctex)', body)
    if m:
        fname = m.group(1)
        is_ph = "placeholder" in fname
        if not is_ph:
            return f"{set1_rel_dir}/{fname}", False, Path(fname).stem

    # Even PlaceholderArtCard / AncientPlaceholderArtCard automatically resolve images/cards/<snake>.ctex
    # via CardArtSetPortraitPathPatch once a Set 1 .ctex is added!
    candidate = ASSETS_CARDS_SET1 / f"{snake}.ctex"
    if candidate.is_file():
        return f"{set1_rel_dir}/{snake}.ctex", False, snake

    if base_class == "AncientPlaceholderArtCard":
        return f"{set1_rel_dir}/card_placeholder_ancient.ctex", True, snake
    return f"{set1_rel_dir}/card_placeholder.ctex", True, snake


def load_sfx_meta() -> dict[str, dict[str, Any]]:
    if not SFX_META_PATH.is_file():
        return {}
    try:
        data = json.loads(SFX_META_PATH.read_text(encoding="utf-8"))
        return data if isinstance(data, dict) else {}
    except Exception:
        return {}


def save_sfx_meta(meta: dict[str, dict[str, Any]]) -> None:
    if not meta:
        if SFX_META_PATH.is_file():
            SFX_META_PATH.unlink()
        return
    ASSETS_AUDIO_CARDS.mkdir(parents=True, exist_ok=True)
    SFX_META_PATH.write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")


def load_card_pools() -> tuple[set[str], set[str]]:
    """Return (pool1_classes, pool2_classes) from assets/data/card_pools.json."""
    if not CARD_POOLS_PATH.is_file():
        return set(), set()
    try:
        data = json.loads(CARD_POOLS_PATH.read_text(encoding="utf-8"))
        p1 = set(data.get("pool1") or []) if isinstance(data.get("pool1"), list) else set()
        p2 = set(data.get("pool2") or []) if isinstance(data.get("pool2"), list) else set()
        return p1, p2
    except Exception:
        return set(), set()


def save_card_pools(pool1: set[str], pool2: set[str]) -> None:
    CARD_POOLS_PATH.parent.mkdir(parents=True, exist_ok=True)
    payload: dict[str, list[str]] = {}
    if pool1:
        payload["pool1"] = sorted(pool1)
    payload["pool2"] = sorted(pool2)
    CARD_POOLS_PATH.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def set_card_pool_membership(class_name: str, pool1_target: bool | None = None, pool2_target: bool | None = None) -> dict[str, Any]:
    """Update obtainable card pool membership for a card in assets/data/card_pools.json."""
    if not CARD_POOLS_PATH.is_file():
        return {"class_name": class_name, "in_pool1": False, "in_pool2": False, "skipped": "no_card_pools_file"}
    p1, p2 = load_card_pools()
    if pool1_target is True:
        p1.add(class_name)
    elif pool1_target is False:
        p1.discard(class_name)
    if pool2_target is True:
        p2.add(class_name)
    elif pool2_target is False:
        p2.discard(class_name)
    save_card_pools(p1, p2)
    return {"class_name": class_name, "in_pool1": class_name in p1, "in_pool2": class_name in p2}


def load_card_annotations() -> dict[str, str]:
    """Return {class_name: annotation_text} from assets/data/card_annotations.json."""
    if not CARD_ANNOTATIONS_PATH.is_file():
        return {}
    try:
        data = json.loads(CARD_ANNOTATIONS_PATH.read_text(encoding="utf-8"))
        if not isinstance(data, dict):
            return {}
        out: dict[str, str] = {}
        for k, v in data.items():
            if isinstance(v, str) and v.strip():
                out[k] = v.strip()
            elif isinstance(v, dict) and isinstance(v.get("text"), str) and v["text"].strip():
                out[k] = v["text"].strip()
        return out
    except Exception:
        return {}


def save_card_annotations(annotations: dict[str, str]) -> None:
    CARD_ANNOTATIONS_PATH.parent.mkdir(parents=True, exist_ok=True)
    cleaned = {k: v.strip() for k, v in sorted(annotations.items()) if isinstance(v, str) and v.strip()}
    CARD_ANNOTATIONS_PATH.write_text(json.dumps(cleaned, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def set_card_annotation(class_name: str, text: str) -> dict[str, Any]:
    """Set or clear free annotation text for a card in assets/data/card_annotations.json."""
    annotations = load_card_annotations()
    cleaned = (text or "").strip()
    if cleaned:
        annotations[class_name] = cleaned
    else:
        annotations.pop(class_name, None)
    save_card_annotations(annotations)
    return {"class_name": class_name, "annotation": annotations.get(class_name, "")}


def find_active_card_sfx(snake_name: str, meta: dict[str, dict[str, Any]] | None = None) -> dict[str, Any]:
    sfx_meta = meta if meta is not None else load_sfx_meta()
    for ext in SUPPORTED_SFX_EXTS:
        p = ASSETS_AUDIO_CARDS / f"{snake_name}{ext}"
        if p.is_file():
            entry = sfx_meta.get(snake_name) or {}
            vol = float(entry.get("volume_db", 0.0)) if isinstance(entry, dict) else 0.0
            return {
                "has_sfx": True,
                "asset_path": p.relative_to(REPO_ROOT).as_posix(),
                "ext": ext,
                "volume_db": round(vol, 2),
                "size_bytes": p.stat().st_size,
            }
    return {
        "has_sfx": False,
        "asset_path": None,
        "ext": None,
        "volume_db": 0.0,
        "size_bytes": 0,
    }


def load_cards_catalog() -> list[dict[str, Any]]:
    """Parse all Viridis cards from C# sources, localization JSON, art, and SFX files."""
    zhs = json.loads(LOC_ZHS_CARDS.read_text(encoding="utf-8-sig")) if LOC_ZHS_CARDS.is_file() else {}
    eng = json.loads(LOC_ENG_CARDS.read_text(encoding="utf-8-sig")) if LOC_ENG_CARDS.is_file() else {}
    sfx_meta = load_sfx_meta()
    has_card_pools_file = CARD_POOLS_PATH.is_file()
    pool1_set, pool2_set = load_card_pools()
    annotations = load_card_annotations()

    reg_pattern = re.compile(
        r"\[RegisterCard\s*\(\s*typeof\s*\(\s*(\w+)\s*\)(?:\s*,\s*StableEntryStem\s*=\s*\"([^\"]+)\")?\s*\)\s*\][\s\r\n]*"
        r"(?:\[[^\]]+\][\s\r\n]*)*"
        r"public\s+(?:sealed\s+|partial\s+)*class\s+(\w+)\s*:\s*(\w+)",
        re.S,
    )

    cards: list[dict[str, Any]] = []
    seen: set[str] = set()
    all_cs_clean: list[tuple[str, str]] = []
    own_spans: dict[str, tuple[str, int, int]] = {}

    for cs_path in sorted(CODE_DIR.rglob("*.cs")):
        if any(part in {"bin", "obj", ".build"} for part in cs_path.parts):
            continue
        raw_src = cs_path.read_text(encoding="utf-8-sig")
        clean_src = strip_cs_comments(raw_src)
        rel_cs = cs_path.relative_to(REPO_ROOT).as_posix()
        all_cs_clean.append((rel_cs, clean_src))
        raw_lines: list[str] | None = None

        for m in reg_pattern.finditer(clean_src):
            pool_name, stable_stem, class_name, base_class = m.group(1), m.group(2), m.group(3), m.group(4)
            if class_name in seen:
                continue
            seen.add(class_name)

            brace_idx = clean_src.find("{", m.end())
            if brace_idx == -1:
                continue
            end_brace = extract_brace_block(clean_src, brace_idx)
            body = clean_src[brace_idx : end_brace + 1]
            own_spans[class_name] = (rel_cs, m.start(), end_brace + 1)

            start_line = clean_src.count("\n", 0, m.start()) + 1
            end_line = clean_src.count("\n", 0, end_brace) + 1
            # Include leading XML doc comment if present
            if raw_lines is None:
                raw_lines = raw_src.splitlines()
            doc_start = start_line - 1
            while doc_start > 0 and raw_lines[doc_start - 1].lstrip().startswith("///"):
                doc_start -= 1
            source_snippet = "\n".join(raw_lines[doc_start:end_line])

            # Constructor : base(cost, CardType.X, CardRarity.Y, TargetType.Z)
            ctor_m = re.search(
                rf"public\s+{re.escape(class_name)}\s*\(\s*\)\s*:\s*base\s*\(\s*([^,]+),\s*CardType\.(\w+),\s*CardRarity\.(\w+),\s*TargetType\.(\w+)\s*\)",
                body,
            )
            cost_raw: int | str = 0
            card_type = "Skill"
            rarity = "Common"
            target = "None"
            if ctor_m:
                c_txt = ctor_m.group(1).strip()
                try:
                    cost_raw = int(c_txt)
                except ValueError:
                    cost_raw = c_txt
                card_type = ctor_m.group(2)
                rarity = ctor_m.group(3)
                target = ctor_m.group(4)

            is_x_cost = bool(re.search(r"HasEnergyCostX\s*=>\s*true", body))
            if is_x_cost:
                cost_display: int | str = "X"
                upgraded_cost: int | str = "X"
            else:
                cost_display = cost_raw
                upgraded_cost = cost_raw
                if isinstance(cost_raw, int):
                    up_body = extract_on_upgrade_body(body)
                    if up_body:
                        ec_m = re.search(r"EnergyCost\.UpgradeBy\(\s*([-+]?\d+)\s*\)", up_body)
                        if ec_m:
                            upgraded_cost = max(0, cost_raw + int(ec_m.group(1)))

            multiplayer_only = "CardMultiplayerConstraint.MultiplayerOnly" in body
            vars_map = parse_dynamic_vars(body)
            base_kw, up_kw = parse_keywords(body)

            targeted_m = re.search(r"TargetedHarvestCardId\s*=>\s*ModelDb\.Card<(\w+)>", body)
            targeted_harvest = targeted_m.group(1) if targeted_m else None

            snake_lower = to_snake_lower(class_name)
            entry_stem = stable_stem or class_name
            loc_base = f"VIRIDIS_CARD_{to_upper_snake(entry_stem)}"
            title_zhs = zhs.get(f"{loc_base}.title", class_name)
            title_eng = eng.get(f"{loc_base}.title", class_name)
            desc_zhs_raw = zhs.get(f"{loc_base}.description", "")
            desc_eng_raw = eng.get(f"{loc_base}.description", "")

            set1_rel, set1_placeholder, set1_stem = resolve_set1_art(class_name, base_class, body)
            set1_png = ART_SOURCE_SET1 / f"{set1_stem}.png"
            set2_ctex = ASSETS_CARDS_SET2 / f"{snake_lower}.ctex"
            set2_png = ART_SOURCE_SET2 / f"{snake_lower}.png"
            has_set2 = set2_ctex.is_file() or set2_png.is_file()

            is_ancient = rarity == "Ancient"
            rec_w, rec_h = ANCIENT_ART_SIZE if is_ancient else NORMAL_ART_SIZE
            rel_cs_posix = cs_path.relative_to(REPO_ROOT).as_posix()
            is_isolated = (base_class == "SongPlaceholderCard") or rel_cs_posix.endswith("Cards/SongPlaceholderCards.cs")
            isolated_group = "song_gacha" if is_isolated else None

            if has_card_pools_file:
                in_pool1 = class_name in pool1_set
                in_pool2 = class_name in pool2_set
                in_obtainable_pool = in_pool2
            else:
                in_pool1 = pool_name == "ViridisCardPool"
                in_pool2 = False
                in_obtainable_pool = in_pool1

            cards.append(
                {
                    "class_name": class_name,
                    "snake_name": snake_lower,
                    "loc_key": loc_base,
                    "mode": MODE,
                    "pool": pool_name,
                    "in_pool1": in_pool1,
                    "in_pool2": in_pool2,
                    "in_obtainable_pool": in_obtainable_pool,
                    "has_card_pools_file": has_card_pools_file,
                    "is_isolated": is_isolated,
                    "isolated_group": isolated_group,
                    "annotation": annotations.get(class_name, ""),
                    "base_class": base_class,
                    "source_file": rel_cs_posix,
                    "start_line": doc_start + 1,
                    "end_line": end_line,
                    "source_code": source_snippet,
                    "cost": cost_display,
                    "upgraded_cost": upgraded_cost,
                    "card_type": card_type,
                    "rarity": rarity,
                    "target": target,
                    "multiplayer_only": multiplayer_only,
                    "keywords": base_kw,
                    "upgraded_keywords": up_kw,
                    "targeted_harvest": targeted_harvest,
                    "dynamic_vars": vars_map,
                    "title_zhs": title_zhs,
                    "title_eng": title_eng,
                    "desc_zhs_raw": desc_zhs_raw,
                    "desc_eng_raw": desc_eng_raw,
                    "desc_zhs_base": render_smart_description(desc_zhs_raw, vars_map, upgraded=False),
                    "desc_zhs_upgraded": render_smart_description(desc_zhs_raw, vars_map, upgraded=True),
                    "desc_eng_base": render_smart_description(desc_eng_raw, vars_map, upgraded=False),
                    "desc_eng_upgraded": render_smart_description(desc_eng_raw, vars_map, upgraded=True),
                    "art": {
                        "set1_stem": set1_stem,
                        "set1_ctex": set1_rel,
                        "set1_is_placeholder": set1_placeholder,
                        "set1_source_png": set1_png.relative_to(REPO_ROOT).as_posix() if set1_png.is_file() else None,
                        "set2_ctex": set2_ctex.relative_to(REPO_ROOT).as_posix() if set2_ctex.is_file() else None,
                        "set2_source_png": set2_png.relative_to(REPO_ROOT).as_posix() if set2_png.is_file() else None,
                        "has_set2": has_set2,
                        "is_ancient_aspect": is_ancient,
                        "recommended_size": [rec_w, rec_h],
                    },
                    "sfx": find_active_card_sfx(snake_lower, sfx_meta),
                }
            )

    # Compute cross-references across mods/Viridis/**/*.cs in a single pass per file
    # so UI/agents know whether moving a card to TokenCardPool effectively disables it.
    refs_by_class: dict[str, list[str]] = {c["class_name"]: [] for c in cards}
    if cards:
        # Match `<ClassName`, `typeof(ClassName`, `is ClassName` across all known card classes at once
        class_names_sorted = sorted((c["class_name"] for c in cards), key=len, reverse=True)
        ref_pat = re.compile(
            r"(?:<|typeof\s*\(\s*|\bis\s+)(" + "|".join(re.escape(cn) for cn in class_names_sorted) + r")\b"
        )
        for rel_cs, txt in all_cs_clean:
            short_rel = re.sub(r"^(?:src|mods/Viridis(?:\.(?:Main|B))?)/", "", rel_cs)
            found_in_file: set[str] = set()
            for rm in ref_pat.finditer(txt):
                cls = rm.group(1)
                if cls in found_in_file:
                    continue
                span = own_spans.get(cls)
                if span and span[0] == rel_cs and span[1] <= rm.start() < span[2]:
                    continue
                found_in_file.add(cls)
                refs_by_class[cls].append(short_rel)

    for card in cards:
        card["referenced_by"] = refs_by_class.get(card["class_name"], [])

    rarity_order = {
        "Basic": 0,
        "Common": 1,
        "Uncommon": 2,
        "Rare": 3,
        "Ancient": 4,
        "Token": 5,
        "Status": 6,
        "Event": 7,
    }
    cards.sort(key=lambda c: (rarity_order.get(c["rarity"], 99), str(c["cost"]), c["title_zhs"]))
    return cards


def decode_ctex_to_webp_bytes(ctex_path: Path) -> bytes:
    """Extract embedded WebP stream from a GST2 v1 .ctex file."""
    data = ctex_path.read_bytes()
    if len(data) < 56 or data[:4] != b"GST2":
        raise ValueError(f"Unsupported .ctex header in {ctex_path}")
    # Header layout matches tools/png_to_ctex.py (56 bytes)
    webp_len = struct.unpack_from("<I", data, 52)[0]
    webp = data[56 : 56 + webp_len]
    if len(webp) < 12 or webp[:4] != b"RIFF":
        # Fallback: locate RIFF header inside payload
        idx = data.find(b"RIFF", 32)
        if idx == -1:
            raise ValueError(f"Cannot locate WebP stream in {ctex_path}")
        webp = data[idx:]
    return webp


def render_image_to_target(
    src_bytes_or_path: bytes | Path,
    target_size: tuple[int, int],
    fit_mode: str = "cover",
    focus_x: float = 0.5,
    focus_y: float = 0.5,
    zoom: float = 1.0,
) -> Image.Image:
    """Standardize an uploaded image into exact RGB target dimensions for STS2 card art."""
    if isinstance(src_bytes_or_path, Path):
        im = Image.open(src_bytes_or_path)
    else:
        im = Image.open(io.BytesIO(src_bytes_or_path))

    im = ImageOps.exif_transpose(im)
    if im.mode in ("RGBA", "LA") or (im.mode == "P" and "transparency" in im.info):
        rgba = im.convert("RGBA")
        bg = Image.new("RGBA", rgba.size, (18, 22, 18, 255))
        bg.alpha_composite(rgba)
        rgb = bg.convert("RGB")
    else:
        rgb = im.convert("RGB")

    tw, th = target_size
    sw, sh = rgb.size
    zoom = max(1.0, min(4.0, float(zoom)))
    focus_x = max(0.0, min(1.0, float(focus_x)))
    focus_y = max(0.0, min(1.0, float(focus_y)))

    if fit_mode == "stretch":
        return rgb.resize((tw, th), Image.Resampling.LANCZOS)

    if fit_mode == "contain":
        scale = min(tw / sw, th / sh)
        nw = max(1, round(sw * scale))
        nh = max(1, round(sh * scale))
        resized = rgb.resize((nw, nh), Image.Resampling.LANCZOS)
        canvas = Image.new("RGB", (tw, th), (18, 22, 18))
        canvas.paste(resized, ((tw - nw) // 2, (th - nh) // 2))
        return canvas

    # Default: "cover" crop with focus & zoom
    target_ratio = tw / th
    src_ratio = sw / sh
    if src_ratio > target_ratio:
        crop_h = sh / zoom
        crop_w = crop_h * target_ratio
    else:
        crop_w = sw / zoom
        crop_h = crop_w / target_ratio

    crop_w = min(sw, crop_w)
    crop_h = min(sh, crop_h)
    max_x = max(0.0, sw - crop_w)
    max_y = max(0.0, sh - crop_h)
    left = max_x * focus_x
    top = max_y * focus_y
    cropped = rgb.crop((left, top, left + crop_w, top + crop_h))
    return cropped.resize((tw, th), Image.Resampling.LANCZOS)


def install_card_art(
    src_path: Path,
    stem_name: str,
    art_set: str = "set2",
    is_ancient: bool = False,
    fit_mode: str = "cover",
    focus_x: float = 0.5,
    focus_y: float = 0.5,
    zoom: float = 1.0,
) -> dict[str, Any]:
    """Write standardized PNG into art_source/cards[_alt] and compile .ctex into assets/images/cards[_alt]."""
    target_size = ANCIENT_ART_SIZE if is_ancient else NORMAL_ART_SIZE
    out_img = render_image_to_target(
        src_path,
        target_size=target_size,
        fit_mode=fit_mode,
        focus_x=focus_x,
        focus_y=focus_y,
        zoom=zoom,
    )

    if art_set == "set1":
        src_dir, ctex_dir = ART_SOURCE_SET1, ASSETS_CARDS_SET1
    else:
        src_dir, ctex_dir = ART_SOURCE_SET2, ASSETS_CARDS_SET2

    src_dir.mkdir(parents=True, exist_ok=True)
    ctex_dir.mkdir(parents=True, exist_ok=True)

    dst_png = src_dir / f"{stem_name}.png"
    dst_ctex = ctex_dir / f"{stem_name}.ctex"
    out_img.save(dst_png, format="PNG", optimize=True)
    w, h, ctex_bytes = png_to_ctex(dst_png, dst_ctex)

    return {
        "art_set": art_set,
        "stem_name": stem_name,
        "snake_name": stem_name,
        "width": w,
        "height": h,
        "png_path": dst_png.relative_to(REPO_ROOT).as_posix(),
        "ctex_path": dst_ctex.relative_to(REPO_ROOT).as_posix(),
        "ctex_bytes": ctex_bytes,
    }


def install_set2_art(
    src_path: Path,
    snake_name: str,
    is_ancient: bool = False,
    fit_mode: str = "cover",
    focus_x: float = 0.5,
    focus_y: float = 0.5,
    zoom: float = 1.0,
) -> dict[str, Any]:
    """Backward-compatible wrapper for installing Set 2 art."""
    return install_card_art(
        src_path,
        stem_name=snake_name,
        art_set="set2",
        is_ancient=is_ancient,
        fit_mode=fit_mode,
        focus_x=focus_x,
        focus_y=focus_y,
        zoom=zoom,
    )


def remove_card_art(stem_name: str, art_set: str = "set2") -> dict[str, Any]:
    """Remove PNG and .ctex for a card in Set 1 or Set 2 if present."""
    if art_set == "set1":
        targets = (ART_SOURCE_SET1 / f"{stem_name}.png", ASSETS_CARDS_SET1 / f"{stem_name}.ctex")
    else:
        targets = (ART_SOURCE_SET2 / f"{stem_name}.png", ASSETS_CARDS_SET2 / f"{stem_name}.ctex")
    removed: list[str] = []
    for p in targets:
        if p.is_file():
            p.unlink()
            removed.append(p.relative_to(REPO_ROOT).as_posix())
    return {"art_set": art_set, "stem_name": stem_name, "removed": removed}


def remove_set2_art(snake_name: str) -> dict[str, Any]:
    """Backward-compatible wrapper for removing Set 2 art."""
    return remove_card_art(snake_name, art_set="set2")


def install_card_sfx(src_path: Path, snake_name: str, volume_db: float = 0.0) -> dict[str, Any]:
    """Install card play SFX (.ogg/.mp3/.wav) into art_source/audio/cards and assets/audio/cards."""
    import shutil

    ext = src_path.suffix.lower()
    if ext not in SUPPORTED_SFX_EXTS:
        raise ValueError(f"Unsupported audio format {ext}; supported: {', '.join(SUPPORTED_SFX_EXTS)}")

    ART_SOURCE_AUDIO_CARDS.mkdir(parents=True, exist_ok=True)
    ASSETS_AUDIO_CARDS.mkdir(parents=True, exist_ok=True)

    # Remove any previous extension for this card to avoid ambiguity
    for old_ext in SUPPORTED_SFX_EXTS:
        for folder in (ART_SOURCE_AUDIO_CARDS, ASSETS_AUDIO_CARDS):
            old_p = folder / f"{snake_name}{old_ext}"
            if old_p.is_file() and old_p.resolve() != src_path.resolve():
                old_p.unlink()

    dst_src = ART_SOURCE_AUDIO_CARDS / f"{snake_name}{ext}"
    dst_asset = ASSETS_AUDIO_CARDS / f"{snake_name}{ext}"
    if src_path.resolve() != dst_src.resolve():
        shutil.copy2(src_path, dst_src)
    if src_path.resolve() != dst_asset.resolve():
        shutil.copy2(src_path, dst_asset)

    vol = round(max(-24.0, min(12.0, float(volume_db))), 2)
    meta = load_sfx_meta()
    if abs(vol) > 0.01:
        meta[snake_name] = {"volume_db": vol}
    else:
        meta.pop(snake_name, None)
    save_sfx_meta(meta)

    return {
        "snake_name": snake_name,
        "ext": ext,
        "volume_db": vol,
        "source_path": dst_src.relative_to(REPO_ROOT).as_posix(),
        "asset_path": dst_asset.relative_to(REPO_ROOT).as_posix(),
        "size_bytes": dst_asset.stat().st_size,
    }


def remove_card_sfx(snake_name: str) -> dict[str, Any]:
    """Remove active card play SFX and meta entry for a card."""
    removed: list[str] = []
    for ext in SUPPORTED_SFX_EXTS:
        for folder in (ART_SOURCE_AUDIO_CARDS, ASSETS_AUDIO_CARDS):
            p = folder / f"{snake_name}{ext}"
            if p.is_file():
                p.unlink()
                removed.append(p.relative_to(REPO_ROOT).as_posix())
    meta = load_sfx_meta()
    if snake_name in meta:
        meta.pop(snake_name, None)
        save_sfx_meta(meta)
    return {"snake_name": snake_name, "removed": removed}


def export_catalog_snapshot() -> Path:
    """Write live card catalog snapshot for the active mode into studio_data/."""
    STUDIO_DATA_DIR.mkdir(parents=True, exist_ok=True)
    cards = load_cards_catalog()
    payload = {
        "generated_at": now_iso(),
        "mode": MODE,
        "mode_label": mode_label(MODE),
        "total_cards": len(cards),
        "set2_count": sum(1 for c in cards if c["art"]["has_set2"]),
        "cards": cards,
    }
    raw = json.dumps(payload, ensure_ascii=False, indent=2)
    per_mode = catalog_snapshot_path_for_mode(MODE)
    per_mode.write_text(raw, encoding="utf-8")
    out = STUDIO_DATA_DIR / "catalog_snapshot.json"
    out.write_text(raw, encoding="utf-8")
    return per_mode
