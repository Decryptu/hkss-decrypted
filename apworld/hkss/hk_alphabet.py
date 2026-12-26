"""Hollow Knight letter items and the Spelling Bee goal in the combined world."""

from BaseClasses import Item, ItemClassification
from Options import OptionError

from .ids import GAME_NAME, HK_BLOCK_START, hk_name
from .silksong.alphabet_mode import ALPHABET_ITEM_NAMES, parse_spelling_bee_phrase

LETTERS = {hk_name(name): HK_BLOCK_START + 56_500 + offset
           for offset, name in enumerate(ALPHABET_ITEM_NAMES)}


class HkLetter(Item):
    game: str = GAME_NAME


def create_letter(name: str, player: int, required: tuple[str, ...]) -> HkLetter:
    kind = ItemClassification.progression if name in required else ItemClassification.useful
    return HkLetter(name, kind, LETTERS[name], player)


def spelling_bee(value: str) -> tuple[str, tuple[str, ...]]:
    parsed = parse_spelling_bee_phrase(value)
    if parsed is None or len(parsed[0]) > 80:
        raise OptionError("Hollow Knight Spelling Bee needs a phrase of up to 80 characters using English letters and common punctuation.")
    phrase, items = parsed
    return phrase, tuple(hk_name(name) for name in items)


def add_letters(world, required: tuple[str, ...]) -> None:
    player, pool = world.player, world.multiworld.itempool
    fillers = [index for index, item in enumerate(pool)
               if item.player == player and item.name.startswith("HK ")
               and item.classification == ItemClassification.filler]
    if len(fillers) < len(LETTERS):
        raise OptionError(f"Hollow Knight Alphabet Mode needs {len(LETTERS)} filler items; this slot has {len(fillers)}.")
    for name, index in zip(LETTERS, world.random.sample(fillers, len(LETTERS))):
        pool[index] = create_letter(name, player, required)
