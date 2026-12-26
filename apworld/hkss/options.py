"""Combined option set for Hollow Knight x Silksong.

Three layers:
1. Shared combo options (games, combo_goal, death_link)
2. Hollow Knight options (from vendored worlds/hk)
3. Silksong options (from vendored silksong)
"""

from __future__ import annotations

from dataclasses import fields, make_dataclass
from typing import get_type_hints

import Options as _Options
from Options import Choice, DeathLink, DefaultOnToggle, FreeText, NamedRange, OptionGroup, PerGameCommonOptions, Range, Toggle

from .hk.Options import hollow_knight_options
from .silksong import options as _ss_options_mod
from .silksong.options import SilksongOptions, silksong_option_groups


class Games(Choice):
    """Which games are included in this slot."""

    display_name = "Games"
    option_both = 0
    option_hollow_knight_only = 1
    option_silksong_only = 2
    default = 0


class ComboGoal(Choice):
    """How completion is determined when both games are enabled."""

    display_name = "Combo Goal"
    option_both = 0
    option_either = 1
    default = 0


class ShuffleEntrances(Choice):
    """Unified coupled entrance and room randomization across both games.

    per_game: use each game's own entrance setting.
    off: keep all entrances vanilla in both games.
    interiors: shuffle interior doorway pairs in both games.
    within_areas: shuffle coupled room transitions inside each area.
    full: shuffle coupled room transitions across each game's world.
    """

    display_name = "Shuffle Entrances"
    option_per_game = 0
    option_off = 1
    option_interiors = 2
    option_within_areas = 3
    option_full = 4
    default = 0


class ShuffleCharmsAndCrests(Choice):
    """Unified randomization for Hollow Knight Charms and Silksong Crests & Tools.

    per_game: use each game's individual option.
    off: keep Charms, Crests, and Tools vanilla.
    on: randomize Charms, Crests, and Tools into the shared item pool.
    """

    display_name = "Shuffle Charms & Crests"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleShops(Choice):
    """Unified shop price/cost randomization across both games.

    per_game: use each game's individual shop options.
    vanilla: keep shop costs and prices vanilla in both games.
    randomized: enable Hollow Knight shop Costsanity and Silksong shop price shuffling.
    """

    display_name = "Shuffle Shops"
    option_per_game = 0
    option_vanilla = 1
    option_randomized = 2
    default = 0


