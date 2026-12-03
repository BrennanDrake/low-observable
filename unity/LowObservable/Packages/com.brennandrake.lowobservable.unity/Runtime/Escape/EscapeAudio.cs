using System.Collections.Generic;
using LowObservable.Core.Stages;
using LowObservable.Unity.Input;
using UnityEngine;

namespace LowObservable.Unity.Escape
{
    /// <summary>
    /// Sound for the escape campaign: one-shot effects for core events and a music loop per zone. Clips load
    /// from <c>Assets/LowObservable/Resources/LowObservable/Audio</c> (CC0, Kenney; see THIRD_PARTY_ASSETS.md);
    /// a missing clip is just silent. Effects are panned by where they happen relative to the camera. Music
    /// rotates through the zone's calm tracks and crossfades to an alert track while WARDEN is on alert.
    /// N mutes the music.
    /// </summary>
    public sealed class EscapeAudio : MonoBehaviour
    {
        public const string AudioFolder = "LowObservable/Audio/";

        public EscapeGame Game;
        [Range(0f, 1f)] public float EffectsVolume = 0.8f;
        [Range(0f, 1f)] public float MusicVolume = 0.22f;
        [Tooltip("World distance (m) at which an effect is panned fully left or right.")]
        public float PanDistance = 12f;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly List<AudioSource> _voices = new List<AudioSource>();
        [Tooltip("Seconds to crossfade between the calm and alert music.")]
        public float MusicFade = 1.5f;

        private AudioSource _calm;
        private AudioSource _tense;
        private string _musicZone;
        private int _trackIndex;
        private bool _musicMuted;
        private int _step;
        private float _alertMix;

        // Calm tracks rotate within a zone (Kenney loops are short, so one alone gets repetitive); the alert
        // track crossfades in while WARDEN is on alert, which turns the alert state into something you hear.
        private static readonly Dictionary<string, string[]> CalmTracks = new Dictionary<string, string[]>
        {
            { "cellblock", new[] { "music_cellblock", "music_cellblock_b" } },
            { "offices", new[] { "music_offices_b", "music_offices" } },
            { "labs", new[] { "music_labs", "music_labs_b" } },
        };
        private static readonly Dictionary<string, string> AlertTracks = new Dictionary<string, string>
        {
            { "cellblock", "music_alert" }, { "offices", "music_alert" }, { "labs", "music_alert_labs" },
        };

        private void Start()
        {
            if (Game == null) Game = FindAnyObjectByType<EscapeGame>();
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var cam = Camera.main;
                (cam != null ? cam.gameObject : gameObject).AddComponent<AudioListener>();
            }
            _calm = MusicSource(false);
            _tense = MusicSource(true);
            Game.EventRaised += OnEvent;
        }

        private void OnDestroy()
        {
            if (Game != null) Game.EventRaised -= OnEvent;
        }

        private AudioSource MusicSource(bool loop)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        private void Update()
        {
            if (InputShim.Pressed(KeyCode.N)) _musicMuted = !_musicMuted;
            var stage = Game.Stage;
            string zone = stage != null ? EscapeArt.ZoneKey(stage.Definition.Zone) : null;
            if (zone != _musicZone)
            {
                _musicZone = zone;
                _trackIndex = 0;
                _calm.Stop();
                _tense.Stop();
                if (zone != null && AlertTracks.TryGetValue(zone, out var alert))
                {
                    _tense.clip = Clip(alert);
                    if (_tense.clip != null) _tense.Play();
                }
            }
            // Calm playlist: when a track ends, play the zone's next one.
            if (zone != null && !_calm.isPlaying && CalmTracks.TryGetValue(zone, out var tracks))
            {
                for (int k = 0; k < tracks.Length; k++)
                {
                    var clip = Clip(tracks[(_trackIndex + k) % tracks.Length]);
                    if (clip == null) continue;
                    _calm.clip = clip;
                    _calm.Play();
                    _trackIndex = (_trackIndex + k + 1) % tracks.Length;
                    break;
                }
            }

            bool playing = stage != null && Game.Screen == EscapeScreen.Playing;
            float level = _musicMuted || stage == null ? 0f : playing ? MusicVolume : MusicVolume * 0.5f;
            bool alerted = stage != null && stage.OnAlert && playing;
            _alertMix = Mathf.MoveTowards(_alertMix, alerted ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(0.05f, MusicFade));
            float step = Time.unscaledDeltaTime * 0.6f;
            _calm.volume = Mathf.MoveTowards(_calm.volume, level * (1f - _alertMix), step);
            _tense.volume = Mathf.MoveTowards(_tense.volume, level * _alertMix, step);
        }

