# Development

Read [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) first. This file covers the local setup, tools, and conventions.

## Layout

| Path | Contents |
|---|---|
| `docs/` | Architecture and design notes |
| `site/` | GitHub Pages player hub (static, no build step) |
| `tools/` | Publication checker, reference fetcher, decompiler wrapper, save backup |
| `local/` | Ignored: reference checkouts, decompiled code, extracted assets, save backups |
| `src/`, `tests/` | Plugins, shared code and tests, see the architecture's [layout](docs/ARCHITECTURE.md#2-one-codebase-shared-as-far-as-possible) |
| `launcher/` | HKSS Launcher (Tauri 2) |
| `apworld/hkss/` | Combined Archipelago world (`silksong/` is HKSS source; `hk/` is vendored from Archipelago at build time) |

## Requirements

- Windows 10/11 with both games installed through Steam.
- .NET 10 SDK (plugins and tests), Python 3.12+ (world and tools), Node 22+, Rust stable and the Visual Studio C++ build tools (launcher).
- Archipelago 0.6.8 or newer.
- `ilspycmd` for decompiling. Set `ILSPYCMD_PATH` if it is not at the default path in `tools/decompile.ps1`.
- Python packages for asset work: `UnityPy`, `Pillow`.

## First-time setup

```powershell
git config core.hooksPath .githooks
pwsh tools/fetch-references.ps1
pwsh tools/backup-saves.ps1
```

`fetch-references.ps1` clones the upstream projects we port from into `local/reference/`: the Hollow Knight Archipelago client, ItemChanger, RandomizerMod, RandomizerCore, MenuChanger, Benchwarp, the HK Modding API (to see which hooks we must rebuild), BatAtVideoGames' Silksong Archipelago Randomizer, and Archipelago 0.6.8's `worlds/hk`.

## Building and running

```powershell
dotnet test tests/HKSS.Core.Tests
python tools/build_apworld.py                # vendors worlds/hk and builds dist/hkss.apworld
python tools/test_apworld.py                 # verifies IDs, archive, solo and multiworld generation on AP 0.6.8 (cases run in parallel; --jobs N, --only <case,...>)
python tools/export_cross_game_areas.py      # sealable areas and their scenes (apworld/hkss/cross_game_areas.json); --check verifies
python tools/export_sea_of_sorrow.py         # Sea of Sorrow pickups, shop rows and fishing spots from the Silksong install
python tools/sync_silksong_upstream.py --from <commit> --out C:/t/sync   # merge newer upstream Silksong world and plugin changes
pwsh tools/build-payload.ps1                 # BepInEx and both plugins into local/payload
cd launcher
npm install
npm run tauri build -- --debug --no-bundle   # src-tauri/target/debug/hkss-launcher.exe
cargo test --manifest-path src-tauri/Cargo.toml
npm run release   # after tools/build-payload.ps1 -Configuration Release: NSIS installer with the payload bundled
```

`tools/fetch-deps.ps1` (called by `build-payload.ps1`) downloads the pinned BepInEx and checks its hash. Set `STEAM_COMMON` if the games are not in the default Steam library.

