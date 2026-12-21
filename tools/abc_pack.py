"""Package the three decks without modifying either legacy resource tree."""
import argparse
import json
import shutil
from pathlib import Path

from abc_bridge import ROOT, ABC, MODS, C, BRIDGE, load, b_text
from pck_pack import collect, build_pck
from pck_verify import read_pck

MAIN = MODS / "Viridis" / "assets"
B = MODS / "Viridis.B" / "assets"
DIST = ROOT / "dist" / "Viridis"


def merged_loc(lang):
    by_file = {}
    for label, folder in (("Main", MAIN / "localization"),
                          ("B", B / "localization"), ("C", C / "localization")):
        patch = {} if label == "C" else load(BRIDGE / f"{label}-{lang}.json")
        for item in sorted((folder / lang).glob("*.json")):
            data = load(item)
            if label == "B":
                data = b_text(data)
            updates = patch.get(item.name, {})
            missing = updates.keys() - data.keys()
            if missing:
                raise ValueError(f"Unresolved {label} translation changes in {item}: {missing}")
            data.update(updates)
            table = by_file.setdefault(item.name, {})
            duplicates = table.keys() & data.keys()
            if duplicates:
                raise ValueError(f"Translation collision in {item}: {duplicates}")
            table.update(data)
    return {f"Viridis/localization/{lang}/{name}":
            json.dumps(data, ensure_ascii=False, indent=2).encode("utf-8")
            for name, data in by_file.items()}


def illustrations(label, prefix, dest):
    for path in sorted((ABC / "Artwork" / label).glob("*.ctex")):
        dest.setdefault(f"{prefix}/images/cards/{path.name}", path.read_bytes())


def entries():
    # Godot looks up translations by mod ID, not by the individual DLL.
    main = {n: d for n, d in collect(MAIN, "Viridis")
            if not n.startswith("Viridis/localization/")}
    alt = {}
    for name, data in collect(B, "Viridis/B"):
        if name.startswith("Viridis/B/localization/"):
            continue
        # One common actor and companion. Preserve the new B ground pets.
        if name.startswith("Viridis/B/characters/viridis/") and "/pets/" not in name:
            continue
        if name.endswith((".tres", ".tscn", ".spatlas", ".import")):
            data = data.replace(b"res://Viridis/", b"res://Viridis/B/")
        alt[name] = data
    # Both former animation archives contain the same rig. Mount it only once.
    main.update(collect(ABC / "Motion", "Viridis"))
    illustrations("Main", "Viridis", main)
    illustrations("B", "Viridis/B", alt)
    for lang in ("zhs", "eng"):
        main.update(merged_loc(lang))
    fusion = dict(collect(C / "assets", "Viridis/C"))
    packs = {"ViridisMain.pck": main, "ViridisB.pck": alt, "ViridisC.pck": fusion}
    # Git checkouts can have CRLF on Windows. Keep assets reproducible on Linux.
    text_types = (".json", ".import", ".tscn", ".tres", ".spjson", ".spatlas", ".svg")
    for contents in packs.values():
        for path, payload in contents.items():
            if path.endswith(text_types):
                contents[path] = payload.replace(b"\r\n", b"\n")
    return packs


def verify_packs(packs, folder):
    seen = set()
    for name, expected in packs.items():
        start, _, files, data = read_pck(folder / name)
        if len(files) != len(expected):
            raise ValueError(f"Unexpected asset count in {name}")
        for key, offset, length, _, _ in files:
            if key in seen or expected.get(key) != data[start+offset:start+offset+length]:
                raise ValueError(f"Wrong or repeated asset: {key}")
            seen.add(key)
        print(name, len(files), "assets", len(data), "bytes")
    return seen


def pack(folder, binaries):
    folder.mkdir(parents=True, exist_ok=True)
    packs = entries()
    for name, data in packs.items():
        build_pck(sorted(data.items()), folder / name)
    verify_packs(packs, folder)
    if binaries:
        for variant in ("Main", "B", "C", "Loader"):
            assembly = "Viridis" + (variant if variant != "Loader" else "") + ".dll"
            shutil.copyfile(ABC / "bin" / variant / "net9.0" / assembly, folder / assembly)
        for name in ("Viridis.json", "README.txt"):
            shutil.copyfile(ABC / name, folder / name)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("out", type=Path, nargs="?", default=DIST)
    cli.add_argument("--assets-only", action="store_true")
    args = cli.parse_args()
    pack(args.out, not args.assets_only)
