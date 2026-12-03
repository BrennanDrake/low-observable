using System.Collections.Generic;
using LowObservable.Core.Stages;
using LowObservable.Core.Tracking;
using LowObservable.Unity.Views;
using UnityEngine;

namespace LowObservable.Unity.Escape
{
    /// <summary>
    /// WARDEN's mind, drawn in red over the map. Each tracker gets the picture that matches its maths, so the
    /// player learns what each algorithm can and can't represent by looking at it:
    ///   SIGHTLINE (last known)  a target lock on one point. No uncertainty, no motion; the brackets open
    ///                           with age only as a hint to the player.
    ///   HEATMAP (grid)          a heat map, one cell per square. Can hold any shape, blurs with time.
    ///   KESTREL (Kalman)        one ellipse (filled 1 sigma, outlined 2 sigma), a velocity arrow, and its
    ///                           forecast (the ellipse 1 and 2 s ahead). One blob, always.
    ///                           Reports it gated out flash grey where they landed.
    ///   SWARM (particles)       a cloud of dots, bigger and hotter by weight, plus its best guess. Can split, can starve.
    /// </summary>
    public sealed class BeliefView : MonoBehaviour
    {
        public EscapeGame Game;
        [Tooltip("Heat map opacity at the hottest cell.")]
        [Range(0f, 1f)] public float HeatAlpha = 0.75f;
        public Color HeatLow = new Color(0.55f, 0.05f, 0.1f);
        public Color HeatMid = new Color(1f, 0.25f, 0.2f);
        public Color HeatHigh = new Color(1f, 0.85f, 0.6f);
        public float ParticleSize = 0.17f;
        [Tooltip("KESTREL's estimated path: forecast ellipses this many seconds ahead.")]
        public float[] ForecastSeconds = { 1f, 2f };
        [Tooltip("Seconds a gated-out report stays visible.")]
        public float RejectedShowSeconds = 1.5f;

        private Stage _built;
        // Last known
        private LineRenderer _xA, _xB;
        private LinePool _reticle;
        // Grid
        private GameObject _heatQuad;
        private Texture2D _heat;
        private Color32[] _heatPixels;
        private Material _heatMaterial;
        // Kalman
        private LineRenderer _ellipse1, _ellipse2, _velocity, _arrowA, _arrowB, _path;
        private GameObject _ellipseFill;
        private Mesh _ellipseFillMesh;
        private readonly List<Vector3> _fillVerts = new List<Vector3>();
        private readonly List<int> _fillTris = new List<int>();
        private readonly List<Color> _fillColors = new List<Color>();
        private LinePool _forecast;
        private ShapePool _dots;
        private readonly List<Vector3> _ellipseBuffer = new List<Vector3>();
        private int _lastRejectedCount;
        private float _rejectedShownUntil;
        private LineRenderer _rejA, _rejB;
        // Particles
        private ParticleSystem _cloud;
        private ParticleSystem.Particle[] _particles;
        private Texture2D _dotTexture;
        private Material _dotMaterial;
        private LineRenderer _swarmA, _swarmB;
        // Report flashes (any tracker): where the latest report was placed.
        private readonly List<(Vector3 pos, float until, bool rejected)> _reports = new List<(Vector3, float, bool)>();
        private LinePool _reportRings;

