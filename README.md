# LateJoinRevived (fork of LateJoin)

> ## ⚠️ EXPERIMENTAL — UNTESTED IN THE LIVE GAME
>
> This is a fork of **LateJoin by Rebateman**, fixed for **R.E.P.O. v0.5.4**
> and published **before any live multiplayer test**. It compiles cleanly and
> the hooks are checked at startup, but nobody has yet verified in the real
> game that a late joiner actually lands in the truck/shop correctly.
> **Early users are testers.** If something breaks, please open an issue via
> the [bug report form](https://github.com/0n26/LateJoin/issues/new/choose)
> and attach the host's
> `BepInEx/LogOutput.log` — the `[LateJoin]` lines show exactly which step
> failed. Back up your save folder before testing, just in case.

> **This is a fork of [Rebateman/LateJoin](https://github.com/Rebateman/LateJoin)**
> by the original author **Rebateman** (nickklmao), with the original credits
> kept below. All original code is theirs; this fork carries compatibility
> fixes for current R.E.P.O. versions plus the additions credited below.
> Licensed under GPL-3.0, same as the original (see [LICENSE](LICENSE)).
>
> Additional credits: the join-zone config and the
> `PunManager.SyncAllDictionaries()` call before spawning are adapted from
> **Hiradpi**'s fork / upstream PR #7; reopening the lobby after
> `LevelGenerator.Start` is adapted from **Cat-NS**'s
> [LateJoinFixed](https://github.com/Cat-NS/LateJoinFixed).

## Fork changes

### 0.3.0 — configurable join zones

- **Zone config** (idea and approach after Hiradpi, PR #7): the host decides
  per zone whether late joiners may enter. Config file
  `BepInEx/config/rebateman.latejoin.cfg`, section `[Zones]`:

  | Option | Default | Zone |
  |---|---|---|
  | `AllowInLobbyMenu` | `true` | Lobby menu |
  | `AllowInTruck` | `true` | Truck (lobby after the shop) |
  | `AllowInShop` | `true` | Shop |
  | `AllowInLevel` | `false` | Mid-level (experimental, not live-tested) |
  | `AllowInArena` | `false` | Arena after a team wipe (experimental, not live-tested) |

  On every level change the host opens or closes the Steam lobby and the
  Photon room according to the current zone and logs
  `[LateJoin] ChangeLevel done: canJoin=..., zone=..., reason: ...`.
- **`PunManager.SyncAllDictionaries()` before a late joiner spawns**
  (after Hiradpi): aims at the state-sync and lost-upgrades-on-rejoin
  issues (upstream #2, #8). Called reflectively; if the API is missing it
  logs a warning and spawning continues. Whether it actually fixes
  upgrades on rejoin still needs a live test.
- **Lobby re-opened after `LevelGenerator.Start`** (after Cat-NS): the game
  can re-lock the lobby during level generation, so the zone config is
  re-applied afterwards.

### 0.2.0 — compatibility fixes for R.E.P.O. v0.5.4

The original was last updated in March 2025 (game ~0.1.x) and no longer
compiles/loads against current game builds. This fork fixes, minimally and
without rewriting the mod:

- `SteamManager.UnlockLobby()` gained a `bool` parameter in newer game
  versions — the call is now made reflectively and tolerates both signatures.
- Two operator-precedence bugs in the original hook conditions
  (`LevelGenerator.Start`, `PlayerAvatar.Start`) that made the
  loading-animation RPC effectively never send and let a hook run for
  non-hosts in the truck.
- Null guards around `runManagerPUN`/`photonView`, `PhotonNetwork.CurrentRoom`
  and the Photon cache internals, so a renamed internal logs a warning instead
  of crashing the level transition.
- Hooks are installed independently: a missing game method disables only that
  hook and logs `Patch target NOT FOUND` instead of killing the plugin.
- Startup API diagnostics in `BepInEx/LogOutput.log` (`[LateJoin] API check
  OK/MISSING`).
- Plugin GUID `rebateman.latejoin` is intentionally kept for compatibility
  and attribution.

## Known limitations (honest list)

Inherited from the original and **not** fixed here (see upstream issues):
voice chat for the joiner (#3), Steam invites in the lobby (#4), players
exploding after joining (#9). RPC sync (#2) and upgrades lost on rejoin
(#8) are targeted by the `SyncAllDictionaries` call but not yet verified
live. Joining mid-level or in the arena is off by default and untested;
enabling it is at your own risk.

Requires BepInExPack with `HideManagerGameObject = true` under `[Chainloader]`
in `BepInEx/config/BepInEx.cfg` on current game builds. Only the host needs
the mod.

On Thunderstore this fork uses the distinct package name `LateJoinRevived`
so it does not impersonate the original package.

## Live test checklist (host + a friend without the mod)

1. Start the game once, check `BepInEx/LogOutput.log`: all
   `[LateJoin] API check OK`, and the `[LateJoin] Zones: ...` line shows
   your config.
2. **Truck:** finish a level, go through the shop back to the truck; the log
   should show `canJoin=True, zone=Truck`. Friend joins via Steam — should
   land in the truck with you.
3. **Shop:** in the shop the log should show `canJoin=True, zone=Shop`;
   friend joins there.
4. **Level (closed by default):** on a run level the log should show
   `canJoin=False, zone=Level` and the lobby must stay closed.
5. **Rejoin/upgrades:** friend leaves and rejoins in the truck; check
   whether their upgrades/health survived, and whether the host log shows
   `SyncAllDictionaries called before player spawn`.
6. Optional, experimental: set `AllowInLevel=true`, restart, and have the
   friend join mid-level; note voice, upgrades and spawn behaviour.
7. Send the host's `LogOutput.log` plus the friend's impressions.

## Bug reports

Use the [issue forms](https://github.com/0n26/LateJoin/issues/new/choose) —
the bug report form asks for the mod/game versions, your role, the join
zone and the host's `BepInEx/LogOutput.log`, which is what makes a report
actionable. Feature ideas go through the feature request form.

---

# LateJoin
Have you ever played R.E.P.O. only to be faced with a friend who wants to join after you've started the lobby? Fret not!

## How can players late join currently?
### Truck (Lobby after the Shop)
The master client will reopen the room after you leave the shop, during the intermission where you are in the truck. Players should be able to join normally, and this mod should support other mods like [MorePlayers](https://thunderstore.io/c/repo/p/zelofi/MorePlayers/) and [REPO ServerList](https://thunderstore.io/c/repo/p/QERT2002/REPO_ServerList/) out of the box.

###  Future plans
We'll try to figure out if we can allow players to join in the shop, (and potentially even during active games, where you would end up as a spectator rather than a player). Theoretically in the case of loading the shop, loading into any level should be possible in that case, but can't be promised and if added, would need to be an experimental feature.

## How does it work?
The game treats the host as the "master client" which dictates players and how they are spawned. Because of this, we are able to change the level for the late joiner, by utilising the buffered RPCs that are provided by Photon PUN. However, doing this requires some fairly major code changes.

**Therefore, be warned, this mod may not be fully compatible with other mods, especially ones that rely on important data that is handled by the client, rather than the master client!**


## Credits
- **nickklmao** for developing the mod
- **felinusfish** for testing and debugging
- **CharlesE2** for help with development
- **R.E.P.O. Modding Server** for the moral support!
