using System;
using UnityEngine;
using UnityEngine.UI;

namespace CLASSIFIED
{
    /// <summary>
    /// The terminal's light: dust drifting behind everything, a glow that rides the head of the
    /// progress ring and the bar, form and a passing glint on the logo, a ring of light as each
    /// step finishes, a burst as access is granted, and an edge and a timer on the notices.
    ///
    /// All of it answers to the load: steps set off the rings, progress moves the heads and
    /// quickens the dust, a slow step turns the heads to the warning colour. All of it is off,
    /// and costs nothing, with Light Effects off. Each part is one mesh (<see cref="Lights"/>).
    /// </summary>
    internal partial class Overlay
    {
        private const float RingRadius = 124f;
        private const float PulseTime = 0.9f;
        private const float BurstTime = 1.1f;
        private const float GlintTime = 1.1f;
        private const float GlintEvery = 6.5f;
        private const int MoteCount = 64;
        private const int SparkCount = 44;
        private const int ShaftCount = 9;

        private Lights _motes;
        private Lights _shafts;
        private Lights _wordLight;
        private Lights _ringLight;
        private Lights _burstLight;
        private Lights _logoLight;
        private Lights _barLight;
        private Lights _memoLight;

        private float _moteClock;
        private float _pulseAt = -10f;
        private float _pulsePower;
        private float _burstAt = -10f;
        private float _glintAt = -10f;
        private float _nextGlint;
        private bool _lockedIn;
        private bool _logoLit;
        private float _barLeft;
        private float _barTop;
        private float _barHead;
        private bool _lightsCleared = true;

        private static readonly Color32 White = new Color32 { r = 255, g = 255, b = 255, a = 255 };
        private static readonly Rect Solid = UMath.MinMaxRect(0.5f, 0.5f, 0.5f, 0.5f);

        internal static bool Lit => ClassifiedPlugin.LightEffects.Value;

        /// <summary>Behind the drawings and the panels, over the backdrop.</summary>
        private void BuildMotes(Transform content)
        {
            _motes = Lights.Create("Motes", content, MoteCount);
            Isolate(_motes);
            _shafts = Lights.Create("Shafts", content, ShaftCount);
            _shafts.SetPicture(Art.Shaft);
            Isolate(_shafts);
        }

        /// <summary>Behind the wordmark, so made before it.</summary>
        private void BuildWordLight(Transform brand)
        {
            _wordLight = Lights.Create("WordLight", brand, 4);
        }

        /// <summary>Behind the ring and the logo: made once the logo's own glow is there and nothing over it.</summary>
        private void BuildRingLight()
        {
            _ringLight = Lights.Create("RingLight", _emblem, 256);
        }

        /// <summary>Over the logo.</summary>
        private void BuildLogoLight()
        {
            _logoLight = Lights.Create("LogoLight", _emblem, 512);
            _burstLight = Lights.Create("BurstLight", _emblem, 160);
        }

        private void BuildBarLight(Transform readout)
        {
            _barLight = Lights.Create("BarLight", readout, 6);
        }

        private void BuildMemoLight()
        {
            _memoLight = Lights.Create("MemoLight", _memo, 24);
        }

        private void ResetLight()
        {
            _pulseAt = _burstAt = _glintAt = -10f;
            _nextGlint = _animClock + GlintEvery;
            _lockedIn = false;
            _logoLit = false;
        }

        /// <summary>Called by Layout once the parts are placed.</summary>
        private void LayoutLight(float barCentre, float barWidth, float barTop)
        {
            _barLeft = barCentre - barWidth * 0.5f;
            _barTop = barTop;
            _logoLit = false;
        }

        /// <summary>A ring of light going out from the logo; <paramref name="power"/> 0 to 1.</summary>
        private void Pulse(float t, float power)
        {
            _pulseAt = t;
            _pulsePower = power;
        }

