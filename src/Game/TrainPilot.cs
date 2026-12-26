using System.Collections.Generic;
using System.Linq;
using BalrondCargoSystems;
using HarmonyLib;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Sits on every power cart and takes its train to a chosen station. Rune Rails still moves the train, on the
    /// computer that owns the engine. This sets the switches, leaves out the stops on the way, and can have the engine
    /// push its carts, which Rune Rails cannot do by itself. The trip is saved with the engine.
    /// </summary>
    public sealed class TrainPilot : MonoBehaviour
    {
        private const string RpcSetTrip = "RRMM_SetTrip", RpcCancel = "RRMM_CancelTrip", RpcDepart = "RRMM_Depart", RpcSay = "RRMM_Say", RpcArrived = "RRMM_Arrived",
            RpcStop = "RRMM_StopTrain", RpcSummon = "RRMM_SummonTrain";
        /// <summary>Switches move when a cart is this close, in metres.</summary>
        private const float SwitchDistance = 14f;
        /// <summary>And move back when all carts are this far away again.</summary>
        private const float SwitchClear = 8f;
        private const float TurnPause = 1.5f;
        /// <summary>A train that was called and stands still for this long, in seconds, does not come any more.</summary>
        private const int GiveUpAfter = 20;

        internal static readonly int RouteKey = "rrmm_route".GetStableHashCode();
        private static readonly int LegKey = "rrmm_leg".GetStableHashCode(),
            StepKey = "rrmm_step".GetStableHashCode(), PushKey = "rrmm_push".GetStableHashCode(), TurnKey = "rrmm_turn".GetStableHashCode(),
            WaitKey = "rrmm_wait".GetStableHashCode(), ArrivedKey = "rrmm_arrived".GetStableHashCode(), HoldKey = "rrmm_hold".GetStableHashCode(), StandsKey = "rrmm_stands".GetStableHashCode();

        private struct MovedSwitch { public BCSRailPiece Rail; public BCSRailSwitchDirection Before; }

        private BCSTrainRuntime _train;
        private BCSCartRoot _engine;
        private ZNetView _view;
        private string _text = "";
        private TrainRoute _route;
        private readonly List<MovedSwitch> _moved = new List<MovedSwitch>();
        private readonly HashSet<string> _set = new HashSet<string>();
        private bool _stopping, _justArrived;
        private float _turnAt, _nextLook;
        private Vector3 _place;

        internal TrainBrakes Brakes { get; private set; }

        public static TrainPilot Of(Component cart) => cart != null ? cart.GetComponent<TrainPilot>() : null;

        private void Awake()
        {
            _train = GetComponent<BCSTrainRuntime>();
            _engine = GetComponent<BCSCartRoot>();
            _view = GetComponent<ZNetView>();
            if (_view == null || _view.GetZDO() == null || _train == null || _engine == null)
            {
                enabled = false;
                return;
            }
            _place = transform.position;
            Brakes = new TrainBrakes(this, _train, _engine);
            _view.Register<string, string>(RpcSetTrip, OnSetTrip);
            _view.Register(RpcCancel, OnCancel);
            _view.Register(RpcDepart, OnDepart);
            _view.Register<string>(RpcSay, OnSay);
            _view.Register(RpcStop, OnStop);
            _view.Register<string>(RpcSummon, OnSummon);
            _view.Register<string>(RpcArrived, OnArrived);
        }

        private ZDO Zdo => _view != null && _view.IsValid() ? _view.GetZDO() : null;
        private bool Owner => Zdo != null && _view.IsOwner();

        /// <summary>The trip this engine is on, or null.</summary>
        public TrainRoute Route
        {
            get
            {
                string text = Zdo?.GetString(RouteKey) ?? "";
                if (text != _text)
                {
                    _text = text;
                    _route = TrainRoute.Parse(text);
                }
                return _route;
            }
        }

        private RouteLeg Leg
        {
            get
            {
                int leg = Zdo?.GetInt(LegKey) ?? 0;
                return Route != null && leg >= 0 && leg < Route.Legs.Count ? Route.Legs[leg] : null;
            }
        }

        private bool LastLeg => Route != null && Zdo.GetInt(LegKey) >= Route.Legs.Count - 1;

        /// <summary>The train stands and waits for its passenger.</summary>
        private bool Waiting => Route != null && Zdo.GetLong(WaitKey) != 0L;

        /// <summary>The engine drives backwards, behind its carts.</summary>
        internal bool Pushing => Zdo != null && Zdo.GetBool(PushKey) && _engine.IsRunning();

        /// <summary>On a trip, and not at the station yet. Stops do not count until then.</summary>
        internal bool OnTrip => Leg != null && !Arrived;

        /// <summary>
        /// The train has reached the station. It obeys stops again, and still goes by the switches to its platform.
        /// </summary>
        private bool Arrived => Zdo != null && Zdo.GetBool(ArrivedKey);

        /// <summary>Whether this engine is on its way, or about to be, to bring a player to a station.</summary>
        public bool GoesTo(string station, P2 position) => OnTrip && !Route.Halt && Route.Final == station &&
            Mathf.Abs(Route.FinalPosition.X - position.X) < 1f && Mathf.Abs(Route.FinalPosition.Z - position.Z) < 1f;

        // What players ask for

        public void RequestTrip(string route, string rail) => _view.InvokeRPC(RpcSetTrip, route, rail);

        public void RequestCancel() => _view.InvokeRPC(RpcCancel);

        private void OnSetTrip(long sender, string route, string rail)
        {
            if (!Owner) return;
            // On its way to someone who has called it, although it may not have set off yet.
            bool called = Route != null && Route.Halt;
            if (called || _engine.IsRunning() || _engine.GetCurrentRailId() != rail || !_engine.CanBeDominantEngine())
            {
                Trips.Tell(sender, "$rrmm_trip_left");
                return;
            }
            ClearOthers();
            ZDO zdo = Zdo;
            zdo.Set(RouteKey, route);
            zdo.Set(LegKey, 0);
            zdo.Set(StepKey, 0);
            zdo.Set(TurnKey, false);
            zdo.Set(ArrivedKey, false);
            _stopping = false;
            if (Route == null) return;
            zdo.Set(WaitKey, Now + Route.Wait);
            string change = Route.Changes > 0 ? "\n$rrmm_trip_later " + Route.NextLine : "";
            Trips.Tell(sender, "$rrmm_trip_set " + Trips.Safe(Route.Station) + change + "\n$rrmm_trip_board " + Route.Line +
                               " $rrmm_trip_within " + (Route.Wait % 60 == 0 ? Route.Wait / 60 + " min" : Route.Wait + " s"));
        }

        /// <summary>Drives, or is about to go on by itself.</summary>
        public bool IsUnderWay => Zdo != null && (_engine.IsRunning() ? _engine.GetActiveEngineId() == _engine.GetCartId()
            : Zdo.GetBool(TurnKey) || _train._timedStopActive && !Zdo.GetBool(HoldKey));

        /// <summary>Stops the train at once. It stays until someone starts it.</summary>
        public void RequestStop() => _view.InvokeRPC(RpcStop);

        private void OnStop(long sender)
        {
            if (!Owner) return;
            Clear();
            Halt();
            Hold();
        }

        /// <summary>Calls the train to a station.</summary>
        public void RequestSummon(string route) => _view.InvokeRPC(RpcSummon, route);

        private void OnSummon(long sender, string route)
        {
            if (!Owner) return;
            if (!_engine.CanBeDominantEngine() || TrainRoute.Parse(route) == null)
            {
                Trips.Tell(sender, "$rrmm_summon_failed");
                return;
            }
            Halt();
            ClearOthers();
            ZDO zdo = Zdo;
            zdo.Set(RouteKey, route);
            zdo.Set(LegKey, 0);
            zdo.Set(StepKey, 0);
            zdo.Set(WaitKey, 0L);
            zdo.Set(ArrivedKey, false);
            // Sets off after a short pause, like after a turn.
            zdo.Set(TurnKey, true);
        }

        private void Halt()
        {
            _train.StopWholeTrain(false);
            _train.ClearPendingSoftStop();
            _train.ClearTimedStop(true);
            _train.ClearDrawbridgeStop();
            _train.ClearSignalStop();
            _stopping = false;
            _turnAt = 0f;
        }

        /// <summary>Timers and signals look at every engine of a train, so all of them have to stay.</summary>
        private void Hold(bool hold = true)
        {
            foreach (BCSCartRoot cart in _engine.BuildConnectedTrainChain().ToArray())
            {
                TrainPilot pilot = Of(cart);
                if (pilot == null || pilot.Zdo == null || pilot.Zdo.GetBool(HoldKey) == hold) continue;
                pilot._view.ClaimOwnership();
                pilot.Zdo.Set(HoldKey, hold);
            }
        }

        /// <summary>Puts a train on the track again after the server has moved it. This engine leads.</summary>
        internal void PutOnTrack(string rail, List<BCSCartRoot> carts, List<Vector3> positions, List<Quaternion> rotations)
        {
            for (int i = 0; i < carts.Count; i++)
            {
                carts[i].GetNetView().ClaimOwnership();
                carts[i].transform.position = positions[i];
                carts[i].transform.rotation = rotations[i];
            }
            BCSRailPiece piece = BCSRailRegistry.FindById(rail);
            if (piece == null || !piece.TryGetClosestDistanceOnRail(positions[0], out float distance, out _)) return;
            bool reversed = _train.DetermineBestReversedForPose(_engine, rail, distance, transform.forward, _engine.IsReversedOnRail());
            _engine.SetRailPosition(rail, distance, reversed);
            _train.ApplyCartPoseFromCenter(_engine, rail, distance);
            _train.ApplyFollowerPositions();
        }

        private void OnCancel(long sender)
        {
            if (!Owner || Route == null) return;
            Trips.Tell(sender, "$rrmm_trip_cancelled");
            GiveUp();
        }

        private void OnDepart(long sender)
        {
            if (Owner && Waiting && !_engine.IsRunning() && _train.CanRestartAfterTimedStop()) _engine.StartTrain();
        }

        private void OnSay(long sender, string text)
        {
            Player player = Player.m_localPlayer;
            if (player != null && IsAboard(_engine, player)) player.Message(MessageHud.MessageType.Center, text);
        }

        private void OnArrived(long sender, string text)
        {
            Player player = Player.m_localPlayer;
            TrainRoute route = TrainRoute.Parse(text);
            if (player == null || route == null) return;
            // Whoever chose the station may be standing on the train.
            bool chose = player.GetPlayerID() == route.Player && Vector3.Distance(player.transform.position, transform.position) < 30f;
            if (chose || IsAboard(_engine, player)) Trips.Arrived(route);
        }

        private void Say(string text) => _view.InvokeRPC(ZNetView.Everybody, RpcSay, text);

        public static bool IsAboard(BCSCartRoot cart, Player player) =>
            player.IsAttached() && cart.BuildConnectedTrainChain().Any(c => c != null && SitsIn(c, player));

        /// <summary>Passenger carts have several seats.</summary>
        public static bool SitsIn(BCSCartRoot cart, Player player) =>
            player.IsAttached() && cart.GetComponentsInChildren<Chair>().Any(c => BCSCommonUtility.IsPlayerUsingChair(c, player));

        private static long Now => (long)ZNet.instance.GetTimeSeconds();

        // The course of a trip, on the computer that owns the engine

        private void Update()
        {
            if (Time.time < _nextLook || Zdo == null) return;
            _nextLook = Time.time + 0.5f;
            if (Waiting)
            {
                Player player = Player.m_localPlayer;
                if (player != null && IsAboard(_engine, player)) _view.InvokeRPC(RpcDepart);
                // Nobody came. The train goes back to its usual service.
                else if (Owner && Now > Zdo.GetLong(WaitKey)) Clear();
            }
            if (!Owner) return;
            RestoreSwitches();
            Expire();
        }

        /// <summary>
        /// Ends a trip when the train does not get anywhere, for whatever reason. The time is saved with the train, so it
        /// also passes while nobody is near.
        /// </summary>
        private void Expire()
        {
            bool moved = Vector3.Distance(transform.position, _place) > 0.5f;
            if (moved) _place = transform.position;
            long since = Zdo.GetLong(StandsKey);
            // A train that waits for its passenger has a time of its own.
            if (Route == null || Waiting || moved)
            {
                if (since != 0L) Zdo.Set(StandsKey, 0L);
            }
            else if (since == 0L) Zdo.Set(StandsKey, Now);
            else if (Now - since > (Route.Halt ? GiveUpAfter : Settings.TransferTimer.Value * 60))
            {
                if (!Route.Halt) Say("$rrmm_trip_expired");
                GiveUp();
            }
        }

        private void FixedUpdate()
        {
            if (!Owner || !Zdo.GetBool(TurnKey) || _engine.IsRunning()) return;
            if (_turnAt <= 0f) _turnAt = Time.time + TurnPause;
            if (Time.time < _turnAt || !_train.CanRestartAfterTimedStop()) return;
            _engine.StartTrain();
        }

        /// <summary>The engine has just been started, by whoever or whatever.</summary>
        internal void Started()
        {
            if (!Owner || !_engine.IsRunning() || _engine.GetActiveEngineId() != _engine.GetCartId()) return;
            ClearOthers();
            Hold(false);
            ZDO zdo = Zdo;
            Headlights.Started(zdo);
            RouteLeg leg = Leg;
            bool push = leg != null && leg.Push;
            if (zdo.GetBool(PushKey) != push) zdo.Set(PushKey, push);
            _stopping = false;
            _turnAt = 0f;
            if (push) _engine.SetTravelReversedOnRail(!_engine.GetDerivedTravelReversedOnRail());
            Brakes.Started();
            if (leg == null) return;
            zdo.Set(WaitKey, 0L);
            zdo.Set(TurnKey, false);
        }

        /// <summary>Only one engine of a train can have a trip.</summary>
        private void ClearOthers()
        {
            foreach (BCSCartRoot cart in _engine.BuildConnectedTrainChain().ToArray())
            {
                TrainPilot other = Of(cart);
                if (other == null || other == this || other.Route == null) continue;
                other._view.ClaimOwnership();
                other.Clear();
            }
        }

        private void Clear()
        {
            if (Zdo != null) ClearTrip(Zdo);
        }

        /// <summary>For a train that may not be loaded.</summary>
        internal static void ClearTrip(ZDO zdo)
        {
            zdo.Set(RouteKey, "");
            zdo.Set(WaitKey, 0L);
            zdo.Set(TurnKey, false);
            zdo.Set(ArrivedKey, false);
            zdo.Set(StandsKey, 0L);
        }

        /// <summary>Ends the trip early. A train that is being pushed cannot simply carry on, so that one stops.</summary>
        private void GiveUp()
        {
            bool stop = Pushing;
            Clear();
            if (!stop) return;
            _train.StopWholeTrain(false);
            _train.ClearPendingSoftStop();
        }

        /// <summary>Sets the switches near the train, and keeps signals from moving them back.</summary>
        internal void SetSwitches()
        {
            RouteLeg leg = Leg;
            if (leg == null) return;
            _set.Clear();
            for (int i = Zdo.GetInt(StepKey); i < leg.Switches.Count; i++)
            {
                BCSRailPiece rail = BCSRailRegistry.FindById(leg.Switches[i].Rail);
                if (rail == null || !IsNear(rail.transform.position, SwitchDistance)) return;
                // A loop can lead over the same switch again. That is for later.
                if (!_set.Add(leg.Switches[i].Rail)) continue;
                BCSRailSwitchDirection wanted = leg.Switches[i].Branch == 1 ? BCSRailSwitchDirection.Right : BCSRailSwitchDirection.Left;
                BCSRailSwitchDirection now = rail.GetSwitchDirection();
                if (now == wanted) continue;
                if (!_moved.Exists(m => m.Rail == rail)) _moved.Add(new MovedSwitch { Rail = rail, Before = now });
                rail.SetSwitchDirectionFromReceiver(wanted);
            }
        }

        private bool IsNear(Vector3 place, float distance)
        {
            foreach (BCSCartRoot cart in _engine.BuildConnectedTrainChain())
                if (cart != null && (cart.transform.position - place).sqrMagnitude < distance * distance) return true;
            return false;
        }

        /// <summary>Puts switches back behind the train, for the trains that rely on them.</summary>
        private void RestoreSwitches()
        {
            for (int i = _moved.Count - 1; i >= 0; i--)
            {
                MovedSwitch m = _moved[i];
                if (m.Rail != null)
                {
                    RouteLeg leg = Leg;
                    if (leg != null && leg.Switches.Skip(Zdo.GetInt(StepKey)).Any(s => s.Rail == m.Rail.GetRailId()) ||
                        IsNear(m.Rail.transform.position, SwitchClear)) continue;
                    var receiver = m.Rail.GetComponent<BCSRailSignalSwitchReceiver>();
                    if (receiver == null || !receiver.enabled) m.Rail.SetSwitchDirectionFromReceiver(m.Before);
                    else if (receiver.IsEventActive()) receiver.ApplyEventState();
                    else receiver.ApplyDefaultState();
                }
                _moved.RemoveAt(i);
            }
        }

        /// <summary>
        /// Called after every move, before the look for stop rails. Returns whether that look has to be left out.
        /// </summary>
        internal bool Moved(string before, string now)
        {
            _justArrived = false;
            RouteLeg leg = Leg;
            if (leg == null) return false;
            if (_stopping) return true;
            int step = Zdo.GetInt(StepKey), old = step;
            BCSRailPiece rail = BCSRailRegistry.FindById(now);
            if (rail == null) return !Arrived;
            if (before != now)
            {
                if (step < leg.Switches.Count && leg.Switches[step].Rail == before) step++;
                if (rail.IsSwitchRail())
                {
                    int here = leg.Switches.FindIndex(step, s => s.Rail == now);
                    if (here < 0)
                    {
                        if (Arrived) Clear();
                        else
                        {
                            Say("$rrmm_trip_lost");
                            Log("left its route");
                            GiveUp();
                        }
                        return false;
                    }
                    step = here;
                }
                if (step != old) Zdo.Set(StepKey, step);
            }
            bool end = now == leg.StopRail && step >= leg.Passed;
            if (LastLeg && !Route.Halt)
            {
                if (!Arrived && (end || Vector3.Distance(transform.position, new Vector3(Route.Marker.X, Route.Marker.Y, Route.Marker.Z)) <= Route.Reach))
                {
                    Zdo.Set(ArrivedKey, true);
                    _justArrived = true;
                    _view.InvokeRPC(ZNetView.Everybody, RpcArrived, Route.ToString());
                }
                if (end) Clear();
                return Leg != null && !Arrived;
            }
            if (!end) return true;

            float distance = rail.GetLength() / 2f;
            if (!rail.IsControlRail()) rail.TryGetClosestDistanceOnRail(new Vector3(leg.Stop.X, leg.Stop.Y, leg.Stop.Z), out distance, out _);
            float at = _engine.GetDistanceOnRail();
            // Behind the train: already passed on a very short piece, or not reached yet on a round track.
            bool ahead = _engine.GetTravelReversedOnRail() ? distance <= at + 0.01f : distance >= at - 0.01f;
            if (!ahead && before == now) return true;
            _stopping = true;
            _train.RequestSoftStop(now, ahead ? distance : at, "rail map trip");
            return true;
        }

        /// <summary>
        /// A stop rail stops a train that enters it. One that is on it already when it arrives at the station has to stop too.
        /// </summary>
        internal void EnterAgain(ref string before)
        {
            if (_justArrived) before = "";
        }

        /// <summary>At the end of a leg that is not the last one. Returns true when it took care of the stop.</summary>
        internal bool TurnAround()
        {
            if (!_stopping || Leg == null || LastLeg) return false;
            _train.StopWholeTrain(false);
            _train.ClearPendingSoftStop();
            _train.ClearTimedStop(true);
            _stopping = false;
            Zdo.Set(LegKey, Zdo.GetInt(LegKey) + 1);
            Zdo.Set(StepKey, 0);
            Zdo.Set(TurnKey, true);
            _turnAt = Time.time + TurnPause;
            return true;
        }

        /// <summary>After a stop at a stop rail or a signal. At the station the trip is over then.</summary>
        internal void Stopped()
        {
            if (Leg == null) return;
            if (Arrived) Clear();
            else if (Route.Halt && _stopping)
            {
                // Called to this station. It waits here for whoever called it, whatever the stop rail says.
                Clear();
                Halt();
                Hold();
            }
        }

        /// <summary>
        /// Whether the train is going to stop on a piece of track ahead, and where on it. Rune Rails and
        /// <see cref="Moved"/> decide that when the train gets there.
        /// </summary>
        internal bool WillStopOn(BCSRailPiece rail, bool reversed, out float place)
        {
            float length = rail.GetLength();
            place = length / 2f;
            bool stops = rail.ShouldStopForEntrySide(reversed ? rail.GetFarTraversalSide() : rail.GetNearTraversalSide());
            RouteLeg leg = Leg;
            if (leg == null || Arrived) return stops;
            bool end = rail.GetRailId() == leg.StopRail && Zdo.GetInt(StepKey) >= leg.Passed;
            if (LastLeg && !Route.Halt)
                return stops && (end || rail.GetPose(place, out Vector3 middle, out _) &&
                    Vector3.Distance(middle, new Vector3(Route.Marker.X, Route.Marker.Y, Route.Marker.Z)) <= Route.Reach);
            if (end && !rail.IsControlRail()) rail.TryGetClosestDistanceOnRail(new Vector3(leg.Stop.X, leg.Stop.Y, leg.Stop.Z), out place, out _);
            return end;
        }

        /// <summary>Something is on the track. Rune Rails stops the train, and does not start it again.</summary>
        internal void InTheWay(string what)
        {
            if (!OnTrip) return;
            Say("$rrmm_trip_obstacle");
            Log("stops, " + what);
        }

        /// <summary>For finding out later why a train did not get where it should.</summary>
        private void Log(string what)
        {
            Vector3 p = transform.position;
            Plugin.Log?.LogInfo($"Train to {Route?.Final}: {what} at {p.x:0}, {p.y:0}, {p.z:0}{(Pushing ? ", pushed" : "")}, {_engine.BuildConnectedTrainChain().Count} carts.");
        }

        /// <summary>The track ahead has ended.</summary>
        internal void Blocked()
        {
            if (Leg == null) return;
            if (!Arrived) Say("$rrmm_trip_blocked");
            Log("found no track ahead");
            Clear();
        }

        /// <summary>
        /// Whether timers and signals must not start the train now. That also goes for the engine at the other end of a
        /// train that stands only to go back: it would take over and end the trip.
        /// </summary>
        internal bool StaysPut()
        {
            if (_engine == null || _engine.IsRunning()) return false;
            if (Waiting || Zdo != null && Zdo.GetBool(HoldKey)) return true;
            foreach (BCSCartRoot cart in _engine.BuildConnectedTrainChain())
            {
                TrainPilot pilot = Of(cart);
                if (pilot != null && pilot.Leg != null && !pilot.Arrived && (pilot != this || pilot.Zdo.GetBool(TurnKey))) return true;
            }
            return false;
        }

        // Pushing

        /// <summary>The carts from the engine to the one in front, and how far that one's end is ahead of the engine.</summary>
        private List<BCSCartRoot> Carts(out float reach)
        {
            List<BCSCartRoot> carts = _train._trainCache;
            _train.BuildOrderedTrainFromActiveEngine(carts);
            reach = 0f;
            for (int i = 1; i < carts.Count; i++) reach += _train.GetActualPairFollowDistance(carts[i - 1], carts[i]);
            if (carts.Count > 0) reach += carts[carts.Count - 1].GetApproxHalfLength();
            return carts;
        }

        internal bool HasTrackAhead(float dt)
        {
            List<BCSCartRoot> carts = Carts(out float reach);
            reach += _train.m_currentSpeed * dt;
            if (IsTrack(reach)) return true;
            // An engine makes every piece it enters look for its neighbors again. Here the carts get there first.
            foreach (BCSCartRoot cart in carts) BCSRailRegistry.FindById(cart.GetCurrentRailId())?.RefreshNeighbors();
            return IsTrack(reach);
        }

        private bool IsTrack(float ahead) => BCSRailTraversalUtility.TryGetPoseAtOffset(_engine.GetCurrentRailId(), _engine.GetDistanceOnRail(),
            _engine.GetTravelReversedOnRail(), ahead, out _, out _, out _, out _);

        private string _crossing = "";
        private BCSRailNodeSide _crossingFrom;

        /// <summary>
        /// A crossing measures distances from the side where it was last entered. Carts in front look back into it from
        /// the other side, so it has to be reminded of the engine's side while the engine is on it.
        /// </summary>
        internal void NoteCrossing()
        {
            string rail = _engine.GetCurrentRailId();
            if (rail == _crossing) return;
            BCSRailPiece piece = BCSRailRegistry.FindById(rail);
            bool crossing = piece != null && piece.IsCrossroadRail();
            _crossing = crossing ? rail : "";
            if (crossing) _crossingFrom = piece.GetActiveCrossroadStartSide();
        }

        private void KeepCrossing()
        {
            if (_crossing.Length > 0) BCSRailRegistry.FindById(_crossing)?.EnsureCrossroadTraversalPath(_crossingFrom);
        }

        internal void PushCarts()
        {
            List<BCSCartRoot> carts = Carts(out _);
            KeepCrossing();
            string rail = _engine.GetCurrentRailId();
            float at = _engine.GetDistanceOnRail(), offset = 0f;
            bool travel = _engine.GetTravelReversedOnRail();
            for (int i = 1; i < carts.Count; i++)
            {
                BCSCartRoot cart = carts[i];
                offset += _train.GetActualPairFollowDistance(carts[i - 1], cart);
                if (!BCSRailTraversalUtility.TryGetPoseAtOffset(rail, at, travel, offset, out string on, out float distance, out _, out _)) continue;
                bool reversed = _train.DetermineBestReversedForPose(cart, on, distance, cart.transform.forward, cart.IsReversedOnRail());
                cart.SetRailPosition(on, distance, reversed);
                _train.ApplyCartPoseFromCenter(cart, on, distance);
                KeepCrossing();
            }
        }

        /// <summary>The free end of the cart in front, where an obstacle would be hit.</summary>
        internal void LeadingEnd(out Transform point, out Vector3 forward)
        {
            List<BCSCartRoot> carts = Carts(out _);
            BCSCartRoot lead = carts.Count > 0 ? carts[carts.Count - 1] : _engine;
            // An engine pushes with the end that it does not pull from.
            bool front = lead == _engine ? !_engine.ShouldMoveTowardFront() : !lead.HasFrontConnection();
            point = (front ? _train.GetFrontCheckTransform(lead) : _train.GetBackCheckTransform(lead)) ?? lead.transform;
            forward = front ? lead.transform.forward : -lead.transform.forward;
        }
    }

    /// <summary>Where <see cref="TrainPilot"/> takes part in what Rune Rails does.</summary>
    [HarmonyPatch]
    internal static class TrainPatches
    {
        [HarmonyPatch(typeof(BCSTrainRuntime), "Awake"), HarmonyPostfix]
        private static void AddPilot(BCSTrainRuntime __instance)
        {
            if (TrainPilot.Of(__instance) == null) __instance.gameObject.AddComponent<TrainPilot>();
            if (__instance.GetComponent<Headlights>() == null) __instance.gameObject.AddComponent<Headlights>();
        }

        [HarmonyPatch(typeof(BCSCartRailPlacementSnap), "TrySnap"), HarmonyPrefix]
        private static bool SnapToTrack(BCSCartRailPlacementSnap __instance) => !Summons.KeepsItsPlace(__instance);

        [HarmonyPatch(typeof(BCSCartRoot), "StartTrain"), HarmonyPostfix]
        private static void Started(BCSCartRoot __instance) => TrainPilot.Of(__instance)?.Started();

        [HarmonyPatch(typeof(BCSTrainRuntime), "UpdateTrainMovement"), HarmonyPrefix]
        private static void BeforeMove(BCSTrainRuntime __instance) => TrainPilot.Of(__instance)?.SetSwitches();

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryRequestSoftStopForEnteredStopRail"), HarmonyPrefix]
        private static bool StopRail(BCSTrainRuntime __instance, ref string previousRailId, string currentRailId)
        {
            TrainPilot pilot = TrainPilot.Of(__instance);
            if (pilot == null) return true;
            if (pilot.Moved(previousRailId, currentRailId)) return false;
            pilot.EnterAgain(ref previousRailId);
            return true;
        }

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryRequestSoftStopForEnteredSignalStopRail"), HarmonyPrefix]
        private static bool SignalRail(BCSTrainRuntime __instance, ref string previousRailId)
        {
            TrainPilot pilot = TrainPilot.Of(__instance);
            if (pilot == null) return true;
            if (pilot.OnTrip) return false;
            pilot.EnterAgain(ref previousRailId);
            return true;
        }

        [HarmonyPatch(typeof(BCSTrainRuntime), "RequestSoftStop"), HarmonyPrefix]
        private static void InTheWay(BCSTrainRuntime __instance, string reason)
        {
            if (reason == "obstacle ahead" || reason == "foreign cart ahead") TrainPilot.Of(__instance)?.InTheWay(reason);
        }

        [HarmonyPatch(typeof(BCSTrainRuntime), "FinalizeSoftStop"), HarmonyPrefix]
        private static bool BeforeStop(BCSTrainRuntime __instance) => !(TrainPilot.Of(__instance)?.TurnAround() ?? false);

        [HarmonyPatch(typeof(BCSTrainRuntime), "FinalizeSoftStop"), HarmonyPostfix]
        private static void AfterStop(BCSTrainRuntime __instance) => TrainPilot.Of(__instance)?.Stopped();

        [HarmonyPatch(typeof(BCSTrainRuntime), "UpdateTimedStopResume"), HarmonyPrefix]
        private static bool Timer(BCSTrainRuntime __instance) => !(TrainPilot.Of(__instance)?.StaysPut() ?? false);

        [HarmonyPatch(typeof(BCSTrainRuntime), "UpdateSignalStopResume"), HarmonyPrefix]
        private static bool Signal(BCSTrainRuntime __instance) => !(TrainPilot.Of(__instance)?.StaysPut() ?? false);

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryRestoreOrResumeSignalStopFromCurrentRail"), HarmonyPrefix]
        private static bool SignalFromRail(BCSTrainRuntime __instance) => !(TrainPilot.Of(__instance)?.StaysPut() ?? false);

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryAdvanceLeader"), HarmonyPrefix]
        private static bool BeforeAdvance(BCSTrainRuntime __instance, float dt, ref bool __result)
        {
            TrainPilot pilot = TrainPilot.Of(__instance);
            if (pilot == null || !pilot.Pushing || pilot.HasTrackAhead(dt)) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryAdvanceLeader"), HarmonyPostfix]
        private static void AfterAdvance(BCSTrainRuntime __instance, bool __result)
        {
            TrainPilot pilot = TrainPilot.Of(__instance);
            if (pilot == null) return;
            if (__result) pilot.NoteCrossing();
            else pilot.Blocked();
        }

        [HarmonyPatch(typeof(BCSTrainRuntime), "ApplyFollowerPositions"), HarmonyPrefix]
        private static bool Followers(BCSTrainRuntime __instance)
        {
            TrainPilot pilot = TrainPilot.Of(__instance);
            if (pilot == null || !pilot.Pushing) return true;
            pilot.PushCarts();
            return false;
        }

        [HarmonyPatch(typeof(BCSTrainRuntime), "TryGetActiveObstacleCheckTransform"), HarmonyPrefix]
        private static bool LookAhead(BCSTrainRuntime __instance, ref Transform checkTransform, ref Vector3 forward, ref bool __result)
        {
            TrainPilot pilot = TrainPilot.Of(__instance);
            if (pilot == null || !pilot.Pushing) return true;
            pilot.LeadingEnd(out checkTransform, out forward);
            __result = true;
            return false;
        }
    }
}
