"""Verify the two PCK directories and payloads against their release inputs."""
import struct
import sys
from pathlib import Path


def verify(pack: Path, assets: Path) -> None:
    data = pack.read_bytes()
    if data[:4] != b"GDPC" or struct.unpack_from("<I", data, 4)[0] != 3:
        raise ValueError(f"{pack}: invalid Godot v3 header")
    base, pos = struct.unpack_from("<QQ", data, 24)
    count, = struct.unpack_from("<I", data, pos)
    pos += 4
    expected = {"Viridis/" + p.relative_to(assets).as_posix(): p
                for p in assets.rglob("*") if p.is_file()}
    if not expected or count != len(expected):
        raise ValueError(f"{pack}: {count} entries, expected {len(expected)}")
    for _ in range(count):
        length, = struct.unpack_from("<I", data, pos)
        pos += 4
        name = data[pos:pos + length].rstrip(b"\0").decode()
        pos += length
        offset, size = struct.unpack_from("<QQ", data, pos)
        pos += 36
        source = expected.pop(name, None)
        start = base + offset
        if source is None or size != source.stat().st_size or data[start:start + size] != source.read_bytes():
            raise ValueError(f"{pack}: unexpected or mismatched entry {name}")
    print(f"{pack}: {count} entries verified")


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1]
    for version, folder in (("Main", "Viridis"), ("B", "Viridis.B")):
        verify(Path(sys.argv[1]) / f"Viridis{version}.pck", root / "mods" / folder / "assets")
