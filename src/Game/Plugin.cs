using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace RuneRailsMetroMap
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    [BepInDependency(RuneRailsGuid)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "runerails.metromap";
        public const string Name = "Rune Rails Metro Map";
        public const string Version = "1.0.2";
        public const string RuneRailsGuid = "balrond.astafaraios.BalrondRuneRails";

        public static ManualLogSource Log;
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);
            Logo.Register();
            MapPieces.Register();
            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(Patches));
            _harmony.PatchAll(typeof(BuildTags));
            PatchTrains();
        }

        /// <summary>
        /// These patches reach deep into Rune Rails. An update of it may break them, and then only sending trains to a
        /// station, or the stripes on carts, are lost.
        /// </summary>
        private void PatchTrains()
        {
            var carts = new Harmony(Guid + ".carts");
            try
            {
                carts.PatchAll(typeof(CartPatches));
            }
            catch (Exception e)
            {
                carts.UnpatchSelf();
                Log.LogWarning("The stripes on carts do not work with this version of Rune Rails. " + e.Message);
            }
            var trains = new Harmony(Guid + ".trains");
            try
            {
                trains.PatchAll(typeof(TrainPatches));
                Trips.Available = true;
            }
            catch (Exception e)
            {
                trains.UnpatchSelf();
                Log.LogWarning("Sending trains to a station does not work with this version of Rune Rails. " + e.Message);
                return;
            }
            var brakes = new Harmony(Guid + ".brakes");
            try
            {
                brakes.PatchAll(typeof(BrakePatches));
            }
            catch (Exception e)
            {
                brakes.UnpatchSelf();
                Log.LogWarning("Smooth stops and starts do not work with this version of Rune Rails. " + e.Message);
            }
        }

        private void Update()
        {
            MapNetwork.Update(Time.deltaTime);
            Rules.Update();
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }

    [HarmonyPatch]
    internal static class Patches
    {
        // A click on a station of a Rail Map is not a punch, and one with the Cart Remote is a button of the remote.
        [HarmonyPatch(typeof(Humanoid), "StartAttack"), HarmonyPrefix]
        private static bool Click(Humanoid __instance, bool secondaryAttack, ref bool __result)
        {
            if (__instance != Player.m_localPlayer) return true;
            if (RailMapBoard.PointedAt() != null)
            {
                __result = false;
                return false;
            }
            if (!CartRemote.IsHeldBy(__instance)) return true;
            // The button press is used up.
            __result = true;
            CartRemote.Press(Player.m_localPlayer, secondaryAttack);
            return false;
        }

        [HarmonyPatch(typeof(Player), "SetControls"), HarmonyPrefix]
        private static void KeepStanding(Player __instance, ref bool crouch)
        {
            if (crouch && __instance == Player.m_localPlayer && RailMapBoard.TakesControl()) crouch = false;
        }

        [HarmonyPatch(typeof(Player), "TryPlacePiece"), HarmonyPrefix]
        private static bool MayBuild(Piece piece, ref bool __result)
        {
            if (piece == null || Rules.MayBuild(piece.gameObject.name)) return true;
            MapNetwork.ShowMessage("$rrmm_denied_build");
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(Game), "Start"), HarmonyPostfix]
        private static void GameStart() => MapNetwork.OnWorldStart();

        [HarmonyPatch(typeof(Minimap), "Start"), HarmonyPostfix]
        private static void MinimapStart(Minimap __instance) => WorldMapOverlay.Attach(__instance);

        // The game removes the icons of types that are switched off, so they cannot be clicked by accident either.
        // Its own filter settings are put back right away.
        [HarmonyPatch(typeof(Minimap), "UpdatePins"), HarmonyPrefix]
        private static void HidePins(Minimap __instance, out bool[] __state)
        {
            __state = __instance.m_visibleIconTypes;
            if (WorldMapOverlay.RailOnly && __instance.m_mode == Minimap.MapMode.Large)
                __instance.m_visibleIconTypes = new bool[__state.Length];
        }

        [HarmonyPatch(typeof(Minimap), "UpdatePins"), HarmonyFinalizer]
        private static void RestorePins(Minimap __instance, bool[] __state)
        {
            if (__state != null) __instance.m_visibleIconTypes = __state;
        }
    }
}
