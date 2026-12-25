"""Standalone Hollow Knight traps for Hollow Knight x Silksong."""

from __future__ import annotations

from dataclasses import dataclass

from BaseClasses import Item, ItemClassification

from .ids import COMBO_BLOCK_START, GAME_NAME


@dataclass(frozen=True)
class HKTrapSpec:
    name: str
    code: int
    effect_key: str


HK_TRAPS: tuple[HKTrapSpec, ...] = (
    HKTrapSpec("HK Geo Spill Trap", COMBO_BLOCK_START + 50_001, "geo_spill"),
    HKTrapSpec("HK Soul Drain Trap", COMBO_BLOCK_START + 50_002, "soul_drain"),
    HKTrapSpec("HK Darkness Trap", COMBO_BLOCK_START + 50_003, "darkness"),
    HKTrapSpec("HK Knockback Trap", COMBO_BLOCK_START + 50_004, "knockback"),
)

HK_TRAPS_BY_NAME: dict[str, HKTrapSpec] = {spec.name: spec for spec in HK_TRAPS}


class HKTrapItem(Item):
    game: str = GAME_NAME


def create_hk_trap_item(spec: HKTrapSpec, player: int) -> HKTrapItem:
    return HKTrapItem(spec.name, ItemClassification.trap, spec.code, player)


def inject_hk_traps(world, count: int) -> int:
    """Replace up to `count` Hollow Knight filler items in the multiworld pool with HK traps."""
    if count <= 0:
        return 0
    player = world.player
    pool = world.multiworld.itempool
    filler_indices = [
        idx
        for idx, item in enumerate(pool)
        if item.player == player
        and item.classification == ItemClassification.filler
        and item.name.startswith("HK ")
    ]
    if not filler_indices:
        return 0
    world.random.shuffle(filler_indices)
    replaced = 0
    for idx in filler_indices[:count]:
        spec = world.random.choice(HK_TRAPS)
        pool[idx] = create_hk_trap_item(spec, player)
        replaced += 1
    return replaced
