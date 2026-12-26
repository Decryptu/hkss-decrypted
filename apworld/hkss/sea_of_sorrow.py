"""Sea of Sorrow checks, native room approaches, and fishing quest milestones."""

from __future__ import annotations

from typing import TYPE_CHECKING, Any

from BaseClasses import CollectionState, Location

from .ids import GAME_NAME, ss_id, ss_name
from .silksong.sea_of_sorrow import CATALOGUE, ENTRANCE_NODES, FISH, FISHING_SPOTS, LOCATIONS, SEAFARER_ITEM, fish_for_group

if TYPE_CHECKING:
    from . import HKSSWorld

# Traversal abilities and keys logic requires inside the expansion, when the slot has them as items.
# Each entry lists the ways the requirement can be met: one item, or every listed item.
MOVEMENT: dict[str, tuple[tuple[str, ...], ...]] = {
    "Swift Step": (("Swift Step",), ("Progressive Swift Step",), ("Swift Step (Left)", "Swift Step (Right)")),
    "Cling Grip": (("Cling Grip",), ("Cling Grip (Left)", "Cling Grip (Right)")),
    "Clawline": (("Clawline",), ("Clawline (Left)", "Clawline (Right)")),
    "Faydown Cloak": (("Faydown Cloak",),),
    "Silk Soar": (("Silk Soar",),),
    "Needolin": (("Needolin",),),
    "Swim": (("Swim",),),
    "Ledge Grab": (("Ledge Grab",), ("Ledge Grab (Left)", "Ledge Grab (Right)")),
    # The island's lock takes the Ward Boss Key, which the pool calls Surgeon's Key.
    "Surgeon's Key": (("Surgeon's Key",),),
    "Seafarer Crest": ((SEAFARER_ITEM,),),
}

Requirement = tuple[tuple[str, ...], ...]
# Reachable Pharloom room(s), plus whether the route needs the submarine districts.
Route = tuple[tuple[str, ...], bool, tuple[str, ...]]
TOWN_LINKS = {
    "shadow_23": ("bay_04",),
    "aqueduct_05": ("bay_05",),
    "bay_04": ("bay_03",),
    "bay_03": ("bay_04", "bay_01"),
    "bay_01": ("bay_03", "bay_02", "bay_shop", "bay_house"),
    "bay_02": ("bay_01", "bay_05", "bay_06"),
    "bay_05": ("bay_02",),
    "bay_06": ("bay_02",),
    "bay_shop": ("bay_01",),
    "bay_house": ("bay_01",),
}
DISTRICT_REQUIREMENTS = {"Surgeon's Key", "Seafarer Crest"}
LINECASTER = ("Linecaster",)
LURE_NAMES = {1: "Lava Lure", 2: "Lifeblood Lure"}
RESEARCHER_KEY = "Researcher's Key"
BEDCHAMBER_KEY = "Bedchamber Key"

# Boat landings and room-to-room transitions whose approaches have been mapped.
# Gamorga's lab entrance is at the top of the surface room. The key receptacles
# are beside the basement descent. The mansion's bedroom lock is handled on
# the Lifeblood Lure source because the upper room has several exterior doors.
EARLY_LANDINGS = ("bay_island", "bay_mansion", "bay_fort_01", "bay_island_test", "bay_raft",
                  "bay_island_clam", "bay_island_tavern", "bay_island_twins")
