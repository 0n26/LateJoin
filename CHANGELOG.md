# Changelog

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
