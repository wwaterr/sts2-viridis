"""Validate a singleplayer ABC build against the source files and pack contents."""
import json
import posixpath
import re
import sys
from pathlib import Path

from abc_bridge import ABC, C, load, prepare, read
from abc_pack import DIST, entries, verify_packs


def require(condition, message):
    if not condition:
        raise ValueError(message)


CARD = re.compile(
    r'\[RegisterCard\(typeof\(\w+\)(?:, StableEntryStem = "([^"]+)")?\)\]'
    r'(?:\s*\[[^\n]*\])*\s*public sealed class (\w+)'
)


def check_fusion_cards(text, names, pool, translations, assets, root):
    songs = set(re.findall(r"public sealed class (\w+)\s*:\s*SongPlaceholderCard\b", text))
    require(len(songs) == 18 and songs <= names and songs.isdisjoint(pool),
            "Expected 18 isolated song cards outside the C pool")
    stems = {re.sub(r"(?<!^)(?=[A-Z])", "_", name) for name in names}
    prefix = root + "/images/cards/"
    portraits = {key for key in assets if key.startswith(prefix) and key.endswith(".ctex")
                 and "/" not in key[len(prefix):]}
    expected = {prefix + stem.lower() + ".ctex" for stem in stems}
    require(portraits == expected, f"Unexpected C portraits: {sorted(portraits ^ expected)}")
    ids = {"VIRIDIS_CARD_FUSION_" + stem.upper() for stem in stems}
    for lang, table in zip(("zhs", "eng"), translations):
        for field in (".title", ".description", ".smartDescription"):
            actual = {key.removesuffix(field) for key in table
                      if key.startswith("VIRIDIS_CARD_FUSION_") and key.endswith(field)}
            require(actual == ids, f"Unexpected C {lang} {field} keys: {sorted(actual ^ ids)}")
        for key in sorted(ids):
            require(table[key + ".description"] == table[key + ".smartDescription"],
                    f"C {lang} description mismatch: {key}")


def check_cards(assets):
    translations = [json.loads(assets[f"Viridis/localization/{lang}/cards.json"])
                    for lang in ("zhs", "eng")]
    card_ids = set()
    for label, count, stem, root, pool_size in (
        ("Main", 113, "", "Viridis", None),
        ("B", 151, "Alt", "Viridis/B", 120),
        ("C", 137, "Fusion", "Viridis/C", 113),
    ):
        if label == "C":
            sources = [p for p in sorted(C.rglob("*.cs"))
                       if not {"bin", "obj"}.intersection(p.relative_to(C).parts)]
        else:
            listing = ABC / "obj" / "bridge" / label / "sources.txt"
            sources = [Path(line) for line in read(listing).splitlines()]
        text = "\n".join(map(read, sources))
        for cue in ("Connect(controller, creature)", "Defend", "Cultivate", "Harvest"):
            require("ViridisMotion." + cue in text, f"{label} missing {cue}")
        require("ViridisMotion.Play(Owner, CreatureAnimator.castTrigger)" in text,
                f"{label} missing card cast animation")
        registered = CARD.findall(text)
        names = {name for _, name in registered}
        require(len(registered) == len(names) == count, f"Unexpected registrations for {label}")
        if pool_size:
            pool = json.loads(assets[root + "/data/card_pools.json"].decode("utf-8-sig"))["pool2"]
            require(len(pool) == len(set(pool)) == pool_size and not set(pool) - names,
                    f"Invalid card pool for {label}")
        if label == "C":
            check_fusion_cards(text, names, pool, translations, assets, root)
        for entry, name in registered:
            require(entry == (stem + name if stem else ""), f"Invalid stem: {entry} / {name}")
            snake = re.sub(r"(?<!^)(?=[A-Z])", "_", name)
            key = "VIRIDIS_CARD_" + (stem.upper() + "_" if stem else "") + snake.upper()
            require(key not in card_ids, "Duplicate card ID " + key)
            card_ids.add(key)
            for table in translations:
                for field in (".title", ".description", ".smartDescription"):
                    require(key + field in table, f"Missing {key}{field}")
            if label == "C":
                portrait = root + "/images/cards/" + snake.lower() + ".ctex"
                require(assets.get(portrait, b"").startswith(b"GST2"), "Missing " + portrait)
        print(label, count, "registered cards")
    print(len(card_ids), "unique card IDs with Chinese and English localization")


def check_motion(assets):
    root = "Viridis/characters/viridis/"
    required = {
        "combat/viridis": "idle_loop attack defend hurt cast cultivate harvest hater die relaxed_loop low_health_loop",
        "companion/companion": "fly glide perch hop lift land calm happy angry dual sharp turn",
        "merchant/merchant": "relaxed_loop",
        "rest_site/rest_site": "overgrowth_loop hive_loop glory_loop _tracks/light_off",
        "selection/selection": "greenhouse_loop",
    }
    for key, cues in required.items():
        scene = root + key
        require(scene + ".tscn" in assets, "Missing scene " + scene)
        motion = json.loads(assets[scene + ".spjson"])
        missing = set(cues.split()) - motion["animations"].keys()
        require(not missing, f"Missing animations in {scene}: {missing}")
    for key, data in assets.items():
        refs = []
        if key.endswith((".tscn", ".tres", ".import")):
            refs = re.findall(r'res://(Viridis/[^"]+)"', data.decode("utf-8"))
        elif key.endswith(".spatlas"):
            # Spine embeds the atlas. Its source_path is editor metadata.
            atlas = json.loads(data)["atlas_data"]
            pages = re.findall(r"^([^\r\n]+\.png)\r?$", atlas, flags=re.M)
            require(pages, f"No atlas pages in {key}")
            refs = [posixpath.normpath(posixpath.join(posixpath.dirname(key), p)) for p in pages]
        for path in refs:
            require(path in assets or path + ".import" in assets, f"Broken {key} -> {path}")
    print(len(required), "animated scenes and resource references verified")


def check(folder):
    specs = load(ABC / "Viridis.json")
    require(load(folder / "Viridis.json") == specs and specs["id"] == "Viridis", "Wrong manifest")
    require(not (folder / "Viridis.pck").exists(), "A legacy Viridis.pck is still present")
    for name in ("Viridis", "ViridisMain", "ViridisB", "ViridisC"):
        require((folder / (name + ".dll")).read_bytes().startswith(b"MZ"), "Bad assembly " + name)
    for label in ("Main", "B"):
        prepare(label)
    packs = entries()
    paths = verify_packs(packs, folder)
    assets = {key: data for pack in packs.values() for key, data in pack.items()}
    check_cards(assets)
    check_motion(assets)
    print("Viridis", specs["version"], "OK:", len(paths), "unique assets")


if __name__ == "__main__":
    check(Path(sys.argv[1]) if len(sys.argv) > 1 else DIST)
