using System.Collections.Generic;
using UnityEngine;

namespace LowObservable.Unity.Escape
{
    /// <summary>
    /// Loads the escape campaign's art from <c>Assets/LowObservable/Resources/LowObservable/Art</c> (CC0 sprites
    /// from Kenney's Topdown Shooter pack; see Assets/LowObservable/THIRD_PARTY_ASSETS.md). Everything is loaded
    /// as a plain Texture2D and turned into sprites at runtime, so it works with Unity's default import settings.
    /// Every lookup can return null, and every view falls back to its flat shapes when it does.
    /// </summary>
    public static class EscapeArt
    {
        public const string ArtFolder = "LowObservable/Art/";

        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        public static Texture2D Texture(string name)
        {
            if (Textures.TryGetValue(name, out var tex)) return tex;
            tex = Resources.Load<Texture2D>(ArtFolder + name);
            if (tex != null) tex.wrapMode = TextureWrapMode.Repeat;
            Textures[name] = tex;
            return tex;
        }

        /// <summary>A sprite one world unit across on its long side, pivot in the middle.</summary>
        public static Sprite Sprite(string name)
        {
            if (Sprites.TryGetValue(name, out var sprite)) return sprite;
            var tex = Texture(name);
            sprite = tex == null ? null
                : UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), Mathf.Max(tex.width, tex.height));
            Sprites[name] = sprite;
            return sprite;
        }

        /// <summary>The shared unlit material with <paramref name="name"/> as its texture (multiplied by vertex colour).</summary>
        public static Material TexturedMaterial(string name)
        {
            if (Materials.TryGetValue(name, out var mat)) return mat;
            var tex = Texture(name);
            if (tex != null)
            {
                mat = new Material(Views.ViewKit.Unlit) { name = "LowObservable " + name, mainTexture = tex };
            }
            Materials[name] = mat;
            return mat;
        }

        /// <summary>The art set for a zone name from a level file: "cellblock", "offices" or "labs".</summary>
        public static string ZoneKey(string zone)
        {
            string z = (zone ?? "").ToLowerInvariant();
            if (z.Contains("admin") || z.Contains("office")) return "offices";
            if (z.Contains("lab") || z.Contains("server") || z.Contains("data")) return "labs";
            return "cellblock";
        }

        /// <summary>Cosmetic props each zone scatters into room corners. They never block movement or sight.</summary>
        public static string[] DecorFor(string zoneKey)
        {
            switch (zoneKey)
            {
                case "offices": return new[] { "decor_bush", "decor_armchair_blue", "decor_armchair_orange", "decor_stool", "decor_table", "decor_bush" };
                case "labs": return new[] { "decor_box", "decor_tank", "decor_debris", "decor_bush", "decor_box" };
                default: return new[] { "decor_stain", "decor_debris", "decor_bush_dry", "decor_plank", "decor_bricks", "decor_stain" };
            }
        }
    }

    /// <summary>A grow-only pool of sprite renderers, the sprite counterpart of <see cref="ShapePool"/>.</summary>
    public sealed class SpritePool
    {
        private readonly Transform _parent;
        private readonly string _name;
        private readonly int _order;
        private readonly List<SpriteRenderer> _sprites = new List<SpriteRenderer>();
        private int _used;

        public SpritePool(Transform parent, string name, int order)
        {
            _parent = parent;
            _name = name;
            _order = order;
        }

        public void Begin() => _used = 0;

        /// <param name="size">World size of the sprite's long side.</param>
        public SpriteRenderer Next(Sprite sprite, Vector3 position, float rotationDegrees, float size, Color tint)
        {
            if (_used == _sprites.Count)
            {
                var go = new GameObject($"{_name} {_sprites.Count}");
                go.transform.SetParent(_parent, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingOrder = _order;
                _sprites.Add(sr);
            }
            var r = _sprites[_used++];
            r.enabled = true;
            if (r.sprite != sprite) r.sprite = sprite;
            r.color = tint;
            r.transform.position = position;
            r.transform.rotation = Quaternion.Euler(0f, 0f, rotationDegrees);
            r.transform.localScale = new Vector3(size, size, 1f);
            return r;
        }

        public void End()
        {
            for (int k = _used; k < _sprites.Count; k++) _sprites[k].enabled = false;
        }
    }
}