        /// <summary>Access is granted: the big one.</summary>
        private void GrantLight(float t)
        {
            _burstAt = t;
            _glintAt = t + 0.1f;
            Pulse(t, 1f);
        }

        /// <param name="elapsed">Since the intro ended: the logo's pieces come together over its first second.</param>
        private void AnimateLight(float t, float elapsed)
        {
            if (!Lit)
            {
                if (!_lightsCleared)
                {
                    ClearLight();
                }
                return;
            }
            _lightsCleared = false;
            if (!_lockedIn && elapsed >= LogoTogether)
            {
                // The last piece of the logo lands.
                _lockedIn = true;
                Pulse(t, 0.6f);
                _glintAt = t;
            }
            float shown = UMath.Clamp01(elapsed / 0.9f);
            DrawMotes(t);
            DrawShafts(t, shown);
            DrawWordLight(shown);
            DrawRingLight(t, shown);
            DrawBurst(t, shown);
            DrawLogoLight(t, elapsed);
            DrawBarLight(t);
            DrawMemoLight(t);
        }

        private void ClearLight()
        {
            _lightsCleared = true;
            _logoLit = false;
            foreach (Lights lights in new[] { _motes, _shafts, _wordLight, _ringLight, _burstLight, _logoLight, _barLight, _memoLight })
            {
                lights.Begin();
                lights.Commit();
            }
        }

        // ---- dust -----------------------------------------------------------------------------

        /// <summary>A fixed value from 0 to 1 for each mote and use: where it starts, how fast it goes, how big it is.</summary>
        private static float Fixed(int i, int use)
        {
            uint h = (uint)(i * 374761393 + use * 668265263 + 1);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }

        private static float Wave(float f) => 0.5f + 0.5f * UMath.Sin(f);

        /// <summary>
        /// Dust at three depths: many small sharp specks far off, fewer nearer, and a handful of
        /// big soft ones out of focus close by. Nearer ones move faster, which is what gives the
        /// flat screen its depth. Where each one is follows from the clock alone.
        /// </summary>
        private void DrawMotes(float t)
        {
            _moteClock += _frameDt * (1f + 0.6f * _shownFraction + 0.8f * _alert);
            _motes.Begin();
            if (!MotesOn)
            {
                _motes.Commit();
                return;
            }
            float u = _u;
            float w = _laidOutSize.x + 240f * u;
            float h = _laidOutSize.y + 240f * u;
            float strength = UMath.Lerp(0.45f, 1f, _mood);
            Vector2 wind = MoteWind;
            bool embers = Embers;
            Color32 near = embers ? UMath.Lerp(Accent, Warn, 0.5f) : Accent;
            for (int i = 0; i < MoteCount; i++)
            {
                int depth = i < 40 ? 0 : i < 56 ? 1 : 2;
                float pace = depth == 0 ? 0.5f : depth == 1 ? 1f : 1.7f;
                pace *= 0.7f + 0.6f * Fixed(i, 2);
                float sway = UMath.Sin(_moteClock * (0.25f + 0.35f * Fixed(i, 3)) + Fixed(i, 4) * 6.283f) * (depth + 1f) * 9f * u;
                float x = UMath.Repeat(Fixed(i, 0) * w + wind.x * pace * u * _moteClock + sway, w) - w * 0.5f;
                float y = UMath.Repeat(Fixed(i, 1) * h + wind.y * pace * u * _moteClock + sway * 0.4f, h) - h * 0.5f;
                float twinkle = Wave(_moteClock * (0.5f + 1.1f * Fixed(i, 5)) + Fixed(i, 6) * 6.283f);
                float size;
                float alpha;
                if (depth == 2)
                {
                    size = (70f + 90f * Fixed(i, 7)) * u;
                    alpha = 11f + 13f * twinkle;
                }
                else if (embers)
                {
                    size = (depth == 0 ? 5f : 9f) * (0.7f + 0.6f * Fixed(i, 7)) * u;
                    alpha = (depth == 0 ? 105f : 200f) * (0.25f + 0.75f * twinkle * twinkle);
                }
                else
                {
                    size = (depth == 0 ? 5f : 8f) * (0.7f + 0.6f * Fixed(i, 7)) * u;
                    alpha = (depth == 0 ? 95f : 165f) * (0.35f + 0.65f * twinkle);
                }
                // Embers burn out on the way up.
                if (embers && depth < 2)
                {
                    alpha *= UMath.Clamp01(1.15f - (y / h + 0.5f));
                }
                Color32 color = Theme.WithAlpha(depth == 0 ? Accent : near, (byte)(alpha * strength));
                if (embers && depth == 1)
                {
                    _motes.Streak(x, y, 0.24f, 0.97f, size * 1.9f, size * 0.8f, color);
                }
                else
                {
                    _motes.Halo(x, y, size, size, color);
                }
            }
            _motes.Commit();
        }

