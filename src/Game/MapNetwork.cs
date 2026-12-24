using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    internal sealed class TrainPosition
    {
        public ZDOID Id;
        public Vector3 Target;
        public Vector3 Shown;
        public float Speed;
    }

    /// <summary>
    /// The server owns the map. Only the server knows every object in the world, so it scans, saves and sends the
    /// result to the players. In single player the game itself is the server and the same code runs locally.
    /// </summary>
    internal static class MapNetwork
    {
        private const string RpcRequestRebuild = "RRMM_RequestRebuild";
        private const string RpcRequestMap = "RRMM_RequestMap";
        private const string RpcMap = "RRMM_Map";
        private const string RpcTrains = "RRMM_Trains";
        private const string RpcMessage = "RRMM_Message";

        private const float TrainInterval = 1f;
        private const float RebuildCooldown = 1f;
        private const float AnswerTimeout = 10f;
        private const int MapRequests = 6;

        public static RailMap Map { get; private set; } = new RailMap();
        public static readonly List<TrainPosition> Trains = new List<TrainPosition>();
        /// <summary>Goes up when the map changes.</summary>
        public static int Revision { get; private set; }

        private static ZRoutedRpc _registeredOn;
        private static bool _received;
        private static int _requests;
        private static float _requestTimer, _trainTimer, _answerTimer, _lastRebuild;
        private static bool _sentEmpty;
        private static List<LinePreset> _localPresets;
        private static float _linesTimer;
        /// <summary>
        /// The map as it was scanned, with the lines of that moment. A line that is gone from the settings for a while,
        /// or only half typed, gets its tracks back from here.
        /// </summary>
        private static RailMap _scanned = new RailMap();

        /// <summary>The server's lines once its map has arrived, the local file before that.</summary>
        public static List<LinePreset> Presets =>
            Map.Presets.Count > 0 ? Map.Presets : _localPresets ?? (_localPresets = Settings.LoadPresets());

        private static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer();

        public static void OnWorldStart()
        {
            ZRoutedRpc rpc = ZRoutedRpc.instance;
            if (rpc == null || rpc == _registeredOn) return;
            _registeredOn = rpc;
            rpc.Register(RpcRequestRebuild, OnRequestRebuild);
            rpc.Register(RpcRequestMap, OnRequestMap);
            rpc.Register<ZPackage>(RpcMap, OnMap);
            rpc.Register<ZPackage>(RpcTrains, OnTrains);
            rpc.Register<string>(RpcMessage, OnMessage);
            Trips.Register(rpc);
            Summons.Register(rpc);

            Trips.Reset();
            Trains.Clear();
            TrainTracker.Reset();
            RailGeometry.Clear();
            RuneRailsSpeed.Clear();
            TrackInfo.Clear();
            _localPresets = null;
            _received = false;
            _requests = 0;
            _requestTimer = _trainTimer = _answerTimer = 0f;
            _lastRebuild = -RebuildCooldown;
            SetMap(new RailMap());
            Logo.OnWorldStart(IsServer);
            if (IsServer) Load();
        }

        public static void Update(float dt)
        {
            if (ZNet.instance == null || ZRoutedRpc.instance == null || ZRoutedRpc.instance != _registeredOn) return;

            if (IsServer)
            {
                if (_linesTimer > 0f && (_linesTimer -= dt) <= 0f)
                {
                    SetMap(_scanned.WithPresets(Settings.LoadPresets()));
                    SendMap(ZRoutedRpc.Everybody);
                }
                Logo.Update(dt);
                TrainTracker.Update(dt);
                _trainTimer += dt;
                if (_trainTimer >= TrainInterval)
                {
                    _trainTimer = 0f;
                    SendTrains();
                }
            }
            else if (!_received && _requests < MapRequests && Player.m_localPlayer != null)
            {
                _requestTimer -= dt;
                if (_requestTimer <= 0f)
                {
                    _requestTimer = 5f;
                    _requests++;
                    ZRoutedRpc.instance.InvokeRoutedRPC(RpcRequestMap);
                }
            }

            if (_answerTimer > 0f && (_answerTimer -= dt) <= 0f)
                ShowMessage("$rrmm_msg_noserver");

            Trips.Update(dt);
            Summons.Update(dt);
            foreach (TrainPosition t in Trains)
                t.Shown = Vector3.MoveTowards(t.Shown, t.Target, t.Speed * dt);
        }

        /// <summary>The line list in the settings has changed. Waits a moment, because it changes with every key.</summary>
        public static void LinesChanged()
        {
            _localPresets = null;
            _linesTimer = 0.5f;
        }

        /// <summary>Called when a player uses a Rail Map.</summary>
        public static void RequestRebuild()
        {
            if (!Rules.Allows(Right.UpdateMap)) return;
            _answerTimer = AnswerTimeout;
            ShowMessage("$rrmm_msg_scanning");
            ZRoutedRpc.instance.InvokeRoutedRPC(RpcRequestRebuild);
        }

        /// <summary>Tells the player when the server does not answer.</summary>
        public static void AwaitAnswer() => _answerTimer = AnswerTimeout;

        public static void AnswerArrived() => _answerTimer = 0f;

        public static void ShowMessage(string text)
        {
            if (Player.m_localPlayer != null) Player.m_localPlayer.Message(MessageHud.MessageType.Center, text);
        }

        // Server side

        private static void OnRequestRebuild(long sender)
        {
            if (!IsServer) return;
            string message;
            if (!Rules.Allows(Right.UpdateMap, sender))
            {
                message = "$rrmm_denied";
            }
            else if (Time.time - _lastRebuild < RebuildCooldown)
            {
                message = "$rrmm_msg_uptodate";
            }
            else
            {
                _lastRebuild = Time.time;
                try
                {
                    Settings.Reload();
                    Logo.Reload();
                    _scanned = WorldScan.Run(Settings.LoadPresets(), out message);
                    SetMap(_scanned);
                    Save();
                    SendMap(ZRoutedRpc.Everybody);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Rail map scan failed: " + e);
                    message = "$rrmm_msg_failed";
                }
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcMessage, message);
        }

        private static void OnRequestMap(long sender)
        {
            if (!IsServer) return;
            SendMap(sender);
            Logo.Send(sender);
        }

        private static void SendMap(long target)
        {
            var package = new ZPackage();
            package.Write(Map.Serialize());
            ZRoutedRpc.instance.InvokeRoutedRPC(target, RpcMap, package);
        }

        private static void SendTrains()
        {
            List<KeyValuePair<ZDOID, Vector3>> trains = TrainTracker.Current();
            if (trains.Count == 0 && _sentEmpty) return;
            _sentEmpty = trains.Count == 0;
            var package = new ZPackage();
            package.Write(trains.Count);
            foreach (var t in trains)
            {
                package.Write(t.Key);
                package.Write(t.Value);
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RpcTrains, package);
        }

        private static string SaveFile =>
            Path.Combine(Paths.ConfigPath, "RuneRailsMetroMap", ZNet.instance.GetWorldUID() + ".railmap");

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SaveFile));
                File.WriteAllBytes(SaveFile, _scanned.Serialize());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Plugin.Log.LogWarning("Could not save the rail map: " + e.Message);
            }
        }

        private static void Load()
        {
            RailMap map = new RailMap();
            try
            {
                if (File.Exists(SaveFile)) map = RailMap.Deserialize(File.ReadAllBytes(SaveFile));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not read the saved rail map. Use a Rail Map to build it again. " + e.Message);
            }
            // The settings may have changed while the world was not running.
            _scanned = map;
            SetMap(map.WithPresets(Settings.LoadPresets()));
        }

        // Player side

        private static bool FromServer(long sender) => sender == ZRoutedRpc.instance.GetServerPeerID() || IsServer;

        private static void OnMap(long sender, ZPackage package)
        {
            // The server already holds the map it has just sent.
            if (IsServer || !FromServer(sender)) return;
            try
            {
                SetMap(RailMap.Deserialize(package.ReadByteArray()));
                _received = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not read the rail map from the server: " + e);
            }
        }

        private static void OnTrains(long sender, ZPackage package)
        {
            if (!FromServer(sender)) return;
            var old = new Dictionary<ZDOID, TrainPosition>();
            foreach (TrainPosition t in Trains) old[t.Id] = t;
            Trains.Clear();
            int count = package.ReadInt();
            for (int i = 0; i < count; i++)
            {
                ZDOID id = package.ReadZDOID();
                Vector3 position = package.ReadVector3();
                if (!old.TryGetValue(id, out TrainPosition t)) t = new TrainPosition { Id = id, Shown = position };
                float distance = Vector3.Distance(t.Shown, position);
                if (distance > 200f) t.Shown = position;
                t.Target = position;
                t.Speed = distance / TrainInterval;
                Trains.Add(t);
            }
        }

        private static void OnMessage(long sender, string text)
        {
            if (!FromServer(sender)) return;
            _answerTimer = 0f;
            ShowMessage(text);
        }

        private static void SetMap(RailMap map)
        {
            Map = map;
            Revision++;
        }
    }
}