LATE_LANDINGS = ("bay_cave_01", "bay_armada", "bay_treasure_island", "bay_island_pillars", "bay_open_sea", "bay_pirate_intro")
DISTRICT_LINKS = {
    "bay_island": (("bay_island_lab", ()), ("bay_island_basement", (RESEARCHER_KEY,))),
    "bay_island_basement": (("bay_island_basement_02", ()), ("bay_island_basement_03", ())),
    "bay_mansion": (("bay_mansion_interior", ()), ("bay_mansion_interior_top", ())),
    "bay_mansion_interior": (("bay_mansion_basement", ()),),
    "bay_fort_01": (("bay_fort_02", ()), ("bay_fort_06", ()), ("bay_fort_10", ())),
    "bay_fort_02": (("bay_fort_03", ()),),
    "bay_fort_03": (("bay_fort_04", ()), ("bay_fort_07", ()), ("bay_fort_09", ()), ("bay_fort_11", ())),
    "bay_fort_06": (("bay_fort_05", ()), ("bay_fort_12", ())),
    "bay_fort_07": (("bay_fort_sub", ()),),
    "bay_fort_12": (("bay_fort_08", ()),),
    "bay_cave_01": (("bay_cave_09", ()),),
    "bay_cave_09": (("bay_cave_06", ()),),
    "bay_cave_06": (("bay_cave_05", ()), ("bay_cave_sub", ()), ("bay_cave_03", ())),
    "bay_cave_05": (("bay_cave_04", ()), ("bay_cave_02", ())),
    "bay_cave_04": (("bay_cave_12", ()),),
    "bay_cave_02": (("bay_cave_11", ()),),
    "bay_cave_03": (("bay_cave_08", ()),),
    "bay_cave_12": (("bay_cave_07", ()), ("bay_cave_10", ())),
    "bay_armada": (("bay_ship_01", ()),),
    "bay_ship_01": (("bay_ship_02", ()), ("bay_ship_05", ())),
    "bay_ship_02": (("bay_ship_08", ()), ("bay_ship_06", ()), ("bay_ship_07", ()), ("bay_ship_04", ()), ("bay_ship_03", ())),
    "bay_ship_05": (("bay_ship_09", ()),),
}
# Start with water groups that can fill the first reward without the Lava Lure.
# For the higher milestone, continue to the remaining water and lava groups.
MANSION_FISHING_GROUPS = (
    "Greymoor Low", "Swamp Aqueduct High", "Bay Town", "Bonegrave", "Peak Core",
    "Shellwood Low", "White Lake", "Swamp Bilewater Low", "Shellwood High",
    "Greymoor High", "Moss", "Swamp Sinners Low", "Swamp Sinners Mid", "Citadel Towers High",
    "Greymoor Wisp", "Memorium Verdania", "Moss Weave Low", "Slab", "Sprintmaster Cave",
    "Swamp Bilewater Pens", "Lava", "Lava Cauldron", "Lava Fields Right",
)


def _reachable_town_rooms(source: str) -> frozenset[str]:
    found = {source}
    pending = [source]
    while pending:
        for destination in TOWN_LINKS.get(pending.pop(), ()):
            if destination not in found:
                found.add(destination)
                pending.append(destination)
    return frozenset(found)


TOWN_REACHABILITY = {
    f"Room Node: {entry['node']}": _reachable_town_rooms(entry["scene"].lower())
    for entry in CATALOGUE["entrances"]
}


def _district_room_requirements() -> dict[str, tuple[bool, tuple[str, ...]]]:
    routes = {**dict.fromkeys(EARLY_LANDINGS, (False, ())), **dict.fromkeys(LATE_LANDINGS, (True, ()))}
    pending = list(routes)
    while pending:
        source = pending.pop()
        late, required = routes[source]
        for destination, gear in DISTRICT_LINKS.get(source, ()):
            if destination not in routes:
                routes[destination] = late, (*required, *gear)
                pending.append(destination)
    return routes


DISTRICT_ROOM_REQUIREMENTS = _district_room_requirements()


class SeaOfSorrowLocation(Location):
    game: str = GAME_NAME


def location_name_to_id() -> dict[str, int]:
    return {ss_name(name): ss_id(row["id"]) for name, row in LOCATIONS.items()}


def location_groups() -> dict[str, set[str]]:
    names = set(location_name_to_id()) | {ss_name(name) for name in FISH}
    return {"Sea of Sorrow": names, "SS Sea of Sorrow": names}


def enabled(world: "HKSSWorld") -> bool:
    return bool(world.has_silksong and world.options.include_sea_of_sorrow.value)


def _region_names(world: "HKSSWorld") -> set[str]:
    return {region.name for region in world.multiworld.regions if region.player == world.player}


def _bay_routes(scene: str, entrances: list[str], gear: tuple[str, ...] = ()) -> list[Route]:
    scene = scene.lower()
    if scene in TOWN_LINKS:
        return [((entrance,), False, gear) for entrance in entrances if scene in TOWN_REACHABILITY[entrance]]
    if scene in DISTRICT_ROOM_REQUIREMENTS:
        late, required = DISTRICT_ROOM_REQUIREMENTS[scene]
        requirements = tuple(dict.fromkeys((*required, *gear)))
        return [((entrance,), late, requirements) for entrance in entrances]
    return []


def _fish_routes(fish: dict[str, Any], regions: set[str], entrances: list[str]) -> list[Route]:
    routes: dict[Route, None] = {}
    for catch in fish["catches"]:
        if catch["weight"] <= 0:
            continue
        lure = LURE_NAMES.get(catch["lure"])
        gear = (*LINECASTER, lure) if lure else LINECASTER
        for spot in FISHING_SPOTS.get(catch["group"], ()):
            if spot["scene"].lower().startswith("bay_"):
                routes.update(dict.fromkeys(_bay_routes(spot["scene"], entrances, gear)))
            elif spot["node"] and (node := f"Room Node: {spot['node']}") in regions:
                routes.update(dict.fromkeys(((entrance, node), False, gear) for entrance in entrances))

    return [(nodes, district, gear) for nodes, district, gear in routes
            if len(nodes) == 1 or ((nodes[0],), district, gear) not in routes]


