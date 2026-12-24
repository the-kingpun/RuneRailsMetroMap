using System.Collections.Generic;
using System.Linq;
using BalrondCargoSystems;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// A hand-held remote control. The attack button stops all moving trains around the player, and the secondary attack
    /// button calls a train to the station that the player is in.
    /// </summary>
    internal static class CartRemote
    {
        private const string PrefabName = "rrmm_cart_remote";
        private const float StopDistance = 100f;
        /// <summary>A button that is held down asks the game for a new attack all the time. It counts once.</summary>
        private const float HeldDown = 0.3f;
        private static readonly float[] _asked = { -1f, -1f };

        public static void Create()
        {
            var config = new ItemConfig
            {
                Name = "$rrmm_item_remote",
                Description = "$rrmm_item_remote_desc",
                CraftingStation = "forge",
                Icon = Icons.BuiltIn("item_remote.png"),
                Requirements = Rules.DefaultMaterials(Rules.Remote).Select(m => new RequirementConfig(m.Key, m.Value)).ToArray()
            };
            var item = new CustomItem(PrefabName, "Club", config);
            GameObject prefab = item.ItemPrefab;
            for (int i = prefab.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(prefab.transform.GetChild(i).gameObject);
            Build(prefab);

            ItemDrop.ItemData.SharedData shared = item.ItemDrop.m_itemData.m_shared;
            // The game asks only this kind of item to attack. What happens then is up to Press.
            shared.m_itemType = ItemDrop.ItemData.ItemType.OneHandedWeapon;
            shared.m_skillType = Skills.SkillType.None;
            shared.m_damages = shared.m_damagesPerLevel = new HitData.DamageTypes();
            shared.m_attackForce = shared.m_blockPower = shared.m_deflectionForce = 0f;
            shared.m_backstabBonus = shared.m_timedBlockBonus = 1f;
            shared.m_maxQuality = 1;
            shared.m_useDurability = false;
            shared.m_weight = 0.5f;
            shared.m_movementModifier = 0f;
            ItemManager.Instance.AddItem(item);
            Rules.SetRemote(item.Recipe.Recipe);
        }

        /// <summary>The hand holds it at the origin, and it points along Z. The buttons are on top.</summary>
        private static void Build(GameObject prefab)
        {
            // Without the game's own name for this part, the remote would not be seen in the hand.
            var attach = new GameObject("attach") { layer = prefab.layer };
            attach.transform.SetParent(prefab.transform, false);
            var box = attach.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0f, 0.05f);
            box.size = new Vector3(0.07f, 0.05f, 0.25f);
            var model = new GameObject("Model") { layer = prefab.layer };
            model.transform.SetParent(attach.transform, false);
            attach.AddComponent<RemoteGrip>();

            Transform looks = model.transform;
            const float top = 0.0135f;
            Material black = MapPieces.Plain(0.09f, 0.09f, 0.1f), grey = MapPieces.Plain(0.55f, 0.56f, 0.58f), white = MapPieces.Plain(0.85f, 0.85f, 0.83f);
            new ShapeMesh()
                .Box(new Vector3(0f, 0f, 0.05f), new Vector3(0.054f, 0.022f, 0.236f))
                .Box(new Vector3(0f, 0.001f, 0.05f), new Vector3(0.048f, 0.024f, 0.24f))
                .Build(looks, "Body", black);
            ShapeMesh Button(float x, float z, float width, float length) =>
                new ShapeMesh().Box(new Vector3(x, top, z), new Vector3(width, 0.006f, length));
            Button(-0.015f, 0.152f, 0.012f, 0.012f).Build(looks, "Power", MapPieces.Plain(0.85f, 0.1f, 0.08f));
            new ShapeMesh().Box(new Vector3(0f, 0.002f, 0.171f), new Vector3(0.03f, 0.014f, 0.004f)).Build(looks, "Lamp", MapPieces.Plain(0.35f, 0.03f, 0.05f));
            var numbers = new ShapeMesh();
            for (int row = 0; row < 4; row++)
            for (int column = -1; column <= 1; column++)
                numbers.Box(new Vector3(column * 0.015f, top, 0.128f - row * 0.014f), new Vector3(0.011f, 0.006f, 0.008f));
            numbers.Build(looks, "Numbers", white);
            // The ring of arrow keys, and the volume and channel keys below it.
            new ShapeMesh()
                .Box(new Vector3(0f, top, 0.062f), new Vector3(0.022f, 0.005f, 0.007f)).Box(new Vector3(0f, top, 0.034f), new Vector3(0.022f, 0.005f, 0.007f))
                .Box(new Vector3(-0.016f, top, 0.048f), new Vector3(0.007f, 0.005f, 0.022f)).Box(new Vector3(0.016f, top, 0.048f), new Vector3(0.007f, 0.005f, 0.022f))
                .Box(new Vector3(0f, top, 0.048f), new Vector3(0.013f, 0.006f, 0.013f))
                .Box(new Vector3(-0.015f, top, 0.013f), new Vector3(0.01f, 0.006f, 0.024f)).Box(new Vector3(0.015f, top, 0.013f), new Vector3(0.01f, 0.006f, 0.024f))
                .Build(looks, "Keys", grey);
            Color[] colors = { new Color(0.8f, 0.1f, 0.08f), new Color(0.1f, 0.55f, 0.2f), new Color(0.95f, 0.75f, 0.1f), new Color(0.1f, 0.3f, 0.75f) };
            for (int i = 0; i < colors.Length; i++)
                Button(-0.0165f + i * 0.011f, -0.012f, 0.008f, 0.006f).Build(looks, "Color" + i, MapPieces.Plain(colors[i].r, colors[i].g, colors[i].b));
        }

        public static bool IsHeldBy(Humanoid user)
        {
            ItemDrop.ItemData item = user.GetCurrentWeapon();
            return item != null && item.m_dropPrefab != null && item.m_dropPrefab.name == PrefabName;
        }

        /// <summary>One of the two attack buttons, instead of an attack.</summary>
        public static void Press(Player player, bool secondary)
        {
            int button = secondary ? 1 : 0;
            bool held = Time.time - _asked[button] < HeldDown;
            _asked[button] = Time.time;
            if (held) return;
            player.m_zanim.SetTrigger("interact");
            if (!Trips.Available) MapNetwork.ShowMessage("$rrmm_remote_broken");
            else if (secondary) Summons.Request(player.transform.position);
            else Stop(player);
        }

        private static void Stop(Player player)
        {
            if (!Rules.Allows(Right.StopTrains)) return;
            var engines = new HashSet<TrainPilot>();
            foreach (BCSCartRoot cart in BCSCartRegistry.GetAll().ToList())
            {
                if (cart == null || cart.GetNetView() == null || !cart.GetNetView().IsValid()) continue;
                if (Vector3.Distance(cart.transform.position, player.transform.position) > StopDistance) continue;
                foreach (BCSCartRoot other in cart.BuildConnectedTrainChain().ToArray())
                {
                    TrainPilot pilot = TrainPilot.Of(other);
                    if (pilot != null && pilot.IsUnderWay) engines.Add(pilot);
                }
            }
            foreach (TrainPilot pilot in engines) pilot.RequestStop();
            MapNetwork.ShowMessage(engines.Count == 0 ? "$rrmm_remote_nothing" : engines.Count == 1 ? "$rrmm_remote_stopped" : engines.Count + " $rrmm_remote_stopped_more");
        }
    }

    /// <summary>
    /// Turns the remote in the hand so that its buttons face up. How the hand is turned depends on the animation, so this
    /// looks at the hand and picks the side of the remote that is up most of the time.
    /// </summary>
    public sealed class RemoteGrip : MonoBehaviour
    {
        private const float Settle = 1.5f;
        private Transform _model;
        private Vector2 _up;
        private int _turn;

        private void Start()
        {
            _model = transform.Find("Model");
            if (_model == null || GetComponentInParent<Humanoid>() == null && GetComponentInParent<VisEquipment>() == null) enabled = false;
        }

        private void LateUpdate()
        {
            Vector3 up = transform.InverseTransformDirection(Vector3.up);
            _up = Vector2.Lerp(new Vector2(up.x, up.y), _up, Mathf.Exp(-Time.deltaTime / Settle));
            int best = _turn;
            for (int i = 0; i < 4; i++)
                // It has to be clearly better, so that the remote does not flip back and forth.
                if (Vector2.Dot(Side(i), _up) > Vector2.Dot(Side(best), _up) + 0.25f) best = i;
            if (best == _turn) return;
            _turn = best;
            _model.localRotation = Quaternion.Euler(0f, 0f, best * 90f);
        }

        /// <summary>Where the buttons point after a number of quarter turns.</summary>
        private static Vector2 Side(int turn) => turn == 0 ? Vector2.up : turn == 1 ? Vector2.left : turn == 2 ? Vector2.down : Vector2.right;
    }
}
