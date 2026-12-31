using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CLASSIFIED
{
    /// <summary>
    /// A UI graphic made of flat polygons: the emblem, the rings and the corner brackets.
    /// UI meshes get no anti-aliasing, so every edge carries a fringe one pixel wide that fades to
    /// clear; that is what keeps the diagonals and the turning rings from looking jagged.
    ///
    /// Build it once with the helpers, then <see cref="Commit"/>. Animate it through its
    /// transform and <c>canvasRenderer.SetAlpha</c>, which move or fade it without rebuilding
    /// the mesh.
    /// </summary>
    internal class Shape : MaskableGraphic
    {
        public Shape(System.IntPtr pointer) : base(pointer) { }

        private readonly Il2CppBuffer<Vector3> _positions = new Il2CppBuffer<Vector3>(32);
        private readonly Il2CppBuffer<Color32> _colors = new Il2CppBuffer<Color32>(32);
        private readonly Il2CppBuffer<int> _indices = new Il2CppBuffer<int>(64);

        // Scratch space for the polygons, shared by every shape: the drawings rebuilt each
        // frame then make no garbage. Main thread only, like all UI.
        private static readonly Vector2[] Tri3 = new Vector2[3];
        private static readonly Vector2[] Quad4 = new Vector2[4];
        private static Vector2[] _outer = new Vector2[16];

        /// <summary>Width of the soft edge, in canvas units. One pixel on a pixel-sized canvas.</summary>
        internal float Feather = 1f;

        internal static Shape Create(string name, Transform parent)
        {
            var go = Il2CppCompat.NewRect(name);
            go.transform.SetParent(parent, false);
            var shape = go.AddComponent<Shape>();
            shape.raycastTarget = false;
            var rect = go.transform.Cast<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2 { x = 0.5f, y = 0.5f };
            rect.sizeDelta = UMath.Vector2Zero;
            return shape;
        }

        internal void Clear()
        {
            _positions.Clear();
            _colors.Clear();
            _indices.Clear();
        }

        /// <summary>
        /// Hands the geometry to Unity. The rect is sized to cover every vertex: a mask culls
        /// a graphic by its rect, and a zero-size rect at the centre made a shape inside a mask
        /// vanish or pop in whole as its centre crossed the mask's edge.
        /// </summary>
        internal void Commit()
        {
            float x = 0f;
            float y = 0f;
            for (int i = 0; i < _positions.Count; i++)
            {
                Vector3 p = _positions[i];
                x = UMath.Max(x, UMath.Abs(p.x));
                y = UMath.Max(y, UMath.Abs(p.y));
            }
            rectTransform.sizeDelta = new Vector2 { x = x * 2f, y = y * 2f };
            SetVerticesDirty();
        }

        /// <summary>A filled convex polygon, either winding, with a soft outer edge.</summary>
        internal void Polygon(Vector2[] points, Color32 color)
        {
            int n = points.Length;
            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = points[i];
                Vector2 b = points[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
            }
            float outward = area > 0f ? 1f : -1f;

            // Each corner's fringe point sits along the mitre of its two edges.
            if (_outer.Length < n)
            {
                _outer = new Vector2[n];
            }
            Vector2[] outer = _outer;
            for (int i = 0; i < n; i++)
            {
                Vector2 previous = points[(i + n - 1) % n];
                Vector2 here = points[i];
                Vector2 next = points[(i + 1) % n];
                Vector2 n0 = UMath.Mul(EdgeNormal(previous, here), outward);
                Vector2 n1 = UMath.Mul(EdgeNormal(here, next), outward);
                Vector2 mitre = UMath.Normalized((UMath.Add(n0, n1)));
                float length = Feather / UMath.Max(UMath.Dot(mitre, n1), 0.25f);
                outer[i] = UMath.Add(here, UMath.Mul(mitre, length));
            }

            Color32 clear = Clear(color);
            int start = _positions.Count;
            for (int i = 0; i < n; i++)
            {
                Add(points[i], color);
            }
            for (int i = 0; i < n; i++)
            {
                Add(outer[i], clear);
            }
            for (int i = 1; i < n - 1; i++)
            {
                Index(start, start + i, start + i + 1);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Index(start + i, start + n + i, start + n + j);
                Index(start + i, start + n + j, start + j);
            }
        }

        internal void Tri(Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            Tri3[0] = a;
            Tri3[1] = b;
            Tri3[2] = c;
            Polygon(Tri3, color);
        }

        /// <summary>
        /// A filled rectangle with rounded corners, each with its own radius (0 for square),
        /// top-left, top-right, bottom-right, bottom-left. Soft-edged like everything else here,
        /// so card-like things look manufactured rather than cut out.
        /// </summary>
        internal void RoundedRect(Vector2 centre, float width, float height, float tl, float tr, float br, float bl, Color32 color)
        {
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            var points = new List<Vector2>(40);
            Corner(points, UMath.Add(centre, new Vector2 { x = -hw + tl, y = hh - tl }), tl, 90f, 180f);
            Corner(points, UMath.Add(centre, new Vector2 { x = -hw + bl, y = -hh + bl }), bl, 180f, 270f);
            Corner(points, UMath.Add(centre, new Vector2 { x = hw - br, y = -hh + br }), br, 270f, 360f);
            Corner(points, UMath.Add(centre, new Vector2 { x = hw - tr, y = hh - tr }), tr, 0f, 90f);
            Polygon(points.ToArray(), color);
        }

        internal void RoundedRect(Vector2 centre, float width, float height, float radius, Color32 color) =>
            RoundedRect(centre, width, height, radius, radius, radius, radius, color);

        /// <summary>A quarter circle of points, anticlockwise from <paramref name="from"/> degrees (0 = right).</summary>
        private static void Corner(List<Vector2> points, Vector2 centre, float radius, float from, float to)
        {
            if (radius <= 0.01f)
            {
                points.Add(centre);
                return;
            }
            for (int i = 0; i <= 6; i++)
            {
                float a = UMath.Lerp(from, to, i / 6f) * Mathf.Deg2Rad;
                points.Add(UMath.Add(centre, UMath.Mul(new Vector2 { x = UMath.Cos(a), y = UMath.Sin(a) }, radius)));
            }
        }

        /// <summary>A filled circle.</summary>
        internal void Disc(Vector2 centre, float radius, Color32 color)
        {
            int n = UMath.Clamp(UMath.CeilToInt(radius * 1.5f), 10, 40);
            var points = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                points[i] = UMath.Add(centre, UMath.Mul(new Vector2 { x = UMath.Cos(a), y = UMath.Sin(a) }, radius));
            }
            Polygon(points, color);
        }

        internal void Line(Vector2 a, Vector2 b, float width, Color32 color)
        {
            Vector2 side = UMath.Mul(UMath.Normalized(new Vector2 { x = -(UMath.Sub(b, a)).y, y = (UMath.Sub(b, a)).x }), (width * 0.5f));
            Quad4[0] = UMath.Sub(a, side);
            Quad4[1] = UMath.Add(a, side);
            Quad4[2] = UMath.Add(b, side);
            Quad4[3] = UMath.Sub(b, side);
            Polygon(Quad4, color);
        }

        /// <summary>A band between two radii, clockwise from <paramref name="startDegrees"/> (0 = up), soft on every side.</summary>
        internal void Arc(float radius, float thickness, float startDegrees, float sweepDegrees, Color32 color)
        {
            if (sweepDegrees <= 0f)
            {
                return;
            }
            bool closed = sweepDegrees >= 359.99f;
            float inner = radius - thickness * 0.5f;
            float outer = radius + thickness * 0.5f;
            // Each side about 2.5 pixels long whatever the ring's size, so a big ring on a big
            // screen stays as round as a small one: its soft edge shows any flat run.
            int least = UMath.Max(2, UMath.CeilToInt(sweepDegrees / 3f));
            int steps = UMath.Clamp(UMath.CeilToInt(sweepDegrees * Mathf.Deg2Rad * outer / 2.5f), least, 720);
            Color32 clear = Clear(color);

            // Four rings of vertices per step: clear, solid, solid, clear.
            int start = _positions.Count;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 d = Direction(startDegrees + sweepDegrees * i / steps);
                Add(UMath.Mul(d, (inner - Feather)), clear);
                Add(UMath.Mul(d, inner), color);
                Add(UMath.Mul(d, outer), color);
                Add(UMath.Mul(d, (outer + Feather)), clear);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = start + i * 4;
                int b = a + 4;
                for (int k = 0; k < 3; k++)
                {
                    Index(a + k, a + k + 1, b + k + 1);
                    Index(a + k, b + k + 1, b + k);
                }
            }

            if (!closed)
            {
                // Soft ends, pushed out along the tangent.
                Cap(startDegrees, inner, outer, -1f, color);
                Cap(startDegrees + sweepDegrees, inner, outer, 1f, color);
            }
        }

        private void Cap(float degrees, float inner, float outer, float sign, Color32 color)
        {
            Vector2 d = Direction(degrees);
            Vector2 tangent = UMath.Mul(new Vector2 { x = d.y, y = -d.x }, (sign * Feather));
            Color32 clear = Clear(color);
            int start = _positions.Count;
            Add(UMath.Mul(d, inner), color);
            Add(UMath.Mul(d, outer), color);
            Add(UMath.Add(UMath.Mul(d, outer), tangent), clear);
            Add(UMath.Add(UMath.Mul(d, inner), tangent), clear);
            Index(start, start + 1, start + 2);
            Index(start, start + 2, start + 3);
        }

        private static Vector2 EdgeNormal(Vector2 a, Vector2 b)
        {
            Vector2 e = UMath.Normalized((UMath.Sub(b, a)));
            return new Vector2 { x = e.y, y = -e.x };
        }

        private static Vector2 Direction(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2 { x = UMath.Sin(radians), y = UMath.Cos(radians) };
        }

        private static Color32 Clear(Color32 color) => new Color32 { r = color.r, g = color.g, b = color.b, a = 0 };

        private void Add(Vector2 position, Color32 color)
        {
            _positions.Add(UMath.ToVector3(position));
            _colors.Add(color);
        }

        private void Index(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        // SPT 5 (IL2CPP): no OnPopulateMesh override. Graphic has two virtual OnPopulateMesh overloads
        // (VertexHelper, and the obsolete Mesh one the legacy path calls); an injected override can end up
        // in the wrong slot, and the exception from VertexHelper.Clear() on a Mesh crossed back into native
        // code and killed the game (CoreCLR ExecutionEngineException). The mesh is built here instead and
        // handed to the CanvasRenderer, the way Hologram does it.
        private Mesh _shapeMesh;
        // One picture coordinate per vertex, all zero and never written: these shapes are flat colour.
        private Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector2> _shapeUvs;
        private static bool _shapeFailed;

        public override void UpdateGeometry()
        {
            // Called from native UI code: nothing may escape it.
            try
            {
                // Counted with the terminal's own work, so the log's ms/frame includes it.
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_shapeMesh == null)
                {
                    _shapeMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    _shapeMesh.MarkDynamic();
                }
                var positions = _positions.Upload();
                if (_shapeUvs == null || _shapeUvs.Length != positions.Length)
                {
                    _shapeUvs = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector2>(positions.Length);
                }

                // Property setters, whole buffers: every SetVertices/SetColors array overload ends in an interop wrapper with invalid IL
                // (InvalidProgramException). Unused tail vertices are never indexed, so nothing extra draws.
                _shapeMesh.Clear();
                _shapeMesh.vertices = positions;
                _shapeMesh.colors32 = _colors.Upload();
                _shapeMesh.SetUVs(0, _shapeUvs);
                _shapeMesh.SetTriangles(_indices.Upload(), 0, _indices.Count, 0, false, 0);
                canvasRenderer.SetMesh(_shapeMesh);
                StartupTracker.NoteTerminal((System.Diagnostics.Stopwatch.GetTimestamp() - started) / (float)System.Diagnostics.Stopwatch.Frequency, frame: false);
            }
            catch (System.Exception e)
            {
                if (!_shapeFailed)
                {
                    _shapeFailed = true;
                    ClassifiedPlugin.Logger.LogError("Shape mesh failed (logged once): " + e);
                }
            }
        }

        /// <summary>The mesh is hidden from Unity's own clean-up, so it goes with the shape or never.</summary>
        public override void OnDestroy()
        {
            try
            {
                base.OnDestroy();
                if (_shapeMesh != null)
                {
                    Destroy(_shapeMesh);
                }
            }
            catch (System.Exception e)
            {
                ClassifiedPlugin.Logger.LogWarning("Shape cleanup failed: " + e.Message);
            }
        }
    }
}
