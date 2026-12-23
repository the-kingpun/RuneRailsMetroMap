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
        public const string Version = "0.3.0";
        public const string RuneRailsGuid = "balrond.astafaraios.BalrondRuneRails";

        public static ManualLogSource Log;
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);
            MapPieces.Register();
            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(Patches));
            _harmony.PatchAll(typeof(BuildTags));
        }

        private void Update()
        {
            MapNetwork.Update(Time.deltaTime);
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }

    [HarmonyPatch]
    internal static class Patches
    {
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