| Variable | Effect |
|---|---|
| `HKSS_PAYLOAD` | Mod files to use, normally `local/payload`. Overrides the payload bundled with the installed launcher. |
| `HKSS_HOME` | Replaces `%LOCALAPPDATA%\HKSS`. Use a short path for tests. |
| `HKSS_DEV_PLAY` | Starts that run slot without a click and without the travel screen; the launcher exits when it ends. |
| `HKSS_DEV_AUTOTRAVEL` | Debug plugins only: travels this many seconds after the game is ready, once the player has control. F8 travels at once. |
| `HKSS_DEV_START_IN_TOWN` | Debug plugins only: `hk`, `ss`, or `both` warps a fresh run from the tutorial scene straight to that game's town gate behind the travel screen. |
| `HKSS_DEV_COMBAT_TEST` | Debug plugins only: `1` turns on the combat display, brings the three nearest enemies next to the player and hits them a few times. Combine it with `HKSS_DEV_SCREENSHOT_DIR` to check numbers and bars. |
| `HKSS_DEV_SKIN_TEST` | Debug plugins only: `1` writes a test skin made from the game's own art into the skins folder and wears it, then takes it off and puts it back on. Sheets are inverted and single sprites get a four-colour test image (red at the top left), so a screenshot shows whether they are drawn the right way round. `panel` also opens the **Skins** tab. |
| `HKSS_DEV_MAP_BENCH_TEST` | Debug plugins only: `1`, `hollow_knight` or `silksong` unlocks the maps, adds every catalogued bench, aims the map picker at an on-screen bench and warps there. Combine it with `HKSS_DEV_MAP_BENCH_OPEN=OPEN INVENTORY MAP` to open the map without input, and with `HKSS_DEV_SCREENSHOT_DIR` for `map-aim.png` and `after-warp.png`. Added benches use the `RestBench` marker, so the test skips Silksong Bellways, which only get a respawn point once unlocked. |
| `HKSS_DEV_SCREENSHOT_DIR` | Debug plugins only: saves `<game>.png` into this folder shortly after the game becomes ready. |
| `HKSS_AP_HOST` | Overrides the Archipelago server host (accepts `host` or `host:port`) from `ap.json`. Press `F6` in game to open the connection panel. |
| `HKSS_AP_PORT` | Overrides the Archipelago server port from `ap.json`. |
| `HKSS_AP_SLOT` | Overrides the Archipelago slot name from `ap.json`. |
| `HKSS_AP_PASSWORD` | Overrides the Archipelago room password from `ap.json`. |

Run logs are in `runs/slot-<n>/logs/`: `launcher.log` has timings and memory, `<game>-player.log` is Unity's log. BepInEx logs to `games/<game>/BepInEx/LogOutput.log`.

The Archipelago panel opens with F6 by default. Under **Links & QoL**, both games share the same run-local settings in `player-options.cfg`. Auto-quill fills visited rooms where you own the area map. The check pin filter can use the game's setting, show unchecked or checked pins, or filter unchecked pins by reachability. The DeathLink shade/cocoon setting applies to incoming deaths and defaults to the room setting. Bench recovery is opt-in and can return you to a discovered bench when input is stuck during otherwise safe gameplay. The Combat section turns on damage numbers, health bars over enemies you hit and a boss health bar at the bottom of the screen. Enemies count as bosses when they have a lot of health; in Hollow Knight, any enemy whose health Godhome rescales also counts. To rebind a shortcut, select it and press the new key. Escape cancels.

The world options **Challenge Trap Count** and **Timed Challenge Trap Interval** deliver the same effects in either game. Received traps apply to the game that receives the item live. The timed interval measures active gameplay across the two games and survives travel. Double Enemy can create temporary copies of up to three nearby contact enemies. The copies can hit the player and can be defeated for practice. Only original enemies grant checks and rewards. The optional **Practice** tab is enabled by the seed. It records use in the run summary and offers room checkpoints, no-clip with a return point, damage immunity, and bench warp. Room checkpoints restore supported ordinary enemies and looping hazards along with the player. Defeated opponents and spent stalactites reappear as room-local practice copies.

**Randomize Pantheon Rewards** adds checks for clearing each of Hollow Knight's five Pantheons, independent of the slot's final goal. The check map and PopTracker group them at the Godhome entrance. **Randomize Boss Victories** adds the mapped overworld and dream boss checks. **Randomize Hall of Gods Victories** tracks mapped statues at Attuned difficulty and above. **Bench Warp Passes** adds checks and warp passes at mapped resting benches. Native resting and respawns remain available. **Directional Needle** shuffles the left, right and upward needle attacks in Silksong and starts with downward slashes available. Hollow Knight’s **Alphabet Mode** shuffles 26 letters. Choose **Spelling Bee** as the goal to complete it by collecting the unique letters in the configured phrase. On either game map, press F2 to select check details and use **Links & QoL** to choose which areas show pins. A checkout without the optional multiworld icon archive uses the ordinary fallback icons.

