"""Sea of Sorrow (Silksong 1.1 expansion) catalogue.

The item catalogue (names, IDs and assets) follows BatAtVideoGames' Silksong
Archipelago Randomizer (MIT) so both projects share IDs. Locations, entrances
and rules are HKSS's and come from tools/export_sea_of_sorrow.py.
"""

from __future__ import annotations

import json
import pkgutil

CATALOGUE = json.loads(pkgutil.get_data(__package__, "sea_of_sorrow.json").decode("utf-8"))

# Items keep their own category so no existing category option adds them to the pool.
ITEM_CATEGORY = "SeaOfSorrow"
ITEMS = {row["name"]: row for row in CATALOGUE["items"]}
LOCATIONS = {}
for _row in CATALOGUE["locations"]:
    LOCATIONS.setdefault(_row["name"], _row)
ENTRANCE_NODES = tuple(row["node"] for row in CATALOGUE["entrances"])

# Items the locations hand out that already exist in the base game's tables.
BASE_GAME_ITEMS = frozenset({"Memory Locket"})


def location_id(name: str) -> int:
    return LOCATIONS[name]["id"]