class ShuffleGrubsAndFleas(Choice):
    """Unified randomization for Hollow Knight Grubs and Silksong Fleas.

    per_game: use each game's individual option.
    off: keep Grubs and Fleas vanilla.
    on: randomize Grubs and Fleas into the shared item pool.
    """

    display_name = "Shuffle Grubs & Fleas"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleJournalEntries(Choice):
    """Unified randomization for Hunter's Journal entries in both games.

    per_game: use each game's individual option.
    off: keep journal entries vanilla.
    on: randomize journal entries into the shared item pool in both games.
    """

    display_name = "Shuffle Journal Entries"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleLoreTablets(Choice):
    """Unified randomization for Lore Tablets in both games.

    per_game: use each game's individual option.
    off: keep lore tablets vanilla.
    on: randomize lore tablets into the shared item pool in both games.
    """

    display_name = "Shuffle Lore Tablets"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleLevers(Choice):
    """Unified randomization for Levers in both games.

    per_game: use each game's individual lever option.
    off: keep levers as normal non-check switches.
    on: pulling levers in either game sends a check from the shared item pool.
    """

    display_name = "Shuffle Levers"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleBreakableWalls(Choice):
    """Unified randomization for Breakable Walls in both games.

    per_game: use each game's individual breakable wall option.
    off: keep breakable walls as normal non-check obstacles.
    on: breaking breakable walls in either game sends a check from the shared item pool.
    """

    display_name = "Shuffle Breakable Walls"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleGrass(Choice):
    """Unified randomization for Grass in both games.

    per_game: use each game's individual grass option.
    off: keep grass as normal scenery.
    on: cutting grass in a grass-bearing room sends a check from the shared item pool.
    """

    display_name = "Shuffle Grass"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleMaps(Choice):
    """Unified randomization for area maps in both games.

    per_game: use each game's individual option.
    off: keep Hallownest maps (Cornifer, Iselda) and Pharloom maps (Shakra) vanilla.
    on: randomize the maps of both games into the shared item pool.
    """

    display_name = "Shuffle Maps"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleFastTravel(Choice):
    """Unified randomization for fast travel in both games.

    per_game: use each game's individual options.
    off: keep Stag Stations, Bellways, and Ventricas vanilla.
    on: randomize Stag Stations (Hallownest), Bellways and Ventricas (Pharloom) into the shared item pool.

    Silksong cannot keep both Bellways and skills vanilla: with Shuffle Skills off, leave this on.
    """

    display_name = "Shuffle Fast Travel"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleMasksAndVessels(Choice):
    """Unified randomization for health and resource upgrades in both games.

    per_game: use each game's individual options.
    off: keep Mask Shards, Vessel Fragments, and Spool Fragments vanilla.
    on: randomize Mask Shards and Vessel Fragments (Hallownest), and Mask Shards and Spool Fragments
    (Pharloom) into the shared item pool.
    """

    display_name = "Shuffle Masks & Vessels/Spools"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleRelics(Choice):
    """Unified randomization for Relics in both games.

    per_game: use each game's individual option.
    off: keep Hallownest relics (Wanderer's Journals, Seals, Idols, Eggs) and Pharloom relics vanilla.
    on: randomize the relics of both games into the shared item pool.
    """

    display_name = "Shuffle Relics"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleSkills(Choice):
    """Unified randomization for skills in both games.

    per_game: use each game's individual options.
    off: keep skills vanilla.
    on: randomize Hollow Knight skills (movement, spells, nail arts, Dream Nail), and Silksong
    traversal skills and Silk Skills into the shared item pool.

    Silksong cannot keep both skills and Bellways vanilla: with Shuffle Fast Travel off, leave this on.
    """

    display_name = "Shuffle Skills"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ShuffleHeal(Choice):
    """Unified randomization for healing in both games.

    per_game: use each game's individual options.
    off: Focus (Hallownest) and Bind (Pharloom) work from the start.
    on: remove Focus and one shared Bind, and randomize them into the shared item pool.
    per_crest: like on, but Silksong adds one Bind item for each crest.
    """

    display_name = "Shuffle Heal (Focus/Bind)"
    option_per_game = 0
    option_off = 1
    option_on = 2
    option_per_crest = 3
    default = 0


class ShuffleSwim(Choice):
    """Unified randomization for swimming in both games.

    per_game: use each game's individual options.
    off: both the Knight and Hornet can swim from the start.
    on: remove the ability to swim in both games and randomize it into the shared item pool.
    With Cross-Game Items, both become one Shared Swim.
    """

    display_name = "Shuffle Swim"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class RandomizeLevers(Toggle):
    """Add Hollow Knight levers as checks in the shared item pool.

    Levers still open their normal gates or shortcuts when hit, and also send a check.
    """

    display_name = "Randomize Levers"
    default = False


class RandomizeBreakableWalls(Toggle):
    """Add Hollow Knight breakable walls and quake floors as checks in the shared item pool.

    Walls still break normally when hit, and also send a check.
    """

    display_name = "Randomize Breakable Walls"
    default = False


class RandomizeGrass(Toggle):
    """Add one check per Hollow Knight room that contains cuttable grass.

    Cutting any grass in a room sends that room's grass check.
    """

    display_name = "Randomize Grass"
    default = False


class LeverRandomization(Toggle):
    """Add Silksong levers as checks in the shared item pool.

    Levers still activate their normal gates or mechanisms when hit, and also send a check.
    """

    display_name = "Lever Randomization"
    default = False


class BreakableWallRandomization(Toggle):
    """Add Silksong breakable walls as checks in the shared item pool.

    Walls still break normally when hit, and also send a check.
    """

    display_name = "Breakable Wall Randomization"
    default = False


