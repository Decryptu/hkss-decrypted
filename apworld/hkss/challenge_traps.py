"""Trap items triggered in whichever game their recipient is playing."""

from BaseClasses import Item, ItemClassification

from .ids import COMBO_BLOCK_START, GAME_NAME

CHALLENGE_TRAPS = {
    "Challenge: Darkness": COMBO_BLOCK_START + 50_101,
    "Challenge: Stagger": COMBO_BLOCK_START + 50_102,
    "Challenge: Currency Spill": COMBO_BLOCK_START + 50_103,
    "Challenge: Weakened Weapon": COMBO_BLOCK_START + 50_104,
    "Challenge: Forward Attacks Only": COMBO_BLOCK_START + 50_105,
    "Challenge: Double Enemy": COMBO_BLOCK_START + 50_106,
}


class ChallengeTrapItem(Item):
    game: str = GAME_NAME


def create_challenge_trap(name: str, player: int) -> ChallengeTrapItem:
    return ChallengeTrapItem(name, ItemClassification.trap, CHALLENGE_TRAPS[name], player)


def inject_challenge_traps(world, count: int) -> None:
    if not count:
        return
    player, pool = world.player, world.multiworld.itempool
    fillers = [index for index, item in enumerate(pool)
               if item.player == player and item.classification == ItemClassification.filler]
    names = tuple(CHALLENGE_TRAPS)
    for index in world.random.sample(fillers, min(count, len(fillers))):
        pool[index] = create_challenge_trap(world.random.choice(names), player)
