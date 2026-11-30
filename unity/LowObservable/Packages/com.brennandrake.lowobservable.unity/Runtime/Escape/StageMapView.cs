using System.Collections.Generic;
using LowObservable.Core.Stages;
using LowObservable.Core.World;
using LowObservable.Unity.Views;
using UnityEngine;

namespace LowObservable.Unity.Escape
{
    /// <summary>Draw order for the escape views (higher draws on top).</summary>
    public static class EscapeLayers
    {
        public const int Floor = 0;
        public const int Props = 10;
        public const int Cones = 15;
        public const int Belief = 20;
        public const int BeliefMarks = 25;
        public const int Gadgets = 30;
        public const int Units = 40;
        public const int Sound = 45;
        public const int Player = 50;
        public const int Aim = 60;
    }

    /// <summary>
    /// The facility as the player sees it: floor tinted by zone, walls, dark cells, closed doors, and every
    /// prop (exits, lockers, checkpoints, throwables, notes, terminals, keycards, tool crates, light switches).
    /// The floor mesh is rebuilt when a door opens or a light circuit flips, since both change the plan.
    /// </summary>
    public sealed class StageMapView : MonoBehaviour
    {
        public EscapeGame Game;
        public Color WallColor = new Color(0.09f, 0.10f, 0.12f);
        public Color DarkColor = new Color(0.12f, 0.13f, 0.19f);

        private Stage _built;
        private bool _dirty;
        private GameObject _floor;
        private Mesh _floorMesh;
        private GameObject _walls;
        private Mesh _wallMesh;
        private SpritePool _decor;
        private SpritePool _propSprites;
        private readonly List<(Sprite sprite, Vector3 pos, float rot, float size)> _decorItems = new List<(Sprite, Vector3, float, float)>();
        private ShapePool _props;
        private ShapePool _propsSmall;
        private float _pulse;

        private void Start()
        {
            if (Game == null) Game = FindAnyObjectByType<EscapeGame>();
            _floor = EscapeDraw.CreateMeshObject(transform, "Floor", EscapeLayers.Floor, out _floorMesh);
            _walls = EscapeDraw.CreateMeshObject(transform, "Walls", EscapeLayers.Floor + 1, out _wallMesh);
            _decor = new SpritePool(transform, "Decor", EscapeLayers.Floor + 2);
            _propSprites = new SpritePool(transform, "Prop sprite", EscapeLayers.Props);
            _props = new ShapePool(transform, "Prop", 0.6f, EscapeLayers.Props);
            _propsSmall = new ShapePool(transform, "Prop small", 0.3f, EscapeLayers.Props + 1);
            Game.EventRaised += OnEvent;
        }

        private void OnDestroy()
        {
            if (Game != null) Game.EventRaised -= OnEvent;
        }

        private void OnEvent(StageEvent e)
        {
            if (e.Type == StageEventType.DoorOpened || e.Type == StageEventType.LightsToggled) _dirty = true;
        }

        private void LateUpdate()
        {
            var stage = Game.Stage;
            if (stage == null) { _floor.SetActive(false); _walls.SetActive(false); _decor.Begin(); _decor.End(); return; }
            _floor.SetActive(true);
            _walls.SetActive(true);
            if (stage != _built || _dirty)
            {
                BuildFloor(stage);
                _built = stage;
                _dirty = false;
            }
            _pulse += Time.deltaTime;
            _decor.Begin();
            foreach (var d in _decorItems) _decor.Next(d.sprite, d.pos, d.rot, d.size, DecorTint);
            _decor.End();
            DrawProps(stage);
        }

