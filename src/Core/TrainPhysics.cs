using System;

namespace RuneRailsMetroMap.Core
{
    /// <summary>What a track piece does to the speed of a train.</summary>
    public enum TrackKind
    {
        /// <summary>Curves, slopes, switches, stops and so on: no bonus for running straight.</summary>
        Other,
        Straight,
        SpeedBoost,
        SpeedSlow
    }

    /// <summary>A train on its way: everything that Rune Rails remembers from one moment to the next.</summary>
    public struct Ride
    {
        public float Seconds;
        public float Speed;
        public float RailMultiplier, Impulse, ImpulseLeft;
        public float Momentum;
        public float StraightDistance, StraightBonus;
        public bool HasForward;
        public P3 Forward;
        /// <summary>The track piece the train is on.</summary>
        public int Piece;
    }

    /// <summary>
    /// Follows the speed rules of Rune Rails (BCSTrainRuntime, version 1.1.2) step by step, because the speed at one
    /// spot depends on what came before it: straight track, slopes and speed rails all have an effect that lasts. The
    /// values are the ones Rune Rails ships with; the game side replaces them by the real ones.
    /// </summary>
    public sealed class TrainPhysics
    {
        /// <summary>Seconds per step. Rune Rails uses 0.02; this is much faster and within about one percent.</summary>
        private const float Step = 0.05f;

        // Settings of Rune Rails.
        public float SpeedMultiplier = 1f, MaximumSpeed = 16f, SpeedRailMultiplier = 1.75f;
        public bool Slopes = true, StraightRun = true;

        // Values of the power cart.
        public float BaseSpeed = 8f, MinSpeed = 4f, SpeedChangeRate = 2f;
        public float SpeedRailResponse = 6f, ImpulseDecay = 8f, MaxBoostExtra = 14f, MaxSlowdown = 6f;
        public float StraightRequired = 4f, StraightPerMeter = 0.35f, StraightMax = 4f, StraightReset = 8f, StraightDot = 0.985f;
        public float UphillFactor = 1.2f, DownhillFactor = 1f, MaxUphill = 0.3f, MaxDownhill = 0.3f;
        public float UphillMultiplier = 0.8f, DownhillMultiplier = 1.5f;
        public float MomentumBuild = 1.35f, MomentumDecay = 0.55f, MomentumMax = 1.5f, MomentumInfluence = 1f, MomentumDeadzone = 0.01f;

        // Values of the speed rail.
        public float BoostImpulse = 8f, SlowImpulse = -5f, BoostSeconds = 1.25f, SlowSeconds = 1f;

        private float Lowest => Clamp(MinSpeed * SpeedMultiplier, 0.05f, MaximumSpeed);
        private float Cruise => Clamp(BaseSpeed * SpeedMultiplier, Lowest, MaximumSpeed);

        /// <summary>A train that sets off. In Rune Rails it has its cruising speed at once.</summary>
        public Ride Start() => new Ride { Speed = Cruise, RailMultiplier = 1f, Piece = -1 };

        /// <summary>Moves the train along a straight stretch of one track piece.</summary>
        /// <param name="direction">Direction of travel, with a length of 1.</param>
        public void Move(ref Ride r, float distance, P3 direction, TrackKind kind, int piece)
        {
            if (piece != r.Piece)
            {
                // Not for the piece the train starts on.
                if (r.Piece >= 0 && (kind == TrackKind.SpeedBoost || kind == TrackKind.SpeedSlow)) EnterSpeedRail(ref r, kind);
                r.Piece = piece;
            }
            while (distance > 1e-4f)
            {
                float time = Math.Min(Step, distance / r.Speed);
                ChangeSpeed(ref r, time, direction.Y, kind);
                float way = Math.Min(distance, r.Speed * time);
                time = way / r.Speed;
                distance -= way;
                r.Seconds += time;
                if (r.ImpulseLeft > 0f) r.ImpulseLeft -= time;
                RunStraight(ref r, way, time, direction, kind);
            }
        }