        /// <summary>Shafts of light fanning out slowly from behind the logo, no two the same, stronger as the load goes on.</summary>
        private void DrawShafts(float t, float shown)
        {
            float u = _u * _brandScale;
            Vector2 at = _emblem.anchoredPosition;
            Color32 tone = UMath.Lerp(Accent, Warn, _alert * 0.6f);
            float strength = shown * UMath.Lerp(0.5f, 1f, _mood) * (0.6f + 0.4f * _shownFraction + 0.5f * _beat);
            _shafts.Begin();
            for (int i = 0; i < ShaftCount; i++)
            {
                float turn = (i + 0.7f * Fixed(i, 21)) / ShaftCount * 6.283f + t * (i % 2 == 0 ? 0.035f : -0.024f);
                float dx = UMath.Sin(turn);
                float dy = UMath.Cos(turn);
                float length = (900f + 500f * Fixed(i, 22)) * u;
                float width = (90f + 130f * Fixed(i, 23)) * u;
                float breath = Wave(t * (0.3f + 0.3f * Fixed(i, 24)) + i * 1.9f);
                // Starts at the logo: centred half its length out.
                _shafts.Streak(at.x + dx * length * 0.42f, at.y + dy * length * 0.42f, dx, dy, length, width,
                    Theme.WithAlpha(tone, (byte)UMath.Min(255f, (7f + 15f * breath) * strength)));
            }
            _shafts.Commit();
        }

        // ---- the brand ------------------------------------------------------------------------

        /// <summary>A pool of light under the wordmark, wider as the load goes on.</summary>
        private void DrawWordLight(float shown)
        {
            float u = _u * _brandScale;
            Vector2 at = _wordmark.rectTransform.anchoredPosition;
            float width = (520f + 220f * _shownFraction) * u;
            float alpha = (44f + 26f * _shownFraction + 40f * _beat) * shown;
            _wordLight.Begin();
            _wordLight.Halo(at.x, at.y, width, 120f * u, Theme.WithAlpha(Primary, (byte)alpha));
            _wordLight.Commit();
        }

