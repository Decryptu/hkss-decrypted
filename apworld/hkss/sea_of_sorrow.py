"""Sea of Sorrow (Silksong 1.1 expansion) checks for the combined world.

The expansion is not part of the Silksong room graph. Its checks hang off the two
Pharloom rooms that lead into it, and logic asks for Hornet's full movement kit:
every traversal ability the slot randomizes. Story items stay vanilla, so the
expansion's own progression never depends on a placement.
"""

from __future__ import annotations

from typing import TYPE_CHECKING, Any

from BaseClasses import CollectionState, Location

from .ids import GAME_NAME, ss_id, ss_name
from .silksong.sea_of_sorrow import ENTRANCE_NODES, LOCATIONS

if TYPE_CHECKING:
    from . import HKSSWorld

# Traversal abilities logic requires inside the expansion, when the slot randomizes them.
# Each entry lists the ways the ability can be owned: one item, or every listed item.
MOVEMENT: dict[str, tuple[tuple[str, ...], ...]] = {
    "Swift Step": (("Swift Step",), ("Progressive Swift Step",), ("Swift Step (Left)", "Swift Step (Right)")),
    "Cling Grip": (("Cling Grip",), ("Cling Grip (Left)", "Cling Grip (Right)")),
    "Clawline": (("Clawline",), ("Clawline (Left)", "Clawline (Right)")),
    "Faydown Cloak": (("Faydown Cloak",),),
    "Silk Soar": (("Silk Soar",),),
    "Needolin": (("Needolin",),),
    "Swim": (("Swim",),),
    "Ledge Grab": (("Ledge Grab",), ("Ledge Grab (Left)", "Ledge Grab (Right)")),
}
EXTRA_RULES: dict[str, tuple[str, ...]] = {
    # The Linecaster comes from the Mansion Attendant inside the expansion and stays vanilla.
    "linecaster": (),
}


class SeaOfSorrowLocation(Location):
    game: str = GAME_NAME


def location_name_to_id() -> dict[str, int]:
    return {ss_name(name): ss_id(row["id"]) for name, row in LOCATIONS.items()}


def location_groups() -> dict[str, set[str]]:
    names = set(location_name_to_id())
    return {"Sea of Sorrow": names, "SS Sea of Sorrow": names}


def _entrance_regions(world: "HKSSWorld") -> list[str]:
    names = {region.name for region in world.multiworld.regions if region.player == world.player}
    return [f"Room Node: {node}" for node in ENTRANCE_NODES if f"Room Node: {node}" in names]


def enabled(world: "HKSSWorld") -> bool:
    return bool(world.has_silksong and world.options.sea_of_sorrow.value)


def create_locations(world: "HKSSWorld") -> list[str]:
    """Create the expansion's locations; returns the entrance regions they use (empty when disabled)."""
    if not enabled(world):
        return []
    entrances = _entrance_regions(world)
    if not entrances:
        # The goal leaves both rooms out of the slot (an Act 1 goal), so the expansion stays closed.
        return []
    menu = world.multiworld.get_region("Menu", world.player)
    for name, row in LOCATIONS.items():
        menu.locations.append(SeaOfSorrowLocation(world.player, ss_name(name), ss_id(row["id"]), menu))
    return entrances


def create_items(world: "HKSSWorld", entrances: list[str]) -> None:
    """Add each location's vanilla item, keeping the pool the same size as the locations."""
    if not entrances:
        return
    for row in LOCATIONS.values():
        world.multiworld.itempool.append(world.create_item(ss_name(row["vanilla_item"])))


def _owned_item_names(world: "HKSSWorld") -> set[str]:
    player = world.player
    names = {item.name for item in world.multiworld.itempool if item.player == player}
    names.update(item.name for item in world.multiworld.precollected_items[player])
    names.update(location.item.name for location in world.multiworld.get_locations()
                 if location.item is not None and location.item.player == player)
    return names


def required_movement(world: "HKSSWorld") -> list[tuple[tuple[str, ...], ...]]:
    """Movement requirements, prefixed, for abilities that exist as items in this slot."""
    present = _owned_item_names(world)
    result = []
    for ways in MOVEMENT.values():
        prefixed = tuple(tuple(ss_name(name) for name in way) for way in ways)
        if any(name in present for way in prefixed for name in way):
            result.append(prefixed)
    return result


def set_rules(world: "HKSSWorld", entrances: list[str]) -> None:
    if not entrances:
        return
    player = world.player
    movement = required_movement(world)

    def rule(state: CollectionState) -> bool:
        if not any(state.can_reach_region(region, player) for region in entrances):
            return False
        return all(any(all(state.has(name, player) for name in way) for way in ways) for ways in movement)

    for name in LOCATIONS:
        world.multiworld.get_location(ss_name(name), player).access_rule = rule


def slot_data(world: "HKSSWorld", entrances: list[str]) -> dict[str, Any]:
    """Map-logic requirements for the client and trackers, in unprefixed Silksong names."""
    if not entrances:
        return {}
    movement = [tuple(tuple(name[len("SS "):] for name in way) for way in ways) for ways in required_movement(world)]
    # Expand to disjunctive normal form over entrances and each ability's ways of being owned.
    alternatives: list[list[str]] = [[region] for region in entrances]
    for ways in movement:
        alternatives = [branch + list(way) for branch in alternatives for way in ways]
    requirement = {"alternatives": [{"all_of": branch} for branch in alternatives]}
    return {name: requirement for name in LOCATIONS}
