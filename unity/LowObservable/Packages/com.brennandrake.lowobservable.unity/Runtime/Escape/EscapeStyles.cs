using LowObservable.Core.Stages;
using LowObservable.Core.Tracking;
using UnityEngine;

namespace LowObservable.Unity.Escape
{
    /// <summary>
    /// Shared IMGUI styles and the one text palette for the HUD and menus. IMGUI needs no UI package, prefabs or fonts, so
    /// the MVP runs from an empty scene; replace with UI Toolkit in the art pass. Sizes scale with screen height.
    /// </summary>
    public sealed class EscapeStyles
    {
        public GUIStyle Label, Small, Title, Heading, Box, Panel, Button, Selected, Note, Center, Mono;
        /// <summary>WARDEN's voice: monospace, for machine readouts (status, feed, barks, spec sheets, titles).</summary>
        public GUIStyle Machine, MachineSmall, MachineCenter;
        public float Scale;
        private Texture2D _panelTex, _noteTex, _boxTex, _selTex, _btnTex, _btnHoverTex;
        private int _builtFor;

        public static readonly Color PanelColor = new Color(0.035f, 0.045f, 0.065f, 0.9f);

        // One palette for every text area. Two voices: the machine speaks in monospace cyan, red for threat;
        // the human side (C-7, notes left by staff and earlier escapees) in warm sans. Use these, not ad hoc hex.
        public const string Text = "E8ECF2", Dim = "8A93A6", Faint = "5A6273";
        public const string MachineHex = "7FD8FF", Danger = "FF5A5F", Good = "7CFFA0", Warm = "FFB86B";
        public static readonly Color MachineColor = new Color(0.5f, 0.85f, 1f);

        public static string C(string hex, string text) => $"<color=#{hex}>{text}</color>";
        public static readonly Color NoteColor = new Color(0.98f, 0.94f, 0.75f, 0.97f);

        public void Ensure()
        {
            if (_builtFor == Screen.height && Label != null) return;
            _builtFor = Screen.height;
            Scale = Mathf.Clamp(Screen.height / 900f, 0.75f, 2.5f);
            int fs = Mathf.RoundToInt(15 * Scale);

            _noteTex = _noteTex != null ? _noteTex : Solid(NoteColor);
            _boxTex = _boxTex != null ? _boxTex : Solid(new Color(1f, 1f, 1f, 0.08f));
            _selTex = _selTex != null ? _selTex : Solid(new Color(0.12f, 0.45f, 0.25f, 0.85f));
            _btnTex = _btnTex != null ? _btnTex : Solid(new Color(1f, 1f, 1f, 0.12f));
            _btnHoverTex = _btnHoverTex != null ? _btnHoverTex : Solid(new Color(1f, 1f, 1f, 0.24f));

            _panelTex = _panelTex != null ? _panelTex : Framed(PanelColor, new Color(0.5f, 0.85f, 1f, 0.35f), new Color(0.5f, 0.85f, 1f, 0.9f));
            var mono = MonoFont(fs);
            Label = new GUIStyle(GUI.skin.label) { fontSize = fs, richText = true, wordWrap = true };
            Label.normal.textColor = new Color(0.92f, 0.92f, 0.95f);
            Small = new GUIStyle(Label) { fontSize = Mathf.RoundToInt(12 * Scale) };
            Small.normal.textColor = new Color(0.75f, 0.76f, 0.82f);
            Mono = new GUIStyle(Small) { fontStyle = FontStyle.Italic };
            Title = new GUIStyle(Label) { font = mono, fontSize = Mathf.RoundToInt(40 * Scale), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            Title.normal.textColor = MachineColor;
            Heading = new GUIStyle(Label) { font = mono, fontSize = Mathf.RoundToInt(18 * Scale), fontStyle = FontStyle.Bold };
            Machine = new GUIStyle(Label) { font = mono, fontSize = Mathf.RoundToInt(14 * Scale) };
            Machine.normal.textColor = new Color(0.86f, 0.93f, 0.98f);
            MachineSmall = new GUIStyle(Machine) { fontSize = Mathf.RoundToInt(12 * Scale) };
            MachineSmall.normal.textColor = new Color(0.66f, 0.74f, 0.82f);
            MachineCenter = new GUIStyle(Machine) { alignment = TextAnchor.MiddleCenter };
            Center = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter };
            Panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(Px(14), Px(12), Px(10), Px(10)), richText = true, border = new RectOffset(4, 2, 2, 2) };
            Panel.normal.background = _panelTex;
            Box = new GUIStyle(Panel) { padding = new RectOffset(Px(8), Px(8), Px(6), Px(6)) };
            Box.normal.background = _boxTex;
            // The default box text is mid grey, unreadable on the green "selected" tint.
            Box.normal.textColor = new Color(0.95f, 0.95f, 0.97f);
            Selected = new GUIStyle(Box);
            Selected.normal.background = _selTex;
            Button = new GUIStyle(GUI.skin.button) { fontSize = fs, richText = true, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(Px(10), Px(10), Px(6), Px(6)), wordWrap = true };
            Button.normal.background = _btnTex;
            Button.hover.background = _btnHoverTex;
            Button.active.background = _selTex;
            Button.normal.textColor = Button.hover.textColor = Button.active.textColor = new Color(0.95f, 0.95f, 0.97f);
            Note = new GUIStyle(Label) { fontSize = Mathf.RoundToInt(17 * Scale), padding = new RectOffset(Px(18), Px(18), Px(16), Px(16)), fontStyle = FontStyle.Normal };
            Note.normal.background = _noteTex;
            Note.normal.textColor = new Color(0.15f, 0.13f, 0.1f);
        }

