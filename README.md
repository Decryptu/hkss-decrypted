<p align="center">
  <img src="site/assets/logo-256.png" alt="HKSS Decrypted logo" width="220" />
</p>

# HKSS Decrypted

An unofficial combo randomizer and [Archipelago](https://archipelago.gg) world for *Hollow Knight* and *Hollow Knight: Silksong*. One seed spans Hallownest and Pharloom: abilities and items from either game can turn up in the other, and you travel between the two games during the run.

- [Website](https://decryptu.github.io/hkss-decrypted/)
- [Architecture](docs/ARCHITECTURE.md)
- [Development setup](DEVELOPMENT.md)
- [Host smoke test](docs/PLAYTEST.md)

## Play

First playtest release: follow the [setup checklist](https://decryptu.github.io/hkss-decrypted/setup.html) for the installer and `hkss.apworld`. Use the [YAML generator](https://decryptu.github.io/hkss-decrypted/yaml.html) to configure your slot and the [item map](https://decryptu.github.io/hkss-decrypted/map.html) to find checks and follow your run live. The tested builds are Hollow Knight 1.5.12620 and Silksong 1.1.33502 on Steam, with Windows and Archipelago 0.6.8 or newer.

- **One mod for both games** on BepInEx 5: Hollow Knight's randomizer and BatAtVideoGames' [Silksong Archipelago Randomizer](https://github.com/Batatvideogames/silksong-archipelago-randomizer) ported to the current Steam builds.
- **One Archipelago game**, `Hollow Knight x Silksong`: one YAML and one slot covering both games, with single-game modes.
- **HKSS Launcher**: runs modded copies of both games (your Steam installs stay vanilla), keeps each run's saves apart, travels between games behind a loading screen, and exports bug reports.
- **Benchwarp** in both games: `F7` lists your discovered benches by sub-zone. On the in-game map, each discovered bench gets a ring. Point at one to see its sub-zone and name, then press `F7`, click, or press R3 to warp there.
- **Check map** in both games. `F2` selects a pin for details. With map logic active, `F3` points toward the nearest visible reachable check, giving priority to checks already hinted as progression. Where the route is mapped, it shows the next exit in Hollow Knight or the next room in Silksong using the seed's entrance layout.
- **Skins**: Custom Knight skins for the Knight and Patchwork, Stitchwork or Customizer packs for Hornet, chosen in the `F6` **Skins** tab, with an option for a random skin at each bench.

## Credits & license

Built on the work of the Hollow Knight randomizer and Archipelago communities and on BatAtVideoGames' Silksong Archipelago Randomizer. See [NOTICE.md](NOTICE.md).

Unofficial fan project. Not affiliated with Team Cherry. Distributed under the [MIT License](LICENSE); code ported from LGPL-2.1 projects keeps that license.
