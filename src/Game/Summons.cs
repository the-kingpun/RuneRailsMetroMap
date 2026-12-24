using System;
using System.Collections.Generic;
using System.Linq;
using BalrondCargoSystems;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Calls the nearest train of a line to the station that a player is in, or to the track beside the player. The server knows every train of the world, so
    /// it picks one and puts it on the track some way out. The game of the player who called then drives it in.
    /// </summary>
    internal static class Summons
    {
        private const string RpcSummon = "RRMM_Summon", RpcAnswer = "RRMM_SummonAnswer";
        /// <summary>Someone this close to the middle of a cart, in metres, is aboard.</summary>
        private const float Aboard = 3f;
        private const float Cooldown = 3f, Timeout = 20f, Settle = 0.8f;
        /// <summary>
        /// The game keeps the newer version of an object. The train may still be driving on some other computer, which makes
        /// new versions all the time, so this one is far ahead.
        /// </summary>
        private const uint Ahead = 5000;

        private static readonly int RailKey = "hl_current_rail_id".GetStableHashCode(), DistanceKey = "hl_distance_on_rail".GetStableHashCode(),
            ReversedKey = "hl_reversed_on_rail".GetStableHashCode(), RunningKey = "hl_running".GetStableHashCode(),
            HaltingKey = "hl_halting".GetStableHashCode(), ActiveKey = "hl_active_engine_id".GetStableHashCode(),
            PutDownKey = "rrmm_put_down".GetStableHashCode();
        /// <summary>For this long, in seconds, a cart that was put down stays where the server put it.</summary>
        private const long KeepsPlace = 60;

        private struct Placed { public ZDOID Id; public Vector3 Position; public Quaternion Rotation; }

        /// <summary>A train that has been put down, until this computer has it.</summary>
        private sealed class Waiting
        {
            public List<Placed> Carts;
            public string Rail, Route;
            /// <summary>When the server put it down. Tells the new state of a cart from the old one.</summary>
            public long PutDownAt;
            public float Until, Ready;
        }

        private static Waiting _waiting;
        private static float _asked = -Cooldown;
        private static readonly Dictionary<long, float> Served = new Dictionary<long, float>();

        public static void Register(ZRoutedRpc rpc)
        {
            rpc.Register<Vector3>(RpcSummon, OnSummon);
            rpc.Register<ZPackage>(RpcAnswer, OnAnswer);
            _waiting = null;
            _asked = -Cooldown;
            Served.Clear();
        }

        /// <summary>Calls a train to a place.</summary>
        public static void Request(Vector3 place)
        {
            if (!Rules.Allows(Right.SummonTrains) || _waiting != null || Time.time - _asked < 1f) return;
            _asked = Time.time;
            MapNetwork.AwaitAnswer();
            ZRoutedRpc.instance.InvokeRoutedRPC(RpcSummon, place);
        }

        // Server side

        private static void OnSummon(long sender, Vector3 place)
        {
            if (!ZNet.instance.IsServer()) return;
            var answer = new ZPackage();
            try
            {
                if (!Rules.Allows(Right.SummonTrains, sender)) Fail(answer, "$rrmm_denied");
                else if (Served.TryGetValue(sender, out float last) && Time.time - last < Cooldown) Fail(answer, "$rrmm_summon_coming");
                else Find(sender, place, answer);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not call a train: " + e);
                answer = new ZPackage();
                Fail(answer, "$rrmm_msg_failed");
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcAnswer, answer);
        }

        private static void Fail(ZPackage answer, string text)
        {
            answer.Write((int)SummonStatus.NoTrain);
            answer.Write(text);
        }

        private static void Find(long sender, Vector3 place, ZPackage answer)
        {
            var players = new List<P3>();
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                ZDO character = ZDOMan.instance.GetZDO(peer.m_characterID);
                if (character != null) players.Add(RailGeometry.ToP3(character.GetPosition()));
            }
            if (Player.m_localPlayer != null) players.Add(RailGeometry.ToP3(Player.m_localPlayer.transform.position));

            List<List<ZDO>> trains = FindTrains();
            List<SummonTrain> inputs = trains.ConvertAll(t => Describe(t, players));
            ZNetPeer caller = ZNet.instance.GetPeer(sender);
            Vector3 center = caller != null ? caller.GetRefPos() : ZNet.instance.GetReferencePosition();
            SummonPlan plan = WorldScan.Summon(MapNetwork.Presets, RailGeometry.ToP3(place), inputs, players,
                p => ZNetScene.InActiveArea(new Vector3(p.X, p.Y, p.Z), center), out RailMap map);

            string line = plan.Line < 0 ? "" : "\n" + Trips.LineText(map, plan.Line);
            if (plan.Route == null)
            {
                bool stop = plan.Status == SummonStatus.Here && inputs[plan.Train].Running && !inputs[plan.Train].Busy;
                if (stop)
                {
                    // It is just passing through. Hold it.
                    answer.Write((int)SummonStatus.Here);
                    answer.Write("$rrmm_summon_here");
                    answer.Write(trains[plan.Train][0].m_uid);
                    return;
                }
                Fail(answer, plan.Status == SummonStatus.NoTrack ? "$rrmm_summon_notrack"
                    : plan.Status == SummonStatus.NoTrain ? "$rrmm_summon_none" + line
                    : plan.Status == SummonStatus.Busy ? "$rrmm_summon_busy" + line
                    : plan.Status == SummonStatus.NoRoom ? "$rrmm_summon_noroom"
                    : plan.Status == SummonStatus.Here ? "$rrmm_summon_here" : "$rrmm_summon_coming");
                return;
            }

            Served[sender] = Time.time;
            List<ZDO> train = trains[plan.Train];
            answer.Write((int)plan.Status);
            answer.Write((plan.Route.Station.Length > 0 ? "$rrmm_summon_ok " + Trips.Safe(plan.Route.Station) : "$rrmm_summon_ok_here") + line);
            answer.Write(plan.Route.ToString());
            if (plan.Status == SummonStatus.Drive)
            {
                ZDO engine = plan.Engine == 0 ? train[0] : train[train.Count - 1];
                answer.Write(engine.m_uid);
                return;
            }
            long now = Now;
            List<Placed> carts = PutDown(train, plan.Places, sender, now);
            answer.Write(plan.Places[0].Rail);
            answer.Write(now);
            answer.Write(carts.Count);
            foreach (Placed c in carts)
            {
                answer.Write(c.Id);
                answer.Write(c.Position);
                answer.Write(c.Rotation);
            }
        }

        private static long Now => (long)ZNet.instance.GetTimeSeconds();

        /// <summary>
        /// Rune Rails moves every cart to one fixed spot of its track piece when it is loaded. That is meant for new carts, and
        /// pulls a train apart that has just been put down.
        /// </summary>
        public static bool KeepsItsPlace(Component cart)
        {
            ZNetView view = cart.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || ZNet.instance == null) return false;
            long at = view.GetZDO().GetLong(PutDownKey);
            return at != 0L && Math.Abs(Now - at) < KeepsPlace;
        }

        private static bool CanDrive(ZDO cart) => TrainTracker.IsEngine(cart) && (Front(cart).Length == 0 || Back(cart).Length == 0);
        private static string Id(ZDO cart) => cart.GetString("hl_cart_id");
        private static string Front(ZDO cart) => cart.GetString("hl_front_cart_id");
        private static string Back(ZDO cart) => cart.GetString("hl_back_cart_id");

        /// <summary>Every train with an engine at one of its ends. The carts are in order, and that engine is the first.</summary>
        private static List<List<ZDO>> FindTrains()
        {
            List<ZDO> all = TrainTracker.All();
            var byId = new Dictionary<string, ZDO>();
            foreach (ZDO z in all) if (Id(z).Length > 0) byId[Id(z)] = z;
            var seen = new HashSet<ZDO>();
            var trains = new List<List<ZDO>>();
            foreach (ZDO start in all)
            {
                if (!CanDrive(start) || !byId.TryGetValue(Id(start), out ZDO same) || same != start || seen.Contains(start)) continue;
                var train = new List<ZDO>();
                for (ZDO cart = start; cart != null && seen.Add(cart);)
                {
                    train.Add(cart);
                    ZDO before = train.Count > 1 ? train[train.Count - 2] : null, next = null;
                    foreach (string id in new[] { Front(cart), Back(cart) })
                        if (id.Length > 0 && byId.TryGetValue(id, out ZDO other) && other != before) next = other;
                    cart = next;
                }
                trains.Add(train);
            }
            return trains;
        }

        private static SummonTrain Describe(List<ZDO> train, List<P3> players)
        {
            var parts = train.ConvertAll(z => ZNetScene.instance.GetPrefab(z.GetPrefab()).GetComponent<BCSCartRoot>());
            var offsets = new float[train.Count];
            for (int i = 1; i < train.Count; i++)
                offsets[i] = offsets[i - 1] + parts[i - 1].GetPreferredFollowDistanceTo(parts[i],
                    Front(train[i - 1]) == Id(train[i]) ? BCSCartCouplerSide.Front : BCSCartCouplerSide.Back,
                    Front(train[i]) == Id(train[i - 1]) ? BCSCartCouplerSide.Front : BCSCartCouplerSide.Back);
            int last = train.Count - 1;
            var engines = new List<TripStart>();
            foreach (int i in last > 0 ? new[] { 0, last } : new[] { 0 })
            {
                if (!CanDrive(train[i])) continue;
                bool front = Front(train[i]).Length == 0;
                engines.Add(new TripStart
                {
                    Rail = train[i].GetString(RailKey), Position = RailGeometry.ToP3(train[i].GetPosition()),
                    Heading = RailGeometry.ToP3(train[i].GetRotation() * (front ? Vector3.forward : Vector3.back)),
                    Behind = offsets[last] + parts[last - i].GetApproxHalfLength(), Half = parts[i].GetApproxHalfLength()
                });
            }
            P3[] carts = train.Select(z => RailGeometry.ToP3(z.GetPosition())).ToArray();
            var result = new SummonTrain { Engines = engines.ToArray(), Offsets = offsets, Carts = carts, Running = train.Exists(z => z.GetBool(RunningKey)) };
            result.Busy = carts.Any(c => players.Exists(p => P3.Distance(p, c) < Aboard));
            foreach (ZDO z in train)
            {
                TrainRoute route = TrainRoute.Parse(z.GetString(TrainPilot.RouteKey));
                // Calling a train ends the trip it was sent on, unless somebody is aboard.
                if (route != null && route.Halt && result.Running) result.CalledTo = route.Marker;
            }
            return result;
        }

        private static List<Placed> PutDown(List<ZDO> train, CartPlace[] places, long owner, long now)
        {
            var result = new List<Placed>();
            for (int i = 0; i < train.Count; i++)
            {
                ZDO zdo = train[i];
                CartPlace place = places[i];
                var heading = new Vector3(place.Heading.X, place.Heading.Y, place.Heading.Z);
                // The free end of the engine leads. Every other cart is coupled with that end.
                bool forward = i == 0 ? Front(zdo).Length == 0 : Front(zdo) == Id(train[i - 1]);
                var to = new Placed
                {
                    Id = zdo.m_uid, Position = new Vector3(place.Position.X, place.Position.Y, place.Position.Z),
                    Rotation = Quaternion.LookRotation(forward ? heading : -heading)
                };
                result.Add(to);
                zdo.SetOwner(ZDOMan.GetSessionID());
                zdo.Set(RunningKey, false);
                zdo.Set(HaltingKey, false);
                zdo.Set(ActiveKey, "");
                zdo.Set(RailKey, place.Rail);
                zdo.Set(DistanceKey, place.Along);
                zdo.Set(ReversedKey, forward == place.Back);
                TrainPilot.ClearTrip(zdo);
                zdo.Set(PutDownKey, now);
                zdo.SetPosition(to.Position);
                zdo.SetRotation(to.Rotation);
                zdo.DataRevision += Ahead;
                zdo.SetOwner(owner);
                ZDOMan.instance.ForceSendZDO(zdo.m_uid);
                // Somebody plays on this computer too, and sees the train.
                GameObject instance = ZNetScene.instance.FindInstance(zdo.m_uid);
                if (instance != null) instance.transform.SetPositionAndRotation(to.Position, to.Rotation);
            }
            return result;
        }

        // Player side

        private static void OnAnswer(long sender, ZPackage package)
        {
            MapNetwork.AnswerArrived();
            var status = (SummonStatus)package.ReadInt();
            // Whoever calls a train does not wait for the next one of an earlier trip any more.
            if (status >= SummonStatus.Here) Trips.Reset();
            string text = package.ReadString();
            if (status == SummonStatus.Here)
            {
                PilotOf(package.ReadZDOID())?.RequestStop();
            }
            else if (status == SummonStatus.Drive)
            {
                string route = package.ReadString();
                TrainPilot pilot = PilotOf(package.ReadZDOID());
                if (pilot != null) pilot.RequestSummon(route);
                else text = "$rrmm_summon_failed";
            }
            else if (status == SummonStatus.Place)
            {
                _waiting = new Waiting { Route = package.ReadString(), Rail = package.ReadString(), PutDownAt = package.ReadLong(), Carts = new List<Placed>(), Until = Time.time + Timeout };
                for (int i = package.ReadInt(); i > 0; i--)
                    _waiting.Carts.Add(new Placed { Id = package.ReadZDOID(), Position = package.ReadVector3(), Rotation = package.ReadQuaternion() });
            }
            MapNetwork.ShowMessage(text);
        }

        private static TrainPilot PilotOf(ZDOID engine)
        {
            GameObject instance = ZNetScene.instance.FindInstance(engine);
            return instance != null ? instance.GetComponent<TrainPilot>() : null;
        }

        /// <summary>Waits until all carts have been loaded in their new place, and sends the train off.</summary>
        public static void Update(float dt)
        {
            if (_waiting == null) return;
            if (Time.time > _waiting.Until)
            {
                _waiting = null;
                MapNetwork.ShowMessage("$rrmm_summon_failed");
                return;
            }
            var carts = new List<BCSCartRoot>();
            foreach (Placed c in _waiting.Carts)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(c.Id);
                GameObject instance = ZNetScene.instance.FindInstance(c.Id);
                BCSCartRoot cart = instance != null ? instance.GetComponent<BCSCartRoot>() : null;
                if (zdo == null || cart == null || zdo.GetLong(PutDownKey) != _waiting.PutDownAt ||
                    BCSRailRegistry.FindById(cart.GetCurrentRailId()) == null)
                {
                    _waiting.Ready = 0f;
                    return;
                }
                carts.Add(cart);
            }
            // Everything around the train has just been loaded too. Let it settle.
            _waiting.Ready += dt;
            if (_waiting.Ready < Settle || BCSRailRegistry.FindById(_waiting.Rail) == null) return;
            Waiting ready = _waiting;
            _waiting = null;
            TrainPilot pilot = TrainPilot.Of(carts[0]);
            if (pilot == null) return;
            pilot.PutOnTrack(ready.Rail, carts, ready.Carts.ConvertAll(c => c.Position), ready.Carts.ConvertAll(c => c.Rotation));
            pilot.RequestSummon(ready.Route);
        }
    }
}
