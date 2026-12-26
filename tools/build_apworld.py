"""Vendor the upstream Hollow Knight world into apworld/hkss and build hkss.apworld.

The Silksong world in apworld/hkss/silksong is HKSS source and is packaged as is.
"""

from __future__ import annotations

import argparse
import json
import re
import shutil
import subprocess
import zipfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_HK_SRC = REPO_ROOT / "local" / "reference" / "archipelago" / "worlds" / "hk"
APWORLD_DIR = REPO_ROOT / "apworld" / "hkss"
DEFAULT_OUTPUT = REPO_ROOT / "dist" / "hkss.apworld"


def git_rev(repo_dir: Path) -> str:
    try:
        out = subprocess.check_output(
            ["git", "-C", str(repo_dir), "rev-parse", "HEAD"],
            stderr=subprocess.DEVNULL,
            text=True,
        )
        return out.strip()
    except Exception:
        return "unknown"


def must_replace(text: str, old: str, new: str, label: str) -> str:
    if old not in text:
        raise RuntimeError(f"Expected snippet not found in {label}: {old!r}")
    return text.replace(old, new)


def copy_tree_filtered(src: Path, dst: Path, skip_names: set[str]) -> None:
    if dst.exists():
        shutil.rmtree(dst)
    dst.mkdir(parents=True, exist_ok=True)
    for item in src.iterdir():
        if item.name in skip_names or item.name == "__pycache__":
            continue
        target = dst / item.name
        if item.is_dir():
            shutil.copytree(
                item,
                target,
                ignore=shutil.ignore_patterns("__pycache__", "*.pyc", "*.pyo"),
            )
        else:
            shutil.copy2(item, target)


