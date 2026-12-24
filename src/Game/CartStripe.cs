using System.Collections.Generic;
using BalrondCargoSystems;
using HarmonyLib;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// A stripe around a train cart in the color of the line it is on. Every player's game paints its own, from the map.
    /// </summary>
    public sealed class CartStripe : MonoBehaviour
    {
        private const float LookInterval = 0.5f;
        /// <summary>How far the middle of a cart may be from a track of the map. The map leaves out small bends.</summary>
        private const float OnTrack = 2.5f;

        // All carts of Rune Rails have the same body. The stripe covers the plank below its iron edge, in metres.
        private const float Bottom = 0.705f, Top = 0.807f, Thick = 0.03f;
        private const float SideX = 0.62f, SideLength = 1.62f, EndLength = 0.98f, FrontZ = 0.89f, BackZ = -0.915f;

        private static Mesh _mesh;

        private ZNetView _view;
        private GameObject _stripe;
        private Material _material;
        private Vector3 _lookedAt;
        private int _revision = -1, _line = -1;
        private float _next;

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            // A cart that is only being placed has no saved object behind it.
            if (GUIManager.IsHeadless() || _view == null || _view.GetZDO() == null) enabled = false;
        }

        private void Update()
        {
            if (Time.time < _next || !_view.IsValid()) return;
            _next = Time.time + LookInterval;
            bool moved = (transform.position - _lookedAt).sqrMagnitude > 0.04f;
            if (moved || _revision != MapNetwork.Revision)
            {
                _lookedAt = transform.position;
                _revision = MapNetwork.Revision;
                _line = MapNetwork.Map.LineAt(RailGeometry.ToP3(_lookedAt), OnTrack, _line);
            }
            bool show = _line >= 0 && _line < MapNetwork.Map.Presets.Count && Settings.Enabled.Value && Settings.CartStripes.Value;
            if (show && _stripe == null) Create();
            if (_stripe != null && _stripe.activeSelf != show) _stripe.SetActive(show);
            if (!show) return;
            Texture2D color = Icons.Solid(Settings.ToColor(MapNetwork.Map.Presets[_line].Color));
            if (_material.mainTexture != color) _material.mainTexture = color;
        }

        private void Create()
        {
            if (_mesh == null)
            {
                float y = (Bottom + Top) / 2f, tall = Top - Bottom;
                var shape = new ShapeMesh();
                foreach (float x in new[] { -SideX, SideX })
                    shape.Box(new Vector3(x - Mathf.Sign(x) * Thick / 2f, y, 0.01f), new Vector3(Thick, tall, SideLength));
                shape.Box(new Vector3(0f, y, FrontZ - Thick / 2f), new Vector3(EndLength, tall, Thick));
                shape.Box(new Vector3(0f, y, BackZ + Thick / 2f), new Vector3(EndLength, tall, Thick));
                _stripe = shape.Build(transform, "rrmm_stripe", MapPieces.Paint);
                _mesh = _stripe.GetComponent<MeshFilter>().sharedMesh;
            }
            else
            {
                _stripe = new GameObject("rrmm_stripe") { layer = gameObject.layer };
                _stripe.transform.SetParent(transform, false);
                _stripe.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _stripe.AddComponent<MeshRenderer>().sharedMaterial = MapPieces.Paint;
            }
            // A copy of its own, so that every cart can have another color.
            _material = _stripe.GetComponent<MeshRenderer>().material;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }

    [HarmonyPatch]
    internal static class CartPatches
    {
        [HarmonyPatch(typeof(BCSCartRoot), "Awake"), HarmonyPostfix]
        private static void AddStripe(BCSCartRoot __instance)
        {
            if (__instance.GetComponent<CartStripe>() == null) __instance.gameObject.AddComponent<CartStripe>();
        }
    }
}