The **Skins** tab picks the skin for the game that is open. Skins are shared by every run and live next to the runs, in `%LOCALAPPDATA%\HKSS\skins\hollow_knight\` and `skins\silksong\`, one folder per skin. **Open skins folder** opens the right one and **Rescan** reloads the list.

On each game's first start, HKSS writes an example skin made from the player's own game files, so the folder shows the expected layout: **Crimson Knight** (the Knight's sheets recoloured red) and **Soul Hornet** (Hornet's sheets recoloured blue, as a Stitchwork pack with a `pack.json`). Each has a `README.txt` that explains where files go. `skins\examples.txt` records which games already made theirs, so a deleted example does not come back. No game art is shipped.

- Hollow Knight reads [Custom Knight](https://github.com/PrashantMohta/HollowKnight.CustomKnight) skin folders (`Knight.png`, `Sprint.png`, `Hud.png`, `Charms/` and the rest): the Knight, spells, charm effects and companions, the shade, the HUD, geo and charm icons. Custom Knight's preloaded sheets (`Cloak`, `Shriek`, `Wings` and similar), per-object swaps and inventory icons other than charms are not applied. Custom Knight skins are drawn on 1.5.78's sheets; the current build moved some sprites of the HUD and compass sheets, so HKSS moves them into place when a sheet uses the old layout. The table of moved sprites is `src/HKSS.HollowKnight/Data/legacy-layouts.json` (texture coordinates only). To regenerate it, download the 1.5.78 depot from the Steam console (`download_depot 367520 367521 4539921744901848404`), run `python tools/export_hk_legacy_layouts.py "<Steam>/steamapps/content/app_367520/depot_367521"`, then delete the download.
- Silksong reads [Patchwork](https://github.com/Ashiepaws/silksong-patchwork) and Stitchwork packs: any folder holding a `Patchwork/` or `Stitchwork/` folder (a Thunderstore archive extracted as is works), or `Sprites/` and `Spritesheets/` directly. It also reads Customizer packs: a folder per tk2d collection (`Knight/atlas0.png`, `HUD Cln/atlas0.png`), whole Unity textures in `Texture2D/` named as the game names them (the build hash may differ) and single sprites in `layered_images/`. Single tk2d sprites, whole tk2d sheets, single T2D sprites and whole T2D sheets are applied, which covers Hornet, her effects and the HUD. Sounds, videos, text, recolours, anchors and conditional sets are not.

Each game remembers its own skin in `player-options.cfg`. **Random skin at each bench** picks a different installed skin for the open game whenever the player sits on a bench.

To delete a test home, first remove each junction in `games/<game>/` with `cmd /c rmdir <link>`. A recursive delete that follows junctions would delete the Steam install.

### Travel measurements

Hollow Knight 1.5.12620 and Silksong 1.0.30000, debug build, laptop with an RTX 3060 and 16 GB of memory, windowed:

| | Start to playable | Close | Working set | Private memory |
|---|---|---|---|---|
| Hollow Knight | 7.6 to 8.7 s | 0.4 to 0.5 s | 0.7 GB | 1.3 GB |
| Silksong | 10.4 to 12.2 s | 0.6 to 0.7 s | 1.0 GB | 2.1 GB |

A new Silksong game then waits for the player's first Bind, as in normal play. The travel screen owned every sampled point of the display from the first game closing to the second being ready. Save files, Steam folders and game settings were unchanged by the tests, apart from Unity's session counters and `Player.log` rotation.

## Decompiling

```powershell
pwsh tools/decompile.ps1 -Game hk                          # whole Assembly-CSharp project
pwsh tools/decompile.ps1 -Game silksong -Type HeroController
```

Output goes to `local/decompiled/<game>/`. Set `STEAM_COMMON` if the games are not in the default Steam library.

## Reading game assets

Silksong stores most assets in Addressables bundles under `Hollow Knight Silksong_Data\StreamingAssets\aa\StandaloneWindows64`. Their headers omit the Unity version, so set it before loading them with UnityPy:

```python
import UnityPy
UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.61f1"
```

Hollow Knight's assets are in `hollow_knight_Data\resources.assets` and `sharedassets*.assets` and load without that setting. Extracted files stay in `local/`.

## Save safety

Both games keep saves under `%USERPROFILE%\AppData\LocalLow\Team Cherry\`. Other projects test against the same folders.

- Run `tools/backup-saves.ps1` before any test that can write saves. It copies both folders into `local/saves/<timestamp>/` and never writes to the live folders.
- Leave all saves outside HKSS run folders untouched, including vanilla `userN.dat`, `userN.randomizersave`, `userN.randomizerdata` and `randomizer_userN_*.dat`.
- HKSS code writes only inside its own run folders ([saves](docs/ARCHITECTURE.md#5-saves)).
- Restore by hand with both games closed, copying back only the files you changed.

## Game folders

Never put a loader or any other file in the Steam installs. Test through the launcher, which runs the games from mirror folders ([launcher](docs/ARCHITECTURE.md#6-hkss-launcher)).

## Player hub

```powershell
python -m http.server 8766 --directory site
```

Open <http://localhost:8766/>. Pushing to `main` deploys `site/` through `.github/workflows/pages.yml`. The site is a game UI: reuse the existing components (title menu with fleur cursors, ornamental rules, panels, diamond checkboxes) and colour tokens in `site/style.css` rather than adding new visual styles.

Refresh the hub catalog when shipping a world update. Use the exact `.apworld` for that release. The exporter reads the packaged world with the installed Archipelago libraries and uses the Hollow Knight reference checkout for map area labels.

```powershell
python tools/extract_map_geometry.py            # refresh data/map_geometry.json from local Steam installs
python tools/render_maps.py                     # render illustrated maps into site/assets/maps/
python tools/export_hub_data.py --apworld dist/hkss.apworld
python tools/export_hub_data.py --apworld dist/hkss.apworld --check
```

Build the PopTracker pack from the same `.apworld` and attach `dist/hkss-poptracker.zip` to the release. The pack has item grids, an area overview map per game, Archipelago auto-tracking and logic for both games. The logic engines are Lua sources in `tools/poptracker/`; the exporter adds the rule data from the world (`tools/poptracker_logic.py`). Silksong's per-slot logic arrives in the slot data when PopTracker connects.

Then check that the pack's logic still agrees with the world. The check generates seeds for several option sets and compares the pack's answers with the world's own reachability for random item sets. It needs `lupa` (`pip install lupa`):

```powershell
python tools/export_poptracker.py --apworld dist/hkss.apworld
python tools/test_poptracker_logic.py --apworld dist/hkss.apworld
```

Review and include `site/world.json` with the update. It records the world version and archive digest. In a fresh browser profile, check the setup paths, import and download a YAML, and filter the map for each game. The hub works under the project path on GitHub Pages.

The logo is `site/assets/logo.png` (1024×1024, transparent). `logo.webp` (512, used by the page), `logo-256.png` (README) and `favicon.png` (64×64) are resized from it.

## Conventions

- Branches: `feature/<task>`. Commit messages are plain, imperative and human-written; the hooks reject tool or vendor names and co-author trailers. Check PR and release text with `python tools/check_public_metadata.py --text "<text>"`.
- Release titles use `HKSS Decrypted <version>`, with the version taken from the tag without its leading `v`. Use the same title when creating or editing a release. Before publishing, run `python tools/check_public_metadata.py --release v0.1.1 "HKSS Decrypted 0.1.1"` with the actual tag and title. The Public metadata workflow checks releases on publication and edits.
- Ported files start with a comment naming the upstream repository, path, commit and license.
- Start with the smallest test that exercises a change and say what was verified.
- Update docs when commands, interfaces or behavior change.
- Keep game files, decompiled code, extracted assets, saves and build output out of Git.
