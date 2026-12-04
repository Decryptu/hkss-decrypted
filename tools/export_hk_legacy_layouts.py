"""Export where tk2d sprites moved between Hollow Knight 1.5.78 and the current build.

Custom Knight skins were drawn on the 1.5.78 sheets. The current build repacked a few atlases
(the HUD among them), so an old sheet puts some sprites where the game no longer reads them.
This writes, for every sprite that moved, three corners of its rectangle in both builds, as
texture coordinates (no image data), to src/HKSS.HollowKnight/Data/legacy-layouts.json.

Get the old build with the Steam console (it lands outside the game folder):
    download_depot 367520 367521 4539921744901848404
Then:
    python tools/export_hk_legacy_layouts.py "<Steam>/steamapps/content/app_367520/depot_367521"
"""
import argparse
import json
import os
import re
import sys

import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

CURRENT = r"C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight"
OUT = os.path.join(os.path.dirname(__file__), "..", "src", "HKSS.HollowKnight", "Data", "legacy-layouts.json")


def unity_version(game):
    with open(os.path.join(game, "hollow_knight_Data", "globalgamemanagers"), "rb") as f:
        match = re.search(rb"20\d\d\.\d+\.\d+f\d+|6000\.\d+\.\d+f\d+", f.read())
    if not match:
        sys.exit(f"No Unity version found in {game}")
    return match.group().decode()


def collections(game):
    version = unity_version(game)
    UnityPy.config.FALLBACK_UNITY_VERSION = version
    generator = TypeTreeGenerator(version)
    generator.load_local_game(game)
    env = UnityPy.load(os.path.join(game, "hollow_knight_Data", "resources.assets"))
    env.typetree_generator = generator
    found = {}
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        try:
            tree = obj.read_typetree()
        except Exception:
            continue
        if "spriteDefinitions" not in tree or "materials" not in tree:
            continue
        name = tree.get("spriteCollectionName") or tree.get("m_Name")
        sprites = {}
        for d in tree["spriteDefinitions"]:
            uvs = d.get("uvs") or []
            if len(uvs) >= 3:
                sprites[(d["name"], d.get("materialId", 0))] = [(u["x"], u["y"]) for u in uvs[:3]]
        found.setdefault(name, sprites)
    return found


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("legacy", help="the 1.5.78 game folder (holding hollow_knight_Data)")
    parser.add_argument("--current", default=CURRENT)
    parser.add_argument("--out", default=OUT)
    args = parser.parse_args()

    old, new = collections(args.legacy), collections(args.current)
    result = {}
    for name in sorted(new):
        if name not in old:
            continue
        moved = {}
        for key, corners in sorted(new[name].items()):
            before = old[name].get(key)
            if before is None or all(abs(a - b) < 1e-6 for p, q in zip(before, corners) for a, b in zip(p, q)):
                continue
            # New corners first, then the old ones: three corners pin down position, size and rotation.
            values = [round(v, 6) for point in corners + before for v in point]
            moved.setdefault(str(key[1]), []).append(values)
        if moved:
            result[name] = moved
            print(f"{name}: {sum(len(v) for v in moved.values())} moved sprite(s)")

    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(result, f, separators=(",", ":"))
        f.write("\n")
    print(f"Wrote {os.path.normpath(args.out)}")


if __name__ == "__main__":
    main()
