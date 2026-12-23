# Silksong world

The Silksong half of the `Hollow Knight x Silksong` world. It started from the world in BatAtVideoGames' [Silksong Archipelago Randomizer](https://github.com/Batatvideogames/silksong-archipelago-randomizer) (MIT, see [LICENSE](LICENSE)) and is now maintained here.

Synced with upstream commit `95f6940` (Silksong Randomizer 0.7.0). Bring later upstream changes in with `tools/sync_silksong_upstream.py --from 95f6940`.

Names and IDs are translated to the combined game's prefixed names by `_hkss_bridge.py` and `../ids.py`. The plugin embeds the JSON data files in this folder (see `src/HKSS.Silksong/HKSS.Silksong.csproj`).

Every room stores the hash of `map_logic.json`, and the plugin turns the Silksong randomizer off when it differs from its own copy. The file is therefore still the 0.6.1 one, so rooms made since HKSS 0.2.0 keep working; newer rules travel in the slot data. Upstream's later version (from `e298546`, with `_group_crest_alternatives` in `requirements.py`) only stores the same rules more compactly. Take both at the next release that breaks old rooms.
