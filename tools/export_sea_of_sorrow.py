"""Export Sea of Sorrow check data from a local Silksong install.

Reads scene object names, hierarchy paths, positions, item asset names and
fishing groups (no textures, text or other game assets) and writes
apworld/hkss/silksong/sea_of_sorrow.json, which the world and the Silksong
plugin share. The item catalogue (names, IDs, assets) follows BatAtVideoGames'
Silksong Archipelago Randomizer (MIT) so both projects use the same IDs.

    python tools/export_sea_of_sorrow.py [--steam-common <path>]

Run it without `python -I`: UnityPy lives in the user site-packages.
"""

from __future__ import annotations

import argparse
import json
import math
import os
import warnings
from pathlib import Path

warnings.filterwarnings("ignore")
import UnityPy  # noqa: E402

import sys  # noqa: E402

sys.path.insert(0, str(Path(__file__).resolve().parent))
from export_extra_checks import _find_ss_node_for_point  # noqa: E402

REPO_ROOT = Path(__file__).resolve().parent.parent
OUTPUT = REPO_ROOT / "apworld" / "hkss" / "silksong" / "sea_of_sorrow.json"
UPSTREAM_CATALOGUE = (
    REPO_ROOT / "local" / "reference" / "silksong-archipelago-randomizer" / "APWorld" / "silksong" / "sea_of_sorrow.json"
)
MAP_LOGIC = REPO_ROOT / "apworld" / "hkss" / "silksong" / "map_logic.json"
DEFAULT_STEAM_COMMON = Path(os.environ.get("STEAM_COMMON", r"C:\Program Files (x86)\Steam\steamapps\common"))

# Location IDs (upstream numbering, mapped into the Silksong block by ids.ss_id).
# 843000-843999 are upstream's item IDs and 844000-844999 its fish locations.
LOCATION_ID_BASE = 845_000

# Bay shopkeeper stock (ShopItem asset, purchase flag) that becomes checks.
# The Bay Simple Key stays vanilla: it pays for the Bay's own key door, so
# Simple Key logic elsewhere is unchanged.
SHOP = [
    ("Pharloom Bay Shop - Map", "Bay Town Map", "HasBayTownMap", "Map: Pharloom Bay"),
    ("Pharloom Bay Shop - Undersea Map", "Bay Undersea Map", "HasBaySeaMap", "Map: Islands"),
    ("Pharloom Bay Shop - Trextant", "Bay Treasure Tracker", "PurchasedBayTreasureTracker", "Trextant"),
    ("Pharloom Bay Shop - Memory Locket", "Bay Memory Locket", "PurchasedBayMemoryLocket", "Memory Locket"),
]

