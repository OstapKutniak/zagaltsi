using System.Collections.Generic;
using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackGel = RSG.Archer.Characters.ArcherGelEnemy;
using PackWisp = RSG.Archer.Characters.ArcherWispEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher {
    /// Every sound of the game. Nothing to set up: the first Play makes the players and, if the scene has none, a listener.
    ///
    /// The clips are in Resources/ArcherAudio, all synthesised by scripts/sfx_gen.py of the art pipeline. A sound is
    /// called by name; "step_1" .. "step_4" are variants of "step", one of them is taken at random (never the same
    /// twice in a row). The game is seen from above, so the sounds are flat (2D): how far a thing is from the archer
    /// (Focus) only makes it quieter, where it is on the screen moves it a little left or right.
    public static class ArcherAudio {
        /// overall loudness, 0..1
        public static float Volume = 0.9f;
        /// the one who hears: distances are measured from here (the local archer)
        public static Transform Focus;
        /// at this distance, m, a sound is half as loud
        public static float HalfDistance = 9f;

        /// a sound that is playing; Stop() takes it back (a loop, or something cut short)
        public struct Voice {
            internal AudioSource Source;
            internal int Token;
        }

        private const int Voices = 24;
        private const float SameSoundGap = 0.035f;   // the same sound twice in one moment only gets louder and harsher

        private static Dictionary<string, List<AudioClip>> s_clips;
        private static readonly Dictionary<string, int> s_lastVariant = new();
        private static readonly Dictionary<string, float> s_lastTime = new();
        private static ArcherAudioHost s_host;
        private static bool s_warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            s_clips = null;
            s_host = null;
            s_warned = false;
            s_lastVariant.Clear();
            s_lastTime.Clear();
            Focus = null;
            AudioListener.pause = false;
        }

        /// A sound somewhere in the world.
        public static Voice Play(string id, Vector3 at, float volume = 1f, float pitch = 1f, float delay = 0f, float jitter = 0.05f) {
            float gain = volume;
            float pan = 0f;
            if (Focus != null) {
                Vector3 to = at - Focus.position;
                to.y = 0f;
                float d = to.magnitude / Mathf.Max(0.1f, HalfDistance);
                gain *= 1f / (1f + d * d);
            }
            Camera cam = Camera.main;
            if (cam != null) {
                Vector3 v = cam.WorldToViewportPoint(at);
                if (v.z > 0f) pan = Mathf.Clamp((v.x - 0.5f) * 1.3f, -0.75f, 0.75f);
            }
            return Begin(id, gain, pitch, delay, jitter, pan, false, false);
        }

        /// A sound with no place: the archer's own, the interface.
        public static Voice Play(string id, float volume = 1f, float pitch = 1f, float delay = 0f) =>
            Begin(id, volume, pitch, delay, 0f, 0f, false, false);

        /// A sound that is heard also while the game is paused (the controls scroll).
        public static Voice PlayUi(string id, float volume = 1f) => Begin(id, volume, 1f, 0f, 0f, 0f, false, true);

        /// A sound that goes round and round until Stop().
        public static Voice Loop(string id, float volume = 1f) => Begin(id, volume, 1f, 0f, 0f, 0f, true, false);

        /// Loads the sounds and makes the players ahead of time, so the first step doesn't stutter.
        public static void Warm() {
            Pick("step");
            if (s_host == null) s_host = ArcherAudioHost.Make(Voices);
        }

        /// Ends a sound early, fading it out.
        public static void Stop(Voice voice, float fade = 0.08f) {
            if (s_host != null) s_host.Stop(voice, fade);
        }

        private static Voice Begin(string id, float gain, float pitch, float delay, float jitter, float pan, bool loop, bool ui) {
            gain *= Volume;
            if (string.IsNullOrEmpty(id) || gain < 0.015f)
                return default;
            AudioClip clip = Pick(id);
            if (clip == null)
                return default;
            float now = Time.unscaledTime + delay;
            if (!loop && s_lastTime.TryGetValue(id, out float last) && Mathf.Abs(now - last) < SameSoundGap)
                return default;
            s_lastTime[id] = now;
            if (s_host == null) s_host = ArcherAudioHost.Make(Voices);
            if (jitter > 0f) pitch *= 1f + Random.Range(-jitter, jitter);
            return s_host.Play(clip, Mathf.Clamp01(gain), pitch, delay, pan, loop, ui);
        }

        private static AudioClip Pick(string id) {
            if (s_clips == null) {
                s_clips = new Dictionary<string, List<AudioClip>>();
                foreach (AudioClip c in Resources.LoadAll<AudioClip>("ArcherAudio")) {
                    string key = c.name;
                    int cut = key.LastIndexOf('_');
                    if (cut > 0 && cut < key.Length - 1 && int.TryParse(key.Substring(cut + 1), out _))
                        key = key.Substring(0, cut);   // step_3 -> step
                    if (!s_clips.TryGetValue(key, out List<AudioClip> list)) s_clips[key] = list = new List<AudioClip>();
                    list.Add(c);
                }
                if (s_clips.Count == 0 && !s_warned) {
                    s_warned = true;
                    Debug.LogWarning("[ArcherAudio] no sounds in Resources/ArcherAudio");
                }
            }
            if (!s_clips.TryGetValue(id, out List<AudioClip> variants) || variants.Count == 0)
                return null;
            int i = 0;
            if (variants.Count > 1) {
                s_lastVariant.TryGetValue(id, out int before);
                i = Random.Range(0, variants.Count - 1);
                if (i >= before) i++;   // any but the one before
                if (i >= variants.Count) i = 0;
                s_lastVariant[id] = i;
            }
            return variants[i];
        }
    }

    /// The players behind ArcherAudio (made by it).
    public class ArcherAudioHost : MonoBehaviour {
        private const string ObjectName = "ArcherAudio";

        private AudioSource[] _sources;
        private int[] _tokens;
        private float[] _busyUntil, _fadeFrom, _fadeTime, _fadeGain;
        private int _next = 1;

        public static ArcherAudioHost Make(int voices) {
            // a script reload in Play mode forgets the old players: they go
            foreach (ArcherAudioHost old in FindObjectsByType<ArcherAudioHost>(FindObjectsSortMode.None))
                Destroy(old.gameObject);
            var go = new GameObject(ObjectName);
            var host = go.AddComponent<ArcherAudioHost>();
            host._sources = new AudioSource[voices];
            host._tokens = new int[voices];
            host._busyUntil = new float[voices];
            host._fadeFrom = new float[voices];
            host._fadeTime = new float[voices];
            host._fadeGain = new float[voices];
            for (int i = 0; i < voices; i++) {
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.dopplerLevel = 0f;
                host._sources[i] = s;
                host._fadeFrom[i] = -1f;
            }
            if (FindFirstObjectByType<AudioListener>() == null) {
                Camera cam = Camera.main;
                (cam != null ? cam.gameObject : go).AddComponent<AudioListener>();
            }
            return host;
        }

        public ArcherAudio.Voice Play(AudioClip clip, float gain, float pitch, float delay, float pan, bool loop, bool ui) {
            float now = Time.unscaledTime;
            int best = -1;
            float oldest = float.MaxValue;
            for (int i = 0; i < _sources.Length; i++) {
                AudioSource s = _sources[i];
                if (!s.isPlaying && _busyUntil[i] <= now) { best = i; break; }
                if (!s.loop && _busyUntil[i] < oldest) { oldest = _busyUntil[i]; best = i; }   // or the one closest to its end
            }
            if (best < 0)
                return default;
            AudioSource src = _sources[best];
            src.Stop();
            src.clip = clip;
            src.volume = gain;
            src.pitch = Mathf.Clamp(pitch, 0.3f, 3f);
            src.panStereo = pan;
            src.loop = loop;
            src.ignoreListenerPause = ui;
            if (delay > 0f) src.PlayDelayed(delay);
            else src.Play();
            _busyUntil[best] = loop ? float.MaxValue : now + delay + clip.length / src.pitch + 0.05f;
            _fadeFrom[best] = -1f;
            _tokens[best] = _next;
            return new ArcherAudio.Voice { Source = src, Token = _next++ };
        }

        public void Stop(ArcherAudio.Voice voice, float fade) {
            if (voice.Source == null)
                return;
            int i = System.Array.IndexOf(_sources, voice.Source);
            if (i < 0 || _tokens[i] != voice.Token || _fadeFrom[i] >= 0f)
                return;   // that player already has another sound
            if (fade <= 0f) {
                _sources[i].Stop();
                _busyUntil[i] = 0f;
                return;
            }
            _fadeFrom[i] = Time.unscaledTime;
            _fadeTime[i] = fade;
            _fadeGain[i] = _sources[i].volume;
        }

        private void Update() {
            float now = Time.unscaledTime;
            for (int i = 0; i < _sources.Length; i++) {
                if (_fadeFrom[i] < 0f)
                    continue;
                float k = (now - _fadeFrom[i]) / _fadeTime[i];
                if (k >= 1f) {
                    _sources[i].Stop();
                    _sources[i].loop = false;
                    _busyUntil[i] = 0f;
                    _fadeFrom[i] = -1f;
                } else {
                    _sources[i].volume = _fadeGain[i] * (1f - k);
                }
            }
        }
    }

    /// The voice of one enemy: it squeaks when hit, strains before an attack, and dies out loud. Added by
    /// ArcherEnemySpawner; listens to the pack's enemy from outside (its state and health), nothing in the pack changes.
    public class ArcherEnemyAudio : MonoBehaviour {
        private static readonly int MoveHash = Animator.StringToHash("Move");

        private PackEnemy _enemy;
        private Animator _animator;
        private bool _gel, _known, _released;
        private PackEnemy.State _state;
        private int _health;
        private float _attackAt, _windup, _movePhase = -1f;
        private ArcherAudio.Voice _strain;

        private void Start() {
            _enemy = GetComponent<PackEnemy>();
            if (_enemy == null) {
                enabled = false;
                return;
            }
            _gel = _enemy is PackGel;
            _windup = _enemy is PackGel gel ? gel.windup : _enemy is PackWisp wisp ? wisp.windup : 0.7f;
            var visual = GetComponent<PackVisual>();
            _animator = visual != null && visual.animator != null ? visual.animator : GetComponentInChildren<Animator>();
        }

        private void Update() {
            PackEnemy.State state = _enemy.Current;
            int health = _enemy.Health;
            Vector3 at = transform.position;
            if (!_known) {
                _known = true;
                _state = state;
                _health = health;
            }
            if (state != _state) {
                if (state == PackEnemy.State.Dead) {
                    ArcherAudio.Stop(_strain, 0.04f);
                    ArcherAudio.Play(_gel ? "gel_die" : "wisp_die", at);
                } else if (state == PackEnemy.State.Attack) {
                    _attackAt = Time.time;
                    _released = false;
                    _strain = ArcherAudio.Play(_gel ? "gel_windup" : "wisp_charge", at, 0.85f);
                }
                _state = state;
            }
            if (health < _health && state != PackEnemy.State.Dead)
                ArcherAudio.Play(_gel ? "gel_hit" : "wisp_hit", at, 0.9f, 1f, 0f, 0.09f);
            _health = health;

            if (state == PackEnemy.State.Attack && !_released && Time.time - _attackAt >= _windup) {
                _released = true;   // the gel jumps, the wisp lets its bolt go
                ArcherAudio.Stop(_strain, 0.03f);
                ArcherAudio.Play(_gel ? "gel_lunge" : "wisp_shot", at);
            }

            // a gel on the move: a small wet sound with every hop of its Move clip
            float phase = -1f;
            if (_gel && state == PackEnemy.State.Chase && _animator != null) {
                AnimatorStateInfo info = _animator.GetCurrentAnimatorStateInfo(0);
                if (info.shortNameHash == MoveHash && !_animator.IsInTransition(0)) phase = Mathf.Repeat(info.normalizedTime, 1f);
            }
            if (phase >= 0f && _movePhase >= 0f && phase < _movePhase)
                ArcherAudio.Play("gel_hop", at, 0.55f, 1f, 0f, 0.12f);
            _movePhase = phase;
        }

        private void OnDestroy() => ArcherAudio.Stop(_strain, 0f);
    }
}
