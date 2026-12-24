using System.Collections.Generic;
using BalrondCargoSystems;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Two lamps on the free end of a power cart. They are on at night. Of several power carts in a train, the one that
    /// drives or drove last has headlights. The one at the other end has red tail lights, brighter while the train stands.
    /// </summary>
    public sealed class Headlights : MonoBehaviour
    {
        private const float LookInterval = 0.5f;

        // The lamps sit on the short poles of the cart's end, below the stripe and beside the hook, in metres.
        private const float LampX = 0.28f, LampY = 0.475f, LampZ = 0.87f, Radius = 0.07f, Depth = 0.09f;
        /// <summary>The beam starts in front of the hook, which would throw a shadow otherwise.</summary>
        private const float BeamZ = 1.15f;
        /// <summary>Reach of the beam in metres, how far it points down in degrees, and its intensity at full brightness.</summary>
        private const float Reach = 40f, Tilt = 4f, Brightest = 5f;
        /// <summary>The same for the red light behind the train, which is wide and short. It is brighter while the train stands.</summary>
        private const float TailReach = 12f, TailAngle = 110f, TailBeam = 0.8f, StoppedBeam = 3f;
        private static readonly Color TailRed = new Color(1f, 0.06f, 0.03f);
        /// <summary>Shadows cost a lot, so only beams this close to the player have them, in metres.</summary>
        private const float ShadowDistance = 40f;

        private enum Mode { Off, Front, Tail, Stopped }

        private static readonly int StartedKey = "rrmm_started".GetStableHashCode();
        private static Mesh _bodyMesh, _glassMesh;
        private static Material _bodyPaint;
        /// <summary>What the glass looks like in every mode.</summary>
        private static readonly Material[] Glass = new Material[4];

        private ZNetView _view;
        private BCSCartRoot _cart;
        private GameObject _lamps;
        private MeshRenderer _glass;
        private Light _beam;
        private float _next;

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            _cart = GetComponent<BCSCartRoot>();
            // A cart that is only being placed has no saved object behind it.
            if (GUIManager.IsHeadless() || _view == null || _view.GetZDO() == null || _cart == null) enabled = false;
        }

        /// <summary>Remembers that this engine has just been started. Only its owner may call this.</summary>
        public static void Started(ZDO engine) => engine.Set(StartedKey, (long)(ZNet.instance.GetTimeSeconds() * 1000.0));

        private void Update()
        {
            if (Time.time < _next || !_view.IsValid()) return;
            _next = Time.time + LookInterval;
            // An engine between other carts cannot drive.
            bool show = Settings.Enabled.Value && Settings.Headlights.Value && _cart.CanBeDominantEngine();
            if (show && _lamps == null) Create();
            if (_lamps == null) return;
            if (_lamps.activeSelf != show) _lamps.SetActive(show);
            if (!show) return;

            // The free end is the front or the back of the train.
            Quaternion turn = Quaternion.Euler(0f, _cart.ShouldMoveTowardFront() ? 0f : 180f, 0f);
            if (_lamps.transform.localRotation != turn) _lamps.transform.localRotation = turn;

            Mode mode = Settings.HeadlightBrightness.Value > 0 && EnvMan.instance != null &&
                        HeadlightRules.IsNight(EnvMan.instance.GetDayFraction()) ? ModeNow() : Mode.Off;
            if (_beam.enabled != (mode != Mode.Off)) _beam.enabled = mode != Mode.Off;
            Material glass = Glass[(int)mode];
            if (_glass.sharedMaterial != glass) _glass.sharedMaterial = glass;
            if (mode == Mode.Off) return;
            float brightness = Settings.HeadlightBrightness.Value / 100f;
            bool front = mode == Mode.Front, stopped = mode == Mode.Stopped;
            Color color = front ? Settings.HeadlightColor.Value : TailRed;
            _beam.color = color;
            _beam.intensity = brightness * (front ? Brightest : stopped ? StoppedBeam : TailBeam);
            _beam.spotAngle = front ? Settings.HeadlightBeamSize.Value : TailAngle;
            _beam.range = front ? Reach : TailReach;
            Camera camera = Utils.GetMainCamera();
            bool near = front && camera != null && Vector3.Distance(camera.transform.position, transform.position) < ShadowDistance;
            _beam.shadows = near ? LightShadows.Soft : LightShadows.None;
            glass.SetColor("_EmissionColor", color.linear * (brightness * (front || stopped ? 4f : 1f)));
        }

        private Mode ModeNow()
        {
            string active = "";
            bool running = false;
            var engines = new List<KeyValuePair<string, long>>();
            foreach (BCSCartRoot cart in _cart.BuildConnectedTrainChain())
            {
                if (cart == null || cart.GetNetView() == null || !cart.GetNetView().IsValid()) continue;
                running |= cart.IsRunning();
                if (active.Length == 0 && cart.IsRunning()) active = cart.GetActiveEngineId();
                // One between other carts has no lamps.
                if (cart.CanBeDominantEngine()) engines.Add(new KeyValuePair<string, long>(cart.GetCartId(), cart.GetNetView().GetZDO().GetLong(StartedKey)));
            }
            string leader = HeadlightRules.Leader(active, engines);
            return leader == null ? Mode.Off : leader == _cart.GetCartId() ? Mode.Front : running ? Mode.Tail : Mode.Stopped;
        }

        private void Create()
        {
            if (_bodyMesh == null)
            {
                _bodyMesh = Lamps(Radius, Depth, LampZ + Depth / 2f);
                _glassMesh = Lamps(Radius * 0.8f, 0.01f, LampZ + Depth + 0.002f);
            }
            if (_bodyPaint == null)
            {
                _bodyPaint = Paint(new Color(0.12f, 0.12f, 0.13f));
                for (int i = 0; i < Glass.Length; i++)
                {
                    Glass[i] = Paint(i <= (int)Mode.Front ? new Color(0.55f, 0.55f, 0.52f) : new Color(0.5f, 0.03f, 0.02f));
                    if (i != (int)Mode.Off) Glass[i].EnableKeyword("_EMISSION");
                }
            }
            _lamps = new GameObject("rrmm_headlights") { layer = gameObject.layer };
            _lamps.transform.SetParent(transform, false);
            Part("Body", _bodyMesh).sharedMaterial = _bodyPaint;
            _glass = Part("Glass", _glassMesh);
            _glass.sharedMaterial = Glass[(int)Mode.Off];

            var beam = new GameObject("Beam");
            beam.transform.SetParent(_lamps.transform, false);
            beam.transform.localPosition = new Vector3(0f, LampY, BeamZ);
            beam.transform.localRotation = Quaternion.Euler(Tilt, 0f, 0f);
            _beam = beam.AddComponent<Light>();
            _beam.enabled = false;
            _beam.type = LightType.Spot;
            _beam.shadowStrength = 0.9f;
        }

        private static Material Paint(Color color) => new Material(MapPieces.Paint) { mainTexture = Icons.Solid(color) };

        /// <summary>A pair of round plates. They face along X here, and <see cref="Part"/> turns them to the front.</summary>
        private static Mesh Lamps(float radius, float depth, float z)
        {
            var shape = new ShapeMesh();
            foreach (float x in new[] { -LampX, LampX }) shape.Disc(new Vector3(z, LampY, x), radius, depth);
            return shape.ToMesh("rrmm_lamps");
        }

        private MeshRenderer Part(string name, Mesh mesh)
        {
            var part = new GameObject(name) { layer = gameObject.layer };
            part.transform.SetParent(_lamps.transform, false);
            part.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            return part.AddComponent<MeshRenderer>();
        }
    }
}
