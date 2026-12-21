"""Derive the singleplayer A/B adapters without editing either original project."""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MODS = ROOT / "mods"
ABC = MODS / "Viridis.ABC"
C = MODS / "Viridis.C"
BRIDGE = ABC / "Bridge"
# Main owns these global hooks for all three decks. Registering them again on B
# would run the same reward, targeting and visual interception twice.
SHARED_PATCHES = frozenset({
    "Patches/CultivateTitleFontPatch.cs",
    "Patches/EnergyCounterLeafPatch.cs",
    "Patches/SlgTargetingPatch.cs",
})


def read(path):
    return path.read_text(encoding="utf-8-sig")


def load(path):
    return json.loads(read(path))


TYPE_NAMES = load(BRIDGE / "type_names.json")
POOLS = {"ViridisCharacter", "ViridisCardPool", "ViridisRelicPool", "ViridisPotionPool"}
RENAMES = re.compile(r"\b(" + "|".join(sorted(TYPE_NAMES.keys() - POOLS)) + r")\b")
LOC_PREFIX = re.compile(r"VIRIDIS_(POWER|CARD|CHARACTER|RELIC|KEYWORD|POTION|ENCHANTMENT|SETTINGS|POLARITY|CULTIVATE)_")
CARD_REG = re.compile(r"(\[RegisterCard\(typeof\(\w+\))\)\]((?:\s*\[[^\n]*\])*\s*public sealed class )(\w+)")


def scope_b(text):
    # Declarations are renamed, users of the four pool/character aliases keep
    # their original names. Cards keep their CLR names for texture resolution.
    for name in sorted(POOLS):
        text = re.sub(r"\bclass " + name + r"\b", "class Alt" + name, text)
    text = RENAMES.sub(lambda m: TYPE_NAMES[m[1]], text)
    text = text.replace("res://Viridis/", "res://Viridis/B/")
    text = LOC_PREFIX.sub(r"VIRIDIS_\1_ALT_", text)
    text = text.replace('[RegisterOwnedCardKeyword("', '[RegisterOwnedCardKeyword("Alt')
    text = text.replace('GetQualifiedKeywordId(ModEntry.ModId, "', 'GetQualifiedKeywordId(ModEntry.ModId, "Alt')
    return CARD_REG.sub(lambda m: m[1] + ', StableEntryStem = "Alt' + m[3] + '")]' + m[2] + m[3], text)


def b_text(data):
    """Prefix actual registry keys and dynamic variables, never visible prose."""
    result = {}
    for key, value in data.items():
        if key == "CULTIVATE_TEST.select_prompt":
            key = "VIRIDIS_CARD_CULTIVATE_TEST.select_prompt"
        key = LOC_PREFIX.sub(r"VIRIDIS_\1_ALT_", key)
        if key in result:
            raise ValueError("Repeated localization key " + key)
        result[key] = re.sub(r"(?<=\{)(\w+Power)\b", lambda m: TYPE_NAMES.get(m[1], m[1]), value)
    return result


def clean(text):
    return re.sub(r"[ \t]+\n", "\n", text.rstrip() + "\n")


def adapt(files, patch):
    """Apply checked-in context hunks strictly, without invoking an external git.
    Hunk offsets may shift. A missing or ambiguous context always fails the build.
    """
    target = None
    previous = []
    replacement = []
    line_hint = 0
    consumed = 0

    def apply_hunk():
        nonlocal consumed
        if not previous:
            return
        lines = files[target]
        where = line_hint
        if where < consumed or lines[where:where + len(previous)] != previous:
            hits = [i for i in range(consumed, len(lines))
                    if lines[i:i + len(previous)] == previous]
            if len(hits) != 1:
                raise ValueError(f"Review {patch.name} for {target} near line {line_hint + 1}")
            where = hits[0]
        lines[where:where + len(previous)] = replacement
        consumed = where + len(replacement)
        previous.clear()
        replacement.clear()

    for line in read(patch).splitlines(keepends=True):
        # Empty context lines omit the unified diff's single trailing space.
        if line == "\n":
            line = " \n"
        if line.startswith("--- a/"):
            apply_hunk()
            target = line[6:].strip()
            if target not in files:
                raise ValueError(f"Unknown source in {patch.name}: {target}")
            consumed = 0
        elif line.startswith("+++ b/"):
            if line[6:].strip() != target:
                raise ValueError("An adapter cannot rename a source file")
        elif line.startswith("@@ "):
            apply_hunk()
            line_hint = int(line.split()[2].split(",")[0]) - 1
        else:
            if line[0] not in " +-":
                raise ValueError(f"Malformed adapter line in {patch.name}")
            if line[0] != "+":
                previous.append(line[1:])
            if line[0] != "-":
                replacement.append(line[1:])
    apply_hunk()


def prepare(name):
    if name not in ("Main", "B"):
        raise ValueError(name)
    base = MODS / ("Viridis." + name)
    dest = ABC / "obj" / "bridge" / name
    files = {}
    for path in sorted(base.rglob("*.cs")):
        rel = path.relative_to(base)
        if {"obj", "bin"}.intersection(rel.parts):
            continue
        if name == "B" and rel.as_posix() in SHARED_PATCHES:
            continue
        text = read(path)
        if name == "B":
            text = scope_b(text)
        files[rel.as_posix()] = clean(text).splitlines(keepends=True)
    adapt(files, BRIDGE / (name + ".patch"))
    for path in sorted((BRIDGE / name).rglob("*.cs")):
        rel = path.relative_to(BRIDGE / name).as_posix()
        if rel in files:
            raise ValueError("Duplicate compatibility source " + rel)
        files[rel] = read(path).splitlines(keepends=True)
    compiled = []
    for rel, lines in files.items():
        target = dest / rel
        target.parent.mkdir(exist_ok=True, parents=True)
        text = "".join(lines)
        if not target.exists() or read(target) != text:
            target.write_bytes(text.encode("utf-8"))
        compiled.append(str(target.resolve()))
    # Compile exactly this list, ignoring stale files left by an earlier checkout.
    (dest / "sources.txt").write_text("\n".join(compiled), encoding="utf-8")
    print(f"Prepared {name}: {len(compiled)} sources")


if __name__ == "__main__":
    for variant in ("Main", "B"):
        prepare(variant)
