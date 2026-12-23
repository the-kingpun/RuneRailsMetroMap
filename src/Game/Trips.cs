using System;
using System.Collections.Generic;
using System.Linq;
using BalrondCargoSystems;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Destination mode. A player picks a station on a Rail Map, the server works out the way for the train that stands
    /// there, and <see cref="TrainPilot"/> drives it.
    /// </summary>
    internal static class Trips
    {
        private const string RpcPlan = "RRMM_PlanTrip", RpcTrip = "RRMM_Trip", RpcTell = "RRMM_Tell";
        /// <summary>How far from the Rail Map a train may stand, in metres.</summary>
        private const float TrainDistance = 40f;

        /// <summary>False when Rune Rails is not as this mod knows it. Everything else still works then.</summary>
        public static bool Available;

        public static void Register(ZRoutedRpc rpc)
        {
            rpc.Register<ZPackage>(RpcPlan, OnPlan);
            rpc.Register<ZPackage>(RpcTrip, OnTrip);
            rpc.Register<string>(RpcTell, (_, text) => MapNetwork.ShowMessage(text));
        }

        public static void Tell(long player, string text) => ZRoutedRpc.instance.InvokeRoutedRPC(player, RpcTell, text);

        /// <summary>Names come from players, so no markup.</summary>
        public static string Safe(string name) => name.Length == 0 ? "$rrmm_station_unnamed" : name.Replace("<", "\u2039").Replace("$", "");

        /// <summary>The train the player sits in, or else the nearest one that stands near a place.</summary>
        private static List<BCSCartRoot> FindTrain(Vector3 place, out bool moving)
        {
            moving = false;
            Player player = Player.m_localPlayer;
            BCSCartRoot best = null;
            float bestDistance = TrainDistance;
            foreach (BCSCartRoot cart in BCSCartRegistry.GetAll())
            {
                if (cart == null || cart.GetNetView() == null || !cart.GetNetView().IsValid()) continue;
                bool seated = BCSCommonUtility.IsPlayerUsingChair(cart.m_chair, player);
                float distance = seated ? -1f : Vector3.Distance(cart.transform.position, place);
                if (distance > bestDistance) continue;
                if (cart.IsRunning()) { moving = true; continue; }
                if (!cart.BuildConnectedTrainChain().Any(c => c.CanBeDominantEngine())) continue;
                best = cart;
                bestDistance = distance;
            }
            return best != null ? best.BuildConnectedTrainChain().ToList() : null;
        }

        /// <summary>Whether the train near a place is already about to go to a station.</summary>
        public static bool IsDestination(Vector3 place, MapStation station) => PilotTo(place, station) != null;

        private static TrainPilot PilotTo(Vector3 place, MapStation station) =>
            FindTrain(place, out _)?.Select(TrainPilot.Of).FirstOrDefault(p => p != null && p.Route != null &&
                p.Route.Station == station.Name && Mathf.Abs(p.Route.Position.X - station.Position.X) < 1f && Mathf.Abs(p.Route.Position.Z - station.Position.Z) < 1f);

        /// <summary>A player has clicked a station on a Rail Map.</summary>
        public static void Choose(Vector3 place, MapStation station)
        {
            TrainPilot set = PilotTo(place, station);
            if (set != null)
            {
                set.RequestCancel();
                return;
            }
            List<BCSCartRoot> train = FindTrain(place, out bool moving);
            if (train == null)
            {
                MapNetwork.ShowMessage(moving ? "$rrmm_trip_moving" : "$rrmm_trip_notrain");
                return;
            }
            List<BCSCartRoot> engines = train.FindAll(c => c.CanBeDominantEngine() && TrainPilot.Of(c) != null && c.GetCurrentRailId().Length > 0);
            var package = new ZPackage();
            package.Write(station.Name);
            package.Write(station.Position.X);
            package.Write(station.Position.Z);
            package.Write(engines.Count);
            foreach (BCSCartRoot engine in engines)
            {
                package.Write(engine.GetNetView().GetZDO().m_uid);
                package.Write(engine.GetCurrentRailId());
                package.Write(engine.transform.position);
                package.Write(engine.transform.forward * (engine.ShouldMoveTowardFront() ? 1f : -1f));
                package.Write(Length(engine));
                package.Write(engine.GetApproxHalfLength());
            }
            MapNetwork.AwaitAnswer();
            ZRoutedRpc.instance.InvokeRoutedRPC(RpcPlan, package);
        }

        /// <summary>From the middle of an engine to the far end of its train.</summary>
        private static float Length(BCSCartRoot engine)
        {
            var runtime = engine.GetComponent<BCSTrainRuntime>();
            var carts = new List<BCSCartRoot>();
            runtime.BuildOrderedTrainFromActiveEngine(carts);
            float length = carts.Count > 0 ? carts[carts.Count - 1].GetApproxHalfLength() : engine.GetApproxHalfLength();
            for (int i = 1; i < carts.Count; i++) length += runtime.GetActualPairFollowDistance(carts[i - 1], carts[i]);
            return length;
        }

        // Server side

        private static void OnPlan(long sender, ZPackage package)
        {
            if (!ZNet.instance.IsServer()) return;
            var answer = new ZPackage();
            try
            {
                string name = package.ReadString();
                float x = package.ReadSingle(), z = package.ReadSingle();
                int count = Mathf.Clamp(package.ReadInt(), 0, 4);
                var ids = new List<ZDOID>();
                var engines = new List<TripStart>();
                for (int i = 0; i < count; i++)
                {
                    ids.Add(package.ReadZDOID());
                    engines.Add(new TripStart
                    {
                        Rail = package.ReadString(), Position = RailGeometry.ToP3(package.ReadVector3()),
                        Heading = RailGeometry.ToP3(package.ReadVector3()), Behind = package.ReadSingle(), Half = package.ReadSingle()
                    });
                }
                Trip trip = WorldScan.Plan(MapNetwork.Presets, name, x, z, engines, out RailMap map);
                bool ok = trip.Status == TripStatus.Ok;
                answer.Write(ok);
                if (ok)
                {
                    answer.Write(ids[trip.Engine]);
                    answer.Write(engines[trip.Engine].Rail);
                    answer.Write(trip.Route.ToString());
                }
                else answer.Write(Explain(trip, map));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not plan a trip: " + e);
                answer = new ZPackage();
                answer.Write(false);
                answer.Write("$rrmm_msg_failed");
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcTrip, answer);
        }

        private static string Explain(Trip trip, RailMap map)
        {
            if (trip.Status == TripStatus.AlreadyThere) return "$rrmm_trip_here";
            if (trip.Status == TripStatus.NoRoute) return "$rrmm_trip_noroute";
            string line = "$rrmm_trip_otherline";
            if (trip.Line >= 0)
            {
                LinePreset preset = map.Presets[trip.Line];
                line = $"<color=#{preset.Color:X6}>{Safe(preset.Name)}</color> $rrmm_trip_line";
            }
            return trip.Status == TripStatus.TransferHere
                ? "$rrmm_trip_change " + line
                : "$rrmm_trip_take " + Safe(map.Stations[trip.Station].Name) + " $rrmm_trip_andchange " + line;
        }

        // Player side

        private static void OnTrip(long sender, ZPackage package)
        {
            MapNetwork.AnswerArrived();
            if (!package.ReadBool())
            {
                MapNetwork.ShowMessage(package.ReadString());
                return;
            }
            GameObject engine = ZNetScene.instance.FindInstance(package.ReadZDOID());
            string rail = package.ReadString(), route = package.ReadString();
            TrainPilot pilot = engine != null ? engine.GetComponent<TrainPilot>() : null;
            if (pilot == null) MapNetwork.ShowMessage("$rrmm_trip_left");
            else pilot.RequestTrip(route, rail);
        }
    }
}
