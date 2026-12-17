"""Sea of Sorrow (Silksong 1.1 expansion) checks for the combined world.

The expansion is not part of the Silksong room graph. Its checks hang off the two
Pharloom rooms that lead into it, and logic asks for Hornet's full movement kit
(every traversal ability the slot randomizes), the Surgeon's Key that opens the
island, and the Seafarer Crest when it is randomized. Story items, keys and quest
rewards stay vanilla, so the expansion's own progression never depends on a placement.

Fish-sanity adds one check per fish. A fish needs the expansion (the Linecaster and
both lures come from it) and one of its fishing spots: a Bay spot, or a Pharloom spot's
room graph node.
"""

from __future__ import annotations

from typing import TYPE_CHECKING, Any

from BaseClasses import CollectionState, Location

from .ids import GAME_NAME, ss_id, ss_name
from .silksong.sea_of_sorrow import ENTRANCE_NODES, FISH, FISHING_SPOTS, LOCATIONS, SEAFARER_ITEM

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


def _fish_spot_nodes(fish: dict[str, Any], regions: set[str]) -> tuple[bool, list[str]]:
    """Whether the fish bites at a Bay spot, and the Pharloom room nodes where it bites."""
    in_bay = False
    nodes: list[str] = []
    for catch in fish["catches"]:
        if catch["weight"] <= 0:
            continue
        for spot in FISHING_SPOTS.get(catch["group"], ()):
            region = f"Room Node: {spot['node']}" if spot["node"] else None
            if spot["scene"].lower().startswith("bay_"):
                in_bay = True
            elif region in regions and region not in nodes:
                nodes.append(region)
    return in_bay, nodes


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
    for name, row in LOCATIONS.items():
        menu.locations.append(SeaOfSorrowLocation(world.player, ss_name(name), ss_id(row["id"]), menu))
    fish_spots: dict[str, tuple[bool, list[str]]] = {}
    if world.options.fish_sanity.value:
        for name, fish in FISH.items():
            in_bay, nodes = _fish_spot_nodes(fish, regions)
            if not in_bay and not nodes:
                continue
            fish_spots[name] = (in_bay, nodes)
            menu.locations.append(SeaOfSorrowLocation(world.player, ss_name(name), ss_id(fish["location_id"]), menu))
    return {"entrances": entrances, "fish": fish_spots}


def create_items(world: "HKSSWorld", created: dict[str, Any]) -> None:
    """Add each location's vanilla item, and a filler per fish, so the pool matches the locations."""
    if not created:
        return
    for row in LOCATIONS.values():
        world.multiworld.itempool.append(world.create_item(ss_name(row["vanilla_item"])))
    for _ in created["fish"]:
        world.multiworld.itempool.append(world.create_item(world.get_filler_item_name()))


def _owned_item_names(world: "HKSSWorld") -> set[str]:
    player = world.player
    names = {item.name for item in world.multiworld.itempool if item.player == player}
    names.update(item.name for item in world.multiworld.precollected_items[player])
    names.update(location.item.name for location in world.multiworld.get_locations()
                 if location.item is not None and location.item.player == player)
    return names


def required_movement(world: "HKSSWorld") -> list[Requirement]:
    """Requirements, prefixed, for abilities and keys that exist as items in this slot."""
    present = _owned_item_names(world)
    result = []
    for ways in MOVEMENT.values():
        prefixed = tuple(tuple(ss_name(name) for name in way) for way in ways)
        if any(name in present for way in prefixed for name in way):
            result.append(prefixed)
    return result


def _has_all(state: CollectionState, player: int, requirements: list[Requirement]) -> bool:
    return all(any(all(state.has(name, player) for name in way) for way in ways) for ways in requirements)


def set_rules(world: "HKSSWorld", created: dict[str, Any]) -> None:
    if not created:
        return
    player = world.player
    entrances = created["entrances"]
    movement = required_movement(world)

    def bay(state: CollectionState) -> bool:
        return any(state.can_reach_region(region, player) for region in entrances) and _has_all(state, player, movement)

    for name in LOCATIONS:
        world.multiworld.get_location(ss_name(name), player).access_rule = bay
    for name, (in_bay, nodes) in created["fish"].items():
        def fish_rule(state: CollectionState, _in_bay=in_bay, _nodes=tuple(nodes)) -> bool:
            if not bay(state):
                return False
            return _in_bay or any(state.can_reach_region(node, player) for node in _nodes)

        world.multiworld.get_location(ss_name(name), player).access_rule = fish_rule


def slot_data(world: "HKSSWorld", created: dict[str, Any]) -> dict[str, Any]:
    """Map-logic requirements for the client and trackers, in unprefixed Silksong names."""
    if not created:
        return {}
    movement = [tuple(tuple(name[len("SS "):] for name in way) for way in ways) for ways in required_movement(world)]

    def expand(first: list[list[str]], more: list[Requirement]) -> dict[str, Any]:
        branches = first
        for ways in more:
            branches = [branch + list(way) for branch in branches for way in ways]
        return {"alternatives": [{"all_of": branch} for branch in branches]}

    bay_branches = [[region] for region in created["entrances"]]
    result = {name: expand(bay_branches, movement) for name in LOCATIONS}
    for name, (in_bay, nodes) in created["fish"].items():
        branches = list(bay_branches) if in_bay else [[entrance, node] for entrance in created["entrances"] for node in nodes]
        result[name] = expand(branches, movement)
    return result