def _mansion_deposit_nodes(regions: set[str], entrance: str, goal: int) -> tuple[str, ...] | None:
    """Find a route that yields enough different fish for the board reward."""
    species: set[str] = set()
    nodes: list[str] = []
    for group in MANSION_FISHING_GROUPS:
        lava = group.startswith("Lava")
        if lava and goal <= 22:
            continue
        catches = fish_for_group(group, int(lava)) - species
        if not catches:
            continue
        spots = FISHING_SPOTS[group]
        if not any(spot["scene"].lower() in TOWN_REACHABILITY[entrance] for spot in spots):
            node = next((f"Room Node: {spot['node']}" for spot in spots
                         if spot["node"] and f"Room Node: {spot['node']}" in regions), None)
            if node is None:
                continue
            nodes.append(node)
        species.update(catches)
        if len(species) >= goal:
            return tuple(dict.fromkeys(nodes))
    return None


def _mansion_board_route(regions: set[str], entrance: str) -> Route | None:
    """Use a mapped fishing spot for every reelbug on the Mansion board."""
    nodes = {entrance: None}
    gear = dict.fromkeys(LINECASTER)
    district = False
    for fish in FISH.values():
        routes = _fish_routes(fish, regions, [entrance])
        if not routes:
            return None
        fish_nodes, deep, equipment = min(routes, key=lambda route: (
            route[1], len(set(route[2]) - gear.keys()), len(set(route[0]) - nodes.keys())))
        nodes.update(dict.fromkeys(fish_nodes))
        gear.update(dict.fromkeys(equipment))
        district |= deep
    return tuple(nodes), district, tuple(gear)


def create_locations(world: "HKSSWorld") -> dict[str, Any]:
    """Create the expansion's locations. Returns what set_rules and slot_data need (empty when disabled)."""
    if not enabled(world):
        return {}
    regions = _region_names(world)
    entrances = [f"Room Node: {node}" for node in ENTRANCE_NODES if f"Room Node: {node}" in regions]
    if not entrances:
        # The goal leaves both rooms out of the slot (an Act 1 goal), so the expansion stays closed.
        return {}
    menu = world.multiworld.get_region("Menu", world.player)
    routes = {}
    fish_names: list[str] = []
    disabled_checks = {
        code for code, enabled in (("researcher_key_pickup", world.options.shuffle_researchers_key.value),
                                  ("lifeblood_lure_pickup", world.options.shuffle_lifeblood_lure.value),
                                  ("mansion_fishing_rewards", world.options.shuffle_mansion_fishing_rewards.value),
                                  ("brig_key_shuffle", world.options.shuffle_brig_key.value),
                                  ("seafarer_shrine_shuffle", world.options.shuffle_seafarer_shrine.value),
                                  ("route_object_checks", world.options.route_object_checks.value))
        if not enabled
    }
    bedchamber_key_in_pool = (world.options.shuffle_mansion_fishing_rewards.value
                             or ss_name(BEDCHAMBER_KEY) in world.options.start_inventory.value)
    for name, row in LOCATIONS.items():
        constraints = row.get("rule", ())
        if disabled_checks.intersection(constraints):
            continue
        deposit_count = row.get("fish_deposits", 0)
        gear = LINECASTER if "linecaster" in constraints else ()
        if "lifeblood_lure_pickup" in constraints or "bedchamber_lock" in constraints:
            if bedchamber_key_in_pool:
                gear = (BEDCHAMBER_KEY,)
            else:
                deposit_count = 36
        if deposit_count == 36:
            gear = (*LINECASTER, "Lava Lure")
        if "brig_key" in constraints:
            gear = ("Brig Key",)
        if row.get("native_item") == "Fort Cell Key":
            gear = (SEAFARER_ITEM,)
        if "base_seafarer" in constraints:
            gear = (SEAFARER_ITEM,)
        if "researcher_lock" in constraints:
            gear = (RESEARCHER_KEY,)
        location_routes = _bay_routes(row["scene"], entrances, gear)
        if "researcher_lock" in constraints and world.options.shuffle_researchers_key.value:
            location_routes.extend(_bay_routes(row["scene"], entrances, ("Surgeon's Key",)))
        if deposit_count:
            location_routes = [((*nodes, *deposits), district, gear) for nodes, district, gear in location_routes
                               if (deposits := _mansion_deposit_nodes(regions, nodes[0], deposit_count)) is not None]
            if not location_routes:
                continue
        if "mansion_complete_board" in constraints:
            location_routes = [route for entrance in entrances
                               if (route := _mansion_board_route(regions, entrance)) is not None]
            if not location_routes:
                continue
        routes[name] = location_routes
        menu.locations.append(SeaOfSorrowLocation(world.player, ss_name(name), ss_id(row["id"]), menu))
    if world.options.fish_sanity.value:
        for name, fish in FISH.items():
            fish_routes = _fish_routes(fish, regions, entrances)
            if not fish_routes:
                continue
            routes[name] = fish_routes
            fish_names.append(name)
            menu.locations.append(SeaOfSorrowLocation(world.player, ss_name(name), ss_id(fish["location_id"]), menu))
    return {"routes": routes, "fish": fish_names}