def vendor_hk(hk_src: Path, hk_dst: Path) -> None:
    copy_tree_filtered(
        hk_src,
        hk_dst,
        skip_names={"test", "docs", "templates", "archipelago.json", ".gitignore"},
    )

    # Optional checks can require Godhome access even when the slot has another goal.
    init = hk_dst / "__init__.py"
    init.write_text(must_replace(
        init.read_text(encoding="utf-8"),
        "if self.options.Goal in [Goal.option_godhome, Goal.option_godhome_flower, Goal.option_any]:",
        "if (self.options.Goal in [Goal.option_godhome, Goal.option_godhome_flower, Goal.option_any]\n"
        "                or bool(self.options.RandomizePantheons.value)\n"
        "                or bool(self.options.RandomizeGodhomeStatues.value)\n"
        "                or bool(self.options.RandomizeBossVictories.value)\n"
        "                or bool(self.options.bench_warp_passes.value)\n"
        "                or bool(self.options.route_object_checks.value)):",
        "hk/__init__.py Godhome events",
    ), encoding="utf-8")

    options_path = hk_dst / "Options.py"
    options_path.write_text(must_replace(
        options_path.read_text(encoding="utf-8"),
        "    option_grub_hunt = 6",
        "    option_grub_hunt = 6\n    option_spelling_bee = 7",
        "hk/Options.py Spelling Bee goal",
    ), encoding="utf-8")

    # 1. Rewrite LogicMixin method names in Rules.py, GeneratedRules.py, GodhomeData.py
    for rel in ("Rules.py", "GeneratedRules.py", "GodhomeData.py"):
        p = hk_dst / rel
        if not p.exists():
            continue
        text = p.read_text(encoding="utf-8")
        text = text.replace("._hk_notches(", "._hkss_hk_notches(")
        text = text.replace("._hk_option(", "._hkss_hk_option(")
        text = text.replace("._hk_start(", "._hkss_hk_start(")
        if rel == "GeneratedRules.py":
            text = must_replace(
                text,
                '''    fn("Grub-Crossroads_Spike", lambda state: state.count('Crossroads_31[right1]', player))''',
                '''    fn("Grub-Crossroads_Spike", lambda state: state.count('Crossroads_31[right1]', player) and (state._hkss_hk_option(player, 'SplitMothwingCloak') == 0 or state.count('LEFTDASH', player)))''',
                "hk/GeneratedRules.py Crossroads spike grub split dash",
            )
        if rel == "Rules.py":
            text = must_replace(
                text,
                "from ..generic.Rules import set_rule, add_rule\nfrom ..AutoWorld import World",
                "from worlds.generic.Rules import set_rule, add_rule\n"
                "from worlds.AutoWorld import World\n"
                "from ..ids import hk_name",
                "hk/Rules.py imports",
            )
            text = must_replace(
                text,
                "        try:\n"
                "            locations = [hk_world.multiworld.get_location(location, player)]\n"
                "        except KeyError:\n"
                "            return",
                "        try:\n"
                "            locations = [hk_world.multiworld.get_location(hk_name(location), player)]\n"
                "        except KeyError:\n"
                "            try:\n"
                "                locations = [hk_world.multiworld.get_location(location, player)]\n"
                "            except KeyError:\n"
                "                return",
                "hk/Rules.py hk_set_rule lookup",
            )
            text = must_replace(
                text,
                "    for location in hk_world.multiworld.get_locations(player):\n"
                "        if location.costs:",
                "    for location in hk_world.multiworld.get_locations(player):\n"
                "        if getattr(location, 'costs', None):",
                "hk/Rules.py location.costs",
            )
        p.write_text(text, encoding="utf-8")

    # 1b. Enable all 16 "ANY"-logic Hollow Knight starting locations in ExtractedData.py and Options.py
    ed_p = hk_dst / "ExtractedData.py"
    ed_text = ed_p.read_text(encoding="utf-8")
    ed_text = must_replace(
        ed_text,
        '''starts = {"king's_pass": 'Tutorial_01'}''',
        '''starts = {
    "king's_pass": 'Tutorial_01',
    "stag_nest": 'Cliffs_03[right1]',
    "west_crossroads": 'Crossroads_36[right1]',
    "east_crossroads": 'Crossroads_03[top1]',
    "ancestral_mound": 'Crossroads_ShamanTemple[left1]',
    "west_fog_canyon": 'Fungus3_30[bot1]',
    "east_fog_canyon": 'Fungus3_25[right1]',
    "queen's_station": 'Fungus2_01[left1]',
    "fungal_wastes": 'Fungus2_28[left1]',
    "greenpath": 'Fungus1_32[left1]',
    "lower_greenpath": 'Fungus1_13[right1]',
    "west_blue_lake": 'Crossroads_50[left1]',
    "city_storerooms": 'Ruins1_17[right1]',
    "king's_station": 'Ruins2_10b[right1]',
    "outside_colosseum": 'Deepnest_East_09[right1]',
    "crystallized_mound": 'Mines_35[left1]',
}
start_display_names = {
    "king's_pass": "King's Pass",
    "stag_nest": "Stag Nest",
    "west_crossroads": "West Crossroads",
    "east_crossroads": "East Crossroads",
    "ancestral_mound": "Ancestral Mound",
    "west_fog_canyon": "West Fog Canyon",
    "east_fog_canyon": "East Fog Canyon",
    "queen's_station": "Queen's Station",
    "fungal_wastes": "Fungal Wastes",
    "greenpath": "Greenpath",
    "lower_greenpath": "Lower Greenpath",
    "west_blue_lake": "West Blue Lake",
    "city_storerooms": "City Storerooms",
    "king's_station": "King's Station",
    "outside_colosseum": "Outside Colosseum",
    "crystallized_mound": "Crystallized Mound",
}''',
        "hk/ExtractedData.py starts",
    )
    ed_p.write_text(ed_text, encoding="utf-8")

    opt_p = hk_dst / "Options.py"
    opt_text = opt_p.read_text(encoding="utf-8")
    opt_text = must_replace(
        opt_text,
        '    "__doc__": "Choose your start location. "\n'
        '               "This is currently only locked to King\'s Pass.",',
        '    "__doc__": "Choose your Hollow Knight starting location. "\n'
        '               "In combo runs, Silksong (Pharloom) unlocks once you can reach Dirtmouth.",\n'
        '    "default": 0,',
        "hk/Options.py StartLocation doc",
    )
    opt_p.write_text(opt_text, encoding="utf-8")

    # 2. Rewrite hk/__init__.py
    init_p = hk_dst / "__init__.py"
    text = init_p.read_text(encoding="utf-8")
    text = must_replace(
        text,
        "from worlds.AutoWorld import World, LogicMixin, WebWorld",
        "from worlds.AutoWorld import LogicMixin\n"
        "from ..ids import GAME_NAME as HKSS_GAME_NAME, hk_id, hk_name, strip_hk_prefix",
        "hk/__init__.py imports",
    )
    # Remove HKWeb class (not needed when vendored)
    text = re.sub(
        r"class HKWeb\(WebWorld\):.*?(?=\nclass HKWorld)",
        "",
        text,
        flags=re.S,
    )
    text = must_replace(
        text,
        "class HKWorld(World):",
        "class HKWorld:",
        "hk/__init__.py HKWorld base",
    )
    text = must_replace(
        text,
        '    game: str = "Hollow Knight"\n'
        "    options_dataclass = HKOptions\n"
        "    options: HKOptions\n"
        "    settings: typing.ClassVar[HollowKnightSettings]\n\n"
        "    web = HKWeb()",
        "    game: str = HKSS_GAME_NAME\n"
        "    options_dataclass = HKOptions\n"
        "    options: HKOptions\n"
        "    settings: typing.ClassVar[HollowKnightSettings]",
        "hk/__init__.py HKWorld header",
    )
    text = must_replace(
        text,
        "    def __init__(self, multiworld, player):\n"
        "        super(HKWorld, self).__init__(multiworld, player)",
        "    def __init__(self, multiworld, player, parent_world=None):\n"
        "        self.multiworld = multiworld\n"
        "        self.player = player\n"
        "        self.parent_world = parent_world",
        "hk/__init__.py __init__",
    )
    text = must_replace(
        text,
        "            # if minimum > maximum, set minimum to maximum\n"
        "            mini.value = min(mini.value, maxi.value)\n"
        "            self.ranges[term] = mini.value, maxi.value",
        "            # Archipelago rolls the two YAML bounds independently. Keep both rolls.\n"
        "            mini.value, maxi.value = sorted((mini.value, maxi.value))\n"
        "            self.ranges[term] = mini.value, maxi.value",
        "hk/__init__.py price ranges",
    )
    # Reuse existing Menu region if already created
    text = must_replace(
        text,
        "        menu_region: Region = create_region(self.multiworld, self.player, 'Menu')\n"
        "        self.multiworld.regions.append(menu_region)",
        "        try:\n"
        "            menu_region = self.multiworld.get_region('Menu', self.player)\n"
        "        except KeyError:\n"
        "            menu_region = create_region(self.multiworld, self.player, 'Menu')\n"
        "            self.multiworld.regions.append(menu_region)",
        "hk/__init__.py create_regions Menu reuse",
    )
    # Vessel_Fragment-Basin check uses basename (unprefixed)
    text = must_replace(
        text,
        '                if location.name == "Vessel_Fragment-Basin":',
        '                if location.basename == "Vessel_Fragment-Basin":',
        "hk/__init__.py Vessel_Fragment-Basin",
    )
    # CostSanity walks every region of the slot, which also holds Silksong locations.
    text = must_replace(
        text,
        "            for location in region.locations:\n"
        "                if location.vanilla:\n"
        "                    continue\n"
        "                if not location.costs:",
        "            for location in region.locations:\n"
        "                if not isinstance(location, HKLocation) or location.vanilla:\n"
        "                    continue\n"
        "                if not location.costs:",
        "hk/__init__.py apply_costsanity HK locations",
    )
    # Return completion predicate instead of overwriting multiworld.completion_condition directly
    text = must_replace(
        text,
        "    def set_rules(self):\n"
        "        multiworld = self.multiworld\n"
        "        player = self.player\n"
        "        goal = self.options.Goal\n"
        "        if goal == Goal.option_hollowknight:\n"
        "            multiworld.completion_condition[player] = lambda state: _hk_can_beat_thk(state, player)\n"
        "        elif goal == Goal.option_siblings:\n"
        "            multiworld.completion_condition[player] = lambda state: _hk_siblings_ending(state, player)\n"
        "        elif goal == Goal.option_radiance:\n"
        "            multiworld.completion_condition[player] = lambda state: _hk_can_beat_radiance(state, player)\n"
        "        elif goal == Goal.option_godhome:\n"
        "            multiworld.completion_condition[player] = lambda state: state.count(\"Defeated_Pantheon_5\", player)\n"
        "        elif goal == Goal.option_godhome_flower:\n"
        "            multiworld.completion_condition[player] = lambda state: state.count(\"Godhome_Flower_Quest\", player)\n"
        "        elif goal == Goal.option_grub_hunt:\n"
        "            multiworld.completion_condition[player] = lambda state: self.can_grub_goal(state)\n"
        "        else:\n"
        "            # Any goal\n"
        "            multiworld.completion_condition[player] = lambda state: _hk_siblings_ending(state, player) and \\\n"
        "                _hk_can_beat_radiance(state, player) and state.count(\"Godhome_Flower_Quest\", player) and \\\n"
        "                self.can_grub_goal(state)\n"
        "\n"
        "        set_rules(self)",
        "    def get_completion_condition(self):\n"
        "        player = self.player\n"
        "        goal = self.options.Goal\n"
        "        if goal == Goal.option_hollowknight:\n"
        "            return lambda state: _hk_can_beat_thk(state, player)\n"
        "        if goal == Goal.option_siblings:\n"
        "            return lambda state: _hk_siblings_ending(state, player)\n"
        "        if goal == Goal.option_radiance:\n"
        "            return lambda state: _hk_can_beat_radiance(state, player)\n"
        "        if goal == Goal.option_godhome:\n"
        "            return lambda state: bool(state.count(\"Defeated_Pantheon_5\", player))\n"
        "        if goal == Goal.option_godhome_flower:\n"
        "            return lambda state: bool(state.count(\"Godhome_Flower_Quest\", player))\n"
        "        if goal == Goal.option_grub_hunt:\n"
        "            return lambda state: self.can_grub_goal(state)\n"
        "        return lambda state: (_hk_siblings_ending(state, player) and\n"
        "            _hk_can_beat_radiance(state, player) and bool(state.count(\"Godhome_Flower_Quest\", player)) and\n"
        "            self.can_grub_goal(state))\n"
        "\n"
        "    def set_rules(self):\n"
        "        set_rules(self)",
        "hk/__init__.py set_rules",
    )
    # Grub goal checks "Grub" (collected by both vanilla Grub events and randomized HK Grub items)
    # stage_pre_fill iterates over HKSS players that have HK enabled
    text = must_replace(
        text,
        '        worlds = [world for world in multiworld.get_game_worlds(cls.game) if world.options.Goal in ["any", "grub_hunt"]]\n'
        '        if worlds:\n'
        '            grubs = [item for item in multiworld.get_items() if item.name == "Grub"]',
        '        worlds = [world.hk for world in multiworld.get_game_worlds(cls.game) if getattr(world, "has_hk", False) and world.options.Goal in ["any", "grub_hunt"]]\n'
        '        if worlds:\n'
        '            grubs = [item for item in multiworld.get_items() if item.name in ("Grub", hk_name("Grub"))]',
        "hk/__init__.py stage_pre_fill worlds",
    )
    text = must_replace(
        text,
        "            for player, count in grub_count_per_player.items():\n"
        "                multiworld.worlds[player].grub_count = count\n"
        "\n"
        "            for player, grub_player_count in per_player_grubs_per_player.items():\n"
        "                if player in all_grub_players:\n"
        "                    multiworld.worlds[player].grub_player_count = grub_player_count",
        "            for player, count in grub_count_per_player.items():\n"
        "                if getattr(multiworld.worlds[player], 'has_hk', False):\n"
        "                    multiworld.worlds[player].hk.grub_count = count\n"
        "\n"
        "            for player, grub_player_count in per_player_grubs_per_player.items():\n"
        "                if player in all_grub_players and getattr(multiworld.worlds[player], 'has_hk', False):\n"
        "                    multiworld.worlds[player].hk.grub_player_count = grub_player_count",
        "hk/__init__.py stage_pre_fill grub counts",
    )
    # fill_slot_data handles shared death_link and non-HK locations without .costs
    text = must_replace(
        text,
        "from .ExtractedData import locations, starts, multi_locations, event_names, item_effects, connectors, \\\n"
        "    vanilla_shop_costs, vanilla_location_costs",
        "from .ExtractedData import locations, starts, start_display_names, multi_locations, event_names, item_effects, connectors, \\\n"
        "    vanilla_shop_costs, vanilla_location_costs",
        "hk/__init__.py import start_display_names",
    )
    text = must_replace(
        text,
        "        for option_name in hollow_knight_options:\n"
        "            option = getattr(self.options, option_name)",
        "        for option_name in hollow_knight_options:\n"
        "            option = self.options.death_link if option_name == 'DeathLink' else getattr(self.options, option_name)",
        "hk/__init__.py fill_slot_data options",
    )
    text = must_replace(
        text,
        "        # 32 bit int\n"
        '        slot_data["seed"] = self.random.randint(-2147483647, 2147483646)',
        '        options["StartLocationName"] = start_display_names.get(\n'
        '            self.options.StartLocation.current_key, "King\'s Pass"\n'
        '        )\n'
        "\n"
        "        # 32 bit int\n"
        '        slot_data["seed"] = self.random.randint(-2147483647, 2147483646)',
        "hk/__init__.py fill_slot_data StartLocationName",
    )
    text = must_replace(
        text,
        "                if location.costs:\n"
        "                    location_costs[location.name] = location.costs",
        "                if getattr(location, 'costs', None):\n"
        "                    location_costs[strip_hk_prefix(location.name)] = location.costs",
        "hk/__init__.py fill_slot_data costs",
    )
    text = must_replace(
        text,
        "    def create_vanilla_location(self, location: str, item: Item):\n"
        "        costs = self.vanilla_shop_costs.get((location, item.name))",
        "    def create_vanilla_location(self, location: str, item: Item):\n"
        "        costs = self.vanilla_shop_costs.get((location, strip_hk_prefix(item.name)))",
        "hk/__init__.py create_vanilla_location costs",
    )
    text = must_replace(
        text,
        '        slot_data["is_race"] = self.settings.disable_spoilers or self.multiworld.is_race',
        '        slot_data["is_race"] = bool(getattr(self.parent_world.settings, "disable_spoilers", False)) or self.multiworld.is_race',
        "hk/__init__.py fill_slot_data is_race",
    )
    # Trackers cannot know which split cloak side a vanilla Shade Cloak became (a random pick).
    text = must_replace(
        text,
        "        slot_data[\"is_race\"] = bool(getattr(self.parent_world.settings, \"disable_spoilers\", False)) or self.multiworld.is_race\n"
        "\n"
        "        return slot_data\n",
        "        slot_data[\"is_race\"] = bool(getattr(self.parent_world.settings, \"disable_spoilers\", False)) or self.multiworld.is_race\n"
        "\n"
        "        for location in self.multiworld.get_locations(self.player):\n"
        "            if (isinstance(location, HKLocation) and location.address is None and location.name == \"Shade_Cloak\"\n"
        "                    and location.item is not None and location.item.name.endswith(\"_Mothwing_Cloak\")):\n"
        "                slot_data[\"vanilla_shade_cloak\"] = strip_hk_prefix(location.item.name)\n"
        "\n"
        "        return slot_data\n",
        "hk/__init__.py fill_slot_data vanilla shade cloak side",
    )
    # create_item / create_location / HKItem / HKLocation prefixing & ID mapping
    text = must_replace(
        text,
        "        if multi is not None:\n"
        "            i = len(multi) + 1\n"
        "            name = f\"{name}_{i}\"",
        "        if multi is not None:\n"
        "            i = len(multi) + 1\n"
        "            name = f\"{name}_{i}\"",
        "hk/__init__.py create_location multi",
    )
    text = must_replace(
        text,
        "    def collect(self, state, item: HKItem) -> bool:\n"
        "        change = super(HKWorld, self).collect(state, item)\n"
        "        if change:\n"
        "            for effect_name, effect_value in item_effects.get(item.name, {}).items():\n"
        "                state.prog_items[item.player][effect_name] += effect_value\n"
        "            if item.name in {\"Left_Mothwing_Cloak\", \"Right_Mothwing_Cloak\"}:\n"
        "                if state.prog_items[item.player].get('RIGHTDASH', 0) and \\\n"
        "                        state.prog_items[item.player].get('LEFTDASH', 0):\n"
        "                    (state.prog_items[item.player][\"RIGHTDASH\"], state.prog_items[item.player][\"LEFTDASH\"]) = \\\n"
        "                        ([max(state.prog_items[item.player][\"RIGHTDASH\"], state.prog_items[item.player][\"LEFTDASH\"])] * 2)\n"
        "        return change\n"
        "\n"
        "    def remove(self, state, item: HKItem) -> bool:\n"
        "        change = super(HKWorld, self).remove(state, item)\n"
        "\n"
        "        if change:\n"
        "            for effect_name, effect_value in item_effects.get(item.name, {}).items():\n"
        "                if state.prog_items[item.player][effect_name] == effect_value:\n"
        "                    del state.prog_items[item.player][effect_name]\n"
        "                else:\n"
        "                    state.prog_items[item.player][effect_name] -= effect_value\n"
        "\n"
        "        return change",
        "    def collect_effects(self, state, item: Item) -> None:\n"
        "        raw_name = strip_hk_prefix(item.name)\n"
        "        for effect_name, effect_value in item_effects.get(raw_name, {}).items():\n"
        "            state.prog_items[item.player][effect_name] += effect_value\n"
        "        if raw_name in {\"Left_Mothwing_Cloak\", \"Right_Mothwing_Cloak\"}:\n"
        "            if state.prog_items[item.player].get('RIGHTDASH', 0) and \\\n"
        "                    state.prog_items[item.player].get('LEFTDASH', 0):\n"
        "                (state.prog_items[item.player][\"RIGHTDASH\"], state.prog_items[item.player][\"LEFTDASH\"]) = \\\n"
        "                    ([max(state.prog_items[item.player][\"RIGHTDASH\"], state.prog_items[item.player][\"LEFTDASH\"])] * 2)\n"
        "\n"
        "    def remove_effects(self, state, item: Item) -> None:\n"
        "        raw_name = strip_hk_prefix(item.name)\n"
        "        for effect_name, effect_value in item_effects.get(raw_name, {}).items():\n"
        "            if state.prog_items[item.player][effect_name] == effect_value:\n"
        "                del state.prog_items[item.player][effect_name]\n"
        "            else:\n"
        "                state.prog_items[item.player][effect_name] -= effect_value",
        "hk/__init__.py collect/remove",
    )
    text = must_replace(
        text,
        "        hk_players = multiworld.get_game_players(cls.game)",
        "        hk_players = [p for p in multiworld.get_game_players(cls.game) if getattr(multiworld.worlds[p], 'has_hk', False)]\n"
        "        if not hk_players:\n"
        "            return",
        "hk/__init__.py stage_write_spoiler players",
    )
    text = text.replace(
        "hk_world: HKWorld = multiworld.worlds[player]",
        "hk_world: HKWorld = multiworld.worlds[player].hk",
    )
    text = must_replace(
        text,
        "                        if loc.costs",
        "                        if getattr(loc, 'costs', None)",
        "hk/__init__.py stage_write_spoiler costs",
    )
    # HKLocation prefixes real location names and maps code via hk_id
    text = must_replace(
        text,
        'class HKLocation(Location):\n'
        '    game: str = "Hollow Knight"',
        'class HKLocation(Location):\n'
        '    game: str = HKSS_GAME_NAME',
        "hk/__init__.py HKLocation game",
    )
    text = must_replace(
        text,
        "        self.basename = basename or name\n"
        "        super(HKLocation, self).__init__(player, name, code if code else None, parent)",
        "        self.basename = basename or name\n"
        "        mapped_name = hk_name(name) if code else name\n"
        "        mapped_code = hk_id(code) if code else None\n"
        "        super(HKLocation, self).__init__(player, mapped_name, mapped_code, parent)",
        "hk/__init__.py HKLocation __init__",
    )
    # HKItem prefixes real item names and maps code via hk_id
    text = must_replace(
        text,
        'class HKItem(Item):\n'
        '    game = "Hollow Knight"',
        'class HKItem(Item):\n'
        '    game = HKSS_GAME_NAME',
        "hk/__init__.py HKItem game",
    )
    text = must_replace(
        text,
        "        super(HKItem, self).__init__(name, classification, code if code else None, player)",
        "        mapped_name = hk_name(name) if code else name\n"
        "        mapped_code = hk_id(code) if code else None\n"
        "        super(HKItem, self).__init__(mapped_name, classification, mapped_code, player)",
        "hk/__init__.py HKItem __init__",
    )
    # Rename HKLogicMixin -> HkssHKLogicMixin
    text = must_replace(
        text,
        "class HKLogicMixin(LogicMixin):\n"
        "    multiworld: MultiWorld\n"
        "\n"
        "    def _hk_notches(self, player: int, *notches: int) -> int:\n"
        "        return sum(self.multiworld.worlds[player].charm_costs[notch] for notch in notches)\n"
        "\n"
        "    def _hk_option(self, player: int, option_name: str) -> int:\n"
        "        return getattr(self.multiworld.worlds[player].options, option_name).value\n"
        "\n"
        "    def _hk_start(self, player, start_location: str) -> bool:\n"
        "        return self.multiworld.worlds[player].options.StartLocation == start_location",
        "class HkssHKLogicMixin(LogicMixin):\n"
        "    multiworld: MultiWorld\n"
        "\n"
        "    def _hkss_hk_notches(self, player: int, *notches: int) -> int:\n"
        "        return sum(self.multiworld.worlds[player].hk.charm_costs[notch] for notch in notches)\n"
        "\n"
        "    def _hkss_hk_option(self, player: int, option_name: str) -> int:\n"
        "        opts = self.multiworld.worlds[player].options\n"
        "        opt = opts.death_link if option_name == 'DeathLink' else getattr(opts, option_name)\n"
        "        return opt.value\n"
        "\n"
        "    def _hkss_hk_start(self, player, start_location: str) -> bool:\n"
        "        return self.multiworld.worlds[player].options.StartLocation == start_location",
        "hk/__init__.py HKLogicMixin",
    )
    init_p.write_text(text, encoding="utf-8")


