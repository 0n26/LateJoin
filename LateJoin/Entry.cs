using System;
using System.Reflection;
using BepInEx;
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
    // Original author: Rebateman (nickklmao). This fork only fixes compatibility
    // with R.E.P.O. v0.5.4; the plugin GUID is kept for compatibility.
    [BepInPlugin("rebateman.latejoin", MOD_NAME, "0.2.0")]
    internal sealed class Entry : BaseUnityPlugin
    {
        private const string MOD_NAME = "Late Join";

        internal static readonly ManualLogSource logger = BepInEx.Logging.Logger.CreateLogSource(MOD_NAME);
        
        private static readonly FieldInfo removeFilterFieldInfo = AccessTools.Field(typeof(PhotonNetwork), "removeFilter");
        private static readonly FieldInfo keyByteSevenFieldInfo = AccessTools.Field(typeof(PhotonNetwork), "keyByteSeven");
        private static readonly FieldInfo serverCleanOptionsFieldInfo = AccessTools.Field(typeof(PhotonNetwork), "ServerCleanOptions");
        private static readonly MethodInfo raiseEventInternalMethodInfo = AccessTools.Method(typeof(PhotonNetwork), "RaiseEventInternal");
        
        private static void RunManager_ChangeLevelHook(Action<RunManager, bool, bool, RunManager.ChangeLevelType> orig, RunManager self, bool _completedLevel, bool _levelFailed, RunManager.ChangeLevelType _changeLevelType)
        {
            if (_levelFailed || !PhotonNetwork.IsMasterClient)
            {
                orig.Invoke(self, _completedLevel, _levelFailed, _changeLevelType);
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
            
            var canJoin = SemiFunc.RunIsLobbyMenu() || SemiFunc.RunIsLobby(); // SemiFunc.RunIsShop()
            
            SetLobbyOpen(canJoin);

            if (PhotonNetwork.CurrentRoom != null)
                PhotonNetwork.CurrentRoom.IsOpen = canJoin;

            logger.LogInfo($"[LateJoin] ChangeLevel done: canJoin={canJoin} (lobbyMenu={SemiFunc.RunIsLobbyMenu()}, truck={SemiFunc.RunIsLobby()}, shop={SemiFunc.RunIsShop()})");
        }

        private static void PlayerAvatar_SpawnHook(Action<PlayerAvatar, Vector3, Quaternion> orig, PlayerAvatar self, Vector3 position, Quaternion rotation)
        {
            if ((bool) AccessTools.Field(typeof(PlayerAvatar), "spawned").GetValue(self))
                return;
            
            orig.Invoke(self, position, rotation);
        }
        
        private static void LevelGenerator_StartHook(Action<LevelGenerator> orig, LevelGenerator self)
        {
            if (PhotonNetwork.IsMasterClient && (SemiFunc.RunIsShop() || SemiFunc.RunIsLobby()))
                PhotonNetwork.RemoveBufferedRPCs(self.PhotonView.ViewID);
            
            orig.Invoke(self);
        }
        
        private static void PlayerAvatar_StartHook(Action<PlayerAvatar> orig, PlayerAvatar self)
        {
            orig.Invoke(self);

            if (!PhotonNetwork.IsMasterClient || (!SemiFunc.RunIsLobby() && !SemiFunc.RunIsShop()))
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
            logger.LogInfo("[LateJoin] Fork of Rebateman/LateJoin, compatibility fixes for R.E.P.O. v0.5.4.");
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