def create_items(world: "HKSSWorld", created: dict[str, Any]) -> None:
    """Add each location's vanilla item, and a filler per fish, so the pool matches the locations."""
    if not created:
        return
    for row in LOCATIONS.values():
        if row["name"] in created["routes"]:
            item = row.get("vanilla_item")
            if row.get("crest") == "Seafarer" and world.resolve_starting_crest() == "seafarer":
                item = None
            world.multiworld.itempool.append(world.create_item(ss_name(item) if item else world.get_filler_item_name()))
    for _ in created["fish"]:
        world.multiworld.itempool.append(world.create_item(world.get_filler_item_name()))


def _owned_item_names(world: "HKSSWorld") -> set[str]:
    player = world.player
    names = {item.name for item in world.multiworld.itempool if item.player == player}
    names.update(item.name for item in world.multiworld.precollected_items[player])
    names.update(location.item.name for location in world.multiworld.get_locations()
                 if location.item is not None and location.item.player == player)
    return names


def _rule_parts(world: "HKSSWorld") -> tuple[list[Requirement], list[Requirement], set[str]]:
    """Build the requirements once, keeping only alternatives the slot can actually receive."""
    present = {name.removeprefix("SS ") for name in _owned_item_names(world) if name.startswith("SS ")}
    town, districts = [], []
    for ability, ways in MOVEMENT.items():
        included = {name for way in ways for name in way} & present
        if not included:
            continue
        possible = tuple(way for way in ways if all(name in present for name in way))
        if not possible:
            # One half can start vanilla. Preserve the previous safe requirement
            # when the pool doesn't describe all the starting capabilities.
            possible = ways
        target = districts if ability in DISTRICT_REQUIREMENTS else town
        target.append(possible)
    return town, districts, present


def _expand(nodes: tuple[str, ...], groups: list[Requirement]) -> list[tuple[str, ...]]:
    branches = [nodes]
    for alternatives in groups:
        branches = [branch + alternative for branch in branches for alternative in alternatives]
    return branches


def set_rules(world: "HKSSWorld", created: dict[str, Any]) -> None:
    if not created:
        return
    player = world.player
    town, districts, present = _rule_parts(world)
    requirements = {}
    for name, routes in created["routes"].items():
        district_requirements = districts
        location = LOCATIONS.get(name, {})
        if location.get("kind") == "shrine":
            district_requirements = [group for group in district_requirements if (SEAFARER_ITEM,) not in group]
        if (world.options.shuffle_researchers_key.value and RESEARCHER_KEY in present
                and location.get("scene") not in {"Bay_Island_Lab", "Bay_Mansion_Interior"}):
            district_requirements = [*district_requirements, ((RESEARCHER_KEY,),)]
        branches = tuple(dict.fromkeys(
            branch for nodes, district, equipment in routes
            # Missing fishing equipment comes from native quests whose routes still use district requirements.
            for branch in _expand(nodes, town + (district_requirements if district or any(
                item not in present and item in (*LINECASTER, *LURE_NAMES.values()) for item in equipment
            ) else [])
                                  + [((item,),) for item in equipment if item in present])
        ))
        requirements[name] = branches

        def access(state: CollectionState, _branches=branches) -> bool:
            return any(all(
                state.can_reach_region(term, player) if term.startswith("Room Node: ")
                else state.has(ss_name(term), player)
                for term in branch
            ) for branch in _branches)

        world.multiworld.get_location(ss_name(name), player).access_rule = access
    created["requirements"] = requirements


def slot_data(created: dict[str, Any]) -> dict[str, Any]:
    """Export the same alternatives used by generation for map logic and PopTracker."""
    return {
        name: {"alternatives": [{"all_of": list(branch)} for branch in branches]}
        for name, branches in created.get("requirements", {}).items()
    }