        /// <summary>
        /// The progress ring glows, faintly at its start and strongly at its head, where a point
        /// of light rides; the rings going out from the logo are drawn here too.
        /// </summary>
        private void DrawRingLight(float t, float shown)
        {
            float u = _u;
            float r = RingRadius * u;
            Color32 tone = UMath.Lerp(Accent, Warn, _alert);
            _ringLight.Begin();
            // The logo lights the plate it sits on.
            _ringLight.Halo(0f, 0f, 250f * u, 250f * u, Theme.WithAlpha(Primary, (byte)((58f + 50f * _beat) * shown)));
            if (RingShows && _shownFraction > 0.003f)
            {
                float sweep = 360f * _shownFraction;
                float power = shown * (1f + 0.5f * _beat);
                int steps = UMath.Max(6, UMath.CeilToInt(sweep / 5f));
                // From nothing where the ring starts, so there is no cut there; even all round once it closes.
                float closed = UMath.Clamp01((_shownFraction - 0.9f) * 10f);
                _ringLight.Ring(r, 40f * u, 0f, sweep, Theme.WithAlpha(tone, (byte)(110f * power * closed)), Theme.WithAlpha(tone, (byte)(110f * power)), steps);
                if (_shownFraction < 0.999f)
                {
                    float a = sweep * Mathf.Deg2Rad;
                    float x = UMath.Sin(a) * r;
                    float y = UMath.Cos(a) * r;
                    float flicker = 0.88f + 0.12f * UMath.Sin(t * 9f);
                    _ringLight.Halo(x, y, 78f * u, 78f * u, Theme.WithAlpha(tone, (byte)(150f * power * flicker / 1.5f)));
                }
            }
            float age = (t - _pulseAt) / PulseTime;
            if (age >= 0f && age < 1f)
            {
                float ease = 1f - (1f - age) * (1f - age) * (1f - age);
                float radius = r + (30f + 210f * _pulsePower) * u * ease;
                float fade = (1f - age) * (1f - age) * _pulsePower;
                Color32 color = Theme.WithAlpha(tone, (byte)(150f * fade));
                _ringLight.Ring(radius, (16f + 40f * ease) * u, 0f, 360f, color, color, 96);
            }
            _ringLight.Commit();
        }

        /// <summary>Access granted: a flare across the logo, a bloom behind it, and sparks thrown out that slow and die.</summary>
        private void DrawBurst(float t, float shown)
        {
            float age = (t - _burstAt) / BurstTime;
            _burstLight.Begin();
            if (RingShows && _shownFraction > 0.003f && _shownFraction < 0.999f)
            {
                // The point riding the ring's head, over the ring.
                float a = 360f * _shownFraction * Mathf.Deg2Rad;
                float x = UMath.Sin(a) * RingRadius * _u;
                float y = UMath.Cos(a) * RingRadius * _u;
                _burstLight.Halo(x, y, 26f * _u, 26f * _u, Theme.WithAlpha(UMath.Lerp(Accent, Warn, _alert), (byte)(230f * shown)));
                _burstLight.Halo(x, y, 12f * _u, 12f * _u, Theme.WithAlpha(White, (byte)(255f * shown)));
            }
            if (age >= 0f && age < 1f)
            {
                float u = _u;
                float fade = (1f - age) * (1f - age);
                float ease = 1f - (1f - age) * (1f - age) * (1f - age);
                float rise = UMath.Clamp01(age / 0.06f);
                Color32 hot = UMath.Lerp(Accent, White, 0.5f);
                _burstLight.Halo(0f, 0f, (300f + 300f * ease) * u, (300f + 300f * ease) * u, Theme.WithAlpha(Accent, (byte)(120f * fade * rise)));
                _burstLight.Halo(0f, 0f, (500f + 1100f * ease) * u, 16f * u, Theme.WithAlpha(hot, (byte)(230f * fade * rise)));
                _burstLight.Halo(0f, 0f, (400f + 700f * ease) * u, 60f * u, Theme.WithAlpha(Accent, (byte)(90f * fade * rise)));
                for (int i = 0; i < SparkCount; i++)
                {
                    float a = (i + Fixed(i, 11)) / SparkCount * 6.283f;
                    float dx = UMath.Sin(a);
                    float dy = UMath.Cos(a);
                    float reach = RingRadius + (60f + 260f * Fixed(i, 12)) * ease;
                    float own = UMath.Clamp01(fade * (0.6f + 0.8f * Fixed(i, 13)));
                    float length = (10f + 46f * (1f - ease)) * u;
                    Color32 color = Theme.WithAlpha(i % 3 == 0 ? hot : Accent, (byte)(235f * own * rise));
                    _burstLight.Streak(dx * reach * u, (dy * reach - 40f * age * age) * u, dx, dy, length, 5f * u, color);
                }
            }
            _burstLight.Commit();
        }