# Physical pickups that become checks: (location, scene, hierarchy path, native item, vanilla item, extra rule).
# Quest items stay with their native sources until their gates are mapped. The lab key is optional.
PICKUPS = [
    ("Scourer's Fort - Memory Locket", "Bay_Fort_Sub", "Collectable Item Pickup", "Crest Socket Unlocker", "Memory Locket", []),
    ("Scourer's Fort (Armada Departed) - Memory Locket", "Bay_Fort_07", "Armada Vehicles/Departed/Collectable Item Pickup",
     "Crest Socket Unlocker", "Memory Locket", []),
    ("Scourer's Fort - Bone Scroll", "Bay_Fort_07", "Collectable Item Pickup", "Bone Record Bay Fort",
     "Relic: Bone Scroll (Scourer's Fort)", []),
    ("Scourer's Fort - Saltpillo", "Bay_Fort_11", "Collectable Item Pickup", "Dustpilo", "Saltpillo", []),
    ("Scourer's Fort - Map", "Bay_Fort_11", "Bay Hanging Map Inspect Variant/Inspect", "Bay Fort Map",
     "Map: Scourer's Fort", []),
    ("Pharloom Bay Mansion - Choral Commandment", "Bay_Mansion_Basement", "Collectable Item Pickup",
     "Seal Chit Bay Mansion Basement", "Relic: Choral Commandment (Mansion Basement)", []),
    ("Drowned Depths - Pearl Cluster", "Bay_Cave_05", "Collectable Item Pickup", "Rosary_Set_Huge_Pearl", "Pearl Cluster", []),
    ("Drowned Depths - Psalm Cylinder", "Bay_Cave_07", "Linecaster Snaggable Pickup/Collectable Item Pickup Snag",
     "Psalm Cylinder Bay Kelp Caves", "Relic: Psalm Cylinder (Drowned Depths)", ["linecaster"]),
    ("Drowned Depths - Map", "Bay_Cave_08", "Map Battle Scene/Bay Kelp Cave Map Inspect", "Bay Kelp Cave Map",
     "Map: Drowned Depths", []),
    ("Drowned Depths - Deep Pearl", "Bay_Cave_10", "Boss Scene/Pickup Return", "Deep Pearl", "Deep Pearl", []),
    ("Gamorga - Map", "Bay_Island_Lab", "Map Inspect/Inspect", "Blue Island Map", "Map: Gamorga", []),
    ("Dauntilus - Map", "Bay_Ship_01", "Scene Control/Initial/map_collectable/Map Inspect", "BayGalleonMap", "Map: Dauntilus", []),
    ("Dauntilus - Map", "Bay_Ship_01", "Base/map_collectable/Map Inspect", "BayGalleonMap", "Map: Dauntilus", []),
    ("Dauntilus - Map", "Bay_Ship_06", "map_collectable/Map Inspect", "BayGalleonMap", "Map: Dauntilus", []),
    ("Dauntilus - Map", "Bay_Ship_08", "Scene Control/Initial/map_collectable/Map Inspect", "BayGalleonMap", "Map: Dauntilus", []),
    ("Gamorga - Researcher's Key", "Bay_Island_Lab", "Collectable Item Pickup", "Bay Island Lab Key", "Researcher's Key", ["researcher_key_pickup"]),
    ("Pharloom Bay Mansion - Lifeblood Lure", "Bay_Mansion_Interior_Top", "Lure Collectables/Collectable Item Pickup (1)",
     "Mansion Locket", "Lifeblood Lure", ["lifeblood_lure_pickup"]),
    ("Pharloom Bay Mansion - Lifeblood Lure", "Bay_Mansion_Interior_Top", "Lure Collectables/Collectable Item Pickup (2) No Plasmium",
     "Mansion Locket", "Lifeblood Lure", ["lifeblood_lure_pickup"]),
]

# Mansion Attendant/Dialogue state names. Keep these after the existing pick-up IDs.
MANSION_REWARDS = [
    ("Pharloom Bay Mansion - Linecaster", "Linecaster", "Get Linecaster", "SetToolUnlocked", 0),
    ("Pharloom Bay Mansion - Lava Lure", "Lava Lure", "Lure Reward", "SavedItemGetV2", 22),
    ("Pharloom Bay Mansion - Bedchamber Key", "Bedchamber Key", "Key Reward", "SavedItemGetV2", 36),
]
LATE_MANSION_REWARDS = [
    ("Pharloom Bay Mansion - Fishing Quest", "Memory Locket", "Quest Reward", "SavedItemGetV2", 12),
    ("Pharloom Bay Mansion - Reeler's Memento", "Reeler's Memento", "Complete Reward", "SavedItemGetV2", 0),
]
MANSION_SCENE = "Bay_Mansion_Interior"
MANSION_ATTENDANT = "Bay Mansion Attendant"
MANSION_DIALOGUE = "Dialogue"
BRIG_KEY_PICKUP = ("Undersea Airship - Brig Key", "Bay_Island_Test", "airship states/present/End Scene/Collectable Item Pickup Brig Key",
                   "Fort Cell Key", "Brig Key", ["brig_key_shuffle"])
BRIG_LOCK = {"name": "Scourer's Fort - Open Brig", "kind": "lock", "scene": "Bay_Fort_11",
             "object": "Bay Fort Lock", "fsm": "Control", "state": "Unlock Flash", "rule": ["brig_key_shuffle", "brig_key"]}
NATIVE_LOCKS = (
    ("Scourer's Fort - Simple Key Gate", "Bay_Fort_08", ("bay_simple_key_gate/lock",), ()),
    ("Gamorga - Basement Lock", "Bay_Island",
     ("bay_island_lock_mechanism/Interactable Parent", "bay_island_lock_machine (1)"), ("researcher_lock",)),
    ("Pharloom Bay Mansion - Bedchamber Lock", "Bay_Mansion_Interior_Top",
     ("bay_mansion_key_gate/lock",), ("bedchamber_lock",)),
)
SEAFARER_SHRINES = [
    ("Crest Unlock: Seafarer", "Seafarer", "completedMemory_seafarer", ["seafarer_shrine_shuffle"]),
    ("Crest Upgrade: Seafarer", "Seafarer_v2", "upgradedSeafarerCrest", ["seafarer_shrine_shuffle", "base_seafarer"]),
]

