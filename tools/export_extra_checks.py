"""Extract lever, breakable wall, and grass check metadata from local HK and Silksong installs.

Reads only object names, world coordinates, scene IDs, and logic-graph references
(no textures, sprites, dialogue, or other copyrighted game assets). Writes
apworld/hkss/extra_checks_data.json as the single source of truth for the APWorld,
both plugins, the player hub, and the PopTracker pack.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import os
import sys
import warnings
from collections import defaultdict
from pathlib import Path
from typing import Any

warnings.filterwarnings("ignore")
import UnityPy

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_STEAM_COMMON = Path(
    os.environ.get("STEAM_COMMON", r"C:\Program Files (x86)\Steam\steamapps\common")
)
DEFAULT_OUTPUT = REPO_ROOT / "apworld" / "hkss" / "extra_checks_data.json"
MAP_GEOMETRY = REPO_ROOT / "data" / "map_geometry.json"
HK_ROOMS_JSON = (
    REPO_ROOT / "local" / "reference" / "hk-randomizermod" / "RandomizerMod" / "Resources" / "Data" / "rooms.json"
)
SS_MAP_LOGIC = REPO_ROOT / "apworld" / "hkss" / "silksong" / "map_logic.json"

# Fixed ID block bases inside HK_BLOCK (84,100,000-84,199,999) and SS_BLOCK (84,200,000-84,299,999).
HK_LEVER_ID_BASE = 84_150_000
HK_WALL_ID_BASE = 84_152_000
HK_GRASS_ID_BASE = 84_154_000

HK_PANTHEON_ID_BASE = 84_156_000
HK_BOSS_ID_BASE = 84_156_100
HK_STATUE_ID_BASE = 84_156_200
HK_BENCH_ID_BASE = 84_156_300
HK_BENCH_PASS_ID_BASE = 84_156_400
SS_BENCH_ID_BASE = 84_256_300
SS_BENCH_PASS_ID_BASE = 84_256_400
HK_ROPE_ID_BASE = 84_156_500
HK_DOOR_ID_BASE = 84_156_520
HK_VINE_ID_BASE = 84_156_540
HK_BOSS_SOUL_ID_BASE = 84_156_600
HK_NPC_ID_BASE = 84_156_700
HK_NPC_SOUL_ID_BASE = 84_156_750
HK_ENEMY_ID_BASE = 84_156_800
HK_ENEMY_SOUL_ID_BASE = 84_156_850
SS_DOOR_ID_BASE = 84_256_500
SS_ROPE_ID_BASE = 84_256_550

SS_LEVER_ID_BASE = 84_250_000
SS_WALL_ID_BASE = 84_252_000
SS_GRASS_ID_BASE = 84_254_000

HK_SKIP_SCENE_PREFIXES = (
    "GG_",
    "Menu_",
    "Pre_Menu",
    "Quit_",
    "Beta",
    "Opening_",
    "Cinematic_",
    "End_",
    "PermaDeath",
    "Knight_Pickup",
    "Room_Colosseum_Gold",
    "Room_Colosseum_Bronze",
    "Room_Colosseum_Silver",
    "Dream_",
    "Room_Final_Boss_Core",
)

HK_POP_SCENES = frozenset({
    "White_Palace_17",
    "White_Palace_18",
    "White_Palace_19",
    "White_Palace_20",
})

# Silksong area IDs that are Act 3 only or post-Act-1 (used to match goal scoping).
SS_ACT3_AREA_PREFIXES = (
    "the-abyss/",
    "verdania/",
    "lost-verdania/",
    "memory-",
    "surface/",
)
SS_ACT3_SCENES = frozenset({
    "Cradle_03_Destroyed",
    "Abandoned_town",
    "Bellway_Centipede_Arena",
    "Bone_Steel_Servant",
})
SS_ACT1_AREAS = frozenset({
    "moss-grotto",
    "bone-bottom",
    "the-marrow",
    "deep-docks",
    "far-fields",
    "hunter-s-march",
    "greymoor",
    "bellhart",
    "shellwood",
    "wormways",
    "blasted-steps",
    "sinner-s-road",
    "weavenest-atla",
})


def _load_hk_logic_data():
    sys.path.insert(0, str(REPO_ROOT / "apworld" / "hkss" / "hk"))
    import ExtractedData as hk_ed  # type: ignore

    return hk_ed


def _hk_scene_transitions(scene: str, hk_ed) -> list[str]:
    """Return sorted HK logic transitions/nodes that enter or represent `scene`."""
    prefix = scene + "["
    transitions = sorted(
        t for t in hk_ed.connectors
        if t.startswith(prefix) and hk_ed.connectors[t]
    )
    if transitions:
        return transitions
    if scene in hk_ed.event_names:
        return [scene]
    return []


def _extract_hk(steam_common: Path, geom: dict[str, Any]) -> dict[str, list[dict[str, Any]]]:
    hk_data = steam_common / "Hollow Knight" / "hollow_knight_Data"
    hk_ed = _load_hk_logic_data()

    env0 = UnityPy.load(str(hk_data / "globalgamemanagers"))
    scene_names = [
        Path(s).stem
        for obj in env0.objects
        if obj.type.name == "BuildSettings"
        for s in obj.read().scenes
    ]
    env_ggm = UnityPy.load(str(hk_data / "globalgamemanagers.assets"))
    scripts_by_pid = {
        obj.path_id: obj.read().m_ClassName
        for obj in env_ggm.objects
        if obj.type.name == "MonoScript"
    }

    rooms_meta: dict[str, dict[str, Any]] = {}
    if HK_ROOMS_JSON.is_file():
        raw_rooms = json.loads(HK_ROOMS_JSON.read_text(encoding="utf-8"))
        if isinstance(raw_rooms, dict):
            rooms_meta = raw_rooms
        elif isinstance(raw_rooms, list):
            for entry in raw_rooms:
                if isinstance(entry, dict) and "SceneName" in entry:
                    rooms_meta[entry["SceneName"]] = entry

    hk_geom = geom["HK"]
    interior_to_map = hk_geom.get("interiorToMapRoom", {})
    geom_rooms = {r["id"]: r for r in hk_geom["rooms"]}

    hk_logic_scenes = set(hk_ed.location_to_region_lookup.values())
    for k in hk_ed.connectors:
        hk_logic_scenes.add(k.split("[")[0])

    target_scenes = [
        (i, s)
        for i, s in enumerate(scene_names)
        if s in hk_logic_scenes and not s.startswith(HK_SKIP_SCENE_PREFIXES)
    ]

    raw_levers: list[dict[str, Any]] = []
    raw_walls: list[dict[str, Any]] = []
    raw_grass: list[dict[str, Any]] = []

    def scan_scene(item: tuple[int, str]):
        idx, sc = item
        transitions = _hk_scene_transitions(sc, hk_ed)
        if not transitions:
            return [], [], None

        lv = UnityPy.load(str(hk_data / f"level{idx}"))
        gos: dict[int, str] = {}
        transforms: dict[int, tuple[float, float]] = {}
        go_scripts: dict[int, list[str]] = defaultdict(list)

        for obj in lv.objects:
            t = obj.type.name
            if t == "GameObject":
                gos[obj.path_id] = obj.read().m_Name
            elif t == "Transform":
                d = obj.read()
                pos = d.m_LocalPosition
                transforms[d.m_GameObject.path_id] = (round(float(pos.x), 2), round(float(pos.y), 2))
            elif t == "MonoBehaviour":
                d = obj.read(check_read=False)
                sname = scripts_by_pid.get(d.m_Script.path_id, "")
                if sname in ("PersistentBoolItem", "BridgeLever", "GrassCut", "Grass", "TownGrass"):
                    go_scripts[d.m_GameObject.path_id].append(sname)

        map_room = interior_to_map.get(sc, sc)
        area = (
            rooms_meta.get(sc, {}).get("MapArea")
            or geom_rooms.get(map_room, {}).get("area")
            or ("White Palace" if sc.startswith("White_Palace_") else "Hallownest")
        )
        wp = "pop" if sc in HK_POP_SCENES else ("palace" if sc.startswith("White_Palace_") else "none")

        sc_levers = []
        sc_walls = []
        has_grass = False

        for gid, slist in go_scripts.items():
            gname = gos.get(gid, "")
            gl = gname.lower()
            x, y = transforms.get(gid, (0.0, 0.0))
            if "GrassCut" in slist or "Grass" in slist or "TownGrass" in slist:
                has_grass = True
            has_persist = "PersistentBoolItem" in slist
            if "BridgeLever" in slist or (
                has_persist
                and ("lever" in gl or "switch" in gl)
                and not any(bad in gl for bad in ("toll", "bench", "stag", "gate", "door", "boss", "statue"))
            ):
                sc_levers.append({
                    "scene": sc,
                    "mapRoom": map_room,
                    "area": area,
                    "objectName": gname,
                    "x": x,
                    "y": y,
                    "whitePalace": wp,
                    "transitions": transitions,
                })
            elif has_persist and any(
                k in gl
                for k in (
                    "breakable wall",
                    "breakable_wall",
                    "one way",
                    "one_way",
                    "quake floor",
                    "quake_floor",
                    "secret wall",
                    "secret_wall",
                    "break_wall",
                    "breakable floor",
                    "breakable_floor",
                )
            ):
                sc_walls.append({
                    "scene": sc,
                    "mapRoom": map_room,
                    "area": area,
                    "objectName": gname,
                    "x": x,
                    "y": y,
                    "requiresQuake": "quake" in gl,
                    "whitePalace": wp,
                    "transitions": transitions,
                })

        sc_grass = None
        if has_grass:
            sc_grass = {
                "scene": sc,
                "mapRoom": map_room,
                "area": area,
                "whitePalace": wp,
                "transitions": transitions,
            }
        return sc_levers, sc_walls, sc_grass

    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as ex:
        for sc_l, sc_w, sc_g in ex.map(scan_scene, target_scenes):
            raw_levers.extend(sc_l)
            raw_walls.extend(sc_w)
            if sc_g:
                raw_grass.append(sc_g)

    def assign_hk(entries: list[dict[str, Any]], kind: str, prefix: str, id_base: int) -> list[dict[str, Any]]:
        entries.sort(key=lambda e: (e["scene"], e.get("x", 0.0), e.get("y", 0.0), e.get("objectName", "")))
        by_scene: dict[str, list[dict[str, Any]]] = defaultdict(list)
        for e in entries:
            by_scene[e["scene"]].append(e)
        result: list[dict[str, Any]] = []
        next_id = id_base
        for sc in sorted(by_scene):
            group = by_scene[sc]
            for i, e in enumerate(group, 1):
                name = f"{prefix}-{sc}" if len(group) == 1 else f"{prefix}-{sc}_{i}"
                rec = {"id": next_id, "name": name, "kind": kind, **e}
                result.append(rec)
                next_id += 1
        return result

    return {
        "levers": assign_hk(raw_levers, "lever", "Lever", HK_LEVER_ID_BASE),
        "breakable_walls": assign_hk(raw_walls, "breakable_wall", "Breakable_Wall", HK_WALL_ID_BASE),
        "grass": assign_hk(raw_grass, "grass", "Grass", HK_GRASS_ID_BASE),
    }


def _find_ss_node_for_point(
    room: dict[str, Any],
    x: float,
    y: float,
    valid_nodes: set[str],
) -> str | None:
    """Return the Silksong 'Room Node: ...' containing (x, y), or nearest valid node in the room."""
    candidates = []
    fallback = None
    for n in room.get("nodes", []):
        rn = "Room Node: " + n["id"]
        if rn not in valid_nodes:
            continue
        if fallback is None:
            fallback = rn
        if n.get("annotation_x") is None or n.get("annotation_y") is None:
            continue
        nx = float(n.get("annotation_x") or 0.0)
        ny = float(n.get("annotation_y") or 0.0)
        nw = float(n.get("annotation_width") or 0.0)
        nh = float(n.get("annotation_height") or 0.0)
        if nx - 1.5 <= x <= nx + nw + 1.5 and ny - 1.5 <= y <= ny + nh + 1.5:
            return rn
        cx = nx + nw * 0.5
        cy = ny + nh * 0.5
        dist2 = (x - cx) ** 2 + (y - cy) ** 2
        candidates.append((dist2, rn))
    if candidates:
        candidates.sort(key=lambda item: item[0])
        return candidates[0][1]
    return fallback


def _compute_ss_reachable(
    abstract_reqs: dict[str, Any],
    forbidden: set[str],
) -> set[str]:
    known: set[str] = set()
    all_syms: set[str] = set()
    for k, v in abstract_reqs.items():
        all_syms.add(k)
        for alt in v.get("alternatives", ()):
            all_syms.update(alt.get("all_of", ()))
            for ic in alt.get("item_counts", ()):
                all_syms.update(ic.get("items", ()))
    for s in all_syms:
        if s not in abstract_reqs and s not in forbidden:
            known.add(s)
    changed = True
    while changed:
        changed = False
        for k, v in abstract_reqs.items():
            if k in known or k in forbidden:
                continue
            for alt in v.get("alternatives", ()):
                if not all(req in known for req in alt.get("all_of", ())):
                    continue
                item_counts_ok = True
                for ic in alt.get("item_counts", ()):
                    if int(ic.get("minimum", 1)) > 0 and not any(
                        item in known for item in ic.get("items", ())
                    ):
                        item_counts_ok = False
                        break
                if item_counts_ok:
                    known.add(k)
                    changed = True
                    break
    return known


def _ss_room_dimensions(room: dict[str, Any]) -> tuple[float, float]:
    max_x = 1.0
    max_y = 1.0
    for n in room.get("nodes", []):
        if n.get("annotation_x") is None or n.get("annotation_y") is None:
            continue
        max_x = max(max_x, float(n.get("annotation_x") or 0.0) + float(n.get("annotation_width") or 0.0))
        max_y = max(max_y, float(n.get("annotation_y") or 0.0) + float(n.get("annotation_height") or 0.0))
    return round(max_x, 2), round(max_y, 2)


def _extract_ss(steam_common: Path, geom: dict[str, Any]) -> dict[str, list[dict[str, Any]]]:
    UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.61f1"
    ss_aa = (
        steam_common
        / "Hollow Knight Silksong"
        / "Hollow Knight Silksong_Data"
        / "StreamingAssets"
        / "aa"
        / "StandaloneWindows64"
    )
    ms_env = UnityPy.load(str(ss_aa / "94696d22b6ed0a74097d1bd58feb4dce_monoscripts.bundle"))
    target_scripts = {
        "Lever",
        "Lever_tk2d",
        "BridgeLever",
        "PersistentBoolItem",
        "Breakable",
        "GrassCut",
        "Grass",
    }
    target_pids = {
        obj.path_id: obj.read().m_ClassName
        for obj in ms_env.objects
        if obj.type.name == "MonoScript"
    }
    target_pids = {pid: name for pid, name in target_pids.items() if name in target_scripts}

    map_logic = json.loads(SS_MAP_LOGIC.read_text(encoding="utf-8"))
    abstract_reqs = map_logic["logic"]["abstract_requirements"]
    valid_nodes = {
        k
        for k in abstract_reqs
        if k.startswith("Room Node: ")
    }
    act3_forbidden = {
        "Act: 3",
        "Elegy of the Deep",
        "Beastling Call",
        "Pale Nails",
        "Everbloom",
        "Craw Summons",
        "Pollen Heart",
        "Hunter's Heart",
        "Encrusted Heart",
        "Conjoined Heart",
        "Farsight",
        "Pristine Core",
    }
    reachable_act2 = _compute_ss_reachable(abstract_reqs, act3_forbidden)
    reachable_act2_no_ss = _compute_ss_reachable(abstract_reqs, act3_forbidden | {"Silk Soar"})
    reachable_act1 = _compute_ss_reachable(
        abstract_reqs,
        act3_forbidden
        | {
            "Act: 2",
            "Silk Soar",
            "Faydown Cloak",
            "Clawline",
            "White Key",
            "Architect's Key",
            "Apostate Key",
            "Slab Key",
            "Surgeon's Key",
        },
    )
    rooms_by_scene: dict[str, dict[str, Any]] = {}
    for room in map_logic["room_geometry"]["rooms"]:
        ig = room.get("in_game_id")
        if ig and ig.lower() not in rooms_by_scene:
            rooms_by_scene[ig.lower()] = room

    ss_geom_by_id = {r["id"].lower(): r for r in geom["SS"]["rooms"]}

    sc_dir = ss_aa / "scenes_scenes_scenes"
    bundles = sorted(
        b for b in sc_dir.rglob("*.bundle")
        if b.stem.lower() in rooms_by_scene
    )

    raw_levers: list[dict[str, Any]] = []
    raw_walls: list[dict[str, Any]] = []
    raw_grass: list[dict[str, Any]] = []

    def scan_bundle(b: Path):
        room = rooms_by_scene[b.stem.lower()]
        sc = room["in_game_id"]
        room_id = room["id"]
        room_name = " ".join(room["name"].replace('"', "'").split())
        area = ss_geom_by_id.get(sc.lower(), {}).get("area") or room.get("room_group_name", "Pharloom")
        sw, sh = _ss_room_dimensions(room)
        act3_only = sc in SS_ACT3_SCENES or room_id.startswith(SS_ACT3_AREA_PREFIXES)
        act1_area = room_id.split("/", 1)[0] in SS_ACT1_AREAS and not act3_only

        lv = UnityPy.load(str(b))
        go_scripts: dict[int, list[str]] = defaultdict(list)
        go_objs: dict[int, Any] = {}
        tf_objs: dict[int, Any] = {}

        for obj in lv.objects:
            t = obj.type.name
            if t == "MonoBehaviour":
                d = obj.read(check_read=False)
                sname = target_pids.get(d.m_Script.path_id)
                if sname:
                    go_scripts[d.m_GameObject.path_id].append(sname)
            elif t == "GameObject":
                go_objs[obj.path_id] = obj
            elif t == "Transform":
                tf_objs[obj.path_id] = obj

        def get_go_info(gid: int) -> tuple[str, float, float]:
            gobj = go_objs.get(gid)
            if gobj is None:
                return "", sw * 0.5, sh * 0.5
            gd = gobj.read()
            name = gd.m_Name
            for comp in gd.m_Component:
                cid = comp.component.path_id
                if cid in tf_objs:
                    pos = tf_objs[cid].read().m_LocalPosition
                    return name, round(float(pos.x), 2), round(float(pos.y), 2)
            return name, sw * 0.5, sh * 0.5

        sc_levers = []
        sc_walls = []
        grass_nodes: set[str] = set()

        for gid, slist in go_scripts.items():
            is_grass = "GrassCut" in slist or "Grass" in slist
            has_persist = "PersistentBoolItem" in slist
            if not is_grass and not has_persist:
                continue
            gname, x, y = get_go_info(gid)
            if is_grass:
                rn = _find_ss_node_for_point(room, x, y, valid_nodes)
                if rn:
                    grass_nodes.add(rn)
            if not has_persist:
                continue
            gl = gname.lower()
            if any(s in slist for s in ("Lever", "Lever_tk2d", "BridgeLever")):
                rn = _find_ss_node_for_point(room, x, y, valid_nodes)
                if rn:
                    node_act3 = act3_only or (rn not in reachable_act2)
                    node_silk_soar = (not node_act3) and (rn not in reachable_act2_no_ss)
                    node_act1 = act1_area and (not node_act3) and (rn in reachable_act1)
                    sc_levers.append({
                        "scene": sc,
                        "roomId": room_id,
                        "roomName": room_name,
                        "area": area,
                        "objectName": gname,
                        "x": x,
                        "y": y,
                        "sceneWidth": sw,
                        "sceneHeight": sh,
                        "nodes": [rn],
                        "act3Only": node_act3,
                        "requiresSilkSoar": node_silk_soar,
                        "act1Scope": node_act1,
                    })
            elif ("Breakable" in slist or "break" in gl) and any(
                k in gl
                for k in (
                    "wall",
                    "floor",
                    "ceiling",
                    "secret",
                    "barrier",
                    "crumble",
                    "break_wall",
                    "breakable_wall",
                )
            ):
                rn = _find_ss_node_for_point(room, x, y, valid_nodes)
                if rn:
                    node_act3 = act3_only or (rn not in reachable_act2)
                    node_silk_soar = (not node_act3) and (rn not in reachable_act2_no_ss)
                    node_act1 = act1_area and (not node_act3) and (rn in reachable_act1)
                    sc_walls.append({
                        "scene": sc,
                        "roomId": room_id,
                        "roomName": room_name,
                        "area": area,
                        "objectName": gname,
                        "x": x,
                        "y": y,
                        "sceneWidth": sw,
                        "sceneHeight": sh,
                        "nodes": [rn],
                        "act3Only": node_act3,
                        "requiresSilkSoar": node_silk_soar,
                        "act1Scope": node_act1,
                    })

        sc_grass = None
        if grass_nodes:
            sorted_gnodes = sorted(grass_nodes)
            grass_act3 = act3_only or not any(rn in reachable_act2 for rn in sorted_gnodes)
            grass_silk_soar = (not grass_act3) and not any(rn in reachable_act2_no_ss for rn in sorted_gnodes)
            grass_act1 = act1_area and (not grass_act3) and any(rn in reachable_act1 for rn in sorted_gnodes)
            sc_grass = {
                "scene": sc,
                "roomId": room_id,
                "roomName": room_name,
                "area": area,
                "x": round(sw * 0.5, 2),
                "y": round(sh * 0.5, 2),
                "sceneWidth": sw,
                "sceneHeight": sh,
                "nodes": sorted_gnodes,
                "act3Only": grass_act3,
                "requiresSilkSoar": grass_silk_soar,
                "act1Scope": grass_act1,
            }
        return sc_levers, sc_walls, sc_grass

    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as ex:
        for sc_l, sc_w, sc_g in ex.map(scan_bundle, bundles):
            raw_levers.extend(sc_l)
            raw_walls.extend(sc_w)
            if sc_g:
                raw_grass.append(sc_g)

    def assign_ss(entries: list[dict[str, Any]], kind: str, label: str, id_base: int) -> list[dict[str, Any]]:
        entries.sort(key=lambda e: (e["scene"], e.get("x", 0.0), e.get("y", 0.0), e.get("objectName", "")))
        by_name: dict[str, list[dict[str, Any]]] = defaultdict(list)
        for e in entries:
            by_name[e["roomName"]].append(e)
        result: list[dict[str, Any]] = []
        next_id = id_base
        for rname in sorted(by_name):
            group = by_name[rname]
            for i, e in enumerate(group, 1):
                name = f"{label}: {rname}" if len(group) == 1 else f"{label}: {rname} #{i}"
                rec = {"id": next_id, "name": name, "kind": kind, **e}
                result.append(rec)
                next_id += 1
        return result

    return {
        "levers": assign_ss(raw_levers, "lever", "Lever", SS_LEVER_ID_BASE),
        "breakable_walls": assign_ss(raw_walls, "breakable_wall", "Breakable Wall", SS_WALL_ID_BASE),
        "grass": assign_ss(raw_grass, "grass", "Grass", SS_GRASS_ID_BASE),
    }


def _hk_boss_victories() -> list[dict[str, Any]]:
    # Native defeat flags distinguish field fights from their Godhome rematches.
    rows = (
        ("Gruz Mother", "Gruz_Mother", "Crossroads_04", "Forgotten Crossroads", "giantFlyDefeated", False),
        ("False Knight", "False_Knight", "Crossroads_10", "Forgotten Crossroads", "falseKnightDefeated", False),
        ("Brooding Mawlek", "Brooding_Mawlek", "Crossroads_09", "Forgotten Crossroads", "mawlekDefeated", False),
        ("Hornet Protector", "Hornet_1", "Fungus1_04", "Greenpath", "hornet1Defeated", False),
        ("Mantis Lords", "Mantis_Lords", "Fungus2_15", "Fungal Wastes", "defeatedMantisLords", False),
        ("Soul Master", "Soul_Master", "Ruins1_24", "City of Tears", "mageLordDefeated", False),
        ("Flukemarm", "Flukemarm", "Waterways_12", "Royal Waterways", "flukeMotherDefeated", False),
        ("Dung Defender", "Dung_Defender", "Waterways_05", "Royal Waterways", "defeatedDungDefender", False),
        ("Hornet Sentinel", "Hornet_2", "Deepnest_East_Hornet", "Kingdom's Edge", "hornetOutskirtsDefeated", False),
        ("Uumuu", "Uumuu", "Fungus3_archive_02", "Fog Canyon", "defeatedMegaJelly", False),
        ("The Collector", "Collector", "Ruins2_11", "City of Tears", "collectorDefeated", False),
        ("Elder Hu", "Elder_Hu", "Fungus2_32", "Fungal Wastes", "elderHuDefeated", True),
        ("Xero", "Xero", "RestingGrounds_02", "Resting Grounds", "xeroDefeated", True),
        ("Gorb", "Gorb", "Cliffs_02", "Howling Cliffs", "aladarSlugDefeated", True),
        ("Marmu", "Marmu", "Fungus3_40", "Queen's Gardens", "mumCaterpillarDefeated", True),
        ("No Eyes", "No_Eyes", "Fungus1_35", "Greenpath", "noEyesDefeated", True),
        ("Galien", "Galien", "Deepnest_40", "Deepnest", "galienDefeated", True),
        ("Markoth", "Markoth", "Deepnest_East_10", "Kingdom's Edge", "markothDefeated", True),
        ("Failed Champion", "Failed_Champion", "Crossroads_10", "Forgotten Crossroads", "falseKnightDreamDefeated", False),
        ("Soul Tyrant", "Soul_Tyrant", "Ruins1_24", "City of Tears", "mageLordDreamDefeated", False),
        ("Lost Kin", "Lost_Kin", "Abyss_19", "Ancient Basin", "infectedKnightDreamDefeated", False),
        ("White Defender", "White_Defender", "Waterways_15", "Royal Waterways", "whiteDefenderDefeated", False),
        ("Grey Prince Zote", "Grey_Prince_Zote", "Room_Bretta", "Dirtmouth", "greyPrinceDefeated", False),
        ("Crystal Guardian", "Crystal_Guardian", "Mines_18", "Crystal Peak", "defeatedMegaBeamMiner", False),
        ("Enraged Guardian", "Enraged_Guardian", "Mines_32", "Crystal Peak", "defeatedMegaBeamMiner2", False),
        ("Pale Lurker", "Pale_Lurker", "GG_Lurker", "Kingdom's Edge", "killedPaleLurker", False),
        ("Broken Vessel", "Broken_Vessel", "Abyss_19", "Ancient Basin", "killedInfectedKnight", False),
        ("Traitor Lord", "Traitor_Lord", "Fungus3_23", "Queen's Gardens", "killedTraitorLord", False),
        ("Hive Knight", "Hive_Knight", "Hive_05", "The Hive", "killedHiveKnight", False),
    )
    # These arenas are dead ends. Their access gates never replace a through-route.
    soul_arenas = ("Flukemarm", "Uumuu", "Collector", "Elder_Hu", "Galien", "Markoth", "White_Defender", "Grey_Prince_Zote")
    souls = {event: HK_BOSS_SOUL_ID_BASE + index for index, event in enumerate(soul_arenas)}
    souls["Gruz_Mother"] = HK_BOSS_SOUL_ID_BASE + len(souls)
    entries = [
        {
            "id": HK_BOSS_ID_BASE + offset,
            "name": f"Boss: {name}",
            "kind": "boss",
            "scene": scene,
            "area": area,
            "event": f"Defeated_{event}",
            "completionField": field,
            "completionIsCounter": counter,
            **({"objects": ["Giant Fly"]} if event == "Gruz_Mother" else {}),
            **({"soulId": souls[event], "soulItem": f"Soul of {'the Collector' if event == 'Collector' else name}"}
               if event in souls else {}),
        }
        for offset, (name, event, scene, area, field, counter) in enumerate(rows)
    ]
    # These fights set an arena-specific persistent switch at the end of the battle.
    persistent_victories = (
        ("Watcher Knights", "Watcher_Knights", "Ruins2_03", "City of Tears", "Ruins2_03", "Battle Control"),
        ("Nosk", "Nosk", "Deepnest_32", "Deepnest", "Deepnest_32", "Battle Scene"),
        ("Soul Warrior (Sanctum)", "Sanctum_Warrior", "Ruins1_23", "City of Tears", "Ruins1_23", "Battle Scene v2"),
        ("Soul Warrior (Elegant Key)", "Elegant_Warrior", "Ruins1_31b", "City of Tears", "Ruins1_31", "Battle Scene v2"),
    )
    for name, event, scene, area, saved_scene, object_name in persistent_victories:
        entries.append({"id": HK_BOSS_ID_BASE + len(entries), "name": f"Boss: {name}", "kind": "boss", "scene": scene,
                        "area": area, "event": f"Defeated_{event}",
                        "completionScene": saved_scene, "completionObject": object_name})
    for number, name, field in ((1, "Warrior", "Bronze"), (2, "Conqueror", "Silver"), (3, "Fool", "Gold")):
        entries.append({"id": HK_BOSS_ID_BASE + len(entries), "name": f"Boss: Trial of the {name}", "kind": "boss",
                        "scene": "Room_Colosseum_01", "area": "Kingdom's Edge", "event": f"Defeated_Colosseum_{number}",
                        "completionField": f"colosseum{field}Completed"})
    entries.append({"id": HK_BOSS_ID_BASE + len(entries), "name": "Boss: Troupe Master Grimm", "kind": "boss",
                    "scene": "Grimm_Main_Tent", "area": "Dirtmouth", "event": "Defeated_Grimm",
                    "completionField": "killedGrimm"})
    entries.append({"id": HK_BOSS_ID_BASE + len(entries), "name": "Boss: Nightmare King Grimm", "kind": "boss",
                    "scene": "Grimm_Main_Tent", "area": "Dirtmouth", "event": "Defeated_Grimm",
                    "requiredCounts": {"FLAMES": 9, "DREAMNAIL": 1}, "completionField": "defeatedNightmareGrimm"})
    return entries


def _bench_checks() -> tuple[list[dict[str, Any]], list[dict[str, Any]]]:
    hk_rooms = (
        ("Town", "Dirtmouth", "Dirtmouth"),
        ("Crossroads_30", "Crossroads Hot Spring", "Forgotten Crossroads"),
        ("Crossroads_47", "Crossroads Stag", "Forgotten Crossroads"),
        ("Fungus2_02", "Queen's Station", "Fungal Wastes"),
        ("Ruins2_08", "King's Station", "City of Tears"),
        ("Deepnest_30", "Deepnest Hot Spring", "Deepnest"),
        ("RestingGrounds_09", "Resting Grounds Stag", "Resting Grounds"),
        ("Abyss_22", "Hidden Station", "Ancient Basin"),
        ("Room_nailmaster", "Mato", "Howling Cliffs"),
        ("Crossroads_04", "Salubra", "Forgotten Crossroads"),
        ("Crossroads_ShamanTemple", "Ancestral Mound", "Forgotten Crossroads"),
        ("Fungus1_37", "Stone Sanctuary", "Greenpath"),
        ("Room_Slug_Shrine", "Lake of Unn", "Greenpath"),
        ("Fungus2_26", "Leg Eater", "Fungal Wastes"),
        ("Ruins1_02", "City Entrance", "City of Tears"),
        ("Ruins1_29", "City Storerooms", "City of Tears"),
        ("Waterways_02", "Royal Waterways", "Royal Waterways"),
        ("Deepnest_14", "Failed Tramway", "Deepnest"),
        ("Deepnest_East_13", "Kingdom's Edge Camp", "Kingdom's Edge"),
        ("RestingGrounds_12", "Grey Mourner", "Resting Grounds"),
        ("Room_Final_Boss_Atrium", "Black Egg Temple", "Forgotten Crossroads"),
        ("Fungus1_01b", "Waterfall", "Greenpath"),
        ("Fungus1_16_alt", "Greenpath Stag", "Greenpath"),
        ("Fungus1_31", "Greenpath Toll", "Greenpath"),
        ("Fungus1_15", "Sheo", "Greenpath"),
        ("Fungus3_archive", "Teacher's Archives", "Fog Canyon"),
        ("Fungus2_13", "Bretta", "Fungal Wastes"),
        ("Fungus2_31", "Mantis Village", "Fungal Wastes"),
        ("Ruins1_31", "Soul Sanctum Toll", "City of Tears"),
        ("Ruins1_18", "Watcher's Spire", "City of Tears"),
        ("Ruins_Bathhouse", "Pleasure House", "City of Tears"),
        ("Mines_18", "Crystal Guardian", "Crystal Peak"),
        ("Mines_29", "Dark Room", "Crystal Peak"),
        ("Deepnest_Spider_Town", "Beast's Den", "Deepnest"),
        ("Abyss_18", "Basin Toll", "Ancient Basin"),
        ("Deepnest_East_06", "Oro", "Kingdom's Edge"),
        ("Room_Colosseum_02", "Colosseum", "Kingdom's Edge"),
        ("Hive_01", "Hive", "The Hive"),
        ("Fungus1_24", "Gardens Cornifer", "Queen's Gardens"),
        ("Fungus3_50", "Gardens Toll", "Queen's Gardens"),
        ("Fungus3_40", "Gardens Stag", "Queen's Gardens"),
        ("White_Palace_01", "Palace Entrance", "White Palace"),
        ("White_Palace_03_hub", "Palace Atrium", "White Palace"),
        ("White_Palace_06", "Palace Balcony", "White Palace"),
        ("Room_Tram", "Lower Tram", "Tram"),
        ("Room_Tram_RG", "Upper Tram", "Tram"),
        ("GG_Atrium", "Godhome Atrium", "Godhome"),
        ("GG_Atrium_Roof", "Godhome Roof", "Godhome"),
        ("GG_Workshop", "Hall of Gods", "Godhome"),
    )
    ss_rooms = (
        ("Bonetown", "Bone Bottom", "Bone Bottom", "bone-bottom/bone-bottom-town#ground-level", True),
        ("Belltown", "Bellhart", "Bellhart", "bellhart/belltown#lower-area", True),
        ("Song_Enclave", "Songclave", "Choral Chambers", "choral-chambers/songclave#base", False),
        ("Slab_06", "The Slab", "The Slab", "the-slab/slab-bellway#bench", False),
        ("Wisp_04", "Wisp Thicket", "Greymoor", "wisp-thicket/wisp-thicket-bench#bench", False),
        ("Dust_10", "Sinner's Road", "Sinner's Road", "sinner-s-road/sinner-s-road-bench#bench", True),
        ("Cog_Bench", "Cogwork Core", "Cogwork Core", "cogwork-core/cogwork-core-bench-map#bench", False),
        ("Library_08", "Whispering Vaults", "Whispering Vaults", "whispering-vaults/whispering-vaults-bench#bench-room", False),
        ("Shadow_08", "Bilewater East", "Bilewater", "bilewater/bilewater-east-bench#bench-room", False),
        ("Organ_01", "Exhaust Organ", "Bilewater", "bilewater/exhaust-organ-interior#bench-room", False),
        ("Slab_16", "Slab Arena", "The Slab", "the-slab/slab-arena#bench", False),
        ("Tut_03", "Ruined Chapel", "Moss Grotto", "moss-grotto/ruined-chapel#bench-spot", True),
        ("Tut_04", "Ruined Chapel Interior", "Moss Grotto", "moss-grotto/ruined-chapel-interior#ritual-chamber", True),
        ("Mosstown_02c", "Mosshome Druid", "Bone Bottom", "bone-bottom/mosshome-druid#room", True),
        ("Bone_01c", "The Marrow Bell Bench", "The Marrow", "the-marrow/the-marrow-bell-bench#bell-bench", True),
        ("Bone_04", "The Marrow Map Shop", "The Marrow", "the-marrow/the-marrow-map-shop#bench-spot", True),
        ("Bellshrine", "The Marrow Bellshrine", "The Marrow", "the-marrow/the-marrow-bellshrine#room", True),
        ("Bone_12", "The Marrow Jail", "The Marrow", "the-marrow/the-marrow-jail#ground-floor", True),
        ("Weave_07", "Weavenest Atla Bench", "Weavenest Atla", "weavenest-atla/weavenest-atla-bench#bench-area", True),
        ("Crawl_08", "Wormways Laboratory", "Wormways", "wormways/wormways-laboratory#zyolotl-lab", True),
        ("Dock_01", "Deep Docks Bench Shaft", "Deep Docks", "deep-docks/deep-docks-bench-shaft#room", True),
        ("Bellshrine_05", "Deep Docks Bellshrine", "Deep Docks", "deep-docks/deep-docks-bellshrine#room", True),
        ("Room_Forge", "Deep Docks Forge", "Deep Docks", "deep-docks/deep-docks-forge#forge-daughter", True),
        ("Dock_06_Church", "Deep Docks Church", "Deep Docks", "deep-docks/deep-docks-church#bottom", True),
        ("Dock_10", "Deep Docks Sauna", "Deep Docks", "deep-docks/deep-docks-sauna#room", True),
        ("Room_Diving_Bell", "Deep Docks Diving Bell Interior", "Deep Docks", "deep-docks/deep-docks-diving-bell-interior#room", True),
        ("Bone_East_10_Room", "Pilgrim's Rest", "Far Fields", "far-fields/far-fields-pilgrims-rest-shop#mort-is-in-the-shop", True),
        ("Bone_East_Umbrella", "Far Fields Pinstress Hut Interior", "Far Fields", "far-fields/far-fields-pinstress-hut-interior#room", True),
        ("Bellway_03", "Far Fields Bellway", "Far Fields", "far-fields/far-fields-bellway#bellway", True),
        ("Bone_East_15", "Far Fields Deep Docks Loopback", "Far Fields", "far-fields/far-fields-dock-loopback#dock-fields-bell-crossing-shrine", True),
        ("Bone_East_Weavehome", "Weavenest Cindril", "Far Fields", "far-fields/weavenest-cindril#entrance", True),
        ("Bone_East_27", "Far Fields Deep Fort", "Far Fields", "far-fields/far-fields-deep-bench#bench-area", True),
        ("Bellshrine_03", "Shellwood Bellshrine", "Shellwood", "shellwood/shellwood-bellshrine#room", True),
        ("Mosstown_03", "Greyroot Basement", "Shellwood", "shellwood/shellwood-diddy-basement-tall-room#bottom", True),
        ("Shellwood_08c", "Shellwood Lower Toll", "Shellwood", "shellwood/shellwood-lower-toll-bench#room", True),
        ("Shellwood_01b", "Sister Splinter Approach", "Shellwood", "shellwood/shellwood-sister-splinter-bench#above-arena", True),
        ("Bellshrine_02", "Greymoor Bellshrine", "Greymoor", "greymoor/greymoor-bellshrine#room", True),
        ("Greymoor_02", "Greymoor East Bellshrine Room", "Greymoor", "greymoor/greymoor-east-bellshrine-room#lower-section-right", True),
        ("Halfway_01", "Halfway Home", "Greymoor", "greymoor/greymoor-halfway-home#room", True),
        ("Clover_20", "Dead Verdania", "Verdania", "verdania/dead-verdania-bench#bench", False),
        ("Bellway_08", "Blasted Steps Bellway", "Blasted Steps", "blasted-steps/blasted-steps-bellway#room", True),
        ("Coral_02", "Blasted Steps Toll Bench Bottom", "Blasted Steps", "blasted-steps/blasted-steps-toll-bench-bottom#bottom-right", True),
        ("Room_Pinstress", "Windy Pinstress Room", "Blasted Steps", "blasted-steps/windy-pinstress-room#room", True),
        ("Dust_11", "Sinner's Road Styx Room", "Sinner's Road", "sinner-s-road/sinner-s-road-styx-room#right", True),
        ("Dust_Maze_09_entrance", "Mist Entrance", "The Mist", "the-mist/mist-entrance#room", False),
        ("Under_17", "Underworks Twelfth Architect", "Underworks", "underworks/underworks-twelfth-architect#ground-floor-west", False),
        ("Under_01b", "Broken Elevator", "Underworks", "underworks/broken-elevator#room", False),
        ("Under_08", "Confession Toll", "Underworks", "underworks/confession-toll#base", False),
        ("Hang_01", "High Halls Entrance", "Choral Chambers", "choral-chambers/high-halls-entrance#room", False),
        ("Bellshrine_Enclave", "Songclave Bellshrine", "Choral Chambers", "choral-chambers/bellshrine-enclave#room", False),
        ("Song_10", "Choral Chambers Spa", "Choral Chambers", "choral-chambers/choral-chambers-spa#high-showers", False),
        ("Song_18", "Choral Chambers Below Dining", "Choral Chambers", "choral-chambers/choral-chambers-below-dining#top", False),
        ("Song_01b", "Choral Chambers Ventrica Room", "Choral Chambers", "choral-chambers/choral-chambers-ventrica-room#ventrica", False),
        ("Under_07b", "Choral Chambers Underworks Entrance", "Choral Chambers", "choral-chambers/choral-chambers-outside-underworks#room", False),
        ("Bellway_City", "Grand Bellway", "Choral Chambers", "choral-chambers/grand-bellway#base", False),
        ("Library_10", "Vaultkeeper Cauldron Entrance", "Whispering Vaults", "whispering-vaults/vaultkeeper-cauldron-entrance#right-side", False),
        ("Ward_01", "Whiteward Entrance", "Whiteward", "whiteward/whiteward-entrance#top-third", False),
        ("Hang_06b", "High Halls Ventrica", "High Halls", "high-halls/high-halls-ventrica#room", False),
        ("Bellway_Shadow", "Bilewater Bellway", "Bilewater", "bilewater/bilewater-bellway#room", False),
        ("Arborium_04", "Memorium Bench", "Memorium", "memorium/memorium-bench#post-wall", False),
        ("Slab_20", "Slab Grindle", "The Slab", "the-slab/slab-grindle#room", False),
        ("Bellway_Peak", "Mount Fay Bench Toll", "Mount Fay", "mount-fay/mount-fay-bench-toll#lower-area", False),
        ("Peak_12", "Mount Fay Peak Bench", "Mount Fay", "mount-fay/mount-fay-peak-bench#room", False),
        ("Peak_07", "Mount Fay Right Side Middle Room", "Mount Fay", "mount-fay/mount-fay-right-side-middle-room#bottom", False),
        ("Peak_02", "Mount Fay Shakra", "Mount Fay", "mount-fay/mount-fay-shakra#shakra", False),
        ("Coral_Tower_01", "Coral Tower", "Sands of Karak", "sands-of-karak/coral-tower#bench", False),
        ("Bellshrine_Coral", "Sands of Karak Bellshrine", "Sands of Karak", "sands-of-karak/sands-of-karak-bellshrine#room", False),
        ("Room_Huntress", "Huntress", "Putrified Ducts", "putrified-ducts/huntress#room", False),
        ("Bellway_Aqueduct", "Putrified Ducts Bellway", "Putrified Ducts", "putrified-ducts/putrified-ducts-bellway#bellway", False),
        ("Tube_Hub", "Terminus", "The Cradle", "the-cradle/terminus-ventrica#ventricas", False),
        ("Cradle_Destroyed_Challenge_Bench", "Cradle Path of Pain", "The Cradle", "the-cradle/path-of-pain-bench#bench", False),
        ("Abyss_12", "Abyss Final Bench", "The Abyss", "the-abyss/abyss-final-bench#room", False),
    )
    hk_ed = _load_hk_logic_data()
    # These rooms have arrivals on both sides of obstacles before the bench.
    hk_bench_access = {
        "Crossroads_04": [["Crossroads_04[door_charmshop]"]],
        "Ruins1_02": [["Ruins1_02[top1]"], ["Ruins1_02[bot1]", "LEFTCLAW"],
                      ["Ruins1_02[bot1]", "RIGHTCLAW"], ["Ruins1_02[bot1]", "WINGS"]],
        "Waterways_02": [["Waterways_02[top3]", "QUAKE"], ["Waterways_02", "LEFTCLAW"],
                         ["Waterways_02", "WINGS", "RIGHTCLAW"]],
        "RestingGrounds_12": [["RestingGrounds_12[door_Mansion]"]],
        "Room_Final_Boss_Atrium": [["Opened_Black_Egg_Temple"]],
        "Fungus1_01b": [["Fungus1_01b[left1]"]],
        "Fungus1_31": [["Fungus1_31[bot1]", "Can_Replenish_Geo"]],
        "Fungus1_15": [["Fungus1_15[door1]"]],
        "Fungus3_archive": [["Fungus3_archive[bot1]", movement] for movement in ("LEFTCLAW", "RIGHTCLAW", "WINGS")],
        "Fungus2_13": [["Fungus2_13"]],
        "Fungus2_31": [["Fungus2_31[left1]", "Defeated_Mantis_Lords"]],
        "Ruins1_31": [["Ruins1_31[left1]", "Can_Replenish_Geo"]],
        "Ruins1_18": [["Ruins1_18[right2]"]],
        "Ruins_Bathhouse": [["Ruins_Bathhouse[door1]"], ["Ruins_Bathhouse[right1]"]],
        "Mines_18": [["Mines_18[left1]", "Defeated_Crystal_Guardian"]],
        "Mines_29": [["Mines_29[left1]"]],
        "Deepnest_Spider_Town": [["Deepnest_Spider_Town[left1]", "LEFTCLAW", "RIGHTCLAW"],
                                  ["Deepnest_Spider_Town[left1]", "WINGS", "LEFTCLAW"],
                                  ["Deepnest_Spider_Town[left1]", "WINGS", "RIGHTCLAW"]],
        "Abyss_18": [["Abyss_18[right1]", "Can_Replenish_Geo"]],
        "Deepnest_East_06": [["Deepnest_East_06[door1]"], ["Deepnest_East_06[right1]"]],
        "Hive_01": [["Hive_01[right2]"]],
        "Fungus1_24": [["Fungus1_24[left1]", movement] for movement in ("LEFTCLAW", "RIGHTCLAW", "WINGS")],
        "Fungus3_50": [["Fungus3_50[right1]", "Can_Replenish_Geo"]],
        "Fungus3_40": [["Fungus3_40[right1]"]],
        "White_Palace_01": [["White_Palace_01"]],
        "White_Palace_03_hub": [["White_Palace_03_hub"]],
        "White_Palace_06": [["White_Palace_06[top1]"]],
        "Room_Tram": [["Lower_Tram"]],
        "Room_Tram_RG": [["Upper_Tram"]],
        "GG_Atrium": [["Bench-Godhome_Atrium"]],
        "GG_Atrium_Roof": [["GG_Atrium_Roof"]],
        "GG_Workshop": [["Bench-Hall_of_Gods"]],
    }
    hk_bench_map_rooms = {"Room_Tram": "Abyss_03", "Room_Tram_RG": "Crossroads_46b",
                          "GG_Atrium": "Waterways_09", "GG_Atrium_Roof": "Waterways_09", "GG_Workshop": "Waterways_09"}
    hk = [
        {
            "id": HK_BENCH_ID_BASE + offset,
            "passId": HK_BENCH_PASS_ID_BASE + offset,
            "name": f"Bench: {name}",
            "item": f"Bench Warp Pass: {name}",
            "kind": "bench",
            "scene": scene,
            "area": area,
            "transitions": _hk_scene_transitions(scene, hk_ed),
            **({"alternatives": hk_bench_access[scene]} if scene in hk_bench_access else {}),
            **({"mapRoom": hk_bench_map_rooms[scene]} if scene in hk_bench_map_rooms else {}),
            **({"whitePalace": "palace"} if scene.startswith("White_Palace_") else {}),
            **({"objects": ["RestBench Return"]} if scene == "Deepnest_Spider_Town" else {}),
        }
        for offset, (scene, name, area) in enumerate(hk_rooms)
    ]
    ss = [
        {
            "id": SS_BENCH_ID_BASE + offset,
            "passId": SS_BENCH_PASS_ID_BASE + offset,
            "name": f"Bench: {name}",
            "item": f"Bench Warp Pass: {name}",
            "kind": "bench",
            "scene": scene,
            "area": area,
            "nodes": [f"Room Node: {node}"],
            "act1Scope": act1,
            **({"act3Only": True} if node.startswith(SS_ACT3_AREA_PREFIXES)
               or scene == "Cradle_Destroyed_Challenge_Bench" else {}),
        }
        for offset, (scene, name, area, node, act1) in enumerate(ss_rooms)
    ]
    if any(not entry["transitions"] and not entry.get("alternatives") for entry in hk):
        raise ValueError("A Hollow Knight bench has no room transitions")
    return hk, ss


def _hk_godhome_statues() -> list[dict[str, Any]]:
    # Attuned completion is a separate native flag for each Hall of Gods statue.
    rows = (
        ("Gruz Mother", "GruzMother", "Defeated_Gruz_Mother"),
        ("Brooding Mawlek", "BroodingMawlek", "Defeated_Brooding_Mawlek"),
        ("False Knight", "FalseKnight", "Defeated_False_Knight"),
        ("Failed Champion", "FailedChampion", "Defeated_Failed_Champion"),
        ("Hornet Protector", "Hornet1", "Defeated_Hornet_1"),
        ("Hornet Sentinel", "Hornet2", "Defeated_Hornet_2"),
        ("Mantis Lords", "MantisLords", "Defeated_Mantis_Lords"),
        ("Oblobbles", "Oblobbles", "Defeated_Colosseum_2"),
        ("Grey Prince Zote", "GreyPrince", "Defeated_Grey_Prince_Zote"),
        ("Broken Vessel", "BrokenVessel", "Defeated_Broken_Vessel"),
        ("Lost Kin", "LostKin", "Defeated_Lost_Kin"),
        ("Nosk", "Nosk", "Defeated_Nosk"),
        ("Flukemarm", "Flukemarm", "Defeated_Flukemarm"),
        ("The Collector", "Collector", "Defeated_Collector"),
        ("Watcher Knights", "WatcherKnights", "Defeated_Watcher_Knights"),
        ("Soul Master", "SoulMaster", "Defeated_Soul_Master"),
        ("Soul Tyrant", "SoulTyrant", "Defeated_Soul_Tyrant"),
        ("God Tamer", "GodTamer", "Defeated_Colosseum_3"),
        ("Crystal Guardian", "CrystalGuardian1", "Defeated_Crystal_Guardian"),
        ("Enraged Guardian", "CrystalGuardian2", "Defeated_Enraged_Guardian"),
        ("Uumuu", "Uumuu", "Defeated_Uumuu"),
        ("Dung Defender", "DungDefender", "Defeated_Dung_Defender"),
        ("White Defender", "WhiteDefender", "Defeated_White_Defender"),
        ("Hive Knight", "HiveKnight", "Defeated_Hive_Knight"),
        ("Traitor Lord", "TraitorLord", "Defeated_Traitor_Lord"),
        ("Troupe Master Grimm", "Grimm", "Defeated_Grimm"),
        ("Pure Vessel", "HollowKnight", "Defeated_Pantheon_4"),
        ("Elder Hu", "ElderHu", "Defeated_Elder_Hu"),
        ("Galien", "Galien", "Defeated_Galien"),
        ("Markoth", "Markoth", "Defeated_Markoth"),
        ("Marmu", "Marmu", "Defeated_Marmu"),
        ("No Eyes", "NoEyes", "Defeated_No_Eyes"),
        ("Xero", "Xero", "Defeated_Xero"),
        ("Gorb", "Gorb", "Defeated_Gorb"),
        ("Absolute Radiance", "Radiance", "Defeated_Pantheon_5"),
        ("Great Nailsage Sly", "Sly", "Defeated_Pantheon_3"),
        ("Brothers Oro and Mato", "Nailmasters", "Defeated_Pantheon_1"),
        ("Soul Warrior", "MageKnight", "Defeated_Any_Soul_Warrior"),
        ("Paintmaster Sheo", "Paintmaster", "Defeated_Pantheon_2"),
        ("Winged Nosk", "NoskHornet", "Defeated_Pantheon_5"),
        ("Sisters of Battle", "MantisLordsExtra", "Defeated_Pantheon_5"),
        ("Vengefly King", "Vengefly", "Defeated_Pantheon_1"),
        ("Massive Moss Charger", "MegaMossCharger", "Defeated_Pantheon_1"),
        ("Nightmare King Grimm", "NightmareGrimm", "Defeated_Pantheon_5"),
    )
    return [
        {
            "id": HK_STATUE_ID_BASE + offset,
            "name": f"Hall of Gods: {name}",
            "kind": "statue",
            "scene": "GG_Workshop",
            "mapRoom": "GG_Waterways",
            "area": "Godhome",
            "event": event,
            "completionField": f"statueState{field}",
        }
        for offset, (name, field, event) in enumerate(rows)
    ] + [{
        "id": HK_STATUE_ID_BASE + len(rows),
        "name": "Hall of Gods: Eternal Ordeal",
        "kind": "statue",
        "scene": "GG_Workshop",
        "mapRoom": "GG_Waterways",
        "area": "Godhome",
        "completionField": "ordealAchieved",
        "completionIsBool": True,
        "alternatives": [["GG_Workshop", "WINGS", "LEFTCLAW", "RIGHTCLAW", "DOWNSLASH", "FIREBALL", "QUAKE"]],
    }]


def _hk_pantheons() -> list[dict[str, Any]]:
    names = ("Master", "Artist", "Sage", "Knight", "Hallownest")
    return [
        {
            "id": HK_PANTHEON_ID_BASE + tier - 1,
            "name": f"Pantheon: {name}",
            "kind": "pantheon",
            "scene": "GG_Atrium_Roof" if tier == 5 else "GG_Atrium",
            "mapRoom": "GG_Waterways",
            "area": "Godhome",
            "event": f"Defeated_Pantheon_{tier}",
            "tier": tier,
        }
        for tier, name in enumerate(names, 1)
    ]


def _hk_rope_checks() -> list[dict[str, Any]]:
    entries = [{
        "id": HK_ROPE_ID_BASE,
        "name": "Rope: Watcher Knights Chandelier",
        "kind": "rope",
        "scene": "Ruins2_03",
        "area": "City of Tears",
        "alternatives": [[gate, "WINGS", claw, "UPSLASH", "LEFTSLASH"]
                         for gate in ("Ruins2_03[bot1]", "Ruins2_03[top1]")
                         for claw in ("LEFTCLAW", "RIGHTCLAW")],
        "completionField": "watcherChandelier",
    }]
    # VinePlatformCut activates the parent VinePlatform's saved bool. These are
    # the native platforms, ordered left to right or bottom to top in each room.
    vines = (
        ("Fungus1_06", "Cornifer Cavern", ("left1", "bot1"), (
            (0, 22.233, 7.694), (1, 34.19, 13.01), (5, 61.106, 9.016), (2, 88.579, 9.188),
            (3, 100.79, 21.22), (4, 116.59, 21.71), (6, 141.14, 20.26))),
        ("Fungus1_07", "Hunter's Journal Cavern", ("top1", "right1", "left1"), (
            (3, 43.07, 17.161), (2, 33.883, 28.698), (1, 43.125, 46.37), (0, 7.2, 47.05))),
        ("Fungus1_09", "Stone Sanctuary Approach", ("right1",), ((0, 243.128, 22.13),)),
        ("Fungus1_13", "Moss Charger Cavern", ("left1", "right1"), (
            (2, 47.63, 17.13), (1, 61.63, 18.78), (0, 130.495, 33.66))),
        ("Fungus1_14", "Lake of Unn", ("left1",), ((0, 73.52, 7.6),)),
        ("Fungus1_21", "Stag Station Cavern", ("left1", "right1", "top1"), (
            (0, 6.52, 14.53), (2, 72.53, 13.96))),
        ("Fungus1_22", "Lower Greenpath Shaft", ("top1", "left1"), (
            (0, 5.52, 48.84), (1, 31.09, 107.64))),
    )
    for scene, label, gates, platforms in vines:
        for number, (native_number, x, y) in enumerate(platforms, 1):
            obj = "Vine Platform" + (f" ({native_number})" if native_number else "")
            suffix = f" #{number}" if len(platforms) > 1 else ""
            movement = ("WINGS", "LEFTCLAW", "RIGHTCLAW") if scene in {"Fungus1_13", "Fungus1_22"} else ("WINGS",)
            branches = [[f"{scene}[{gate}]", *movement, slash]
                        for gate in gates for slash in ("LEFTSLASH", "RIGHTSLASH")]
            if (scene, native_number) in {("Fungus1_06", 0), ("Fungus1_21", 0), ("Fungus1_21", 2)}:
                gate = "right1" if native_number == 2 else "left1"
                slash = "LEFTSLASH" if native_number == 2 else "RIGHTSLASH"
                branches.append([f"{scene}[{gate}]", slash])
            entries.append({"id": HK_VINE_ID_BASE + len(entries) - 1, "name": f"Rope: {label}{suffix}",
                            "kind": "rope", "scene": scene, "area": "Greenpath", "x": x, "y": y,
                            "alternatives": branches, "completionScene": scene, "completionObject": obj})
    return entries


def _hk_key_door_checks() -> list[dict[str, Any]]:
    # Include arrival from the unlocked side, which sets the same native flag in entrance seeds.
    rows = (
        ("Tower of Love", "Ruins2_11_b", "City of Tears", "openedLoveDoor", [["Ruins2_11_b[left1]"], ["Ruins2_11_b[right1]", "LOVE"]]),
        ("Soul Sanctum", "Ruins1_31", "City of Tears", "openedMageDoor_v2", [["Ruins1_31[left3]"], ["Ruins1_31", "ELEGANT"]]),
        ("Waterways Manhole", "Ruins1_05b", "City of Tears", "openedWaterwaysManhole", [["Opened_Waterways_Manhole"], ["Waterways_01[top1]"]]),
        ("Dirtmouth Confessor", "Town", "Dirtmouth", "jijiDoorUnlocked", [["Town[door_jiji]"]]),
        ("Junk Pit Coffin", "GG_Waterways", "Royal Waterways", "godseekerUnlocked", [["GG_Waterways", "GODTUNERUNLOCK"]]),
        ("City Gate", "Fungus2_21", "Fungal Wastes", "openedCityGate", [["Fungus2_21[left1]", "CREST"]]),
        ("Black Egg Temple", "Room_temple", "Forgotten Crossroads", "openedBlackEggDoor", [["Opened_Black_Egg_Temple"]]),
        ("Abyss Gate", "Abyss_06_Core", "Ancient Basin", "abyssGateOpened", [["Abyss_06_Core[top1]", "BRAND"]]),
        ("Lower Tram", "Abyss_03", "Ancient Basin", "openedTramLower", [["Lower_Tram"]]),
        ("Upper Tram", "Crossroads_46", "Forgotten Crossroads", "openedTramRestingGrounds", [["Upper_Tram"]]),
        ("Spirits' Glade", "RestingGrounds_05", "Resting Grounds", "gladeDoorOpened", [["Opened_Glade_Door"]]),
    )
    return [
        {
            "id": HK_DOOR_ID_BASE + index,
            "name": f"Key Door: {name}",
            "kind": "door",
            "scene": scene,
            "area": area,
            "completionField": flag,
            "alternatives": alternatives,
        }
        for index, (name, scene, area, flag, alternatives) in enumerate(rows)
    ]


def _hk_npc_checks() -> list[dict[str, Any]]:
    # Each NPC is in a separate interior with one entrance and a persistent meeting flag.
    rows = (
        ("Mato", "Room_nailmaster", "Cliffs_02", "Howling Cliffs", "metNailmasterMato"),
        ("Sheo", "Room_nailmaster_02", "Fungus1_15", "Greenpath", "metNailmasterSheo"),
        ("Oro", "Room_nailmaster_03", "Deepnest_East_06", "Kingdom's Edge", "metNailmasterOro"),
        ("Iselda", "Room_mapper", "Town", "Dirtmouth", "metIselda"),
        ("Sly", "Room_shop", "Town", "Dirtmouth", "metSlyShop"),
        ("Elderbug", "Town", "Town", "Dirtmouth", "metElderbug"),
    )
    hk_ed = _load_hk_logic_data()
    return [
        {
            "id": HK_NPC_ID_BASE + index,
            "name": f"Meet: {name}",
            "kind": "npc",
            "scene": scene,
            "mapRoom": map_room,
            "area": area,
            "transitions": _hk_scene_transitions(scene, hk_ed),
            "completionField": flag,
            **({"objects": ["Elderbug", "Elderbug Grimm"]} if name == "Elderbug" else {}),
            "soulId": HK_NPC_SOUL_ID_BASE + index,
            "soulItem": f"Soul of {name}",
        }
        for index, (name, scene, map_room, area, flag) in enumerate(rows)
    ]


def _hk_enemy_checks() -> list[dict[str, Any]]:
    # These are roaming enemies. Their defeat does not open a native arena or advance a quest.
    rows = (
        ("Crawlid", "Tutorial_01", "Town", "King's Pass", ["Tutorial_01", "Tutorial_01[right1]"],
         ["Crawler 1", "Crawler 2", "Crawler 3", "Crawler Fixed"]),
        ("Vengefly", "Tutorial_01", "Town", "King's Pass", ["Tutorial_01", "Tutorial_01[right1]"],
         ["Buzzer", "Buzzer 1", "Buzzer 2"]),
        ("Moss Walker", "Fungus1_01", "Fungus1_01", "Greenpath", ["Fungus1_01[left1]", "Fungus1_01[right1]"],
         ["Moss Walker", "Moss Walker (1)", "Moss Walker (2)", "Moss Walker (3)"]),
        ("Squit", "Fungus1_06", "Fungus1_06", "Greenpath", ["Fungus1_06[left1]", "Fungus1_06[bot1]"],
         ["Mosquito", "Mosquito (1)", "Mosquito (2)", "Mosquito (3)"]),
        ("Sporg", "Fungus2_08", "Fungus2_08", "Fungal Wastes", ["Fungus2_08[left2]", "Fungus2_08[right1]"],
         ["Mushroom Turret (1)", "Mushroom Turret (2)"]),
        ("Mossfly", "Fungus3_11", "Fungus3_11", "Queen's Gardens", ["Fungus3_11[left2]", "Fungus3_11[right1]"],
         ["Moss Flyer (3)", "Moss Flyer (5)"]),
        ("Hwurmp", "Waterways_01", "Waterways_01", "Royal Waterways", ["Waterways_01[right1]"],
         ["Inflater", "Inflater (1)", "Inflater (2)", "Inflater (3)", "Inflater (4)"]),
    )
    return [
        {
            "id": HK_ENEMY_ID_BASE + index,
            "name": f"Enemy: {name}",
            "kind": "enemy",
            "scene": scene,
            "mapRoom": map_room,
            "area": area,
            "transitions": transitions,
            "objects": objects,
            "soulId": HK_ENEMY_SOUL_ID_BASE + index,
            "soulItem": f"Soul of {name}",
        }
        for index, (name, scene, map_room, area, transitions, objects) in enumerate(rows)
    ]


def _ss_key_door_checks() -> list[dict[str, Any]]:
    doors = [
        ("Wormways", "Crawl_02", "Wormways", "wormways/wormways-shaft#entrance-tunnel", True),
        ("Deep Docks", "Room_Forge", "Deep Docks", "deep-docks/deep-docks-forge#forge-daughter", True),
        ("Green Prince", "Dust_02", "Sinner's Road", "sinner-s-road/sinner-s-road-vertical-hall-west#green-cell", True),
        ("Rosary Bank", "Hang_06", "High Halls", "high-halls/high-halls-vault#bank", False),
    ]
    entries = [
        {
            "id": SS_DOOR_ID_BASE + index,
            "name": f"Key Door: {name}",
            "kind": "door",
            "scene": scene,
            "area": area,
            "nodes": [f"Room Node: {node}"],
            "key": f"Simple Key ({name})",
            "act1Scope": act1,
        }
        for index, (name, scene, area, node, act1) in enumerate(doors)
    ]
    locks = (
        ("Bellhome", "Belltown", "Bellhart", "belltown#upper-area", "bellhart", "Door Lock", 60.78, 40.14, None, None, True),
        ("Diving Bell", "Dock_12", "Deep Docks", "deep-docks-diving-bell-room#diving-bell-platform", "deep-docks",
         "lock", 30.35, 29.38, "Diving Bell Key", "diving_bell_key_randomization", False),
        ("Architect Shrine", "Under_17", "Underworks", "underworks-twelfth-architect#second-floor", "underworks",
         "Architect Shrine Door", 26.29, 36.08, "Architect's Key", None, False),
        ("Whiteward Elevator", "Ward_01", "Whiteward", "whiteward-entrance#top-third", "whiteward",
         "key_machine", 29.25, 97.939, "White Key", None, False),
        ("Whiteward Surgery Hatch", "Ward_02", "Whiteward", "whiteward-unravelled-arena-room#surgery-tables-left", "whiteward",
         "lock_machine", 41.52, 60.594, "Surgeon's Key", None, False),
    )
    for name, scene, area, node, zone, obj, x, y, key, key_option, act1 in locks:
        requirements = {}
        if name == "Bellhome":
            requirements["roomEvent"] = "Room Event: event:mapper/934e6a4c-212a-4a42-9c9e-98a71e9b60e5"  # Bellhome Key
        if name == "Diving Bell":
            requirements.update(act3Only=True, roomEvent="Room Event: event:mapper/reviewed:dark-below-accepted")
        entries.append({"id": SS_DOOR_ID_BASE + len(entries), "name": f"Key Door: {name}", "kind": "door",
                        "scene": scene, "area": area, "nodes": [f"Room Node: {zone}/{node}"], "act1Scope": act1,
                        "objectName": obj, "x": x, "y": y,
                        **({"key": key} if key else {}), **({"keyOption": key_option} if key_option else {}), **requirements})

    # Two faces of one gate share a check. Match the native lock by scene and object name.
    slab = (
        ("Apostate Cell", "Slab_03", "slab-cell", ("why2", "why1"), "C", ("Slab Lock (1)",), 27.03, 245.23),
        ("Upper Bridge", "Slab_03", "slab-cell", ("bridge-upper", "bridge-upper-internal"), "B", ("Slab Lock",), 20.7, 152.2),
        ("Flea Passage", "Slab_03", "slab-cell", ("flea2",), "C", ("Slab Lock (2)",), 1.94, 81.23),
        ("Cavern Passage", "Slab_03", "slab-cell", ("cavern",), "B", ("Slab Lock (3)",), 35.53, 92.05),
        ("First Sinner Antechamber", "Slab_03", "slab-cell", ("prelude1", "prelude2"), "B", ("Slab Lock (4)",), 27.24, 49.32),
        ("Lower Flea Passage", "Slab_05", "slab-infleatween-bottom", ("middle",), "C", ("Slab Lock (2)",), 97.01, 10.27),
        ("Indolent Cell", "Slab_14", "slab-indolent-room", ("left", "right"), "A", ("Slab Lock L", "Slab Lock R"), 81.4, 4.39),
        ("Chilly Prison", "Slab_15", "slab-chilly-prison", ("left", "right"), "A", ("Slab Lock (2)", "Slab Lock (1)"), 80.54, 4.39),
        ("Arena Passage", "Slab_16", "slab-arena", ("mid", "right-entrance"), "B", ("Slab Lock (1)", "Slab Lock (2)"), 81.12, 20.39),
        ("Shaft Cell", "Slab_21", "slab-shaft", ("mid",), "C", ("Slab Lock",), -31.01, 105.22),
        ("Cavern Exit", "Slab_23", "slab-cavern-exit", ("left", "arena"), "A", ("Slab Lock L",), 46.3, 10.31),
    )
    keys = {"A": "Key of Indolent", "B": "Key of Heretic", "C": "Key of Apostate"}
    for name, scene, room, nodes, key, objects, x, y in slab:
        entries.append({"id": SS_DOOR_ID_BASE + len(entries), "name": f"Key Door: Slab {name}", "kind": "door",
                        "scene": scene, "area": "The Slab", "nodes": [f"Room Node: the-slab/{room}#{node}" for node in nodes],
                        "objects": objects, "x": x, "y": y, "key": keys[key], "act1Scope": False})
    return entries


def _ss_rope_checks() -> list[dict[str, Any]]:
    ropes = (
        ("Mosshome Vine Platform", "Mosstown_02", "Bone Bottom", "bone-bottom/mosshome-upper#silkspear-passage",
         "Vine Platform", 40.09, 39.14, None, True, False),
        ("Marrow Chain Platform", "Bone_02", "The Marrow", "the-marrow/the-marrow-lava-intro#chain-break-spot",
         "Chain Drop Platform", 66.698, 28.05, None, True, False),
        ("Nyleth Approach Chain", "Under_27", "Grand Gate", "grand-gate/entrance-to-nyleth#entrance-uppper",
         "Fall_platform_barrel", 95.51, 73.89, "event:mapper/fbf83d7b-98f5-48c2-833b-91a9c2c80be6", False, True),
    )
    return [{"id": SS_ROPE_ID_BASE + index, "name": f"Rope: {name}", "kind": "rope", "scene": scene, "area": area,
             "nodes": [f"Room Node: {node}"], "objectName": obj, "x": x, "y": y,
             "act1Scope": act1, "act3Only": act3, **({"roomEvent": f"Room Event: {event}"} if event else {})}
            for index, (name, scene, area, node, obj, x, y, event, act1, act3) in enumerate(ropes)]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--steam-common", type=Path, default=DEFAULT_STEAM_COMMON)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--check", action="store_true", help="Verify output matches committed JSON.")
    args = parser.parse_args()

    geom = json.loads(MAP_GEOMETRY.read_text(encoding="utf-8"))
    hk_benches, ss_benches = _bench_checks()
    payload = {
        "schemaVersion": 1,
        "hollow_knight": {
            **_extract_hk(args.steam_common, geom),
            "pantheons": _hk_pantheons(),
            "bosses": _hk_boss_victories(),
            "statues": _hk_godhome_statues(),
            "benches": hk_benches,
            "ropes": _hk_rope_checks(),
            "doors": _hk_key_door_checks(),
            "npcs": _hk_npc_checks(),
            "enemies": _hk_enemy_checks(),
        },
        "silksong": {**_extract_ss(args.steam_common, geom), "benches": ss_benches,
                     "doors": _ss_key_door_checks(), "ropes": _ss_rope_checks()},
    }
    encoded = json.dumps(payload, indent=2, sort_keys=False) + "\n"

    if args.check:
        if not args.output.is_file():
            print(f"MISSING: {args.output}")
            return 1
        existing = args.output.read_text(encoding="utf-8")
        if existing != encoded:
            print(f"DRIFT: {args.output} does not match freshly extracted data.")
            return 1
        print(f"OK: {args.output} is up to date.")
        return 0

    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(encoded, encoding="utf-8")
    hk = payload["hollow_knight"]
    ss = payload["silksong"]
    print(
        f"Wrote {args.output.relative_to(REPO_ROOT)}: "
        f"HK(levers={len(hk['levers'])}, walls={len(hk['breakable_walls'])}, grass={len(hk['grass'])}) "
        f"SS(levers={len(ss['levers'])}, walls={len(ss['breakable_walls'])}, grass={len(ss['grass'])})"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