class GrassRandomization(Toggle):
    """Add one check per Silksong room that contains cuttable grass.

    Cutting any grass in a room sends that room's grass check.
    """

    display_name = "Grass Randomization"
    default = False


class CrossGameSeals(Range):
    """Number of areas in each game that stay sealed until you find a key ability from the other game.

    For example, Deepnest may need Silksong's Faydown Cloak, and Shellwood may need Hollow Knight's
    Mantis Claw. Doorways into a sealed area turn you back until the key has been received. The
    randomizer's logic expects the key before anything in the area. Starting areas, travel gate
    towns, early hubs, and Silksong's Act 3 areas are never sealed.

    0 turns seals off. Only used when both games are in the slot.
    """

    display_name = "Cross-Game Seals"
    range_start = 0
    range_end = 4
    default = 0


class CrossGameItems(Toggle):
    """Merge paired movement abilities into single shared items that unlock in both games.

    For example, Shared Dash grants both Mothwing Cloak (Hallownest) and Swift Step (Pharloom),
    Shared Wall Jump grants Mantis Claw and Cling Grip, Shared Double Jump grants Monarch Wings
    and Faydown Cloak, and Shared Swim grants Swim when randomized in both games. Directional
    splits are also merged when matching split options are enabled in both games.

    Off by default. Only used when both games are in the slot.
    """

    display_name = "Cross-Game Items"
    default = False


class DoubleSteelSoul(Toggle):
    """Play both games in Steel Soul mode for one combo run.

    A Steel Soul death in either Hallownest or Pharloom marks the combo run defeated across both
    games (even while the other game is closed). Both games and the launcher surface the defeat,
    and the launcher can reset the run with fresh saves in both games.

    Off by default.
    """

    display_name = "Double Steel Soul"
    default = False


class StartWithFullMaps(Toggle):
    """Start with every area map unlocked and every room already revealed in both games.

    In Hollow Knight, unlocks the map panel, Quill, all area maps, and reveals every room on the
    map from the start without needing to buy maps from Cornifer or Iselda.
    In Silksong, enables both Start With Maps and Start Fully Mapped.

    Off by default (when off, Silksong still respects its own map start options).
    """

    display_name = "Start With Full Maps"
    default = False


class ComboAutomaticCompass(Choice):
    """Always show the player's position on the map in both games, without finding or equipping a compass.

    per_game: use each game's own option.
    off: the Wayward Compass (Hallownest) and Compass (Pharloom) work as in the base games.
    on: always show the Knight and Hornet on the map.
    """

    display_name = "Automatic Compass"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class EnemyCurrencyMultiplier(Choice):
    """Multiply the Geo (Hallownest) and Rosaries (Pharloom) dropped by defeated enemies.

    per_game: use each game's own option.
    """

    display_name = "Enemy Currency Multiplier"
    option_per_game = 0
    option_x1 = 1
    option_x1_5 = 2
    option_x2 = 3
    option_x3 = 4
    option_x5 = 5
    option_x10 = 6
    default = 0


class ComboFasterDialogue(Choice):
    """Show each page of ordinary NPC dialogue at once in both games, without skipping conversations.

    per_game: use each game's own option.
    """

    display_name = "Faster Dialogue"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class EarlyDash(Choice):
    """Place the dash early in both games when skills are randomized.

    per_game: use each game's own option.
    on: place Mothwing Cloak (Hallownest) and Swift Step (Pharloom) in early locations of this world.
    With directional splits, both halves are placed early. With Cross-Game Items, the shared item is.
    """

    display_name = "Early Dash / Sprint"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class CurrencyLink(Choice):
    """Share currency with other players on your team who turn on the same link.

    per_game: use each game's own option.
    on: share Geo (GeoLink, Hallownest) and loose Rosaries (Rosary Link, Pharloom).
    Shell Shards keep their own Silksong option.
    """

    display_name = "Currency Link"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ResourceLink(Choice):
    """Share the base heal resource with other players on your team who turn on the same link.

    per_game: use each game's own option.
    on: share the base Soul vessel (SoulLink, Hallownest) and the base Spool's Silk (Silk Link, Pharloom).
    """

    display_name = "Resource Link"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class ComboKnockbackLink(Choice):
    """Share hit knockback with other players who turn on Knockback Link, in either game.

    per_game: use each game's own option.
    """

    display_name = "Knockback Link"
    option_per_game = 0
    option_off = 1
    option_on = 2
    default = 0