        private void BuildFloor(Stage stage)
        {
            var plan = stage.Plan;
            string zone = EscapeArt.ZoneKey(stage.Definition.Zone);
            var floorMat = EscapeArt.TexturedMaterial("floor_" + zone);
            var wallMat = EscapeArt.TexturedMaterial("wall");
            bool textured = floorMat != null && wallMat != null;
            if (textured)
            {
                _floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;
                _walls.GetComponent<MeshRenderer>().sharedMaterial = wallMat;
            }

            // Textured: the tile texture times a vertex tint (dark enough that cones and WARDEN's red read on
            // top). Untextured fallback: the old flat zone colours.
            var floor = textured ? FloorTint : EscapePalette.ZoneFloor(stage.Definition.Zone);
            var dark = textured ? DarkTint : DarkColor;
            var wall = textured ? WallTint : WallColor;
            var fv = new List<Vector3>(); var fc = new List<Color>(); var fu = new List<Vector2>(); var ft = new List<int>();
            var wv = new List<Vector3>(); var wc = new List<Color>(); var wu = new List<Vector2>(); var wt = new List<int>();
            float s = (float)plan.CellSize;
            for (int i = 0; i < plan.Width; i++)
            {
                for (int j = 0; j < plan.Height; j++)
                {
                    var flags = plan.GetCell(i, j);
                    bool isWall = (flags & CellFlags.Wall) != 0;
                    Color c = isWall ? wall : (flags & CellFlags.Dark) != 0 ? dark : floor;
                    if (!isWall && !textured && ((i + j) & 1) == 0) c *= 0.94f;
                    c.a = 1f;
                    // Walls go in their own mesh when textured; untextured, everything shares the floor mesh.
                    bool toWalls = isWall && textured;
                    AddQuad(toWalls ? wv : fv, toWalls ? wc : fc, toWalls ? wu : fu, toWalls ? wt : ft, i * s, j * s, s, c);
                }
            }
            // Fake depth: walls cast a soft shadow onto the floor below (south) and right (east) of them, as if
            // lit from the top left. Drawn after the floor quads in the same mesh, so they paint on top.
            if (textured)
            {
                for (int i = 0; i < plan.Width; i++)
                {
                    for (int j = 0; j < plan.Height; j++)
                    {
                        if (plan.IsWall(i, j)) continue;
                        var flags = plan.GetCell(i, j);
                        Color c = (flags & CellFlags.Dark) != 0 ? dark : floor;
                        c.a = 1f;
                        var shade = c * ShadowStrength;
                        shade.a = 1f;
                        if (j + 1 < plan.Height && plan.IsWall(i, j + 1))
                            AddGradient(fv, fc, fu, ft, i * s, (j + 1 - ShadowDepth) * s, s, ShadowDepth * s, c, shade, vertical: true);
                        if (i > 0 && plan.IsWall(i - 1, j))
                            AddGradient(fv, fc, fu, ft, i * s, j * s, ShadowDepth * s, s, shade, c, vertical: false);
                    }
                }
            }
            Apply(_floorMesh, fv, fc, fu, ft);
            Apply(_wallMesh, wv, wc, wu, wt);
            BuildDecor(stage, zone);
        }

        public Color DecorTint = new Color(0.62f, 0.62f, 0.66f);
        [Tooltip("Floor brightness right at a wall's edge, relative to open floor.")]
        public float ShadowStrength = 0.55f;
        [Tooltip("How far a wall's shadow reaches onto the floor, in cells.")]
        public float ShadowDepth = 0.35f;
        public Color FloorTint = new Color(0.50f, 0.52f, 0.55f);
        public Color DarkTint = new Color(0.20f, 0.22f, 0.32f);
        public Color WallTint = new Color(0.22f, 0.25f, 0.30f);

        private static void AddQuad(List<Vector3> v, List<Color> c, List<Vector2> u, List<int> t, float x, float y, float s, Color color)
        {
            int b = v.Count;
            v.Add(new Vector3(x, y)); v.Add(new Vector3(x + s, y)); v.Add(new Vector3(x + s, y + s)); v.Add(new Vector3(x, y + s));
            c.Add(color); c.Add(color); c.Add(color); c.Add(color);
            // One texture tile per metre, continuous across cells (the texture wraps).
            u.Add(new Vector2(x, y)); u.Add(new Vector2(x + s, y)); u.Add(new Vector2(x + s, y + s)); u.Add(new Vector2(x, y + s));
            t.Add(b); t.Add(b + 2); t.Add(b + 1);
            t.Add(b); t.Add(b + 3); t.Add(b + 2);
        }