        /// <summary>
        /// The logo catches the light: lit from above, shaded below, and every so often a glint
        /// passes across it. Keeps to the logo's own shape. Still between glints, so it is drawn
        /// again only while one passes.
        /// </summary>
        private void DrawLogoLight(float t, float elapsed)
        {
            if (elapsed < LogoTogether)
            {
                if (_logoLit)
                {
                    _logoLit = false;
                }
                _logoLight.Begin();
                _logoLight.Commit();
                return;
            }
            // The form fades up once the pieces are together.
            _logoLight.canvasRenderer.SetAlpha(UMath.Clamp01((elapsed - LogoTogether) / 0.35f));
            if (_phase == Phase.Loading && t >= _nextGlint)
            {
                _nextGlint = t + GlintEvery;
                _glintAt = t;
            }
            float age = (t - _glintAt) / GlintTime;
            bool glint = age >= 0f && age < 1f;
            if (_logoLit && !glint)
            {
                return;
            }
            _logoLit = !glint;

            float r = LogoRadius * _u;
            _logoLight.Begin();
            Color32 light = Theme.WithAlpha(White, 62);
            Color32 none = Theme.WithAlpha(White, 0);
            ShadeLogo(0f, 1f, 0f, r, none, light);
            ShadeLogo(0f, 1f, -r, 0f, Theme.WithAlpha(Ink, 105), Theme.WithAlpha(Ink, 0));
            if (glint)
            {
                // A soft-edged bar leaning over, crossing from the lower left.
                float ease = age * age * (3f - 2f * age);
                float at = UMath.Lerp(-1.5f, 1.5f, ease) * r;
                float wide = 0.34f * r;
                Color32 bright = Theme.WithAlpha(White, 190);
                ShadeLogo(0.9f, 0.436f, at - wide, at, none, bright);
                ShadeLogo(0.9f, 0.436f, at, at + wide, bright, none);
            }
            _logoLight.Commit();
        }

        // ---- the readout ----------------------------------------------------------------------

        /// <summary>The bar lights what is around it, most at its head.</summary>
        private void DrawBarLight(float t)
        {
            float u = _u;
            float head = BarHead();
            // The segments step; the light glides.
            _barHead = head < _barHead ? head : UMath.Lerp(_barHead, head, 1f - UMath.Exp(-_frameDt * 14f));
            float length = _barHead - _barLeft;
            _barLight.Begin();
            if (length > 1f)
            {
                Color32 tone = _slow ? Warn : Accent;
                float power = _phase == Phase.Loading ? 1f : UMath.Clamp01(1f - (t - _grantedClock) * 1.5f);
                float centre = _barLeft + length * 0.5f;
                _barLight.Halo(centre, _barTop, length + 60f * u, 34f * u, Theme.WithAlpha(tone, 46));
                _barLight.Halo(_barHead, _barTop, 120f * u, 46f * u, Theme.WithAlpha(tone, (byte)((92f + 24f * UMath.Sin(t * 6f)) * power)));
                _barLight.Halo(_barHead, _barTop, 26f * u, 15f * u, Theme.WithAlpha(White, (byte)(205f * power)));
            }
            _barLight.Commit();
        }

        private float _grantedClock;

