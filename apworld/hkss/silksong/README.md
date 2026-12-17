# Silksong world

The Silksong half of the `Hollow Knight x Silksong` world. It started from the world in BatAtVideoGames' [Silksong Archipelago Randomizer](https://github.com/Batatvideogames/silksong-archipelago-randomizer) (MIT, see [LICENSE](LICENSE)) and is now maintained here.

Synced with upstream commit `7692d0a` (Silksong Randomizer 0.6.1). Bring later upstream changes in with `tools/sync_silksong_upstream.py --from 7692d0a`.

Names and IDs are translated to the combined game's prefixed names by `_hkss_bridge.py` and `../ids.py`. The plugin embeds the JSON data files in this folder (see `src/HKSS.Silksong/HKSS.Silksong.csproj`).