        private void OnEvent(StageEvent e)
        {
            var stage = Game.Stage;
            switch (e.Type)
            {
                case StageEventType.Footstep:
                {
                    // Louder steps (running) are louder here too; sneaking is barely a whisper.
                    string surface = stage != null && EscapeArt.ZoneKey(stage.Definition.Zone) == "offices" ? "carpet" : "concrete";
                    float vol = Mathf.Clamp01((float)e.Radius / 9f) * 0.7f + 0.08f;
                    Play($"step_{surface}_{_step++ % 5}", e, vol);
                    break;
                }
                case StageEventType.Suspicious: Play("suspicious", e, 0.35f); break;
                case StageEventType.Sighted: Play("sighted", e, 0.6f); break;
                case StageEventType.Captured: Play("captured", e, 1f); break;
                case StageEventType.DoorOpened: Play("door", e, 0.8f); break;
                case StageEventType.TerminalProgress: Play("terminal_tick", e, 0.5f); break;
                case StageEventType.TerminalDone: Play("terminal_done", e, 0.8f); break;
                case StageEventType.PickedUp: Play("pickup", e, 0.7f); break;
                case StageEventType.ToolUnlocked: Play("pickup", e, 0.9f); break;
                case StageEventType.KeycardTaken: Play("keycard", e, 0.8f); break;
                case StageEventType.ThrowLanded: Play("throw_land", e, 0.9f); break;
                case StageEventType.Noise: Play("noisemaker", e, 0.25f); break;
                case StageEventType.JammerPlaced: Play("jammer", e, 0.6f); break;
                case StageEventType.MirrorPlaced: Play("mirror", e, 0.7f); break;
                case StageEventType.Forged: Play("forge", e, 0.8f); break;
                case StageEventType.LightsToggled: Play("lights", e, 0.8f); break;
                case StageEventType.Escaped: Play("escaped", e, 1f); break;
                case StageEventType.Exploit: Play("exploit", e, 0.9f); break;
                case StageEventType.Bump: Play("bump", e, 0.6f); break;
                case StageEventType.LaserTripped: Play("laser", e, 0.6f); break;
                case StageEventType.Hid:
                case StageEventType.Unhid: Play("hide", e, 0.6f); break;
                case StageEventType.NoteRead: Play("note", e, 0.7f); break;
                case StageEventType.Denied: Play("denied", e, 0.5f); break;
            }
        }

        private void Play(string name, StageEvent e, float volume)
        {
            var clip = Clip(name);
            if (clip == null) return;
            var voice = Voice();
            float pan = 0f;
            var cam = Camera.main;
            if (cam != null) pan = Mathf.Clamp(((float)e.Position.X - cam.transform.position.x) / PanDistance, -1f, 1f) * 0.7f;
            voice.panStereo = pan;
            voice.pitch = 0.95f + 0.1f * ((_step * 37 + name.Length * 11) % 10) / 10f; // a little variety, no RNG
            voice.PlayOneShot(clip, volume * EffectsVolume);
        }

        /// <summary>A free audio source from a small pool, so pans don't fight each other.</summary>
        private AudioSource Voice()
        {
            foreach (var v in _voices) if (!v.isPlaying) return v;
            if (_voices.Count >= 12) return _voices[_step % _voices.Count];
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            _voices.Add(s);
            return s;
        }

        private AudioClip Clip(string name)
        {
            if (_clips.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>(AudioFolder + name);
            _clips[name] = c;
            return c;
        }
    }
}
