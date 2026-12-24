using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using ExitGames.Client.Photon;
using HarmonyLib;
using MonoMod.RuntimeDetour;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace LateJoin
{
    // Fork of Rebateman/LateJoin (https://github.com/Rebateman/LateJoin), GPL-3.0.
    // Original author: Rebateman (nickklmao). Compatibility fixes for
    // R.E.P.O. v0.5.4 by 0n26; zone config + SyncAllDictionaries adapted from
    // Hiradpi's fork / upstream PR #7, lobby reopening after LevelGenerator.Start
    // adapted from Cat-NS/LateJoinFixed. Plugin GUID kept for compatibility.
    [BepInPlugin("rebateman.latejoin", MOD_NAME, "0.3.0")]
    internal sealed class Entry : BaseUnityPlugin
    {
        private const string MOD_NAME = "Late Join";

        internal static readonly ManualLogSource logger = BepInEx.Logging.Logger.CreateLogSource(MOD_NAME);
        
        private static readonly FieldInfo removeFilterFieldInfo = AccessTools.Field(typeof(PhotonNetwork), "removeFilter");
        private static readonly FieldInfo keyByteSevenFieldInfo = AccessTools.Field(typeof(PhotonNetwork), "keyByteSeven");
        private static readonly FieldInfo serverCleanOptionsFieldInfo = AccessTools.Field(typeof(PhotonNetwork), "ServerCleanOptions");
        private static readonly MethodInfo raiseEventInternalMethodInfo = AccessTools.Method(typeof(PhotonNetwork), "RaiseEventInternal");

        // Zone config adapted from Hiradpi's fork (upstream PR #7), with
        // conservative defaults: level/arena joins stay off until live-tested.
        private static ConfigEntry<bool>? allowInLobbyMenu;
        private static ConfigEntry<bool>? allowInTruck;
        private static ConfigEntry<bool>? allowInShop;
        private static ConfigEntry<bool>? allowInLevel;
        private static ConfigEntry<bool>? allowInArena;

        private enum Zone { LobbyMenu, Truck, Shop, Arena, Level, Other }

        private static Zone CurrentZone()
        {
            // Arena before Level: a run level check may also match the arena.
            if (SemiFunc.RunIsLobbyMenu()) return Zone.LobbyMenu;
            if (SemiFunc.RunIsLobby()) return Zone.Truck;
            if (SemiFunc.RunIsShop()) return Zone.Shop;
            if (SemiFunc.RunIsArena()) return Zone.Arena;
            if (SemiFunc.RunIsLevel()) return Zone.Level;
            return Zone.Other;
        }

        private static bool ZoneAllowed(Zone zone) => zone switch
        {
            Zone.LobbyMenu => allowInLobbyMenu?.Value ?? true,
            Zone.Truck => allowInTruck?.Value ?? true,
            Zone.Shop => allowInShop?.Value ?? true,
            Zone.Level => allowInLevel?.Value ?? false,
            Zone.Arena => allowInArena?.Value ?? false,
            _ => false,
        };

        private static string ZoneConfigKey(Zone zone) => zone switch
        {
            Zone.LobbyMenu => "AllowInLobbyMenu",
            Zone.Truck => "AllowInTruck",
            Zone.Shop => "AllowInShop",
            Zone.Level => "AllowInLevel",
            Zone.Arena => "AllowInArena",
            _ => "(no zone)",
        };

        // Opens or closes the lobby for late joiners based on the current
        // zone and config. Host only; safe to call repeatedly.
        private static void ApplyLobbyState(string context)
        {
            if (!PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom)
                return;

            var zone = CurrentZone();
            var canJoin = ZoneAllowed(zone);
            var reason = zone == Zone.Other
                ? "not in a joinable zone"
                : $"{ZoneConfigKey(zone)}={(canJoin ? "true" : "false")} in config";

            SetLobbyOpen(canJoin);
            if (PhotonNetwork.CurrentRoom != null)
                PhotonNetwork.CurrentRoom.IsOpen = canJoin;

            logger.LogInfo($"[LateJoin] {context}: canJoin={canJoin}, zone={zone}, reason: {reason}");
        }

        private static void RunManager_ChangeLevelHook(Action<RunManager, bool, bool, RunManager.ChangeLevelType> orig, RunManager self, bool _completedLevel, bool _levelFailed, RunManager.ChangeLevelType _changeLevelType)
        {
            if (!PhotonNetwork.IsMasterClient)
            {
                orig.Invoke(self, _completedLevel, _levelFailed, _changeLevelType);
                return;
            }

            if (_levelFailed)
            {
                // Team wipe: the game moves to the arena. Still apply the
                // zone config afterwards so AllowInArena can take effect.
                orig.Invoke(self, _completedLevel, _levelFailed, _changeLevelType);
                ApplyLobbyState("ChangeLevel (level failed)");
                return;
            }
            
            var runManagerPUN = AccessTools.Field(typeof(RunManager), "runManagerPUN")?.GetValue(self);
            var runManagerPhotonView = runManagerPUN == null
                ? null
                : AccessTools.Field(typeof(RunManagerPUN), "photonView")?.GetValue(runManagerPUN) as PhotonView;

            if (runManagerPhotonView != null)
                PhotonNetwork.RemoveBufferedRPCs(runManagerPhotonView.ViewID);
            else
                logger.LogWarning("[LateJoin] runManagerPUN/photonView not found; buffered RPCs not cleared.");

            foreach (var photonView in FindObjectsOfType<PhotonView>())
            {
                if (photonView.gameObject.scene.buildIndex == -1)
                    continue;
                
                ClearPhotonCache(photonView);
            }
            
            orig.Invoke(self, _completedLevel, false, _changeLevelType);

            ApplyLobbyState("ChangeLevel done");
        }

        // Adapted from Hiradpi's fork (upstream PR #7): sync the host's state
        // dictionaries before a late joiner spawns, aiming at the RPC-sync
        // (#2) and lost-upgrades-on-rejoin (#8) issues. Reflective and
        // null-tolerant so a renamed API logs a warning instead of crashing.
        private static bool syncDictionariesUnavailableLogged;

        private static void SyncAllDictionaries()
        {
            try
            {
                var punManagerType = AccessTools.TypeByName("PunManager");
                var instance = punManagerType == null
                    ? null
                    : AccessTools.Field(punManagerType, "instance")?.GetValue(null)
                      ?? AccessTools.Property(punManagerType, "instance")?.GetValue(null);
                var sync = punManagerType == null
                    ? null
                    : AccessTools.Method(punManagerType, "SyncAllDictionaries", Type.EmptyTypes);

                if (instance == null || sync == null)
                {
                    if (!syncDictionariesUnavailableLogged)
                    {
                        syncDictionariesUnavailableLogged = true;
                        logger.LogWarning("[LateJoin] PunManager.SyncAllDictionaries not found; skipping dictionary sync before spawn.");
                    }
                    return;
                }

                sync.Invoke(instance, null);
                logger.LogInfo("[LateJoin] PunManager.SyncAllDictionaries called before player spawn.");
            }
            catch (Exception e)
            {
                logger.LogWarning($"[LateJoin] SyncAllDictionaries failed: {e.Message}");
            }
        }

        private static void PlayerAvatar_SpawnHook(Action<PlayerAvatar, Vector3, Quaternion> orig, PlayerAvatar self, Vector3 position, Quaternion rotation)
        {
            if ((bool) AccessTools.Field(typeof(PlayerAvatar), "spawned").GetValue(self))
                return;

            if (PhotonNetwork.IsMasterClient)
                SyncAllDictionaries();

            orig.Invoke(self, position, rotation);
        }
        
        private static void LevelGenerator_StartHook(Action<LevelGenerator> orig, LevelGenerator self)
        {
            if (PhotonNetwork.IsMasterClient && (SemiFunc.RunIsShop() || SemiFunc.RunIsLobby()))
                PhotonNetwork.RemoveBufferedRPCs(self.PhotonView.ViewID);

            orig.Invoke(self);

            // Adapted from Cat-NS/LateJoinFixed: the game may re-lock the
            // lobby during level generation, so re-apply the zone config
            // afterwards (reopens the lobby if this zone allows joining).
            ApplyLobbyState("LevelGenerator.Start done");
        }
        
        private static void PlayerAvatar_StartHook(Action<PlayerAvatar> orig, PlayerAvatar self)
        {
            orig.Invoke(self);

            if (!PhotonNetwork.IsMasterClient || !ZoneAllowed(CurrentZone()))
                return;
            
            self.photonView.RPC("LoadingLevelAnimationCompletedRPC", RpcTarget.AllBuffered);
        }

        private static bool clearCacheUnavailableLogged;

        private static void ClearPhotonCache(PhotonView photonView)
        {
            if (removeFilterFieldInfo == null || keyByteSevenFieldInfo == null ||
                serverCleanOptionsFieldInfo == null || raiseEventInternalMethodInfo == null)
            {
                if (!clearCacheUnavailableLogged)
                {
                    clearCacheUnavailableLogged = true;
                    logger.LogWarning("[LateJoin] PhotonNetwork cache internals not found; skipping cache clear (late join may sync stale RPCs).");
                }
                return;
            }

            var removeFilter = removeFilterFieldInfo.GetValue(null) as Hashtable;
            var keyByteSeven = keyByteSevenFieldInfo.GetValue(null);
            var serverCleanOptions = serverCleanOptionsFieldInfo.GetValue(null) as RaiseEventOptions;
            
            removeFilter![keyByteSeven] = photonView.InstantiationId;
            serverCleanOptions!.CachingOption = EventCaching.RemoveFromRoomCache;
            raiseEventInternalMethodInfo.Invoke(null, [(byte) 202, removeFilter, serverCleanOptions, SendOptions.SendReliable]);
        }
        
        private static void SetLobbyOpen(bool open)
        {
            try
            {
                var steam = SteamManager.instance;
                if (steam == null)
                {
                    logger.LogWarning("[LateJoin] SteamManager.instance is null; lobby lock state unchanged.");
                    return;
                }

                // R.E.P.O. 0.4+/0.5.x: UnlockLobby(bool _open). Older builds: UnlockLobby().
                var unlock = AccessTools.Method(typeof(SteamManager), "UnlockLobby", new[] { typeof(bool) })
                             ?? AccessTools.Method(typeof(SteamManager), "UnlockLobby", Type.EmptyTypes);
                var lockMethod = AccessTools.Method(typeof(SteamManager), "LockLobby", Type.EmptyTypes);

                if (open)
                    unlock?.Invoke(steam, unlock.GetParameters().Length == 1 ? new object[] { true } : null);
                else
                    lockMethod?.Invoke(steam, null);
            }
            catch (Exception e)
            {
                logger.LogWarning($"[LateJoin] Failed to {(open ? "unlock" : "lock")} Steam lobby: {e.Message}");
            }
        }

        private static void CheckApi(string label, object? member)
            => logger.LogInfo($"[LateJoin] API check {(member != null ? "OK" : "MISSING")}: {label}");

        private void InstallHook(string label, Type type, string method, Delegate hook)
        {
            try
            {
                var target = AccessTools.Method(type, method);
                if (target == null)
                {
                    logger.LogError($"[LateJoin] Patch target NOT FOUND: {label}; this hook is disabled, the rest still load.");
                    return;
                }
                new Hook(target, hook);
                logger.LogInfo($"[LateJoin] Hooked {label}");
            }
            catch (Exception e)
            {
                logger.LogError($"[LateJoin] Failed to hook {label}: {e.Message}");
            }
        }

        private void Awake()
        {
            // Zone config adapted from Hiradpi's fork (upstream PR #7).
            allowInLobbyMenu = Config.Bind("Zones", "AllowInLobbyMenu", true,
                "Allow players to join while the team is in the lobby menu.");
            allowInTruck = Config.Bind("Zones", "AllowInTruck", true,
                "Allow players to join while the team is in the truck (lobby after the shop).");
            allowInShop = Config.Bind("Zones", "AllowInShop", true,
                "Allow players to join while the team is in the shop.");
            allowInLevel = Config.Bind("Zones", "AllowInLevel", false,
                "Allow players to join mid-level. Experimental and not live-tested; known upstream issues (voice, upgrades, exploding spawns) may hit the joiner.");
            allowInArena = Config.Bind("Zones", "AllowInArena", false,
                "Allow players to join while the team is in the arena after a wipe. Experimental and not live-tested.");

            logger.LogInfo("[LateJoin] Fork of Rebateman/LateJoin, compatibility fixes for R.E.P.O. v0.5.4.");
            logger.LogInfo($"[LateJoin] Zones: AllowInLobbyMenu={allowInLobbyMenu.Value}, AllowInTruck={allowInTruck.Value}, AllowInShop={allowInShop.Value}, AllowInLevel={allowInLevel.Value}, AllowInArena={allowInArena.Value}");
            CheckApi("RunManager.ChangeLevel", AccessTools.Method(typeof(RunManager), "ChangeLevel"));
            CheckApi("RunManager.runManagerPUN", AccessTools.Field(typeof(RunManager), "runManagerPUN"));
            CheckApi("PlayerAvatar.Spawn", AccessTools.Method(typeof(PlayerAvatar), "Spawn"));
            CheckApi("PlayerAvatar.spawned", AccessTools.Field(typeof(PlayerAvatar), "spawned"));
            CheckApi("LevelGenerator.Start", AccessTools.Method(typeof(LevelGenerator), "Start"));
            CheckApi("SteamManager.UnlockLobby(bool)", AccessTools.Method(typeof(SteamManager), "UnlockLobby", new[] { typeof(bool) }));
            CheckApi("SteamManager.LockLobby", AccessTools.Method(typeof(SteamManager), "LockLobby", Type.EmptyTypes));
            CheckApi("SemiFunc.RunIsLobby", AccessTools.Method(typeof(SemiFunc), "RunIsLobby", Type.EmptyTypes));
            CheckApi("SemiFunc.RunIsLobbyMenu", AccessTools.Method(typeof(SemiFunc), "RunIsLobbyMenu", Type.EmptyTypes));
            CheckApi("SemiFunc.RunIsShop", AccessTools.Method(typeof(SemiFunc), "RunIsShop", Type.EmptyTypes));
            CheckApi("SemiFunc.RunIsLevel", AccessTools.Method(typeof(SemiFunc), "RunIsLevel", Type.EmptyTypes));
            CheckApi("SemiFunc.RunIsArena", AccessTools.Method(typeof(SemiFunc), "RunIsArena", Type.EmptyTypes));
            var punManagerType = AccessTools.TypeByName("PunManager");
            CheckApi("PunManager", punManagerType);
            CheckApi("PunManager.SyncAllDictionaries",
                punManagerType == null ? null : AccessTools.Method(punManagerType, "SyncAllDictionaries", Type.EmptyTypes));
            CheckApi("PhotonNetwork.removeFilter", removeFilterFieldInfo);
            CheckApi("PhotonNetwork.RaiseEventInternal", raiseEventInternalMethodInfo);

            InstallHook("RunManager.ChangeLevel", typeof(RunManager), "ChangeLevel",
                new Action<Action<RunManager, bool, bool, RunManager.ChangeLevelType>, RunManager, bool, bool, RunManager.ChangeLevelType>(RunManager_ChangeLevelHook));
            InstallHook("PlayerAvatar.Spawn", typeof(PlayerAvatar), "Spawn",
                new Action<Action<PlayerAvatar, Vector3, Quaternion>, PlayerAvatar, Vector3, Quaternion>(PlayerAvatar_SpawnHook));
            InstallHook("LevelGenerator.Start", typeof(LevelGenerator), "Start",
                new Action<Action<LevelGenerator>, LevelGenerator>(LevelGenerator_StartHook));
            InstallHook("PlayerAvatar.Start", typeof(PlayerAvatar), "Start",
                new Action<Action<PlayerAvatar>, PlayerAvatar>(PlayerAvatar_StartHook));
            
            // Since we're not currently loading anything but the shop,
            // hooks below are unnecessary at the moment.
            
            /* logger.LogDebug("Hooking `PlayerAvatar.OnDestroy`");
            new Hook(AccessTools.Method(typeof(PlayerAvatar), "OnDestroy"), PlayerAvatar_OnDestroyHook); */
        }
    }
}





/* private static void PlayerAvatar_OnDestroyHook(Action<PlayerAvatar> orig, PlayerAvatar self)
        {
            orig.Invoke(self);

            if (!PhotonNetwork.IsMasterClient || !SemiFunc.RunIsLobby()) // && !SemiFunc.RunIsShop()
                return;

            foreach (var photonView in FindObjectsOfType<PhotonView>())
            {
                if (photonView?.transform.parent && photonView.transform.parent.name is not "Enemies")
                    continue;

                ClearPhotonCache(photonView);
            }
        }*/