        /// <summary>The notice lifts off the screen: a shadow round it, a fine edge, and a line along its foot that runs out as it leaves.</summary>
        private void DrawMemoLight(float t)
        {
            if (_memoShownAt < 0f)
            {
                return;
            }
            float u = _u;
            Vector2 size = _memo.sizeDelta;
            float x = size.x * 0.5f;
            float y = size.y * 0.5f;
            float line = UMath.Max(1f, UMath.Round(u));
            Color32 tone = UMath.ToColor32(_memoStripe.color);
            Color32 edge = Theme.WithAlpha(tone, 70);
            Color32 faint = Theme.WithAlpha(tone, 18);
            _memoLight.Begin();
            _memoLight.SoftEdge(-x, -y, x, y, 34f * u, new Color32 { r = 0, g = 0, b = 0, a = 150 });
            // Light spilling in from the stripe.
            _memoLight.Fill(-x, -y, -x + size.x * 0.55f, y, Theme.WithAlpha(tone, 30), Theme.WithAlpha(tone, 0));
            _memoLight.Fill(-x, y - line, x, y, edge, faint);
            _memoLight.Fill(x - line, -y, x, y, faint, faint);
            _memoLight.Fill(-x, -y, x, -y + line, faint, faint);
            float left = 1f - UMath.Clamp01((t - _memoShownAt - MemoIn) / (MemoHold - MemoIn));
            _memoLight.Fill(-x, -y, -x + size.x * left, -y + 2f * line, Theme.WithAlpha(tone, 200), Theme.WithAlpha(tone, 90));
            _memoLight.Commit();
        }

        // ---- this mod's own -------------------------------------------------------------------

        /// <summary>When the insignia's last piece lands, in seconds after the intro.</summary>
        private const float LogoTogether = 1.06f;

        /// <summary>The insignia's reach from its centre.</summary>
        private const float LogoRadius = 70f;

        private static bool MotesOn => true;

        /// <summary>BEAR's dust is embers off a fire, going up; USEC's is dust in a projector's beam.</summary>
        private bool Embers => _variant.Faction == Faction.Bear;

        /// <summary>How the dust drifts, in 1080p pixels a second.</summary>
        private Vector2 MoteWind => Embers ? new Vector2 { x = 9f, y = 38f } : new Vector2 { x = -14f, y = 5f };

        /// <summary>The gauge's bezel and the steel plate cover the progress ring; the gauge has its needle.</summary>
        private bool RingShows => _variant.Frame != FrameKind.Gauge && _variant.Frame != FrameKind.Plate;

        /// <summary>Where the filled part of the bar ends.</summary>
        private float BarHead()
        {
            if (_variant.Bar == BarKind.Tape)
            {
                return _barLeft + _barWidth * _shownFraction;
            }
            int step = _phase == Phase.Loading ? UMath.Clamp(StartupTracker.Current, StartupTracker.FirstStep, StartupTracker.LastStep) : StartupTracker.LastStep;
            RectTransform segment = _segments[step].rectTransform;
            float width = segment.sizeDelta.x;
            float filled = _phase == Phase.Loading ? _segmentFills[step].rectTransform.anchorMax.x : 1f;
            return segment.anchoredPosition.x - width * 0.5f + width * filled;
        }

        private readonly Vector2[] _logoPiece = new Vector2[4];

        /// <summary>Shades the insignia between two lines across it, through its own picture, so the light keeps to its shape.</summary>
        private void ShadeLogo(float nx, float ny, float near, float far, Color32 nearColor, Color32 farColor)
        {
            Insignia.Piece[] pieces = Insignia.PiecesOf(_variant.Faction);
            _logoLight.SetPicture(Insignia.Atlas(_variant.Faction));
            float r = LogoRadius * _u;
            for (int i = 0; i < _insignia.Count; i++)
            {
                float x = (pieces[i].Centre.x - pieces[i].Size.x * 0.5f) * r;
                float y = (pieces[i].Centre.y - pieces[i].Size.y * 0.5f) * r;
                float w = pieces[i].Size.x * r;
                float h = pieces[i].Size.y * r;
                _logoPiece[0] = new Vector2 { x = x, y = y };
                _logoPiece[1] = new Vector2 { x = x, y = y + h };
                _logoPiece[2] = new Vector2 { x = x + w, y = y + h };
                _logoPiece[3] = new Vector2 { x = x + w, y = y };
                _logoLight.Slice(_logoPiece, nx, ny, near, far, nearColor, farColor, UMath.MinMaxRect(x, y, x + w, y + h), pieces[i].Uv);
            }
        }
    }
}
