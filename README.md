# LateJoin (fork)

> **This is a fork of [Rebateman/LateJoin](https://github.com/Rebateman/LateJoin)**
> by the original author **Rebateman** (nickklmao), with the original credits
> kept below. All original code is theirs; this fork only carries compatibility
> fixes for current R.E.P.O. versions. Licensed under GPL-3.0, same as the
> original (see [LICENSE](LICENSE)).

## Fork changes (0.2.0, for R.E.P.O. v0.5.4)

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
  OK/MISSING`) and a log line on every level change showing whether the room
  was reopened for late joiners.
- Version bumped to 0.2.0. Plugin GUID `rebateman.latejoin` is intentionally
  kept for compatibility and attribution.

Known issues inherited from the original and **not** fixed here (see upstream
issues): not all RPCs sync for the joiner (#2), voice chat for the joiner
(#3), Steam invites in the lobby (#4), upgrades lost on rejoin (#8),
players exploding after joining (#9). Joining is supported in the truck
(lobby after the shop) and lobby menu, as in the original; joining mid-level
or in the shop is not promised.

Requires BepInExPack with `HideManagerGameObject = true` under `[Chainloader]`
in `BepInEx/config/BepInEx.cfg` on current game builds.

If this fork is ever published on Thunderstore it will use a distinct package
name (planned: `LateJoinFixed`) so it does not impersonate the original
package; it is not published yet.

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