class StartingCurrency(NamedRange):
    """Geo (Hallownest) and Rosaries (Pharloom) you start the run with.

    per_game (-1) uses each game's own option.
    """

    display_name = "Starting Currency"
    range_start = -1
    range_end = 1000
    default = -1
    special_range_names = {"per_game": -1}


class HkAutomaticCompass(DefaultOnToggle):
    """Always show the Knight on the map without equipping the Wayward Compass."""

    display_name = "Automatic Compass"


class HkEnemyGeoMultiplier(Choice):
    """Multiply Geo dropped by defeated enemies only."""

    display_name = "Enemy Geo Multiplier"
    option_x1 = 0
    option_x1_5 = 1
    option_x2 = 2
    option_x3 = 3
    option_x5 = 4
    option_x10 = 5
    default = option_x1


class HkFasterDialogue(DefaultOnToggle):
    """Show each page of ordinary NPC dialogue at once, without skipping conversations."""

    display_name = "Faster Dialogue"


class HkEarlyDash(Toggle):
    """Place Mothwing Cloak early when skills are randomized.

    With Split Mothwing Cloak, both directions are placed early.
    """

    display_name = "Early Dash"
    default = False


class HkSoulLink(Toggle):
    """Share the base Soul vessel with other players on your team who turn on SoulLink.

    Soul Vessels stay local. A cracked vessel after death caps what you can hold.
    """

    display_name = "SoulLink"
    default = False


class HkGeoLink(Toggle):
    """Share Geo with other players on your team who turn on GeoLink.

    Geo carried by your shade leaves the shared pool until you recover it.
    """

    display_name = "GeoLink"
    default = False


class HkKnockbackLink(Toggle):
    """Share hit knockback with other players who turn on Knockback Link."""

    display_name = "Knockback Link"
    default = False


class StartingRosaries(Range):
    """Rosaries you start the run with in Pharloom."""

    display_name = "Starting Rosaries"
    range_start = 0
    range_end = 1000
    default = 0


_COMMON_FIELD_NAMES = {f.name for f in fields(PerGameCommonOptions)}

class BenchWarpPasses(Toggle):
    """Add checks for resting at catalogued benches. Their pass items unlock warping to those benches.
    Resting and normal respawns remain available before you receive a pass.
    """

    display_name = "Bench Warp Passes"


class PracticeTools(Toggle):
    """Allow the in-game practice panel with room checkpoints, no-clip, and damage immunity.
    Using it is recorded in the run summary.
    """

    display_name = "Allow Practice Tools"


class RouteObjectChecks(Toggle):
    """Add checks for cutting mapped ropes and chains, dropping the Watcher Knights chandelier, and opening mapped locks in both games."""

    display_name = "Rope and Key Door Checks"


class ChallengeTrapCount(Range):
    """Replace this many of your filler items with challenges triggered in either game.
    Challenges can dim the room, stagger the player, spill currency, weaken the weapon,
    temporarily limit regular attacks to forward slashes, or duplicate nearby contact enemies.
    """

    display_name = "Challenge Trap Count"
    range_start = 0
    range_end = 50
    default = 0


class ChallengeTrapMinutes(Range):
    """Trigger a random challenge trap at this interval in active play.
    The timer is shared across both games. Set to 0 to turn it off.
    """

    display_name = "Timed Challenge Trap Interval (Minutes)"
    range_start = 0
    range_end = 60
    default = 0