def package_apworld(apworld_dir: Path, output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(output_path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        for file_path in sorted(apworld_dir.rglob("*"), key=lambda path: path.relative_to(apworld_dir).as_posix()):
            if file_path.is_dir():
                continue
            if "__pycache__" in file_path.parts or file_path.suffix in {".pyc", ".pyo"}:
                continue
            arcname = Path("hkss") / file_path.relative_to(apworld_dir)
            # Fixed timestamps: the same files always give the same archive and digest.
            info = zipfile.ZipInfo(arcname.as_posix(), (2020, 1, 1, 0, 0, 0))
            info.create_system = 3
            info.external_attr = 0o644 << 16
            data = file_path.read_bytes()
            if file_path.suffix.lower() in {".py", ".json", ".yaml", ".yml", ".md", ".txt", ".csv", ".lua"}:
                data = data.replace(b"\r\n", b"\n")
            zf.writestr(info, data, zipfile.ZIP_DEFLATED, compresslevel=9)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--hk-src", type=Path, default=DEFAULT_HK_SRC)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--vendor-only", action="store_true", help="Vendor the Hollow Knight world without zipping .apworld")
    args = parser.parse_args()

    if not args.hk_src.is_dir():
        raise SystemExit(f"Missing Hollow Knight reference world at {args.hk_src}. Run tools/fetch-references.ps1 first.")

    vendor_hk(args.hk_src, APWORLD_DIR / "hk")

    manifest = {
        "hk": {
            "upstream": "ArchipelagoMW/Archipelago (worlds/hk)",
            "commit": git_rev(args.hk_src),
            "license": "MIT",
        },
    }
    (APWORLD_DIR / "VENDORED.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    if not args.vendor_only:
        package_apworld(APWORLD_DIR, args.output)
        print(f"Built {args.output} ({args.output.stat().st_size:,} bytes)")
    else:
        print("Vendored hk into apworld/hkss/")


if __name__ == "__main__":
    main()
