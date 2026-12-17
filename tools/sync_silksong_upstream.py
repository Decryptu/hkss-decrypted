"""Bring a newer BatAtVideoGames Silksong Archipelago Randomizer into HKSS.

HKSS keeps its own copy of the Silksong world (apworld/hkss/silksong/) and plugin
(src/HKSS.Silksong/Randomizer/). Both started from upstream and carry HKSS changes.
This tool takes upstream's changes between two commits and applies them to our copies
with a three-way merge, file by file, so no upstream history enters the repository.

For the world, both upstream commits first get HKSS's adaptations (prefixed names and
IDs, the combined game name, the Dirtmouth gate), so the merge only sees upstream's
own changes and the HKSS changes made since. New plugin files get a provenance header.

    python tools/sync_silksong_upstream.py --from <synced commit> --to <new commit> --out C:/t/sync

Results go to --out (world/, plugin/) and conflicts are listed; review them, copy the
trees over our copies, then update the synced commit in apworld/hkss/silksong/README.md.
The upstream checkout comes from tools/fetch-references.ps1.
"""

from __future__ import annotations

import argparse
import filecmp
import json
import re
import shutil
import subprocess
import tarfile
import tempfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
UPSTREAM = REPO_ROOT / "local" / "reference" / "silksong-archipelago-randomizer"
WORLD = REPO_ROOT / "apworld" / "hkss" / "silksong"
PLUGIN = REPO_ROOT / "src" / "HKSS.Silksong" / "Randomizer"
HEADER = "// Based on BatAtVideoGames' Silksong Archipelago Randomizer, src/SilksongRandomizer/{path} (MIT)\n#nullable disable\n"


def must_replace(text: str, old: str, new: str, label: str) -> str:
    if old not in text:
        raise RuntimeError(f"Expected snippet not found in {label}: {old!r}")
    return text.replace(old, new)



def copy_tree_filtered(src: Path, dst: Path, skip_names: set[str]) -> None:
    if dst.exists():
        shutil.rmtree(dst)
    dst.mkdir(parents=True, exist_ok=True)
    for item in src.iterdir():
        if item.name in skip_names or item.name == "__pycache__":
            continue
        target = dst / item.name
        if item.is_dir():
            shutil.copytree(
                item,
                target,
                ignore=shutil.ignore_patterns("__pycache__", "*.pyc", "*.pyo"),
            )
        else:
            shutil.copy2(item, target)



