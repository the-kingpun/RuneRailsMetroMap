using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Reads speeds and track types out of Rune Rails while the game runs, so travel times follow its settings. What
    /// cannot be found, perhaps after an update of Rune Rails, keeps the value from <see cref="TrainPhysics"/>.
    /// </summary>
    internal static class RuneRailsSpeed
    {
        private const string Space = "BalrondCargoSystems.";
        private static readonly int CurrentMode = "hl_rail_speed_current_mode".GetStableHashCode();
        private static readonly int DefaultMode = "hl_rail_speed_default_mode".GetStableHashCode();
        private static readonly Dictionary<int, TrackKind> Kinds = new Dictionary<int, TrackKind>();

        public static void Clear() => Kinds.Clear();

        public static TrackKind KindOf(ZDO zdo)
        {
            int prefab = zdo.GetPrefab();
            if (!Kinds.TryGetValue(prefab, out TrackKind kind)) Kinds[prefab] = kind = ReadKind(prefab);
            // 1 is slow. A signal can change it for a while, so this is the state at the time of the scan.
            if (kind == TrackKind.SpeedBoost && zdo.GetInt(CurrentMode, zdo.GetInt(DefaultMode)) == 1) return TrackKind.SpeedSlow;
            return kind;
        }

        private static TrackKind ReadKind(int hash)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(hash);
            Component rail = prefab != null ? prefab.GetComponent("BCSRailPiece") : null;
            if (rail == null || Field(rail, "m_isSwitchRail") is true) return TrackKind.Other;
            string type = Field(rail, "m_pieceType")?.ToString();
            return type == "Speed" ? TrackKind.SpeedBoost : type == "Straight" ? TrackKind.Straight : TrackKind.Other;
        }

        public static TrainPhysics Read()
        {
            var p = new TrainPhysics();
            Type config = AccessTools.TypeByName(Space + "BCSConfig");
            Take(Setting(config, "TrainSpeedMultiplier"), ref p.SpeedMultiplier);
            Take(Setting(config, "MaximumTrainSpeed"), ref p.MaximumSpeed);
            Take(Setting(config, "SpeedRailMultiplier"), ref p.SpeedRailMultiplier);
            Take(Setting(config, "SlopeSpeedEffectsEnabled"), ref p.Slopes);
            Take(Setting(config, "StraightRunAccelerationEnabled"), ref p.StraightRun);

            GameObject cart = ZNetScene.instance.GetPrefab("RailPowerWagon_bal");
            Component train = cart != null ? cart.GetComponent("BCSTrainRuntime") : null;
            Take(Field(train, "m_baseSpeed"), ref p.BaseSpeed);
            Take(Field(train, "m_minSpeed"), ref p.MinSpeed);
            Take(Field(train, "m_speedChangeRate"), ref p.SpeedChangeRate);
            Take(Field(train, "m_speedRailMultiplierResponse"), ref p.SpeedRailResponse);
            Take(Field(train, "m_speedRailImpulseDecayRate"), ref p.ImpulseDecay);
            Take(Field(train, "m_speedRailMaxBoostExtraSpeed"), ref p.MaxBoostExtra);
            Take(Field(train, "m_speedRailMaxSlowdown"), ref p.MaxSlowdown);
            Take(Field(train, "m_straightRunRequiredMeters"), ref p.StraightRequired);
            Take(Field(train, "m_straightRunBonusPerMeter"), ref p.StraightPerMeter);
            Take(Field(train, "m_maxStraightRunBonus"), ref p.StraightMax);
            Take(Field(train, "m_straightRunResetRate"), ref p.StraightReset);
            Take(Field(train, "m_straightDirectionDotThreshold"), ref p.StraightDot);
            Take(Field(train, "m_uphillSlowdownFactor"), ref p.UphillFactor);
            Take(Field(train, "m_downhillBoostFactor"), ref p.DownhillFactor);
            Take(Field(train, "m_maxUphillNormalized"), ref p.MaxUphill);
            Take(Field(train, "m_maxDownhillNormalized"), ref p.MaxDownhill);
            Take(Field(train, "m_minSpeedMultiplierUphill"), ref p.UphillMultiplier);
            Take(Field(train, "m_maxSpeedMultiplierDownhill"), ref p.DownhillMultiplier);
            Take(Field(train, "m_slopeMomentumBuildRate"), ref p.MomentumBuild);
            Take(Field(train, "m_slopeMomentumDecayRate"), ref p.MomentumDecay);
            Take(Field(train, "m_maxSlopeMomentum"), ref p.MomentumMax);
            Take(Field(train, "m_slopeMomentumSpeedInfluence"), ref p.MomentumInfluence);
            Take(Field(train, "m_slopeMomentumDeadzone"), ref p.MomentumDeadzone);

            GameObject rail = ZNetScene.instance.GetPrefab("railtrackSpeed_bal");
            Component boost = rail != null ? rail.GetComponent("BCSRailSignalSpeedReciver") : null;
            Take(Field(boost, "m_boostImpulse"), ref p.BoostImpulse);
            Take(Field(boost, "m_slowImpulse"), ref p.SlowImpulse);
            Take(Field(boost, "m_boostSustainSeconds"), ref p.BoostSeconds);
            Take(Field(boost, "m_slowSustainSeconds"), ref p.SlowSeconds);

            if (config == null || train == null)
                Plugin.Log.LogWarning("Could not read the train speeds of Rune Rails. Travel times use its standard speeds.");
            else
                Plugin.Log.LogInfo($"Train speed {p.BaseSpeed:0.#} m/s x {p.SpeedMultiplier:0.##}, at most {p.MaximumSpeed:0.#}, speed rails x " +
                                   $"{p.SpeedRailMultiplier:0.##}, slope effects {p.Slopes}, straight run bonus {p.StraightRun}.");
            return p;
        }

        private static object Setting(Type type, string name) =>
            type?.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

        internal static object Field(Component component, string name) =>
            component != null ? component.GetType().GetField(name)?.GetValue(component) : null;

        private static void Take<T>(object value, ref T target)
        {
            if (value is T found) target = found;
        }
    }
}