_shared_fields = [
    ("challenge_trap_minutes", ChallengeTrapMinutes),
    ("challenge_trap_count", ChallengeTrapCount),
    ("practice_tools", PracticeTools),
    ("bench_warp_passes", BenchWarpPasses),
    ("route_object_checks", RouteObjectChecks),
    ("games", Games),
    ("combo_goal", ComboGoal),
    ("death_link", DeathLink),
    ("shuffle_entrances", ShuffleEntrances),
    ("shuffle_charms_and_crests", ShuffleCharmsAndCrests),
    ("shuffle_shops", ShuffleShops),
    ("shuffle_grubs_and_fleas", ShuffleGrubsAndFleas),
    ("shuffle_journal_entries", ShuffleJournalEntries),
    ("shuffle_lore_tablets", ShuffleLoreTablets),
    ("shuffle_levers", ShuffleLevers),
    ("shuffle_breakable_walls", ShuffleBreakableWalls),
    ("shuffle_grass", ShuffleGrass),
    ("shuffle_maps", ShuffleMaps),
    ("shuffle_fast_travel", ShuffleFastTravel),
    ("shuffle_masks_and_vessels", ShuffleMasksAndVessels),
    ("shuffle_relics", ShuffleRelics),
    ("shuffle_skills", ShuffleSkills),
    ("shuffle_heal", ShuffleHeal),
    ("shuffle_swim", ShuffleSwim),
    ("cross_game_seals", CrossGameSeals),
    ("cross_game_items", CrossGameItems),
    ("double_steel_soul", DoubleSteelSoul),
    ("start_with_full_maps", StartWithFullMaps),
    ("combo_automatic_compass", ComboAutomaticCompass),
    ("enemy_currency_multiplier", EnemyCurrencyMultiplier),
    ("combo_faster_dialogue", ComboFasterDialogue),
    ("early_dash", EarlyDash),
    ("starting_currency", StartingCurrency),
    ("currency_link", CurrencyLink),
    ("resource_link", ResourceLink),
    ("combo_knockback_link", ComboKnockbackLink),
]

class HkTrapCount(Range):
    """Number of Hollow Knight filler items to replace with standalone traps
    (Geo Spill, Soul Drain, Darkness, Knockback)."""

    display_name = "Hollow Knight Trap Count"
    range_start = 0
    range_end = 50
    default = 0


class HkAlphabetMode(Toggle):
    """Shuffle 26 letters and hide each letter in Hollow Knight's English game text until you find it."""

    display_name = "Hollow Knight Alphabet Mode"


class HkSpellingBeePhrase(FreeText):
    """Find every unique letter in this phrase to complete Hollow Knight's Spelling Bee goal."""

    display_name = "Hollow Knight Spelling Bee Phrase"
    default = "Hollow Knight"


class RandomizeBossVictories(Toggle):
    """Add checks for Hollow Knight's tracked overworld and dream boss victories. Boss drops stay independent."""

    display_name = "Randomize Boss Victories"


class RandomizeGodhomeStatues(Toggle):
    """Add checks for Hall of Gods statue victories at Attuned difficulty or above, and for completing the Eternal Ordeal."""

    display_name = "Randomize Hall of Gods Victories"


class HKBossSouls(Toggle):
    """Shuffle nine Hollow Knight boss souls. Eight open arenas, and Gruz Mother's soul unlocks the fight in Crossroads."""

    display_name = "Hollow Knight Boss Souls"


class HKNpcSouls(Toggle):
    """Shuffle souls that open the interiors of the three Nailmasters, Iselda, and Sly, plus Elderbug's conversation in Dirtmouth."""

    display_name = "Hollow Knight NPC Souls"


class HKEnemySouls(Toggle):
    """Shuffle souls for mapped roaming enemies across Hallownest. Defeating a matching enemy is a check."""

    display_name = "Hollow Knight Enemy Souls"


class RandomizePantheons(Toggle):
    """Add a check for completing each of the five Godhome Pantheons. Their unlock requirements stay vanilla."""

    display_name = "Randomize Pantheon Rewards"


