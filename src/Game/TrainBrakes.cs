using BalrondCargoSystems;
using HarmonyLib;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Lets a train slow down before a stop and speed up after it. Rune Rails stops it from full speed, and starts it at
    /// full speed. Without anything else this takes place on the stop piece, up to its middle and from there. Slow speed
    /// rails that lead to the stop piece, or away from it, make the way longer. They do nothing else then.
    /// </summary>
    internal sealed class TrainBrakes
    {
        private const int MostPieces = 200;

        private readonly TrainPilot _pilot;
        private readonly BCSTrainRuntime _train;
        private readonly BCSCartRoot _engine;

        // Getting going: how far the train has come, and how far it is to full speed. No length yet at the very start.
        private bool _launching;
        private float _launched, _launchWay;
        // Slowing down: the piece to stop on, and where and how fast the train was when it began.
        private string _stopRail;
        private float _brakeWay, _brakeSpeed;

        public TrainBrakes(TrainPilot pilot, BCSTrainRuntime train, BCSCartRoot engine)
        {
            _pilot = pilot;
            _train = train;
            _engine = engine;
        }

        /// <summary>The train has just been started.</summary>
        public void Started()
        {
            BCSRailPiece rail = BCSRailRegistry.FindById(_engine.GetCurrentRailId());
            _launching = rail != null && rail.IsControlRail();
            _launched = _launchWay = 0f;
            _stopRail = null;
        }

        /// <summary>Sets the speed while the train starts or brakes. Returns false when Rune Rails has to do it.</summary>
        public bool Drive(float dt)
        {
            if (!Settings.SmoothStops.Value)
            {
                _launching = false;
                _stopRail = null;
                return false;
            }
            bool stops = StopAhead(out string rail, out float distance);
            if (_launching)
            {
                if (_launchWay <= 0f) _launchWay = Mathf.Max(0.1f, LaunchWay());
                else _launched += _train.m_currentSpeed * dt;
                // The next stop can be so close that it is time to brake again.
                if (_launched < _launchWay && !(stops && distance <= _launched))
                {
                    _train.m_currentSpeed = BrakeCurve.Speed(_train.GetConfiguredBaseSpeed(), _launched, _launchWay);
                    return true;
                }
                _launching = false;
            }
            if (!stops)
            {
                _stopRail = null;
                return false;
            }
            if (_stopRail != rail)
            {
                _stopRail = rail;
                _brakeWay = Mathf.Max(0.1f, distance);
                _brakeSpeed = _train.m_currentSpeed;
                // Rune Rails puts a train that is this close on the exact spot. From a slow speed that would show.
                _train.m_stopRailCenterTolerance = 0.01f;
            }
            _train.m_currentSpeed = BrakeCurve.Speed(_brakeSpeed, distance, _brakeWay);
            return true;
        }

        /// <summary>Whether a slow speed rail only makes the way to or from a stop longer now.</summary>
        public bool Extends(string rail) => Settings.SmoothStops.Value && IsSlow(BCSRailRegistry.FindById(rail)) && (_launching || StopAhead(out _, out _));

        private static bool IsSlow(BCSRailPiece rail)
        {
            if (rail == null || rail.IsSwitchRail() || rail.IsCrossroadRail()) return false;
            var speed = rail.GetComponent<BCSRailSignalSpeedReciver>();
            return speed != null && speed.enabled && speed.GetImpulse() < 0f;
        }

        /// <summary>The next stop, when the train is on its piece already or only slow speed rails lie before it.</summary>
        private bool StopAhead(out string stop, out float distance)
        {
            string id = stop = _engine.GetCurrentRailId();
            float at = _engine.GetDistanceOnRail();
            distance = 0f;
            if (_train._pendingSoftStop)
            {
                distance = Mathf.Abs(_train._pendingStopDistance - at);
                return _train._pendingStopRailId == id;
            }
            bool reversed = _engine.GetTravelReversedOnRail();
            BCSRailPiece rail = BCSRailRegistry.FindById(id);
            for (int i = 0; i < MostPieces && IsSlow(rail); i++)
            {
                if (!GoOn(ref rail, ref at, ref reversed, ref distance)) return false;
                stop = rail.GetRailId();
                if (_pilot.WillStopOn(rail, reversed, out float place))
                {
                    distance += Mathf.Abs(place - at);
                    return true;
                }
            }
            return false;
        }

        /// <summary>From here to the end of this piece, and of the slow speed rails behind it.</summary>
        private float LaunchWay()
        {
            BCSRailPiece rail = BCSRailRegistry.FindById(_engine.GetCurrentRailId());
            float at = _engine.GetDistanceOnRail(), way = 0f;
            bool reversed = _engine.GetTravelReversedOnRail();
            for (int i = 0; i < MostPieces && rail != null; i++)
            {
                if (!GoOn(ref rail, ref at, ref reversed, ref way) || !IsSlow(rail)) break;
            }
            return way;
        }

        /// <summary>
        /// Goes to the next piece of track and adds the way to it. That one has no branches: looking for the way
        /// through a switch or a crossing would set it.
        /// </summary>
        private static bool GoOn(ref BCSRailPiece rail, ref float at, ref bool reversed, ref float way)
        {
            const float over = 0.001f;
            float rest = reversed ? at : rail.GetLength() - at;
            way += rest;
            BCSRailPiece next = BCSRailRegistry.FindById(rail.GetResolvedNeighborRailId(reversed ? BCSRailNodeSide.A : BCSRailNodeSide.B));
            if (next == null || next.IsSwitchRail() || next.IsCrossroadRail()) return false;
            string id = rail.GetRailId();
            if (!BCSRailTraversalUtility.TryMoveAlongRail(ref id, ref at, rest + over, ref reversed) || id != next.GetRailId()) return false;
            rail = next;
            return true;
        }
    }

    [HarmonyPatch]
    internal static class BrakePatches
    {
        [HarmonyPatch(typeof(BCSTrainRuntime), "UpdateDynamicSpeed"), HarmonyPrefix]
        private static bool Speed(BCSTrainRuntime __instance, float dt) => !(TrainPilot.Of(__instance)?.Brakes?.Drive(dt) ?? false);

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryApplySpeedRailImpulse", typeof(string), typeof(string)), HarmonyPrefix]
        private static bool SlowRail(BCSTrainRuntime __instance, string currentRailId) => !(TrainPilot.Of(__instance)?.Brakes?.Extends(currentRailId) ?? false);
    }
}