        public int Px(float v) => Mathf.RoundToInt(v * Scale);

        private static Font _mono;

        /// <summary>A monospace OS font for the machine voice; falls back to the default font if none is found.</summary>
        private static Font MonoFont(int size)
        {
            if (_mono != null) return _mono;
            try { _mono = Font.CreateDynamicFontFromOSFont(new[] { "DejaVu Sans Mono", "Liberation Mono", "Ubuntu Mono", "Consolas", "Menlo", "Courier New" }, size); }
            catch (System.Exception) { _mono = null; }
            return _mono;
        }

        /// <summary>
        /// A 9-sliced panel: dark fill, a thin cyan frame and a brighter 2 px accent bar on the left, the look
        /// of a machine's HUD readout. Used with <c>border = (4, 2, 2, 2)</c> so the edges don't stretch.
        /// </summary>
        private static Texture2D Framed(Color fill, Color frame, Color accent)
        {
            const int n = 8;
            var t = new Texture2D(n, n) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t.SetPixel(x, y, x < 2 ? accent : (x == n - 1 || y == 0 || y == n - 1) ? frame : fill);
            t.Apply();
            return t;
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        /// <summary>A horizontal bar (0..1) drawn with GUI boxes.</summary>
        public void Bar(Rect r, float value, Color color)
        {
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.15f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        public static string TrackerShort(TrackerKind kind) => TrackerSpecs.For(kind).ProductName;

        public static string Marks(bool escaped, bool undetected, bool untouched)
        {
            string on = $"<color=#{Good}>", off = $"<color=#{Faint}>";
            return $"{(escaped ? on : off)}ESCAPED</color>  {(undetected ? on : off)}UNSEEN</color>  {(untouched ? on : off)}UNTOUCHED</color>";
        }

        public static string NoteHeader(NoteKind kind)
        {
            switch (kind)
            {
                case NoteKind.Sticky: return "STICKY NOTE";
                case NoteKind.Poster: return "POSTER";
                case NoteKind.Whiteboard: return "WHITEBOARD";
                case NoteKind.Graffiti: return "SCRATCHED INTO THE WALL";
                case NoteKind.Ticket: return "BUG TRACKER, PRINTED";
                case NoteKind.Screen: return "TERMINAL SCREEN";
                default: return "CHALK";
            }
        }

        public static string FormatTime(double seconds)
        {
            if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return "--:--";
            int s = (int)System.Math.Round(seconds);
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