_hk_extra_fields = [
    ("RandomizePantheons", RandomizePantheons),
    ("HKAlphabetMode", HkAlphabetMode),
    ("HKSpellingBeePhrase", HkSpellingBeePhrase),
    ("RandomizeGodhomeStatues", RandomizeGodhomeStatues),
    ("HKBossSouls", HKBossSouls),
    ("HKNpcSouls", HKNpcSouls),
    ("HKEnemySouls", HKEnemySouls),
    ("RandomizeBossVictories", RandomizeBossVictories),
    ("RandomizeLevers", RandomizeLevers),
    ("RandomizeBreakableWalls", RandomizeBreakableWalls),
    ("RandomizeGrass", RandomizeGrass),
    ("AutomaticCompass", HkAutomaticCompass),
    ("EnemyGeoMultiplier", HkEnemyGeoMultiplier),
    ("FasterDialogue", HkFasterDialogue),
    ("EarlyDash", HkEarlyDash),
    ("SoulLink", HkSoulLink),
    ("GeoLink", HkGeoLink),
    ("KnockbackLink", HkKnockbackLink),
    ("HKTrapCount", HkTrapCount),
]

_hk_fields = [
    (name, opt_cls)
    for name, opt_cls in hollow_knight_options.items()
    if name != "DeathLink" and name not in _COMMON_FIELD_NAMES
] + _hk_extra_fields

_ss_type_hints = get_type_hints(SilksongOptions, globalns={**vars(_Options), **vars(_ss_options_mod)})

_ss_extra_fields = [
    ("lever_randomization", LeverRandomization),
    ("breakable_wall_randomization", BreakableWallRandomization),
    ("grass_randomization", GrassRandomization),
    ("starting_rosaries", StartingRosaries),
]

_ss_fields = [
    (f.name, _ss_type_hints[f.name])
    for f in fields(SilksongOptions)
    if f.name != "death_link" and f.name not in _COMMON_FIELD_NAMES
] + _ss_extra_fields

HKSSOptions = make_dataclass(
    "HKSSOptions",
    _shared_fields + _hk_fields + _ss_fields,
    bases=(PerGameCommonOptions,),
)


def _build_option_groups() -> list[OptionGroup]:
    groups: list[OptionGroup] = [
        OptionGroup(
            "Combo",
            [
                Games,
                ComboGoal,
                DeathLink,
                ShuffleEntrances,
                ShuffleCharmsAndCrests,
                ShuffleShops,
                ShuffleGrubsAndFleas,
                ShuffleJournalEntries,
                ShuffleLoreTablets,
                ShuffleLevers,
                ShuffleBreakableWalls,
                ShuffleGrass,
                ShuffleMaps,
                ShuffleFastTravel,
                ShuffleMasksAndVessels,
                ShuffleRelics,
                ShuffleSkills,
                ShuffleHeal,
                ShuffleSwim,
                CrossGameSeals,
                CrossGameItems,
                DoubleSteelSoul,
                ChallengeTrapMinutes,
                ChallengeTrapCount,
                PracticeTools,
                BenchWarpPasses,
                StartWithFullMaps,
                ComboAutomaticCompass,
                EnemyCurrencyMultiplier,
                ComboFasterDialogue,
                EarlyDash,
                StartingCurrency,
                CurrencyLink,
                ResourceLink,
                ComboKnockbackLink,
            ],
        ),
        OptionGroup(
            "Hollow Knight",
            [opt_cls for _, opt_cls in _hk_fields],
            start_collapsed=True,
        ),
    ]
    ss_extra_added = False
    for group in silksong_option_groups:
        filtered = [opt for opt in group.options if opt is not DeathLink]
        if group.name == "Randomization Options":
            filtered.extend(opt_cls for _, opt_cls in _ss_extra_fields)
            ss_extra_added = True
        if filtered:
            groups.append(
                OptionGroup(
                    f"Silksong: {group.name}",
                    filtered,
                    start_collapsed=True,
                )
            )
    if not ss_extra_added:
        groups.append(
            OptionGroup(
                "Silksong: Randomization Options",
                [opt_cls for _, opt_cls in _ss_extra_fields],
                start_collapsed=True,
            )
        )
    return groups


hkss_option_groups = _build_option_groups()