        private void EnterSpeedRail(ref Ride r, TrackKind kind)
        {
            r.Impulse = kind == TrackKind.SpeedBoost ? BoostImpulse : SlowImpulse;
            r.ImpulseLeft = kind == TrackKind.SpeedBoost ? BoostSeconds : SlowSeconds;
            r.Speed = Clamp(r.Speed + r.Impulse, Lowest, MaximumSpeed);
        }

        private void ChangeSpeed(ref Ride r, float time, float slope, TrackKind kind)
        {
            if (r.ImpulseLeft <= 0f) r.Impulse = Towards(r.Impulse, 0f, ImpulseDecay * time);
            bool speedRail = kind == TrackKind.SpeedBoost || kind == TrackKind.SpeedSlow;
            r.RailMultiplier = Towards(r.RailMultiplier, speedRail ? SpeedRailMultiplier : 1f, SpeedRailResponse * time);

            float target = Cruise;
            if (Slopes)
            {
                float up = Clamp(slope / MaxUphill, 0f, 1f), down = Clamp(-slope / MaxDownhill, 0f, 1f);
                target *= 1f + (UphillMultiplier - 1f) * Clamp(up * UphillFactor, 0f, 1f) +
                          (DownhillMultiplier - 1f) * Clamp(down * DownhillFactor, 0f, 1f);
                if (Math.Abs(slope) <= MomentumDeadzone) r.Momentum = Towards(r.Momentum, 0f, MomentumDecay * time);
                else r.Momentum = Towards(r.Momentum, slope < 0f ? MomentumMax : -MomentumMax, (up + down) * MomentumBuild * time);
                target += r.Momentum * MomentumInfluence;
            }
            if (StraightRun) target += r.StraightBonus;
            target = target * r.RailMultiplier + r.Impulse;

            float low = Math.Max(0.05f, Lowest - MaxSlowdown), high = MaximumSpeed + MaxBoostExtra;
            float rate = Math.Max(SpeedChangeRate, r.Impulse > 0f ? r.Impulse * 6f : -r.Impulse * 8f);
            r.Speed = Clamp(Towards(r.Speed, Clamp(target, low, high), rate * time), low, high);
        }

        private void RunStraight(ref Ride r, float way, float time, P3 forward, TrackKind kind)
        {
            if (!StraightRun) return;
            bool bent = r.HasForward && r.Forward.X * forward.X + r.Forward.Y * forward.Y + r.Forward.Z * forward.Z < StraightDot;
            if (kind == TrackKind.Other || bent)
            {
                r.StraightDistance = 0f;
                r.HasForward = false;
                r.StraightBonus = Towards(r.StraightBonus, 0f, StraightReset * time);
                return;
            }
            r.HasForward = true;
            r.Forward = forward;
            r.StraightDistance += way;
            float bonus = Clamp((r.StraightDistance - StraightRequired) * StraightPerMeter, 0f, StraightMax);
            r.StraightBonus = Towards(r.StraightBonus, bonus, SpeedChangeRate * time);
        }

        private static float Clamp(float v, float low, float high) => v < low ? low : v > high ? high : v;

        private static float Towards(float from, float to, float step) =>
            Math.Abs(to - from) <= step ? to : from + (to > from ? step : -step);
    }

    public static class TravelTime
    {
        /// <summary>A rounded time, because the real one also depends on stops and other trains.</summary>
        public static string Format(float seconds)
        {
            if (seconds < 57.5f) return Math.Max(5, (int)Math.Round(seconds / 5f) * 5) + "s";
            if (seconds >= 595f) return (int)Math.Round(seconds / 60f) + "m";
            int tens = Math.Max(6, (int)Math.Round(seconds / 10f));
            return tens / 6 + "m" + (tens % 6 > 0 ? " " + tens % 6 * 10 + "s" : "");
        }
    }
}
