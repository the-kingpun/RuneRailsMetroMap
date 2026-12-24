using System;
using System.Collections.Generic;
using System.Linq;
using BalrondCargoSystems;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Destination mode. A player picks a station on a Rail Map, the server works out the way for the trains that stand
    /// there, and <see cref="TrainPilot"/> drives the best one. When the player has to change to another line, the same
    /// happens again at that station, until the chosen one is reached.
    /// </summary>
    internal static class Trips
    {
        private const string RpcPlan = "RRMM_PlanTrip", RpcTrip = "RRMM_Trip", RpcTell = "RRMM_Tell";
        /// <summary>How far from the Rail Map a train may stand, in metres. Never less than across a station.</summary>
        private const float TrainDistance = 40f;
        private const int MostTrains = 8, MostEngines = 4;

        /// <summary>How often to look out for the next train at a transfer station, in seconds, and how long to show the arrival first.</summary>
        private const float LookInterval = 1f, MessageTime = 4f;
        /// <summary>Asks again after this many seconds when the same trains are still there.</summary>
        private const float AskInterval = 30f;
        /// <summary>A player this far from the transfer station, in metres, has gone elsewhere.</summary>
        private const float GoneDistance = 150f;

        /// <summary>The rest of a trip, while the player waits for the next train.</summary>
        private sealed class Transfer
        {
            public string Station, NextLine;
            public P2 Position;
            public Vector3 Place;
            /// <summary>Changes left after the next train.</summary>
            public int Changes;
            public float Until, AskedAt = float.MinValue;
            public string AskedFor = "";
        }

        private static Transfer _transfer;
        private static float _look;

        /// <summary>False when Rune Rails is not as this mod knows it. Everything else still works then.</summary>
        public static bool Available;

        public static void Register(ZRoutedRpc rpc)
        {
            rpc.Register<ZPackage>(RpcPlan, OnPlan);
            rpc.Register<ZPackage>(RpcTrip, OnTrip);
            rpc.Register<string>(RpcTell, (_, text) => MapNetwork.ShowMessage(text));
        }

        public static void Reset() => _transfer = null;

        public static void Tell(long player, string text) => ZRoutedRpc.instance.InvokeRoutedRPC(player, RpcTell, text);

        /// <summary>Names come from players, so no markup.</summary>
        public static string Safe(string name) => name.Length == 0 ? "$rrmm_station_unnamed" : name.Replace("<", "\u2039").Replace("$", "");

        /// <summary>The trains that stand near a place. The one that the player sits in comes first, and then the nearest.</summary>
        private static List<List<BCSCartRoot>> FindTrains(Vector3 place, out bool moving)
        {
            moving = false;
            Player player = Player.m_localPlayer;
            float reach = Mathf.Max(TrainDistance, Settings.StationRadius.Value * 2f);
            var near = new List<KeyValuePair<float, BCSCartRoot>>();
            foreach (BCSCartRoot cart in BCSCartRegistry.GetAll())
            {
                if (cart == null || cart.GetNetView() == null || !cart.GetNetView().IsValid()) continue;
                bool seated = player != null && TrainPilot.SitsIn(cart, player);
                float distance = seated ? -1f : Vector3.Distance(cart.transform.position, place);
                if (distance > reach) continue;
                if (cart.IsRunning()) moving = true;
                else near.Add(new KeyValuePair<float, BCSCartRoot>(distance, cart));
            }
            var trains = new List<List<BCSCartRoot>>();
            var seen = new HashSet<BCSCartRoot>();
            foreach (var cart in near.OrderBy(n => n.Key))
            {
                if (seen.Contains(cart.Value)) continue;
                List<BCSCartRoot> train = cart.Value.BuildConnectedTrainChain().ToList();
                foreach (BCSCartRoot c in train) seen.Add(c);
                if (train.Any(c => c.CanBeDominantEngine())) trains.Add(train);
            }
            return trains;
        }

        private static List<BCSCartRoot> Engines(List<BCSCartRoot> train) =>
            train.FindAll(c => c.CanBeDominantEngine() && TrainPilot.Of(c) != null && c.GetCurrentRailId().Length > 0);

        /// <summary>Whether a train near a place is already about to go to a station.</summary>
        public static bool IsDestination(Vector3 place, MapStation station) => PilotTo(place, station.Name, station.Position) != null;

        private static TrainPilot PilotTo(Vector3 place, string station, P2 position) =>
            FindTrains(place, out _).SelectMany(t => t).Select(TrainPilot.Of).FirstOrDefault(p => p != null && p.GoesTo(station, position));

        /// <summary>A player has clicked a station on a Rail Map.</summary>
        public static void Choose(Vector3 place, MapStation station)
        {
            if (!Rules.Allows(Right.Destination)) return;
            _transfer = null;
            TrainPilot set = PilotTo(place, station.Name, station.Position);
            if (set != null)
            {
                set.RequestCancel();
                return;
            }
            List<List<BCSCartRoot>> trains = FindTrains(place, out bool moving);
            if (trains.Count == 0)
            {
                MapNetwork.ShowMessage(moving ? "$rrmm_trip_moving" : "$rrmm_trip_notrain");
                return;
            }
            MapNetwork.AwaitAnswer();
            Ask(station.Name, station.Position, trains, false, int.MaxValue);
        }

        /// <summary>The train has brought this player to its station.</summary>
        public static void Arrived(TrainRoute route)
        {
            string text = "$rrmm_trip_arrived " + Safe(route.Station);
            if (route.Changes > 0) text += "\n$rrmm_trip_change " + route.NextLine;
            MapNetwork.ShowMessage(text);
            // Leaves time to read this first.
            _look = MessageTime;
            _transfer = route.Changes == 0 ? null : new Transfer
            {
                Station = route.Final, Position = route.FinalPosition, NextLine = route.NextLine, Changes = route.Changes - 1,
                Place = new Vector3(route.Marker.X, route.Marker.Y, route.Marker.Z), Until = Time.time + Settings.TransferTimer.Value * 60f
            };
        }

        /// <summary>Looks out for the next train of a trip.</summary>
        public static void Update(float dt)
        {
            if (_transfer == null || (_look -= dt) > 0f) return;
            _look = LookInterval;
            Player player = Player.m_localPlayer;
            if (player == null || Vector3.Distance(player.transform.position, _transfer.Place) > GoneDistance)
            {
                _transfer = null;
                return;
            }
            if (Time.time > _transfer.Until)
            {
                MapNetwork.ShowMessage("$rrmm_trip_later_none " + _transfer.NextLine);
                _transfer = null;
                return;
            }
            // Someone who came along may have been faster. The train is the same one.
            if (PilotTo(_transfer.Place, _transfer.Station, _transfer.Position) != null)
            {
                _transfer = null;
                return;
            }
            List<List<BCSCartRoot>> trains = FindTrains(_transfer.Place, out _);
            // These wait for somebody else.
            trains.RemoveAll(t => t.Any(c => TrainPilot.Of(c) != null && TrainPilot.Of(c).OnTrip));
            if (trains.Count == 0) return;
            string standing = string.Join("|", trains.SelectMany(Engines).Select(e => e.GetCartId() + "@" + e.GetCurrentRailId()));
            if (standing == _transfer.AskedFor && Time.time - _transfer.AskedAt < AskInterval) return;
            _transfer.AskedFor = standing;
            _transfer.AskedAt = Time.time;
            Ask(_transfer.Station, _transfer.Position, trains, true, _transfer.Changes);
        }

        private static void Ask(string station, P2 position, List<List<BCSCartRoot>> trains, bool transfer, int changes)
        {
            var package = new ZPackage();
            package.Write(station);
            package.Write(position.X);
            package.Write(position.Z);
            package.Write(Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerID() : 0L);
            package.Write(transfer);
            package.Write(changes);
            package.Write(Mathf.Min(trains.Count, MostTrains));
            foreach (List<BCSCartRoot> train in trains.Take(MostTrains))
            {
                List<BCSCartRoot> engines = Engines(train);
                package.Write(Mathf.Min(engines.Count, MostEngines));
                foreach (BCSCartRoot engine in engines.Take(MostEngines))
                {
                    package.Write(engine.GetNetView().GetZDO().m_uid);
                    package.Write(engine.GetCurrentRailId());
                    package.Write(engine.transform.position);
                    package.Write(engine.transform.forward * (engine.ShouldMoveTowardFront() ? 1f : -1f));
                    package.Write(Length(engine));
                    package.Write(engine.GetApproxHalfLength());
                }
            }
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
            bool transfer = false;
            if (!Rules.Allows(Right.Destination, sender))
            {
                answer.Write(false);
                answer.Write(false);
                answer.Write("$rrmm_denied");
                ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcTrip, answer);
                return;
            }
            try
            {
                string name = package.ReadString();
                float x = package.ReadSingle(), z = package.ReadSingle();
                long player = package.ReadLong();
                transfer = package.ReadBool();
                int changes = package.ReadInt();
                var ids = new List<List<ZDOID>>();
                var trains = new List<IList<TripStart>>();
                for (int count = Mathf.Clamp(package.ReadInt(), 0, MostTrains); count > 0; count--)
                {
                    var engines = new List<TripStart>();
                    trains.Add(engines);
                    ids.Add(new List<ZDOID>());
                    for (int i = Mathf.Clamp(package.ReadInt(), 0, MostEngines); i > 0; i--)
                    {
                        ids[ids.Count - 1].Add(package.ReadZDOID());
                        engines.Add(new TripStart
                        {
                            Rail = package.ReadString(), Position = RailGeometry.ToP3(package.ReadVector3()),
                            Heading = RailGeometry.ToP3(package.ReadVector3()), Behind = package.ReadSingle(), Half = package.ReadSingle()
                        });
                    }
                }
                Trip trip = WorldScan.Plan(MapNetwork.Presets, name, x, z, trains, changes, out RailMap map);
                answer.Write(transfer);
                answer.Write(trip.Route != null);
                if (trip.Route != null)
                {
                    trip.Route.Player = player;
                    trip.Route.Wait = (transfer ? Settings.TransferTimer.Value : Settings.DepartureTimer.Value) * 60;
                    trip.Route.Line = LineText(map, trip.OwnLine);
                    if (trip.Changes > 0) trip.Route.NextLine = LineText(map, trip.Line);
                    answer.Write(ids[trip.Train][trip.Engine]);
                    answer.Write(trains[trip.Train][trip.Engine].Rail);
                    answer.Write(trip.Route.ToString());
                }
                else
                {
                    answer.Write(trip.Status == TripStatus.AlreadyThere ? "$rrmm_trip_here"
                        : trip.Status == TripStatus.TransferHere ? "$rrmm_trip_change " + LineText(map, trip.Line) + "\n$rrmm_trip_nochange"
                        : "$rrmm_trip_noroute");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not plan a trip: " + e);
                answer = new ZPackage();
                answer.Write(transfer);
                answer.Write(false);
                answer.Write("$rrmm_msg_failed");
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcTrip, answer);
        }

        public static string LineText(RailMap map, int line)
        {
            if (line < 0) return "$rrmm_trip_otherline";
            LinePreset preset = map.Presets[line];
            return $"<color=#{preset.Color:X6}>{Safe(preset.Name)}</color> $rrmm_trip_line";
        }

        // Player side

        private static void OnTrip(long sender, ZPackage package)
        {
            bool transfer = package.ReadBool(), ok = package.ReadBool();
            if (!transfer) MapNetwork.AnswerArrived();
            // The player has chosen something else in the meantime.
            else if (_transfer == null) return;
            if (!ok)
            {
                // At a transfer, the right train may still come.
                if (!transfer) MapNetwork.ShowMessage(package.ReadString());
                return;
            }
            GameObject engine = ZNetScene.instance.FindInstance(package.ReadZDOID());
            string rail = package.ReadString(), route = package.ReadString();
            TrainPilot pilot = engine != null ? engine.GetComponent<TrainPilot>() : null;
            if (pilot != null) pilot.RequestTrip(route, rail);
            else if (!transfer) MapNetwork.ShowMessage("$rrmm_trip_left");
        }
    }
}