# Ways into the expansion from Pharloom: (room graph node the transition leaves from, scene, gate).
ENTRANCES = [
    ("bilewater/bilewater-shakra-room#room", "Shadow_23", "right1"),
    ("putrified-ducts/fleatopia#fleatopia", "Aqueduct_05", "right1"),
]


def _aa_dir(steam_common: Path) -> Path:
    return (steam_common / "Hollow Knight Silksong" / "Hollow Knight Silksong_Data" / "StreamingAssets" / "aa"
            / "StandaloneWindows64")


def _world_position(transform) -> tuple[float, float]:
    """Compose 2D translation, z rotation and scale up the hierarchy."""
    chain = []
    node = transform
    while node is not None:
        chain.append(node)
        node = node.m_Father.read() if node.m_Father.path_id else None
    x = y = 0.0
    for node in chain:
        sx, sy = node.m_LocalScale.x, node.m_LocalScale.y
        q = node.m_LocalRotation
        angle = 2.0 * math.atan2(q.z, q.w)
        px, py = x * sx, y * sy
        x = px * math.cos(angle) - py * math.sin(angle) + node.m_LocalPosition.x
        y = px * math.sin(angle) + py * math.cos(angle) + node.m_LocalPosition.y
    return round(x, 3), round(y, 3)


def _hierarchy(transform) -> str:
    parts = []
    node = transform
    while node is not None:
        parts.append(node.m_GameObject.read().m_Name)
        node = node.m_Father.read() if node.m_Father.path_id else None
    return "/".join(reversed(parts))


def _scan_pickups(aa: Path) -> dict[tuple[str, str], tuple[float, float]]:
    """Find every CollectableItemPickup hierarchy path and world position in the scenes we use."""
    ms = UnityPy.load(str(next(aa.glob("*_monoscripts.bundle"))))
    pickup_scripts = {o.path_id for o in ms.objects
                      if o.type.name == "MonoScript" and o.read().m_ClassName == "CollectableItemPickup"}
    found: dict[tuple[str, str], tuple[float, float]] = {}
    for scene in sorted({row[1] for row in (*PICKUPS, BRIG_KEY_PICKUP)}):
        env = UnityPy.load(str(aa / "scenes_scenes_scenes" / f"{scene.lower()}.bundle"))
        for obj in env.objects:
            if obj.type.name != "MonoBehaviour":
                continue
            try:
                tree = obj.read_typetree()
            except Exception:
                continue
            if tree["m_Script"]["m_PathID"] not in pickup_scripts:
                continue
            go = obj.read().m_GameObject.read()
            transform = next(c.component.read() for c in go.m_Component if c.component.type.name == "Transform")
            found[(scene, _hierarchy(transform))] = _world_position(transform)
    return found


def _validate_fsm_sources(aa: Path, scene: str, expected: dict[tuple[str, str, str], str]) -> None:
    env = UnityPy.load(str(aa / "scenes_scenes_scenes" / f"{scene.lower()}.bundle"))
    expected = expected.copy()
    object_names = {obj for obj, _, _ in expected}
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        data = obj.read()
        if not data.m_GameObject.path_id or (name := data.m_GameObject.read().m_Name) not in object_names:
            continue
        fsm = obj.read_typetree().get("fsm")
        if not isinstance(fsm, dict):
            continue
        for state in fsm.get("states", ()):
            key = (name, fsm["name"], state["name"])
            action = expected.get(key)
            if action and any(actual.rsplit(".", 1)[-1] == action for actual in state["actionData"]["actionNames"]):
                del expected[key]
    if expected:
        raise SystemExit(f"{scene}: missing native check actions {expected}")