def transform_world(ss_src: Path, ss_dst: Path) -> None:
    """Apply HKSS's name, ID and region adaptations to a copy of the upstream world."""
    copy_tree_filtered(
        ss_src,
        ss_dst,
        skip_names={"test", "docs", "archipelago.json", ".apignore"},
    )

    # Helper module inside vendored silksong for clean name/ID translation
    (ss_dst / "_hkss_bridge.py").write_text(
        '"""Bridge helpers between vendored Silksong logic and HKSS prefixed names/IDs."""\n\n'
        "from ..ids import GAME_NAME as HKSS_GAME_NAME, ss_id, ss_name, strip_ss_prefix\n\n"
        "def ss_get_location(multiworld, name: str, player: int):\n"
        "    try:\n"
        "        return multiworld.get_location(ss_name(name), player)\n"
        "    except KeyError:\n"
        "        return multiworld.get_location(name, player)\n\n"
        "def ss_worlds(multiworld, game: str = HKSS_GAME_NAME):\n"
        "    return [w for w in multiworld.get_game_worlds(game) if getattr(w, 'has_silksong', False)]\n",
        encoding="utf-8",
    )

    # 1. Replace game name string in the 6 files that define it
    for rel in (
        "__init__.py",
        "items.py",
        "locations.py",
        "requirement_rules.py",
        "silk_supply.py",
        "tracker/__init__.py",
    ):
        p = ss_dst / rel
        if p.exists():
            t = p.read_text(encoding="utf-8")
            t = t.replace('"Hollow Knight: Silksong"', '"Hollow Knight x Silksong"')
            t = t.replace("'Hollow Knight: Silksong'", "'Hollow Knight x Silksong'")
            p.write_text(t, encoding="utf-8")

    # 2. silk_supply.py: rename LogicMixin and state attribute so it never collides with standalone silksong.apworld
    silk_p = ss_dst / "silk_supply.py"
    t = silk_p.read_text(encoding="utf-8")
    t = t.replace("class SilkSupplyState(LogicMixin):", "class HkssSilkSupplyState(LogicMixin):")
    t = t.replace("_silksong_silk_supply", "_hkss_silksong_silk_supply")
    silk_p.write_text(t, encoding="utf-8")

    # 3. items.py: SilksongItem prefixes real item names and maps code via ss_id
    items_p = ss_dst / "items.py"
    t = items_p.read_text(encoding="utf-8")
    t = must_replace(
        t,
        "class SilksongItem(Item):\n"
        '    game = "Hollow Knight x Silksong"\n'
        "\n"
        "    def __init__(\n"
        "        self,\n"
        "        name: str,\n"
        "        classification: ItemClassification,\n"
        "        code: int,\n"
        "        player: int,\n"
        "        placement_category: str | None = None,\n"
        "    ) -> None:\n"
        "        super().__init__(name, classification, code, player)\n"
        "        self.silksong_placement_category = placement_category",
        "from ._hkss_bridge import ss_id, ss_name\n\n\n"
        "class SilksongItem(Item):\n"
        '    game = "Hollow Knight x Silksong"\n'
        "\n"
        "    def __init__(\n"
        "        self,\n"
        "        name: str,\n"
        "        classification: ItemClassification,\n"
        "        code: int | None,\n"
        "        player: int,\n"
        "        placement_category: str | None = None,\n"
        "    ) -> None:\n"
        "        self.raw_name = name\n"
        "        mapped_name = ss_name(name) if code is not None else name\n"
        "        mapped_code = ss_id(code) if code is not None else None\n"
        "        super().__init__(mapped_name, classification, mapped_code, player)\n"
        "        self.silksong_placement_category = placement_category",
        "silksong/items.py SilksongItem",
    )
    items_p.write_text(t, encoding="utf-8")

    # 4. locations.py: SilksongLocation prefixes real location names and maps address via ss_id
    locs_p = ss_dst / "locations.py"
    t = locs_p.read_text(encoding="utf-8")
    t = must_replace(
        t,
        "class SilksongLocation(Location):\n"
        '    game = "Hollow Knight x Silksong"',
        "from ._hkss_bridge import ss_id, ss_name\n\n\n"
        "class SilksongLocation(Location):\n"
        '    game = "Hollow Knight x Silksong"\n'
        "\n"
        "    def __init__(self, player: int, name: str, address: int | None = None, parent=None):\n"
        "        self.raw_name = name\n"
        "        mapped_name = ss_name(name) if address is not None else name\n"
        "        mapped_address = ss_id(address) if address is not None else None\n"
        "        super().__init__(player, mapped_name, mapped_address, parent)",
        "silksong/locations.py SilksongLocation",
    )
    locs_p.write_text(t, encoding="utf-8")

    # 5. requirement_rules.py: prefix CanReachLocation targets
    rr_p = ss_dst / "requirement_rules.py"
    t = rr_p.read_text(encoding="utf-8")
    t = must_replace(
        t,
        "return CanReachLocation(location_name)",
        "return CanReachLocation(_ss_name(location_name))",
        "silksong/requirement_rules.py CanReachLocation",
    )
    imp = "from ._hkss_bridge import ss_name as _ss_name\n"
    first_nl = t.index("\n") + 1
    t = t[:first_nl] + imp + t[first_nl:]
    rr_p.write_text(t, encoding="utf-8")

    # 6. enemy_souls.py: use ss_get_location
    es_p = ss_dst / "enemy_souls.py"
    t = es_p.read_text(encoding="utf-8")
    if "world.multiworld.get_location(location_name(name), world.player)" in t:
        t = must_replace(
            t,
            "        location = world.multiworld.get_location(location_name(name), world.player)",
            "        from ._hkss_bridge import ss_get_location\n"
            "        location = ss_get_location(world.multiworld, location_name(name), world.player)",
            "silksong/enemy_souls.py get_location",
        )
    es_p.write_text(t, encoding="utf-8")

    # 7. rules.py: use ss_get_location and strip_ss_prefix on location/item names
    rules_p = ss_dst / "rules.py"
    t = rules_p.read_text(encoding="utf-8")
    imp = "from ._hkss_bridge import ss_get_location, strip_ss_prefix\n"
    if t.startswith("from __future__"):
        first_nl = t.index("\n") + 1
        t = t[:first_nl] + imp + t[first_nl:]
    else:
        t = imp + t
    t = must_replace(
        t,
        '    get_location = getattr(world.multiworld, "get_location", None)\n'
        '    if not callable(get_location):\n'
        '        return ()',
        '    if not callable(getattr(world.multiworld, "get_location", None)):\n'
        '        return ()\n'
        '    get_location = lambda name, player: ss_get_location(world.multiworld, name, player)',
        "silksong/rules.py get_location alias",
    )
    t = t.replace(
        "world.multiworld.get_location(",
        "ss_get_location(world.multiworld, ",
    )
    # Strip SS prefix when inspecting location.name / item.name in rules.py
    t = re.sub(r"\b(location|loc)\.item\.name\b(?!\s*=[^=])", r"strip_ss_prefix(\1.item.name)", t)
    t = re.sub(r"(?<!\.)\b(item|location|loc)\.name\b(?!\s*=[^=])", r"strip_ss_prefix(\1.name)", t)
    rules_p.write_text(t, encoding="utf-8")

    # 8. Strip SS prefix in helper modules that compare item.name / location.name against raw sets
    for rel in (
        "category_fill.py",
        "craftmetal.py",
        "boss_souls.py",
        "entrance_randomization.py",
        "generation_diagnostics.py",
        "native_regions.py",
        "vog_hints.py",
    ):
        p = ss_dst / rel
        if not p.exists():
            continue
        t = p.read_text(encoding="utf-8-sig")
        # Insert import after __future__ import if present
        imp = "from ._hkss_bridge import ss_worlds, strip_ss_prefix\n"
        if t.startswith("from __future__"):
            first_nl = t.index("\n") + 1
            t = t[:first_nl] + imp + t[first_nl:]
        else:
            t = imp + t
        # Replace multiworld.get_game_worlds(game) with ss_worlds(multiworld, game)
        t = re.sub(r"multiworld\.get_game_worlds\(([^)]+)\)", r"ss_worlds(multiworld, \1)", t)
        # Replace item.name / location.name / loc.name reads (avoiding assignments like .name =)
        t = re.sub(r"\b(location|loc)\.item\.name\b(?!\s*=[^=])", r"strip_ss_prefix(\1.item.name)", t)
        t = re.sub(r"(?<!\.)\b(item|location|loc)\.name\b(?!\s*=[^=])", r"strip_ss_prefix(\1.name)", t)
        if rel == "category_fill.py":
            t = t.replace(
                "strip_ss_prefix(location.name) in world.location_name_to_id",
                "location.name in world.location_name_to_id",
            )
        if rel == "entrance_randomization.py":
            # Combo runs enter Pharloom through the Dirtmouth gate. With an alternate Hollow Knight
            # start, sphere 0 holds only Hollow Knight checks, so judge Silksong's opening from the gate.
            t = must_replace(
                t,
                "def _early_item_assignment(world):\n"
                "    state = CollectionState(world.multiworld)\n",
                "def _early_item_assignment(world):\n"
                "    state = CollectionState(world.multiworld)\n"
                "    if getattr(world, 'has_hk', False):\n"
                "        state.collect(world.multiworld.get_location('Town', world.player).item, True)\n",
                "silksong/entrance_randomization.py combo early items",
            )
        p.write_text(t, encoding="utf-8")

    # 8a. options.py: in combo runs F4 is the HKSS town warp, which opens the Bone Bottom gate from the start
    so_p = ss_dst / "options.py"
    so_text = so_p.read_text(encoding="utf-8-sig")
    so_text = must_replace(
        so_text,
        "    Bone Bottom's F4 warp unlocks after visiting.\n",
        "    Bone Bottom's F4 warp unlocks after visiting. In combo runs, F4 is the town warp to the\n"
        "    Bone Bottom gate, which works from the first arrival in Pharloom with an alternate start.\n",
        "silksong/options.py StartingLocation doc",
    )
    so_p.write_text(so_text, encoding="utf-8")

    # 8b. tracker/wishes.py: look up prefixed location names in world.location_name_to_id
    tw_p = ss_dst / "tracker" / "wishes.py"
    if tw_p.exists():
        t = tw_p.read_text(encoding="utf-8")
        imp = "from .._hkss_bridge import ss_name as _ss_name\n"
        if t.startswith("from __future__"):
            first_nl = t.index("\n") + 1
            t = t[:first_nl] + imp + t[first_nl:]
        else:
            t = imp + t
        t = must_replace(
            t,
            "mapping[f'{host}/Turn-in: {name}'] = world.location_name_to_id[name]",
            "mapping[f'{host}/Turn-in: {name}'] = world.location_name_to_id[_ss_name(name)]",
            "silksong/tracker/wishes.py location_name_to_id",
        )
        tw_p.write_text(t, encoding="utf-8")

    # 9. silksong/__init__.py: remove World subclass registration, bridge prefixing, hook stage methods
    init_p = ss_dst / "__init__.py"
    t = init_p.read_text(encoding="utf-8")
    t = t.replace("_silksong_silk_supply", "_hkss_silksong_silk_supply")
    t = must_replace(
        t,
        "from rule_builder.cached_world import CachedRuleBuilderWorld",
        "from rule_builder.cached_world import CachedRuleBuilderWorld\n"
        "from ._hkss_bridge import ss_get_location, ss_id, ss_name, ss_worlds, strip_ss_prefix",
        "silksong/__init__.py imports",
    )
    # Prevent AutoWorldRegister from registering vendored SilksongWorld as a standalone World
    t = must_replace(
        t,
        "class SilksongWorld(CachedRuleBuilderWorld):",
        "class SilksongWorld:",
        "silksong/__init__.py SilksongWorld base",
    )
    # Guard get_game_worlds calls so hollow_knight_only players are skipped
    t = re.sub(r"multiworld\.get_game_worlds\(([^)]+)\)", r"ss_worlds(multiworld, \1)", t)
    t = t.replace(
        "multiworld.worlds[player].game == cls.game",
        "multiworld.worlds[player].game == cls.game and getattr(multiworld.worlds[player], 'has_silksong', False)",
    )
    # get_location calls in __init__.py
    t = t.replace(
        "self.multiworld.get_location(",
        "ss_get_location(self.multiworld, ",
    )
    t = t.replace(
        "multiworld.get_location(",
        "ss_get_location(multiworld, ",
    )
    # Reuse existing Menu region if already created (for both mode) and gate Pharloom entry in both mode
    t = must_replace(
        t,
        '        menu = Region("Menu", self.player, self.multiworld)\n'
        '        pharloom = Region("Pharloom", self.player, self.multiworld)\n'
        '        logic_unknown = Region(\n'
        '            LOGIC_UNKNOWN_REGION_NAME,\n'
        '            self.player,\n'
        '            self.multiworld,\n'
        '        )\n'
        '        self.multiworld.regions += [menu, pharloom, logic_unknown]',
        '        try:\n'
        '            menu = self.multiworld.get_region("Menu", self.player)\n'
        '        except KeyError:\n'
        '            menu = Region("Menu", self.player, self.multiworld)\n'
        '            self.multiworld.regions.append(menu)\n'
        '        pharloom = Region("Pharloom", self.player, self.multiworld)\n'
        '        logic_unknown = Region(\n'
        '            LOGIC_UNKNOWN_REGION_NAME,\n'
        '            self.player,\n'
        '            self.multiworld,\n'
        '        )\n'
        '        self.multiworld.regions += [pharloom, logic_unknown]',
        "silksong/__init__.py create_regions Menu reuse",
    )
    t = must_replace(
        t,
        '        menu.connect(pharloom)\n'
        '        self.create_entrance(\n'
        '            pharloom,\n'
        '            logic_unknown,\n'
        '            Has("Victory"),\n'
        '            "Silksong Logic: LogicUnknown",\n'
        '        )\n'
        '        connect_native_logic_regions(self, menu, native_regions)',
        '        if getattr(self, "has_hk", False):\n'
        '            self.create_entrance(\n'
        '                menu,\n'
        '                pharloom,\n'
        '                Has("Town"),\n'
        '                "Dirtmouth Gate -> Pharloom",\n'
        '            )\n'
        '            silksong_entry = pharloom\n'
        '        else:\n'
        '            menu.connect(pharloom)\n'
        '            silksong_entry = menu\n'
        '        self.create_entrance(\n'
        '            pharloom,\n'
        '            logic_unknown,\n'
        '            Has("Victory"),\n'
        '            "Silksong Logic: LogicUnknown",\n'
        '        )\n'
        '        connect_native_logic_regions(self, silksong_entry, native_regions)',
        "silksong/__init__.py create_regions Dirtmouth gate",
    )
    # Filter addressed_unfilled_locations in create_items to SilksongLocation only (so HK locations in both mode don't trip lane count)
    t = must_replace(
        t,
        "                    location.player == self.player\n"
        "                    and location.address is not None\n"
        "                    and location.item is None",
        "                    location.player == self.player\n"
        "                    and isinstance(location, SilksongLocation)\n"
        "                    and location.address is not None\n"
        "                    and location.item is None",
        "silksong/__init__.py addressed_unfilled_locations filter",
    )
    # In stage_post_fill, restore combined completion rule via _refresh_completion_rule
    t = must_replace(
        t,
        '                world.set_completion_rule(\n'
        '                    world._silksong_rule_builder_rules["Completion"]\n'
        '                )',
        '                world._refresh_completion_rule()',
        "silksong/__init__.py stage_post_fill completion rule",
    )
    # In stage_pre_fill, count Silk & Soul point items (events stay unprefixed, items stripped)
    t = must_replace(
        t,
        "        point_items = Counter((item.player, item.name) for item in multiworld.get_items())",
        "        point_items = Counter((item.player, strip_ss_prefix(item.name)) for item in multiworld.get_items())",
        "silksong/__init__.py stage_pre_fill point_items",
    )
    # Strip SS prefix in SilksongWorld's internal item.name / location.name checks
    t = must_replace(
        t,
        "        if item.name == PROGRESSIVE_SWIFT_STEP_ITEM and 'Dash' in self.get_directional_abilities():",
        "        if strip_ss_prefix(item.name) == PROGRESSIVE_SWIFT_STEP_ITEM and 'Dash' in self.get_directional_abilities():",
        "silksong/__init__.py collect_item progressive swift step",
    )
    t = must_replace(
        t,
        "            and not (location.player in silksong_players and location.name in CRAFTMETAL_PURCHASE_LOCATIONS)",
        "            and not (location.player in silksong_players and strip_ss_prefix(location.name) in CRAFTMETAL_PURCHASE_LOCATIONS)",
        "silksong/__init__.py stage_post_fill craftmetal",
    )
    # Strip SS prefix in _prepare_start_inventory_pool / precollected / exclude_locations checks
    t = re.sub(
        r"\b(location|loc)\.item\.name\b(?!\s*=[^=])",
        r"strip_ss_prefix(\1.item.name)",
        t,
    )
    t = re.sub(
        r"(?<!\.)\b(item|location|loc)\.name\b(?!\s*=[^=])",
        r"strip_ss_prefix(\1.name)",
        t,
    )
    # Tell trackers which vanilla pickups the logic collects as events (the PopTracker pack
    # evaluates the map logic and cannot rebuild the world's category and goal exclusions).
    tricks = (
        "        from .tracker.tricks import export_map_tricks\n"
        "        export_map_tricks(self, slot_data)\n"
        if "export_map_tricks(self, slot_data)" in t else ""
    )
    requirement_end = (
        "                        'requirement': slot_data['requirements'][strip_ss_prefix(location.name)],\n"
        "                    })\n"
    )
    t = must_replace(
        t,
        requirement_end + tricks + "        return slot_data\n",
        requirement_end + tricks
        + "        slot_data['tracker_vanilla_sources'] = sorted(\n"
        "            [strip_ss_prefix(location.name), strip_ss_prefix(location.item.name)]\n"
        "            for location in self.get_locations()\n"
        "            if location.address is None and location.item is not None\n"
        "            and location.item.player == self.player and location.item.advancement\n"
        "            and strip_ss_prefix(location.name) in slot_data['requirements']\n"
        "        )\n"
        "        return slot_data\n",
        "silksong/__init__.py fill_slot_data tracker vanilla sources",
    )
    # 9b. room_graph_data.json: written in one normalised form, so three-way merges compare like with like.
    rg_p = ss_dst / "room_graph_data.json"
    if rg_p.exists():
        rg = json.loads(rg_p.read_text(encoding="utf-8"))
        rg_p.write_text(json.dumps(rg, indent=2) + "\n", encoding="utf-8")

    # Restore collect() / _collect_with_silk_supply() exact item.name usage (handled by HKSSWorld)
    init_p.write_text(t, encoding="utf-8")


