"""Sea of Sorrow (Silksong 1.1 expansion) catalogue.

Items, fish and fishing groups come from BatAtVideoGames' Silksong Archipelago
Randomizer (MIT), so both projects share IDs. HKSS adds the locations, entrances
and fishing spots that tools/export_sea_of_sorrow.py reads from the game.
"""

import json
from importlib.resources import files

from Options import OptionError


CATALOGUE = json.loads(files(__package__).joinpath('sea_of_sorrow.json').read_text(encoding='utf-8'))
ITEMS = {row['name']: row for row in CATALOGUE['items']}
FISH = {row['location']: row for row in CATALOGUE['fish']}
FISHING_GROUPS = frozenset(CATALOGUE['fishing_groups'])
CONTENT_MAPPED = True
SEAFARER_ITEM = 'Progressive Seafarer Crest'

LOCATIONS = {}
for _row in CATALOGUE['locations']:
    LOCATIONS.setdefault(_row['name'], _row)
ENTRANCE_NODES = tuple(row['node'] for row in CATALOGUE['entrances'])
FISHING_SPOTS = CATALOGUE.get('fishing_spots', {})


def fish_for_group(group, lure):
    if group not in FISHING_GROUPS:
        raise KeyError('Unknown fishing group: ' + group)
    if lure not in (0, 1, 2):
        raise ValueError('Unknown linecaster lure: ' + str(lure))
    return frozenset(name for name, fish in FISH.items()
                     if any(catch['group'] == group and catch['weight'] > 0
                            and catch['lure'] in (-1, lure) for catch in fish['catches']))


def validate_item(name):
    if not CONTENT_MAPPED and name in ITEMS and name != SEAFARER_ITEM:
        raise OptionError('Sea of Sorrow items are not available in seeds yet. Their routes are still being mapped.')


def validate_options(options):
    # The Linecaster and both lures are found in the expansion.
    if options.fish_sanity and not options.include_sea_of_sorrow:
        raise OptionError('Fish-sanity needs include_sea_of_sorrow: the Linecaster is found in Pharloom Bay.')
    if options.shuffle_researchers_key and not options.include_sea_of_sorrow:
        raise OptionError("Researcher's Key randomization needs include_sea_of_sorrow.")
    if options.shuffle_lifeblood_lure and not options.include_sea_of_sorrow:
        raise OptionError("Lifeblood Lure randomization needs include_sea_of_sorrow.")
    if options.shuffle_mansion_fishing_rewards and not options.include_sea_of_sorrow:
        raise OptionError("Mansion Fishing Rewards needs include_sea_of_sorrow.")
    if options.shuffle_brig_key and not options.include_sea_of_sorrow:
        raise OptionError("Brig Key randomization needs include_sea_of_sorrow.")
    if options.shuffle_seafarer_shrine and not options.include_sea_of_sorrow:
        raise OptionError("Seafarer Shrine Randomization needs include_sea_of_sorrow.")
    if CONTENT_MAPPED:
        return
    requested = set(options.start_inventory.value) | set(options.start_inventory_from_pool.value)
    if requested & (ITEMS.keys() - {SEAFARER_ITEM}):
        raise OptionError('Sea of Sorrow items are not available in seeds yet. Their routes are still being mapped.')

