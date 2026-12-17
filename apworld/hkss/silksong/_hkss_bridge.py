"""Bridge helpers between vendored Silksong logic and HKSS prefixed names/IDs."""

from ..ids import GAME_NAME as HKSS_GAME_NAME, ss_id, ss_name, strip_ss_prefix

def ss_get_location(multiworld, name: str, player: int):
    try:
        return multiworld.get_location(ss_name(name), player)
    except KeyError:
        return multiworld.get_location(name, player)

def ss_worlds(multiworld, game: str = HKSS_GAME_NAME):
    return [w for w in multiworld.get_game_worlds(game) if getattr(w, 'has_silksong', False)]