def export_tree(commit: str, subdir: str, dest: Path) -> Path:
    """Extract one upstream folder at a commit, with LF line endings."""
    with tempfile.TemporaryDirectory() as td:
        archive = Path(td) / "tree.tar"
        subprocess.run(["git", "-C", str(UPSTREAM), "archive", "-o", str(archive), commit, subdir], check=True)
        with tarfile.open(archive) as tar:
            tar.extractall(dest, filter="data")
    normalise(dest)
    return dest / subdir


def normalise(root: Path) -> None:
    for path in root.rglob("*"):
        if path.is_file() and path.suffix in (".py", ".json", ".cs", ".md", ".txt"):
            data = path.read_bytes()
            fixed = data.replace(b"\r\n", b"\n")
            if fixed.startswith(b"\xef\xbb\xbf"):
                fixed = fixed[3:]
            if fixed != data:
                path.write_bytes(fixed)


def files(root: Path, skip: set[str]) -> set[str]:
    return {
        p.relative_to(root).as_posix() for p in root.rglob("*")
        if p.is_file() and "__pycache__" not in p.parts and p.relative_to(root).parts[0] not in skip
    }


def merge(base: Path, theirs: Path, ours: Path, out: Path, skip: set[str], header: bool) -> list[str]:
    """Three-way merge of upstream's base-to-theirs changes into ours; returns conflicted paths."""
    if out.exists():
        shutil.rmtree(out)
    shutil.copytree(ours, out, ignore=shutil.ignore_patterns("__pycache__", "bin", "obj"))
    in_base, in_theirs, in_ours = files(base, skip), files(theirs, skip), files(ours, skip)
    conflicts = []
    for rel in sorted(in_base | in_theirs):
        b, t, o = base / rel, theirs / rel, out / rel
        if rel in in_theirs and rel not in in_base:
            if rel in in_ours:
                if not filecmp.cmp(t, o, shallow=False):
                    conflicts.append(rel + " (added on both sides)")
                continue
            o.parent.mkdir(parents=True, exist_ok=True)
            text = t.read_text(encoding="utf-8")
            if header and rel.endswith(".cs"):
                text = HEADER.format(path=rel) + text
            o.write_text(text, encoding="utf-8", newline="\n")
        elif rel in in_base and rel not in in_theirs:
            if rel in in_ours:
                if filecmp.cmp(b, o, shallow=False):
                    o.unlink()
                else:
                    conflicts.append(rel + " (deleted upstream, changed here)")
        elif rel in in_ours and not filecmp.cmp(b, t, shallow=False):
            result = subprocess.run(["git", "merge-file", "--diff3", "-L", "hkss", "-L", "base", "-L", "upstream",
                                     str(o), str(b), str(t)])
            if result.returncode:
                conflicts.append(rel)
    return conflicts


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--from", dest="base", required=True, help="upstream commit HKSS last synced")
    parser.add_argument("--to", dest="theirs", default="origin/HEAD", help="upstream commit to bring in")
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    work = args.out / "upstream"
    if work.exists():
        shutil.rmtree(work)
    conflicts = {}
    for name, commit in (("base", args.base), ("theirs", args.theirs)):
        world = export_tree(commit, "APWorld/silksong", work / name)
        transform_world(world, work / name / "world")
        normalise(work / name / "world")
        export_tree(commit, "src/SilksongRandomizer", work / name)
    conflicts["world"] = merge(work / "base" / "world", work / "theirs" / "world", WORLD, args.out / "world",
                               set(), header=False)
    conflicts["plugin"] = merge(work / "base" / "src" / "SilksongRandomizer", work / "theirs" / "src" / "SilksongRandomizer",
                                PLUGIN, args.out / "plugin", {"Assets", "SilksongRandomizer.csproj"}, header=True)
    for part, paths in conflicts.items():
        print(f"{part}: {len(paths)} conflict(s)")
        for path in paths:
            print("  " + path)


if __name__ == "__main__":
    main()