        private void Start()
        {
            if (Game == null) Game = FindAnyObjectByType<EscapeGame>();
            var c = EscapePalette.Belief;
            _xA = ViewKit.CreateLine(transform, "Last known A", c, 0.12f, EscapeLayers.BeliefMarks);
            _xB = ViewKit.CreateLine(transform, "Last known B", c, 0.12f, EscapeLayers.BeliefMarks);
            _reticle = new LinePool(transform, "Last known reticle", 0.06f, EscapeLayers.BeliefMarks);
            _ellipse1 = ViewKit.CreateLine(transform, "Kalman 1 sigma", c, 0.06f, EscapeLayers.BeliefMarks, true);
            _ellipse2 = ViewKit.CreateLine(transform, "Kalman 2 sigma", EscapePalette.BeliefSoft, 0.035f, EscapeLayers.BeliefMarks, true);
            _velocity = ViewKit.CreateLine(transform, "Kalman velocity", c, 0.07f, EscapeLayers.BeliefMarks);
            _arrowA = ViewKit.CreateLine(transform, "Kalman arrow A", c, 0.07f, EscapeLayers.BeliefMarks);
            _arrowB = ViewKit.CreateLine(transform, "Kalman arrow B", c, 0.07f, EscapeLayers.BeliefMarks);
            _path = ViewKit.CreateLine(transform, "Kalman path", EscapePalette.BeliefSoft, 0.03f, EscapeLayers.BeliefMarks);
            _ellipseFill = EscapeDraw.CreateMeshObject(transform, "Kalman fill", EscapeLayers.Belief, out _ellipseFillMesh);
            _forecast = new LinePool(transform, "Kalman forecast", 0.03f, EscapeLayers.BeliefMarks);
            _dots = new ShapePool(transform, "Belief dot", 0.16f, EscapeLayers.BeliefMarks + 1);
            _swarmA = ViewKit.CreateLine(transform, "Swarm guess A", Color.white, 0.05f, EscapeLayers.BeliefMarks + 1);
            _swarmB = ViewKit.CreateLine(transform, "Swarm guess B", Color.white, 0.05f, EscapeLayers.BeliefMarks + 1);
            _rejA = ViewKit.CreateLine(transform, "Gated A", EscapePalette.Rejected, 0.08f, EscapeLayers.BeliefMarks);
            _rejB = ViewKit.CreateLine(transform, "Gated B", EscapePalette.Rejected, 0.08f, EscapeLayers.BeliefMarks);
            _reportRings = new LinePool(transform, "Report", 0.05f, EscapeLayers.BeliefMarks);
            _cloud = CreateCloud();
            Game.EventRaised += OnEvent;
            Game.StageStarted += _ => _reports.Clear();
        }

        private void OnDestroy()
        {
            if (Game != null) Game.EventRaised -= OnEvent;
            if (_heat != null) Destroy(_heat);
            if (_heatMaterial != null) Destroy(_heatMaterial);
            if (_dotTexture != null) Destroy(_dotTexture);
            if (_dotMaterial != null) Destroy(_dotMaterial);
        }

