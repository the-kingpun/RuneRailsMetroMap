using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>The red line that shows where a marker snaps while it is being placed. It shows through everything.</summary>
    internal sealed class GuideLine : MonoBehaviour
    {
        private static readonly int DepthTest = Shader.PropertyToID("unity_GUIZTestMode");
        private static Material _material;

        /// <summary>The UI material: always there, see-through and not lit by the world.</summary>
        public static Material Material
        {
            get
            {
                if (_material == null)
                    _material = Setup(new Material(Canvas.GetDefaultCanvasMaterial()) { mainTexture = Icons.Solid(new Color(1f, 0.05f, 0.02f, 0.5f)) });
                return _material;
            }
        }

        private static Material Setup(Material material)
        {
            material.SetInt(DepthTest, (int)UnityEngine.Rendering.CompareFunction.Always);
            return material;
        }

        // The game gives a piece that is being placed its own copies of all materials, before the first frame.
        private void Start() => Setup(GetComponent<MeshRenderer>().material);

        private void OnDestroy() => Destroy(GetComponent<MeshRenderer>().material);
    }
}