        /// <summary>A quad whose colour runs from <paramref name="from"/> to <paramref name="to"/> along y (vertical) or x.</summary>
        private static void AddGradient(List<Vector3> v, List<Color> c, List<Vector2> u, List<int> t, float x, float y, float w, float h, Color from, Color to, bool vertical)
        {
            int b = v.Count;
            v.Add(new Vector3(x, y)); v.Add(new Vector3(x + w, y)); v.Add(new Vector3(x + w, y + h)); v.Add(new Vector3(x, y + h));
            if (vertical) { c.Add(from); c.Add(from); c.Add(to); c.Add(to); }
            else { c.Add(from); c.Add(to); c.Add(to); c.Add(from); }
            u.Add(new Vector2(x, y)); u.Add(new Vector2(x + w, y)); u.Add(new Vector2(x + w, y + h)); u.Add(new Vector2(x, y + h));
            t.Add(b); t.Add(b + 2); t.Add(b + 1);
            t.Add(b); t.Add(b + 3); t.Add(b + 2);
        }

        private static void Apply(Mesh mesh, List<Vector3> v, List<Color> c, List<Vector2> u, List<int> t)
        {
            mesh.Clear();
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetUVs(0, u);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>
        /// Scatters cosmetic props into inside corners (a floor cell with walls on two adjacent sides), away from
        /// anything the player interacts with. The choice is a hash of the cell and level id, so a level always
        /// looks the same. Decor has no collision; corners are where nobody needs to walk anyway.
        /// </summary>
        private void BuildDecor(Stage stage, string zone)
        {
            _decorItems.Clear();
            var names = EscapeArt.DecorFor(zone);
            var plan = stage.Plan;
            var avoid = new List<Vector2> { stage.Definition.PlayerStart.ToVector2() };
            foreach (var x in stage.Exits) avoid.Add(x.ToVector2());
            foreach (var h in stage.HideSpots) avoid.Add(h.ToVector2());
            foreach (var c in stage.Checkpoints) avoid.Add(c.ToVector2());
            foreach (var t in stage.Throwables) avoid.Add(t.Position.ToVector2());
            foreach (var n in stage.Notes) avoid.Add(n.Position.ToVector2());
            foreach (var t in stage.Terminals) avoid.Add(t.Position.ToVector2());
            foreach (var k in stage.Keycards) avoid.Add(k.Position.ToVector2());
            foreach (var p in stage.Pickups) avoid.Add(p.Position.ToVector2());
            foreach (var w in stage.Switches) avoid.Add(w.Position.ToVector2());
            foreach (var d in stage.Doors) avoid.Add(d.Position.ToVector2());
            foreach (var c in stage.Cameras) avoid.Add(c.Position.ToVector2());
            uint seed = 2166136261; // FNV-1a of the level id: stable across runs and platforms, unlike GetHashCode
            foreach (char ch in stage.Definition.Id ?? "") seed = (seed ^ ch) * 16777619;
            float s = (float)plan.CellSize;
            for (int i = 1; i < plan.Width - 1; i++)
            {
                for (int j = 1; j < plan.Height - 1; j++)
                {
                    if (plan.IsWall(i, j)) continue;
                    bool w = plan.IsWall(i - 1, j), e = plan.IsWall(i + 1, j), so = plan.IsWall(i, j - 1), n = plan.IsWall(i, j + 1);
                    if (!((w || e) && (so || n))) continue;
                    uint h = Hash(seed, i, j);
                    if (h % 100 >= 45) continue;
                    var center = new Vector2((i + 0.5f) * s, (j + 0.5f) * s);
                    bool clear = true;
                    foreach (var a in avoid) if ((a - center).sqrMagnitude < 1.5f * 1.5f) { clear = false; break; }
                    if (!clear) continue;
                    var sprite = EscapeArt.Sprite(names[(h >> 8) % (uint)names.Length]);
                    if (sprite == null) continue;
                    // Nudge into the corner and turn to face out of it.
                    var nudge = new Vector2(w ? -0.15f : e ? 0.15f : 0f, so ? -0.15f : n ? 0.15f : 0f) * s;
                    float rot = ((h >> 16) % 4) * 90f;
                    _decorItems.Add((sprite, (Vector3)(center + nudge), rot, 0.75f * s));
                }
            }
        }

        private static uint Hash(uint seed, int i, int j)
        {
            uint h = seed ^ (uint)(i * 73856093) ^ (uint)(j * 19349663);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return h;
        }

        private void DrawProps(Stage stage)
        {
            _props.Begin();
            _propsSmall.Begin();
            float beat = 1f + 0.12f * Mathf.Sin(_pulse * 4f);

            foreach (var x in stage.Exits) _props.Next(EscapePalette.Exit, x.ToVector3(), 0f, 1.4f * beat);
            _propSprites.Begin();
            var crate = EscapeArt.Sprite("crate");
            for (int k = 0; k < stage.HideSpots.Count; k++)
            {
                bool inside = stage.HideSpotIndex == k;
                if (crate != null) _propSprites.Next(crate, stage.HideSpots[k].ToVector3(), 0f, 0.8f, inside ? new Color(0.6f, 0.6f, 0.7f) : Color.white);
                else _props.Next(inside ? EscapePalette.PlayerHidden : EscapePalette.Hide, stage.HideSpots[k].ToVector3(), 0f, 1.1f);
            }
            _propSprites.End();
            foreach (var c in stage.Checkpoints) _propsSmall.Next(EscapePalette.Checkpoint, c.ToVector3(), 45f, 1.3f);
            foreach (var t in stage.Throwables) if (!t.Taken) _propsSmall.Next(EscapePalette.Throwable, t.Position.ToVector3(), 0f, 0.8f);
            foreach (var n in stage.Notes)
            {
                var c = n.Read ? EscapePalette.Note * 0.6f : EscapePalette.Note;
                c.a = 1f;
                _propsSmall.Next(c, n.Position.ToVector3(), 10f, n.Read ? 1f : 1.2f * beat);
            }
            foreach (var t in stage.Terminals)
            {
                var c = t.Forge ? (t.ForgeUsed ? EscapePalette.Jammed : EscapePalette.ForgeTerminal)
                    : (t.Done ? EscapePalette.Exit : EscapePalette.Terminal);
                _props.Next(c, t.Position.ToVector3(), 0f, 0.9f);
            }
            foreach (var k in stage.Keycards) if (!k.Taken) _propsSmall.Next(EscapePalette.Keycard, k.Position.ToVector3(), 45f, 1.1f * beat);
            foreach (var p in stage.Pickups) if (!p.Taken) _props.Next(EscapePalette.Pickup, p.Position.ToVector3(), 45f, 0.9f * beat);
            foreach (var sw in stage.Switches)
            {
                var c = stage.CircuitToggled(sw.Circuit) ? EscapePalette.Switch * 0.5f : EscapePalette.Switch;
                c.a = 1f;
                _propsSmall.Next(c, sw.Position.ToVector3(), 0f, 0.6f);
            }
            foreach (var d in stage.Doors)
            {
                if (d.Open) continue;
                var c = string.IsNullOrEmpty(d.Key) ? EscapePalette.Door : Color.Lerp(EscapePalette.Door, EscapePalette.Keycard, stage.Keys.Contains(d.Key) ? 0.7f : 0.25f);
                _props.Next(c, d.Position.ToVector3(), 0f, 1.6f);
            }
            _props.End();
            _propsSmall.End();
        }
    }
}
