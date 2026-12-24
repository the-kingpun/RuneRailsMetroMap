using System.Collections.Generic;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Collects simple solid shapes into one mesh at their real size. Unlike scaled Unity
    /// primitives, this gives every shape a wood texture of the same scale.
    /// </summary>
    internal sealed class ShapeMesh
    {
        private readonly List<Vector3> _vertices = new List<Vector3>(), _normals = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<int> _triangles = new List<int>();

        /// <summary>A box. The wood grain follows its longest side.</summary>
        public ShapeMesh Box(Vector3 center, Vector3 size)
        {
            Vector3 half = size / 2f;
            int grain = size.y >= size.x && size.y >= size.z ? 1 : size.x >= size.z ? 0 : 2;
            for (int axis = 0; axis < 3; axis++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                if (u == grain) { u = v; v = grain; }
                Vector3 normal = Unit(axis) * sign, a = Unit(u) * half[u], b = Unit(v) * half[v];
                Vector3 middle = center + normal * half[axis];
                Face(normal, u, v, middle - a - b, middle + a - b, middle + a + b, middle - a + b);
            }
            return this;
        }

        /// <summary>A flat plate in the Y/Z plane with a convex outline, given as (z, y) around its middle.</summary>
        public ShapeMesh Plate(Vector3 center, float thickness, params Vector2[] outline)
        {
            Vector3 half = Vector3.right * thickness / 2f;
            Vector3 At(Vector2 p) => center + new Vector3(0f, p.y, p.x);
            var points = new Vector3[outline.Length];
            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int i = 0; i < points.Length; i++) points[i] = At(outline[i]) + half * sign;
                Face(Vector3.right * sign, 2, 1, points);
            }
            Vector2 middle = Vector2.zero;
            foreach (Vector2 p in outline) middle += p / outline.Length;
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length], out2 = new Vector2(b.y - a.y, a.x - b.x).normalized;
                if (Vector2.Dot(out2, a - middle) < 0f) out2 = -out2;
                Vector3 normal = new Vector3(0f, out2.y, out2.x);
                Face(normal, 0, Mathf.Abs(normal.y) > 0.7f ? 2 : 1, At(a) - half, At(a) + half, At(b) + half, At(b) - half);
            }
            return this;
        }

        /// <summary>A round plate in the Y/Z plane.</summary>
        public ShapeMesh Disc(Vector3 center, float radius, float thickness) => Plate(center, thickness, Circle(radius, 32));

        /// <summary>An upright round pole.</summary>
        public ShapeMesh Pole(Vector3 bottom, float radius, float height)
        {
            const int sides = 12;
            Vector2[] ring = Circle(radius, sides);
            Vector3 up = Vector3.up * height;
            Vector3 At(int i) => bottom + new Vector3(ring[i % sides].x, 0f, ring[i % sides].y);
            var top = new Vector3[sides];
            var foot = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                foot[i] = At(i);
                top[i] = foot[i] + up;
                Vector3 normal = ((At(i) + At(i + 1)) / 2f - bottom).normalized;
                Face(normal, Mathf.Abs(normal.x) > 0.7f ? 2 : 0, 1, At(i), At(i + 1), At(i + 1) + up, At(i) + up);
            }
            Face(Vector3.up, 0, 2, top);
            Face(Vector3.down, 0, 2, foot);
            return this;
        }

        private static Vector2[] Circle(float radius, int sides)
        {
            var points = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / sides;
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            }
            return points;
        }

        private static Vector3 Unit(int axis) => axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;

        /// <summary>A convex flat face. The texture repeats every metre along the two given axes.</summary>
        private void Face(Vector3 normal, int u, int v, params Vector3[] points)
        {
            int first = _vertices.Count;
            foreach (Vector3 p in points)
            {
                _vertices.Add(p);
                _normals.Add(normal);
                _uv.Add(new Vector2(p[u] + 0.5f, p[v]));
            }
            // Unity shows the side of a triangle that this product points to.
            bool turned = Vector3.Dot(Vector3.Cross(points[1] - points[0], points[2] - points[0]), normal) < 0f;
            for (int i = 1; i + 1 < points.Length; i++)
            {
                _triangles.Add(first);
                _triangles.Add(first + (turned ? i + 1 : i));
                _triangles.Add(first + (turned ? i : i + 1));
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uv);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            // Final, and closed to other mods that merge or simplify models: signs change after they are built.
            mesh.UploadMeshData(true);
            return mesh;
        }

        public GameObject Build(Transform parent, string name, Material material)
        {
            Mesh mesh = ToMesh("rrmm_" + name);
            var shape = new GameObject(name) { layer = parent.gameObject.layer };
            shape.transform.SetParent(parent, false);
            shape.AddComponent<MeshFilter>().sharedMesh = mesh;
            shape.AddComponent<MeshRenderer>().sharedMaterial = material;
            return shape;
        }
    }
}
