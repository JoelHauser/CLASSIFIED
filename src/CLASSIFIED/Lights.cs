using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace CLASSIFIED
{
    /// <summary>
    /// Light, drawn as soft-textured quads in one mesh: halos, sparks, dust, rings of light, and
    /// the shine on the logo. One graphic is one draw however many quads it holds, and it makes no
    /// garbage: fixed arrays, refilled in place. Quads not used this time are folded to nothing.
    ///
    /// Fill it between <see cref="Begin"/> and <see cref="Commit"/>. With no picture given it
    /// samples Art.Soft: the whole of it for a halo, a line across it for the soft profile of a
    /// ring, its middle for a solid fill.
    /// </summary>
    internal class Lights : MaskableGraphic
    {
        public Lights(IntPtr pointer) : base(pointer) { }

        private Texture _picture;
        private Mesh _mesh;
        private Vector3[] _positions = new Vector3[0];
        private Color32[] _colors = new Color32[0];
        private Vector2[] _uvs = new Vector2[0];
        private int[] _indices = new int[0];
        private int _capacity;
        private int _count;
        private int _drawn;
        private bool _resized;

        public override Texture mainTexture
        {
            get
            {
                try { return _picture != null ? _picture : Art.Soft; }
                catch (Exception) { return null; }
            }
        }

        /// <param name="capacity">The most quads it can hold; any past it are left out.</param>
        internal static Lights Create(string name, Transform parent, int capacity)
        {
            var go = Il2CppCompat.NewRect(name);
            go.transform.SetParent(parent, false);
            var lights = go.AddComponent<Lights>();
            lights.raycastTarget = false;
            var rect = go.transform.Cast<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2 { x = 0.5f, y = 0.5f };
            rect.sizeDelta = UMath.Vector2Zero;
            lights.Allocate(capacity);
            return lights;
        }

        private void Allocate(int capacity)
        {
            _capacity = capacity;
            _positions = new Vector3[capacity * 4];
            _colors = new Color32[capacity * 4];
            _uvs = new Vector2[capacity * 4];
            _indices = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                int v = i * 4;
                int k = i * 6;
                _indices[k] = v;
                _indices[k + 1] = v + 1;
                _indices[k + 2] = v + 2;
                _indices[k + 3] = v;
                _indices[k + 4] = v + 2;
                _indices[k + 5] = v + 3;
            }
            _resized = true;
        }

        /// <summary>What the quads sample instead of the soft disc; null for the disc.</summary>
        internal void SetPicture(Texture picture)
        {
            if (_picture != picture)
            {
                _picture = picture;
                SetMaterialDirty();
            }
        }

        internal void Begin()
        {
            _count = 0;
        }

        internal void Commit()
        {
            if (_count == 0 && _drawn == 0)
            {
                return;
            }
            // Fold away what the last fill used and this one does not.
            for (int i = _count * 4; i < _drawn * 4; i++)
            {
                _positions[i] = UMath.Vector3Zero;
            }
            _drawn = _count;
            SetVerticesDirty();
        }

        /// <summary>A corner of the quad being added, 0 to 3 in order round it.</summary>
        private void Corner(int corner, float x, float y, float u, float v, Color32 color)
        {
            int i = _count * 4 + corner;
            _positions[i] = new Vector3 { x = x, y = y, z = 0f };
            _uvs[i] = new Vector2 { x = u, y = v };
            _colors[i] = color;
        }

        /// <summary>A soft spot of light.</summary>
        internal void Halo(float x, float y, float width, float height, Color32 color)
        {
            if (_count >= _capacity || color.a == 0)
            {
                return;
            }
            float w = width * 0.5f;
            float h = height * 0.5f;
            Corner(0, x - w, y - h, 0f, 0f, color);
            Corner(1, x - w, y + h, 0f, 1f, color);
            Corner(2, x + w, y + h, 1f, 1f, color);
            Corner(3, x + w, y - h, 1f, 0f, color);
            _count++;
        }

        /// <summary>A soft streak centred on (x, y), along the direction (dx, dy), which has length 1.</summary>
        internal void Streak(float x, float y, float dx, float dy, float length, float width, Color32 color)
        {
            if (_count >= _capacity || color.a == 0)
            {
                return;
            }
            float ax = dx * length * 0.5f;
            float ay = dy * length * 0.5f;
            float bx = -dy * width * 0.5f;
            float by = dx * width * 0.5f;
            Corner(0, x - ax - bx, y - ay - by, 0f, 0f, color);
            Corner(1, x - ax + bx, y - ay + by, 0f, 1f, color);
            Corner(2, x + ax + bx, y + ay + by, 1f, 1f, color);
            Corner(3, x + ax - bx, y + ay - by, 1f, 0f, color);
            _count++;
        }

        /// <summary>A plain rectangle, its left and right ends each their own colour.</summary>
        internal void Fill(float left, float bottom, float right, float top, Color32 from, Color32 to)
        {
            if (_count >= _capacity)
            {
                return;
            }
            Corner(0, left, bottom, 0.5f, 0.5f, from);
            Corner(1, left, top, 0.5f, 0.5f, from);
            Corner(2, right, top, 0.5f, 0.5f, to);
            Corner(3, right, bottom, 0.5f, 0.5f, to);
            _count++;
        }

        /// <summary>
        /// A soft band of light along a circle, clockwise from <paramref name="start"/> degrees
        /// (0 = up), its colour running from one end to the other.
        /// </summary>
        internal void Ring(float radius, float width, float start, float sweep, Color32 from, Color32 to, int steps)
        {
            float inner = radius - width * 0.5f;
            float outer = radius + width * 0.5f;
            float a = start * Mathf.Deg2Rad;
            float s0 = UMath.Sin(a);
            float c0 = UMath.Cos(a);
            Color32 last = from;
            for (int i = 1; i <= steps && _count < _capacity; i++)
            {
                float f = i / (float)steps;
                a = (start + sweep * f) * Mathf.Deg2Rad;
                float s1 = UMath.Sin(a);
                float c1 = UMath.Cos(a);
                Color32 next = UMath.Lerp(from, to, f);
                Corner(0, s0 * inner, c0 * inner, 0.5f, 0f, last);
                Corner(1, s0 * outer, c0 * outer, 0.5f, 1f, last);
                Corner(2, s1 * outer, c1 * outer, 0.5f, 1f, next);
                Corner(3, s1 * inner, c1 * inner, 0.5f, 0f, next);
                _count++;
                s0 = s1;
                c0 = c1;
                last = next;
            }
        }

        /// <summary>The soft outside of a rectangle, for a shadow or a glow: nothing is drawn inside it.</summary>
        internal void SoftEdge(float left, float bottom, float right, float top, float margin, Color32 color)
        {
            for (int side = 0; side < 8 && _count < _capacity; side++)
            {
                // Round the rectangle: a side, then the corner after it.
                bool west = side == 0 || side == 1 || side == 7;
                bool east = side == 3 || side == 4 || side == 5;
                bool north = side == 1 || side == 2 || side == 3;
                bool south = side == 5 || side == 6 || side == 7;
                float x0 = west ? left - margin : east ? right : left;
                float x1 = west ? left : east ? right + margin : right;
                float y0 = south ? bottom - margin : north ? top : bottom;
                float y1 = south ? bottom : north ? top + margin : top;
                float u0 = west ? 0f : 0.5f;
                float u1 = east ? 1f : 0.5f;
                float v0 = south ? 0f : 0.5f;
                float v1 = north ? 1f : 0.5f;
                Corner(0, x0, y0, u0, v0, color);
                Corner(1, x0, y1, u0, v1, color);
                Corner(2, x1, y1, u1, v1, color);
                Corner(3, x1, y0, u1, v0, color);
                _count++;
            }
        }

        // ---- shine ----------------------------------------------------------------------------

        private static Vector2[] _clipFrom = new Vector2[16];
        private static Vector2[] _clipTo = new Vector2[16];

        /// <summary>
        /// The part of a convex polygon between two parallel lines, its brightness running from
        /// one line to the other. The lines cross the direction (nx, ny), which has length 1, at
        /// <paramref name="near"/> and <paramref name="far"/>. Its texture coordinates are
        /// <paramref name="uv"/> laid over <paramref name="over"/>, so a shine on a picture keeps
        /// to the picture's own shape.
        /// </summary>
        internal void Slice(Vector2[] polygon, float nx, float ny, float near, float far, Color32 nearColor, Color32 farColor, Rect over, Rect uv)
        {
            int n = polygon.Length;
            for (int i = 0; i < n; i++)
            {
                _clipFrom[i] = polygon[i];
            }
            n = Clip(n, nx, ny, near, 1f);
            n = Clip(n, nx, ny, far, -1f);
            // A fan of triangles, two to a quad.
            for (int i = 1; i < n - 1 && _count < _capacity; i += 2)
            {
                SliceCorner(0, _clipFrom[0], nx, ny, near, far, nearColor, farColor, over, uv);
                SliceCorner(1, _clipFrom[i], nx, ny, near, far, nearColor, farColor, over, uv);
                SliceCorner(2, _clipFrom[i + 1], nx, ny, near, far, nearColor, farColor, over, uv);
                SliceCorner(3, _clipFrom[i + 2 < n ? i + 2 : i + 1], nx, ny, near, far, nearColor, farColor, over, uv);
                _count++;
            }
        }

        private void SliceCorner(int corner, Vector2 p, float nx, float ny, float near, float far, Color32 nearColor, Color32 farColor, Rect over, Rect uv)
        {
            float f = (p.x * nx + p.y * ny - near) / (far - near);
            Corner(corner, p.x, p.y,
                UMath.X(uv) + (p.x - UMath.X(over)) / UMath.Width(over) * UMath.Width(uv),
                UMath.Y(uv) + (p.y - UMath.Y(over)) / UMath.Height(over) * UMath.Height(uv),
                UMath.Lerp(nearColor, farColor, f));
        }

        /// <summary>Keeps the side of the line where sign * (p.n - at) is positive. Works on _clipFrom.</summary>
        private static int Clip(int n, float nx, float ny, float at, float sign)
        {
            int kept = 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = _clipFrom[i];
                Vector2 b = _clipFrom[(i + 1) % n];
                float da = sign * (a.x * nx + a.y * ny - at);
                float db = sign * (b.x * nx + b.y * ny - at);
                if (da >= 0f)
                {
                    _clipTo[kept++] = a;
                }
                if ((da > 0f && db < 0f) || (da < 0f && db > 0f))
                {
                    float f = da / (da - db);
                    _clipTo[kept++] = new Vector2 { x = a.x + (b.x - a.x) * f, y = a.y + (b.y - a.y) * f };
                }
            }
            Vector2[] swap = _clipFrom;
            _clipFrom = _clipTo;
            _clipTo = swap;
            return kept;
        }

        // ---- the mesh -------------------------------------------------------------------------

        // SPT 5 (IL2CPP): no OnPopulateMesh override (see Shape). The quads are filled in C# arrays, where
        // a write is just a write, and copied across in one go. Every override here is called from native
        // UI code, so nothing may escape them.
        private Il2CppStructArray<Vector3> _meshPositions;
        private Il2CppStructArray<Color32> _meshColors;
        private Il2CppStructArray<Vector2> _meshUvs;
        private static bool _failed;

        public override void UpdateGeometry()
        {
            try
            {
                // Counted with the terminal's own work, so the log's ms/frame includes it.
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                Upload();
                StartupTracker.NoteTerminal((System.Diagnostics.Stopwatch.GetTimestamp() - started) / (float)System.Diagnostics.Stopwatch.Frequency, frame: false);
            }
            catch (Exception e)
            {
                if (!_failed)
                {
                    _failed = true;
                    ClassifiedPlugin.Logger.LogError("Light mesh failed (logged once): " + e);
                }
            }
        }

        private void Upload()
        {
            if (_mesh == null)
            {
                _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                _mesh.MarkDynamic();
                _resized = true;
            }
            if (_resized)
            {
                _mesh.Clear();
                _meshPositions = new Il2CppStructArray<Vector3>(_positions.Length);
                _meshColors = new Il2CppStructArray<Color32>(_colors.Length);
                _meshUvs = new Il2CppStructArray<Vector2>(_uvs.Length);
            }
            _positions.AsSpan().CopyTo(_meshPositions.AsSpan());
            _colors.AsSpan().CopyTo(_meshColors.AsSpan());
            _uvs.AsSpan().CopyTo(_meshUvs.AsSpan());
            // Property setters and SetUVs only: the other array overloads are invalid IL (see Shape).
            _mesh.vertices = _meshPositions;
            _mesh.colors32 = _meshColors;
            _mesh.SetUVs(0, _meshUvs);
            if (_resized)
            {
                _mesh.SetTriangles(new Il2CppStructArray<int>(_indices), 0, _indices.Length, 0, false, 0);
                _resized = false;
            }
            canvasRenderer.SetMesh(_mesh);
        }

        public override void OnDestroy()
        {
            try
            {
                base.OnDestroy();
                if (_mesh != null)
                {
                    Destroy(_mesh);
                }
            }
            catch (Exception e)
            {
                ClassifiedPlugin.Logger.LogError("Light clean-up failed: " + e);
            }
        }
    }
}