def _validate_receptacle_sources(aa: Path) -> None:
    scripts = UnityPy.load(str(next(aa.glob("*_monoscripts.bundle"))))
    receptacle_scripts = {o.path_id for o in scripts.objects
                          if o.type.name == "MonoScript" and o.read().m_ClassName == "ItemReceptacle"}
    for _, scene, paths, _ in NATIVE_LOCKS:
        missing = set(paths)
        env = UnityPy.load(str(aa / "scenes_scenes_scenes" / f"{scene.lower()}.bundle"))
        for obj in env.objects:
            if obj.type.name != "MonoBehaviour":
                continue
            data = obj.read(check_read=False)
            if data.m_Script.path_id not in receptacle_scripts or not data.m_GameObject.path_id:
                continue
            go = data.m_GameObject.read()
            transform = next(c.component.read() for c in go.m_Component if c.component.type.name == "Transform")
            missing.discard(_hierarchy(transform))
        if missing:
            raise SystemExit(f"{scene}: missing native key receptacles {sorted(missing)}")


def _scan_fishing_spots(aa: Path) -> dict[str, list[dict]]:
    """Every fishing spot by reelbug group: its scene and, outside the expansion, its room graph node.

    A spot is a ReelbugSource (water surfaces and lava are subclasses). It uses its own group or
    the default group of its scene's map zone, as ReelbugSource.GetReelbug does.
    """
    ms = UnityPy.load(str(next(aa.glob("*_monoscripts.bundle"))))
    classes = {o.path_id: o.read().m_ClassName for o in ms.objects if o.type.name == "MonoScript"}
    groups_env = UnityPy.load(str(aa / "dataassets_assets_assets" / "dataassets" / "reelbuggroups.bundle"))
    group_names = {o.path_id: o.read_typetree()["m_Name"] for o in groups_env.objects if o.type.name == "MonoBehaviour"}
    settings_env = UnityPy.load(str(aa / "globalsettings_assets_all.bundle"))
    zone_groups = next(o.read_typetree()["mapZoneDefaultGroups"] for o in settings_env.objects
                       if o.type.name == "MonoBehaviour" and classes.get(o.read_typetree()["m_Script"]["m_PathID"]) == "Reelbugs")
    zone_groups = [group_names.get(ref["m_PathID"]) for ref in zone_groups]

    logic = json.loads(MAP_LOGIC.read_text(encoding="utf-8"))
    valid_nodes = {k for k in logic["logic"]["abstract_requirements"] if k.startswith("Room Node: ")}
    rooms_by_scene = {}
    for room in logic["room_geometry"]["rooms"]:
        if room.get("in_game_id"):
            rooms_by_scene.setdefault(room["in_game_id"].lower(), room)

    spots: dict[str, list[dict]] = {}
    for bundle in sorted((aa / "scenes_scenes_scenes").glob("*.bundle")):
        scene = bundle.stem
        env = UnityPy.load(str(bundle))
        zone = None
        found = []
        for obj in env.objects:
            if obj.type.name != "MonoBehaviour":
                continue
            try:
                tree = obj.read_typetree()
            except Exception:
                continue
            kind = classes.get(tree.get("m_Script", {}).get("m_PathID"))
            if kind == "CustomSceneManager":
                zone = tree.get("mapZone")
            elif kind in ("SurfaceWaterRegion", "LavaBox", "ReelbugSource") and tree.get("m_Enabled"):
                if tree.get("rejectReelbugLure") or tree.get("isLavaFall"):
                    continue
                go = obj.read().m_GameObject.read()
                transform = next(c.component.read() for c in go.m_Component if c.component.type.name == "Transform")
                override = tree.get("reelbugGroup") or {}
                found.append((group_names.get(override.get("m_PathID")) if override.get("m_PathID") else None,
                              kind == "LavaBox", _world_position(transform)))
        for group, lava, (x, y) in found:
            group = group or (zone_groups[zone] if zone is not None and zone < len(zone_groups) else None)
            if not group or group == "No Reelbugs":
                continue
            room = rooms_by_scene.get(scene.lower())
            node = _find_ss_node_for_point(room, x, y, valid_nodes) if room else None
            row = {"scene": room["in_game_id"] if room else scene, "lava": lava,
                   "node": node[len("Room Node: "):] if node else None}
            if row not in spots.setdefault(group, []):
                spots[group].append(row)
    return {group: spots[group] for group in sorted(spots)}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--steam-common", type=Path, default=DEFAULT_STEAM_COMMON)
    parser.add_argument("--item-catalogue", type=Path, default=UPSTREAM_CATALOGUE)
    args = parser.parse_args()
    UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.61f1"

    catalogue = json.loads(args.item_catalogue.read_text(encoding="utf-8"))
    items = {row["name"]: row for row in catalogue["items"]}
    aa = _aa_dir(args.steam_common)
    positions = _scan_pickups(aa)
    _validate_fsm_sources(aa, MANSION_SCENE, {(MANSION_ATTENDANT, MANSION_DIALOGUE, state): action
                                             for _, _, state, action, _ in (*MANSION_REWARDS, *LATE_MANSION_REWARDS)})
    _validate_fsm_sources(aa, BRIG_LOCK["scene"], {(BRIG_LOCK["object"], BRIG_LOCK["fsm"], BRIG_LOCK["state"]): "CollectableItemTakeV2"})
    _validate_receptacle_sources(aa)
    _validate_fsm_sources(aa, "Bay_Treasure_Island", {(obj, "Control", state): action
                                                    for obj in ("Crest Get Shrine", "Crest Get Shrine Return")
                                                    for state, action in (("Check Unlocked", "GetIsCrestUnlocked"),
                                                                          ("Crest Change", "UnlockCrest"))})

    locations: list[dict] = []
    ids: dict[str, int] = {}

    def location_id(name: str) -> int:
        if name not in ids:
            ids[name] = LOCATION_ID_BASE + len(ids)
        return ids[name]

    for name, asset, flag, item in SHOP:
        locations.append({"name": name, "id": location_id(name), "kind": "shop", "scene": "Bay_Shop",
                          "shop_item": asset, "flag": flag, "vanilla_item": item, "rule": []})
    def pickup_row(pickup):
        name, scene, path, native, item, rule = pickup
        key = (scene, path)
        if key not in positions:
            raise SystemExit(f"{scene}: no CollectableItemPickup at {path!r}. The game data changed; update PICKUPS.")
        x, y = positions[key]
        return {"name": name, "id": location_id(name), "kind": "pickup", "scene": scene, "path": path,
                "native_item": native, "x": x, "y": y, "vanilla_item": item, "rule": rule}

    locations.extend(pickup_row(pickup) for pickup in PICKUPS)
    def mansion_reward_row(reward):
        name, item, state, _, deposits = reward
        rule = ["mansion_fishing_rewards"]
        if deposits:
            rule.append("linecaster")
        if state == "Complete Reward":
            rule.append("mansion_complete_board")
        return {"name": name, "id": location_id(name), "kind": "reward", "scene": MANSION_SCENE,
                "object": MANSION_ATTENDANT, "fsm": MANSION_DIALOGUE, "state": state,
                "vanilla_item": item, "rule": rule, "fish_deposits": deposits}

    locations.extend(mansion_reward_row(reward) for reward in MANSION_REWARDS)
    locations.append(pickup_row(BRIG_KEY_PICKUP))
    locations.append({**BRIG_LOCK, "id": location_id(BRIG_LOCK["name"])})
    for name, crest, flag, rule in SEAFARER_SHRINES:
        locations.append({"name": name, "id": location_id(name), "kind": "shrine", "scene": "Bay_Treasure_Island",
                          "object": "Crest Get Shrine", "fsm": "Control", "state": "Crest Change", "crest": crest,
                          "progress_flag": flag, "vanilla_item": "Progressive Seafarer Crest", "rule": rule})
    locations.extend(mansion_reward_row(reward) for reward in LATE_MANSION_REWARDS)
    for name, scene, paths, rules in NATIVE_LOCKS:
        locations.append({"name": name, "id": location_id(name), "kind": "lock", "scene": scene,
                          "paths": paths, "rule": ["route_object_checks", *rules]})

    for row in locations:
        if (item := row.get("vanilla_item")) and item not in items and item != "Memory Locket":
            raise SystemExit(f"Unknown vanilla item {item!r} for {row['name']}")

    data = {
        "source": "Item catalogue from BatAtVideoGames' Silksong Archipelago Randomizer (MIT); "
                  "locations exported from the game by tools/export_sea_of_sorrow.py.",
        "items": catalogue["items"],
        "fish": catalogue["fish"],
        "fishing_groups": catalogue["fishing_groups"],
        "fishing_spots": _scan_fishing_spots(aa),
        "entrances": [{"node": node, "scene": scene, "gate": gate} for node, scene, gate in ENTRANCES],
        "locations": locations,
    }
    OUTPUT.write_text(json.dumps(data, indent=1) + "\n", encoding="utf-8")
    print(f"Wrote {OUTPUT} ({len(ids)} locations from {len(locations)} sources)")


if __name__ == "__main__":
    main()
