using System.Collections.Generic;
using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackVisual = RSG.Archer.Characters.ArcherCharacterVisual;

namespace Art.RiguliteArcher {
    /// What the staff's skills leave on an enemy.
    ///   Ice (grades 1 and 2): the enemy is slowed for a while - it turns pale blue and frost drifts off it.
    ///   Fire (grade 3): slowed the same way, and it burns - it goes dark as if charred, embers rise from it and
    ///   every second of the burn takes health (a flinch, but no stun and no knockback).
    /// The component is added to the enemy on the first hit and lives with it. The numbers come from ArcherStaffSkills.
    public class ArcherEnemyStatus : MonoBehaviour {
        private static readonly int[] TintIds = {
            Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Tint"), Shader.PropertyToID("_Color")
        };
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly Color IceTint = new(0.62f, 0.86f, 1.3f, 1f);
        private static readonly Color CharTint = new(0.3f, 0.25f, 0.24f, 1f);
        private static readonly Color IceGlow = new(0.6f, 0.88f, 1f);
        private static readonly Color FireGlow = new(1f, 0.45f, 0.1f);

        private struct Tinted {
            public Renderer Renderer;
            public int Id;
            public Color Original;
        }

        private PackEnemy _enemy;
        private PackVisual _visual;
        private readonly List<Tinted> _tinted = new();
        private readonly List<Material> _mats = new();
        private MaterialPropertyBlock _block;
        private ParticleSystem _frost, _embers;
        private Transform _glow;
        private float _baseSpeed, _slow, _chillUntil = -1f, _burnUntil = -1f, _nextTick, _burnInterval = 1f;
        private int _burnDamage = 1;
        private float _ice, _char;          // how much of each look is on, 0..1
        private bool _slowed;

        public bool Chilled => Time.time < _chillUntil;
        public bool Burning => Time.time < _burnUntil;

        /// effect: 1 - ice, 2 - fire (slow + burn). Called by the skills right after their hit.
        public static void Apply(PackEnemy enemy, ArcherStaffSkills.Palette p) {
            if (enemy == null || enemy.Dead || p == null || p.Effect == 0)
                return;
            var status = enemy.GetComponent<ArcherEnemyStatus>();
            if (status == null) {
                status = enemy.gameObject.AddComponent<ArcherEnemyStatus>();
                status.Setup(enemy);
            }
            if (p.ChillTime > 0f && p.ChillSlow > 0f) status.Chill(p.ChillTime, p.ChillSlow, p.Effect == 1);
            if (p.Effect == 2 && p.BurnTime > 0f && p.BurnDamage > 0) status.Burn(p.BurnTime, p.BurnDamage, p.BurnInterval);
        }

        private void Setup(PackEnemy enemy) {
            _enemy = enemy;
            _visual = enemy.visual != null ? enemy.visual : enemy.GetComponent<PackVisual>();
            _baseSpeed = enemy.moveSpeed;
            _block = new MaterialPropertyBlock();
            Renderer[] renderers = _visual != null && _visual.renderers != null && _visual.renderers.Length > 0
                ? _visual.renderers : enemy.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers) {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                foreach (int id in TintIds) {
                    foreach (Material m in r.sharedMaterials) {
                        if (m == null || !m.HasProperty(id)) continue;
                        _tinted.Add(new Tinted { Renderer = r, Id = id, Original = m.GetColor(id) });
                        break;
                    }
                }
            }
        }

        private void Chill(float time, float slow, bool sound) {
            bool fresh = !Chilled;
            _chillUntil = Mathf.Max(_chillUntil, Time.time + time);
            _slow = Mathf.Clamp(Mathf.Max(fresh ? 0f : _slow, slow), 0f, 0.9f);
            if (fresh && sound) {
                ArcherAudio.Play("freeze", _enemy.AimPoint, 0.8f, 1f, 0f, 0.08f);
                Frost().Emit(16);
            }
        }

        private void Burn(float time, int damage, float interval) {
            bool fresh = !Burning;
            _burnInterval = Mathf.Max(0.2f, interval);
            _burnDamage = damage;
            _burnUntil = Time.time + time + 0.05f;       // a hit again: the fire starts over, it doesn't stack
            if (fresh) {
                _nextTick = Time.time + _burnInterval;
                ArcherAudio.Play("ignite", _enemy.AimPoint, 0.8f, 1f, 0f, 0.08f);
                Embers().Emit(14);
            }
        }

