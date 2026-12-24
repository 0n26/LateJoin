# Changelog

## 0.3.0 (fork by 0n26)

Configurable join zones on top of 0.2.0:

- Zone config `[Zones]` in `rebateman.latejoin.cfg`:
  `AllowInLobbyMenu=true`, `AllowInTruck=true`, `AllowInShop=true`,
  `AllowInLevel=false`, `AllowInArena=false`. Idea and approach adapted
  from Hiradpi's fork / upstream PR #7, with conservative defaults
  (level/arena joins off until live-tested). Every level change logs
  `canJoin`, the zone and the reason.
- `PunManager.SyncAllDictionaries()` before a late joiner spawns (after
  Hiradpi), reflective and null-tolerant; aims at upstream #2/#8, not yet
  verified live.
- Lobby state re-applied after `LevelGenerator.Start` (after
  Cat-NS/LateJoinFixed), so a lobby the game re-locked during generation
  reopens when the zone allows joining.
- Manifest package name changed to `LateJoinRevived` (distinct from the
  original and from Cat-NS's LateJoinFixed). Published on Thunderstore as
  **experimental/untested**: no live multiplayer test yet, early users are
  testers, bug reports with the host's `LogOutput.log` are very welcome.

## 0.2.0 (fork by 0n26)

Compatibility fixes for R.E.P.O. v0.5.4 on top of the original
[Rebateman/LateJoin](https://github.com/Rebateman/LateJoin) 0.1.2:

- Fixed `SteamManager.UnlockLobby(bool)` signature change (reflective call,
  tolerates the old parameterless signature too).
- Fixed operator-precedence bugs in `LevelGenerator.Start` and
  `PlayerAvatar.Start` hook conditions.
- Null guards for `runManagerPUN`, `CurrentRoom` and Photon cache internals.
- Independent hook installation with logging; startup API diagnostics.

## 0.1.2 and earlier (original)

See the original repository: https://github.com/Rebateman/LateJoin