        /// <summary>
        /// A crisp round particle: solid red-white core, a thin dark rim so dots read on any floor, and a one-pixel
        /// anti-aliased edge. Untextured particles render as soft squares, which made the cloud look muddy.
        /// </summary>
        private static Texture2D MakeDot()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Belief dot" };
            var px = new Color32[n * n];
            float r = n * 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r)) / r;
                    float alpha = Mathf.Clamp01((1f - d) * r);           // anti-aliased outer edge
                    float rim = Mathf.Clamp01((d - 0.68f) * 8f);           // 0 inside, 1 on the rim
                    float shade = Mathf.Lerp(1f, 0.25f, rim);
                    px[y * n + x] = new Color(shade, shade, shade, alpha);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private void OnEvent(StageEvent e)
        {
            // Every report WARDEN takes in flashes a ring where it was placed, so the player sees a mirror or a
            // noisemaker "becoming" a sighting.
            if (e.Type == StageEventType.Sighted || e.Type == StageEventType.Heard || e.Type == StageEventType.LaserTripped || e.Type == StageEventType.Bump || e.Type == StageEventType.Forged)
                _reports.Add((e.Position.ToVector3(), Time.time + 0.8f, false));
            else if (e.Type == StageEventType.ReportRejected)
                _reports.Add((e.Position.ToVector3(), Time.time + RejectedShowSeconds, true));
        }

        private ParticleSystem CreateCloud()
        {
            var go = new GameObject("Swarm particles");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            // Looping with emission off: nothing spawns, but the system never reaches the end of its duration
            // and stops. Particles handed to a stopped system with SetParticles may not be drawn, which would
            // hide the SWARM cloud on levels 7-9 after the view sat idle through the earlier levels.
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = 10000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1e6f;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            _dotTexture = MakeDot();
            _dotMaterial = new Material(ViewKit.Unlit) { name = "Belief dots (generated)", mainTexture = _dotTexture };
            r.sharedMaterial = _dotMaterial;
            r.sortingOrder = EscapeLayers.Belief;
            ps.Play();
            return ps;
        }

        private void LateUpdate()
        {
            var stage = Game.Stage;
            var tracker = stage?.Tracker;
            if (stage != _built)
            {
                _built = stage;
                _lastRejectedCount = 0;
                if (tracker is OccupancyGridTracker g) BuildHeat(g, stage);
            }
            var kind = tracker?.Kind;
            DrawLastKnown(kind == TrackerKind.LastKnown ? (LastKnownTracker)tracker : null);
            DrawHeat(kind == TrackerKind.OccupancyGrid ? (OccupancyGridTracker)tracker : null);
            DrawKalman(kind == TrackerKind.Kalman ? (KalmanTracker)tracker : null);
            DrawParticles(kind == TrackerKind.Particle ? (ParticleTracker)tracker : null);
            DrawReports();
        }

        private void DrawLastKnown(LastKnownTracker t)
        {
            bool on = t != null && t.HasEstimate;
            _xA.enabled = _xB.enabled = on;
            _reticle.Begin();
            if (!on) { _reticle.End(); return; }
            var p = t.BestGuess.ToVector3();
            // A machine's target lock: a small cross on the last reported point, four corner brackets around
            // it and a dashed scan ring turning slowly. The lock is drawn tight when the report is fresh and
            // drifts open and fades as it ages: SIGHTLINE itself still treats the point as exact (that's its
            // weakness), so the spreading brackets are the player's hint that the point is going stale.
            const float s = 0.18f;
            EscapeDraw.Segment(_xA, p + new Vector3(-s, -s), p + new Vector3(s, s));
            EscapeDraw.Segment(_xB, p + new Vector3(-s, s), p + new Vector3(s, -s));
            float age = Mathf.Min((float)t.Age, 10f);
            float half = 0.45f + age * 0.16f;
            float arm = 0.22f + age * 0.02f;
            var c = EscapePalette.Belief;
            c.a = Mathf.Lerp(1f, 0.45f, age / 10f);
            for (int k = 0; k < 4; k++)
            {
                float sx = (k & 1) == 0 ? -1f : 1f, sy = (k & 2) == 0 ? -1f : 1f;
                var corner = p + new Vector3(sx * half, sy * half);
                var line = _reticle.Next(c);
                line.positionCount = 3;
                line.SetPosition(0, corner - new Vector3(sx * arm, 0f));
                line.SetPosition(1, corner);
                line.SetPosition(2, corner - new Vector3(0f, sy * arm));
            }
            var ring = c;
            ring.a *= 0.5f;
            float r = half * 1.25f, spin = Time.time * 0.6f;
            const int dashes = 12;
            for (int k = 0; k < dashes; k++)
            {
                float a0 = spin + k * 2f * Mathf.PI / dashes, a1 = a0 + 0.6f * 2f * Mathf.PI / dashes;
                EscapeDraw.Segment(_reticle.Next(ring), p + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * r, p + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * r);
            }
            _reticle.End();
        }

        private void BuildHeat(OccupancyGridTracker g, Stage stage)
        {
            if (_heat != null) Destroy(_heat);
            // Bilinear: the grid reads as a smooth heat haze instead of hard squares. Cells are 1 m, so the blur
            // never spans more than a cell.
            _heat = new Texture2D(g.Width, g.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _heatPixels = new Color32[g.Width * g.Height];
            if (_heatQuad == null)
            {
                // A unit quad with UVs and white vertex colours, so the unlit sprite shader shows the texture as is.
                _heatQuad = EscapeDraw.CreateMeshObject(transform, "Heat map", EscapeLayers.Belief, out var mesh);
                mesh.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                mesh.RecalculateBounds();
                _heatMaterial = new Material(ViewKit.Unlit) { name = "Heat map (generated)" };
                _heatQuad.GetComponent<MeshRenderer>().sharedMaterial = _heatMaterial;
            }
            _heatMaterial.mainTexture = _heat;
            var size = stage.Plan.WorldSize;
            _heatQuad.transform.position = new Vector3((float)size.X * 0.5f, (float)size.Y * 0.5f, 0f);
            _heatQuad.transform.localScale = new Vector3((float)size.X, (float)size.Y, 1f);
        }

        private void DrawHeat(OccupancyGridTracker g)
        {
            if (_heatQuad != null) _heatQuad.SetActive(g != null);
            if (g == null || _heat == null) return;
            double max = System.Math.Max(g.MaxProbability, 1e-9);
            for (int j = 0; j < g.Height; j++)
            {
                for (int i = 0; i < g.Width; i++)
                {
                    // Square root so faint, wide belief stays visible next to a sharp peak. A heat ramp (deep red,
                    // through orange, to near white at the peak) so the hottest cell, where WARDEN will send a
                    // unit, stands out from merely warm ones.
                    float v = (float)System.Math.Sqrt(g.Probability(i, j) / max);
                    Color c = v < 0.6f ? Color.Lerp(HeatLow, HeatMid, v / 0.6f) : Color.Lerp(HeatMid, HeatHigh, (v - 0.6f) / 0.4f);
                    c.a = HeatAlpha * v;
                    _heatPixels[j * g.Width + i] = c;
                }
            }
            _heat.SetPixels32(_heatPixels);
            _heat.Apply(false);
        }

        private void DrawKalman(KalmanTracker k)
        {
            bool on = k != null;
            _ellipse1.enabled = _ellipse2.enabled = _velocity.enabled = _path.enabled = on;
            _ellipseFill.SetActive(on);
            _forecast.Begin();
            if (!on)
            {
                _rejA.enabled = _rejB.enabled = _arrowA.enabled = _arrowB.enabled = false;
                _forecast.End();
                _dots.Begin();
                _dots.End();
                return;
            }
            var e = k.Ellipse;
            // A filled 1-sigma core (where KESTREL puts ~39% of its belief) under crisp 1- and 2-sigma outlines.
            FillEllipse(e, 1.0, new Color(1f, 0.22f, 0.25f, 0.22f), new Color(1f, 0.22f, 0.25f, 0.05f));
            ViewKit.SetEllipse(_ellipse1, _ellipseBuffer, e, 1.0, 0f);
            ViewKit.SetEllipse(_ellipse2, _ellipseBuffer, e, 2.0, 0f);
            var m = k.Mean.ToVector3();
            _dots.Begin();
            _dots.Next(EscapePalette.Belief, m, 45f, 1f);

            // Velocity arrow with a head, so the motion model's assumption is unmistakable.
            var v = k.Velocity.ToVector3();
            bool moving = v.sqrMagnitude > 0.04f;
            _arrowA.enabled = _arrowB.enabled = moving;
            EscapeDraw.Segment(_velocity, m, m + v);
            if (moving)
            {
                var tip = m + v;
                var back = -v.normalized * 0.3f;
                EscapeDraw.Segment(_arrowA, tip, tip + Quaternion.Euler(0, 0, 28f) * back);
                EscapeDraw.Segment(_arrowB, tip, tip + Quaternion.Euler(0, 0, -28f) * back);
            }

            // The estimated path: where KESTREL will think you are if nobody reports you, a few seconds out.
            // Outrun it, or turn while it can't see you, and the ghosts sail on without you.
            _path.positionCount = ForecastSeconds.Length + 1;
            _path.SetPosition(0, m);
            for (int i = 0; i < ForecastSeconds.Length; i++)
            {
                var f = k.Forecast(ForecastSeconds[i]);
                var c = EscapePalette.Belief;
                c.a = 0.5f - 0.15f * i;
                ViewKit.SetEllipse(_forecast.Next(c), _ellipseBuffer, f, 1.0, 0f);
                _path.SetPosition(i + 1, f.Center.ToVector3());
                var dc = c;
                dc.a = Mathf.Min(1f, c.a + 0.2f);
                _dots.Next(dc, f.Center.ToVector3(), 45f, 0.6f);
            }
            _forecast.End();
            _dots.End();

            if (k.RejectedCount != _lastRejectedCount)
            {
                _lastRejectedCount = k.RejectedCount;
                _rejectedShownUntil = Time.time + RejectedShowSeconds;
            }
            bool showRej = Time.time < _rejectedShownUntil;
            _rejA.enabled = _rejB.enabled = showRej;
            if (showRej)
            {
                var p = k.LastRejected.ToVector3();
                const float s = 0.3f;
                EscapeDraw.Segment(_rejA, p + new Vector3(-s, -s), p + new Vector3(s, s));
                EscapeDraw.Segment(_rejB, p + new Vector3(-s, s), p + new Vector3(s, -s));
            }
        }

        /// <summary>Triangle fan for a filled ellipse, opaque-ish at the centre and fading toward the rim.</summary>
        private void FillEllipse(Core.Maths.CovarianceEllipse e, double sigmas, Color centre, Color rim)
        {
            const int segments = 48;
            _fillVerts.Clear(); _fillTris.Clear(); _fillColors.Clear();
            _fillVerts.Add(e.Center.ToVector3());
            _fillColors.Add(centre);
            for (int i = 0; i <= segments; i++)
            {
                _fillVerts.Add(e.PointAt(2 * System.Math.PI * i / segments, sigmas).ToVector3());
                _fillColors.Add(rim);
                if (i > 0) { _fillTris.Add(0); _fillTris.Add(i + 1); _fillTris.Add(i); }
            }
            _ellipseFillMesh.Clear();
            _ellipseFillMesh.SetVertices(_fillVerts);
            _ellipseFillMesh.SetColors(_fillColors);
            _ellipseFillMesh.SetTriangles(_fillTris, 0);
            _ellipseFillMesh.RecalculateBounds();
        }

        private void DrawParticles(ParticleTracker t)
        {
            _swarmA.enabled = _swarmB.enabled = t != null && t.HasEstimate;
            if (t == null)
            {
                _cloud.Clear();
                return;
            }
            if (t.HasEstimate)
            {
                // SWARM's best guess: a small white cross, so you can see where the cloud would send a unit.
                var g = t.BestGuess.ToVector3();
                const float s = 0.25f;
                EscapeDraw.Segment(_swarmA, g + new Vector3(-s, 0), g + new Vector3(s, 0));
                EscapeDraw.Segment(_swarmB, g + new Vector3(0, -s), g + new Vector3(0, s));
            }
            if (!_cloud.isPlaying) _cloud.Play();
            var pf = t.Filter;
            int n = pf.Count;
            if (_particles == null || _particles.Length != n) _particles = new ParticleSystem.Particle[n];
            double uniform = 1.0 / n;
            var dim = new Color(0.75f, 0.12f, 0.16f, 0.55f);
            var hot = new Color(1f, 0.55f, 0.5f, 1f);
            for (int k = 0; k < n; k++)
            {
                var p = pf.Positions[k];
                // Weight relative to uniform: a heavily weighted particle (one that agrees with the latest
                // report) is bigger and hotter; one about to die in resampling is small and dim.
                float w = (float)(pf.Weights[k] / uniform);
                float scale = Mathf.Clamp(Mathf.Sqrt(w), 0.7f, 2.2f);
                _particles[k].position = new Vector3((float)p.X, (float)p.Y, 0f);
                _particles[k].startSize = ParticleSize * scale;
                _particles[k].startColor = Color.Lerp(dim, hot, Mathf.Clamp01((w - 0.5f) / 3f));
                _particles[k].remainingLifetime = 1e6f;
                _particles[k].startLifetime = 1e6f;
            }
            _cloud.SetParticles(_particles, n);
        }

        private void DrawReports()
        {
            _reportRings.Begin();
            float now = Time.time;
            for (int k = _reports.Count - 1; k >= 0; k--)
            {
                var r = _reports[k];
                if (now >= r.until) { _reports.RemoveAt(k); continue; }
                float life = r.rejected ? RejectedShowSeconds : 0.8f;
                float age = 1f - (r.until - now) / life;
                var c = r.rejected ? EscapePalette.Rejected : EscapePalette.Belief;
                c.a = 1f - age;
                EscapeDraw.Circle(_reportRings.Next(c), r.pos, 0.3f + age * 0.9f, 24);
            }
            _reportRings.End();
        }
    }
}