        private void Update() {
            if (_enemy == null)
                return;
            bool dead = _enemy.Dead;
            bool chilled = !dead && Chilled, burning = !dead && Burning;

            // the slow: it walks slower, and its walk plays slower too (never its attack: that is timed by the script)
            if (chilled != _slowed) {
                _slowed = chilled;
                _enemy.moveSpeed = _baseSpeed * (chilled ? 1f - _slow : 1f);
            }
            if (_visual != null && _visual.animator != null) {
                bool walking = _enemy.Current == PackEnemy.State.Chase || _enemy.Current == PackEnemy.State.Idle;
                _visual.animator.speed = chilled && walking ? 1f - _slow * 0.75f : 1f;
            }

            if (burning && Time.time >= _nextTick) {
                _nextTick += _burnInterval;
                Scorch();
                dead = _enemy.Dead;
                burning = !dead && Burning;
            }

            // how it looks. A burnt body stays dark; frost melts when the slow ends.
            bool fireLook = burning || (dead && _char > 0.5f);
            bool iceLook = chilled && !fireLook && !burning;
            _char = Mathf.MoveTowards(_char, fireLook ? 1f : 0f, Time.deltaTime * (fireLook ? 4f : 1.5f));
            _ice = Mathf.MoveTowards(_ice, iceLook ? 1f : 0f, Time.deltaTime * 5f);
            if (_frost != null) {
                var e = _frost.emission;
                e.rateOverTime = iceLook ? 12f : 0f;
            }
            if (_embers != null) {
                var e = _embers.emission;
                e.rateOverTime = burning ? 18f : 0f;
            }
            if (_glow != null) {
                float k = burning ? 1f : 0f;
                Camera cam = Camera.main;
                if (cam != null) _glow.rotation = cam.transform.rotation;
                _glow.localScale = Vector3.one * (0.75f + 0.12f * Mathf.Sin(Time.time * 23f));
                _mats[_glowMat].SetFloat(IntensityId, k * (0.75f + 0.25f * Mathf.Sin(Time.time * 31f + 1.3f)));
            }
        }

        /// after ArcherCharacterVisual has written its own values into the same property blocks
        private void LateUpdate() {
            if (_tinted.Count == 0 || (_ice <= 0f && _char <= 0f && !_tintOn))
                return;
            Color tint = Color.Lerp(Color.Lerp(Color.white, IceTint, _ice), CharTint, _char);
            _tintOn = _ice > 0f || _char > 0f;
            foreach (Tinted t in _tinted) {
                if (t.Renderer == null) continue;
                t.Renderer.GetPropertyBlock(_block);
                Color c = t.Original * tint;
                c.a = t.Original.a;
                _block.SetColor(t.Id, c);
                t.Renderer.SetPropertyBlock(_block);
            }
        }

        private bool _tintOn;
        private int _glowMat = -1;

        /// one bite of the fire: health goes down, the enemy flinches, but it is neither stunned nor pushed
        private void Scorch() {
            float stun = _enemy.hitStun, push = _enemy.knockback;
            _enemy.hitStun = 0f;
            _enemy.knockback = 0f;
            try {
                if (!ArcherNet.Cosmetic) _enemy.TakeHit(_burnDamage, -_enemy.transform.forward);
            } finally {
                _enemy.hitStun = stun;
                _enemy.knockback = push;
            }
            ArcherAudio.Play("burn_tick", _enemy.AimPoint, 0.7f, 1f, 0f, 0.1f);
            Embers().Emit(10);
        }

        // ------------------------------------------------------------------ particles
        private Material Mat(Color color, float intensity) {
            Shader shader = Shader.Find("RiguliteArcher/Additive Glow");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader) { name = "ArcherEnemyStatus" };
            m.SetTexture("_MainTex", Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow"));
            m.SetColor("_Color", color);
            m.SetFloat(IntensityId, intensity);
            _mats.Add(m);
            return m;
        }

        private ParticleSystem Motes(string name, Color color, float intensity) {
            ParticleSystem ps = ArcherStaff.Motes(name, transform, Mat(color, intensity));
            ps.transform.localPosition = Vector3.up * Mathf.Max(0.15f, _enemy.aimHeight);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            ps.Play();
            return ps;
        }

        private ParticleSystem Frost() {
            if (_frost != null) return _frost;
            _frost = Motes("Frost", IceGlow, 1.8f);
            var main = _frost.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.gravityModifier = 0.12f;
            return _frost;
        }

        private ParticleSystem Embers() {
            if (_embers != null) return _embers;
            _embers = Motes("Embers", FireGlow, 2.4f);
            var main = _embers.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.gravityModifier = -0.35f;                 // they rise
            _glowMat = _mats.Count;
            _glow = ArcherStaff.Quad("FireGlow", transform, Mat(FireGlow, 0f), 0.75f);
            _glow.localPosition = Vector3.up * Mathf.Max(0.15f, _enemy.aimHeight);
            return _embers;
        }

        private void OnDestroy() {
            foreach (Material m in _mats) Destroy(m);
        }
    }
}
