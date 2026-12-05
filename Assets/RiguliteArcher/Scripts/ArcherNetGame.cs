using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using PackWisp = RSG.Archer.Characters.ArcherWispEnemy;
using PackShot = RSG.Archer.Characters.ArcherArrow;

namespace Art.RiguliteArcher {
    /// Keeps the games of a match (up to three players) in step (see ArcherNet for the room and the lobby).
    ///
    /// - Each player moves his own archer in his own game. 20 times a second it sends where he is, where he goes
    ///   and what he pressed; every other game has a copy of him (an ArcherController with Remote set) that is driven
    ///   by those presses and pulled to where he really is. So his shots, rolls and skills play in every game.
    /// - The host's game is the one that counts: rooms are built from his seed in every game, but only his game
    ///   brings enemies. They come to the guests' games as puppets (the same prefabs, switched off: no thinking of
    ///   their own) that follow the host's game 10 times a second: place, animation, health, death.
    /// - A guest's own shots and blasts are only for the eye (ArcherNet.Cosmetic); in the host's game the copy
    ///   of that guest shoots for real. Enemies hit the copy, and the host sends those hits to that guest (dmg).
    /// - The host sends what flies at the archers (the wisps' bolts, the plants' globs) and which room got cleared.
    /// - Colours by place: the host teal, the first guest purple, the second pink (ArcherPalette).
    [DefaultExecutionOrder(60)]
    public class ArcherNetGame : MonoBehaviour {
        private const float SendRate = 20f, EnemyRate = 10f;

        // ------------------------------------------------------------------ messages (the server adds "p": the sender)
        [System.Serializable] private class Arch { public string t = "a"; public float x, y, z, r, mx, mz; public int f, hp, lv, w, d, rv; }
        /// a friend revived him (ArcherRevive): "to" gets up with ArcherRevive.Health
        [System.Serializable] private class Rv { public string t = "rv"; public int to; }
        [System.Serializable] private class Skill { public string t = "sk"; public int k; public float x, y, z; }
        [System.Serializable] private class Emote { public string t = "em"; public string s; public float l; public bool lp; }
        [System.Serializable] private class Dmg { public string t = "dmg"; public int to, n; public float x, z; public bool h; }
        [System.Serializable] private class Spawn { public string t = "sp"; public int id, k; public float x, y, z, h; }
        [System.Serializable] private class Enemies { public string t = "es"; public int[] i, k, an, hp, fl; public float[] v; }
        [System.Serializable] private class Orb { public string t = "orb"; public float x, y, z, fx, fy, fz; }
        [System.Serializable] private class Glob { public string t = "glob"; public float ax, ay, az, bx, by, bz, fl, hg, rd, cr, cg, cb; }
        [System.Serializable] private class Clear { public string t = "clr"; public int r; }

        private const int Shoot = 1, Roll = 2, Dash = 4, Jump = 8, Swap = 16;

        public static ArcherNetGame Instance { get; private set; }

        private ArcherNet _net;
        private ArcherController _local;
        private ArcherCombat _localCombat;
        private ArcherProgress _localProgress;
        private ArcherEnemySpawner _spawner;
        private ArcherDungeon _dungeon;
        private ArcherRevive _localRevive;
        private bool _paletteSet;
        private float _sendAt, _enemyAt;
        private int _flags;

        /// another player's archer in this game, and what was last heard from him
        private class Remote {
            public int Slot;
            public ArcherController Ctrl;
            public ArcherCombat Combat;
            public ArcherProgress Progress;
            public bool PaletteSet;
            public bool Heard;
            public Vector3 Pos, Vel, Move;
            public float Yaw, HeardAt;
            public int Flags, Hp = -1, Level, Weapon;
            public bool Dead;
            public int Reviving = -1;          // whom he is reviving (a slot), -1 nobody
            public ArcherRevive Revive;
            public float WeaponWrongAt = -1f;
        }
        private readonly SortedDictionary<int, Remote> _remotes = new();

        // host: the enemies it has told about; guest: their puppets
        private readonly Dictionary<PackEnemy, int> _ids = new();
        private readonly Dictionary<PackEnemy, int> _kinds = new();
        private int _nextId = 1;
        private readonly HashSet<int> _shotsSeen = new();
        private class Puppet {
            public PackEnemy E;
            public Animator Anim;
            public Renderer[] Renderers;
            public Vector3 Pos;
            public float Yaw;
            public int Hash, AppliedHash;
            public float SeenAt;
            public bool Visible = true;
        }
        private readonly Dictionary<int, Puppet> _puppets = new();
        private PackShot _orbPrefab;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook() {
            SceneManager.sceneLoaded += (scene, mode) => {
                bool match = ArcherNet.InMatch && scene.name == ArcherNet.GameScene;
                ArcherDungeon.NetSeed = match ? ArcherNet.Instance.Seed : 0;
                ArcherDungeon.OtherArchers.Clear();
                ArcherNet.Puppets.Clear();
                if (match) new GameObject("ArcherNetGame").AddComponent<ArcherNetGame>();
            };
        }

        private void Awake() {
            Instance = this;
            _net = ArcherNet.Instance;
            foreach (ArcherController c in FindObjectsByType<ArcherController>(FindObjectsSortMode.None))
                if (!c.Remote) { _local = c; break; }
            if (_local == null || _net == null) { enabled = false; return; }
            _net.Received += OnMessage;
            _local.SkillCast += OnSkillCast;
            _local.EmotePlayed += OnEmote;
            _localRevive = _local.GetComponent<ArcherRevive>();
            if (_localRevive == null) _localRevive = _local.gameObject.AddComponent<ArcherRevive>();
            if (ArcherNet.IsHost) {
                ArcherEnemySpawner.Spawned += OnSpawned;
                ArcherPoisonGlob.Launched += OnGlob;
                ArcherDungeon.RoomCleared += OnCleared;
            }
            // the ones already in the party stand next to him from the start
            foreach (int slot in _net.Peers.Keys) GetRemote(slot);
        }

        private void OnDestroy() {
            if (Instance == this) Instance = null;
            if (_net != null) _net.Received -= OnMessage;
            ArcherEnemySpawner.Spawned -= OnSpawned;
            ArcherPoisonGlob.Launched -= OnGlob;
            ArcherDungeon.RoomCleared -= OnCleared;
            ArcherDungeon.OtherArchers.Clear();
            ArcherNet.Puppets.Clear();
        }

        /// another player's archer: the same prefab, in that player's colours
        private Remote GetRemote(int slot) {
            if (slot == _net.Slot || slot < 0 || slot >= ArcherNet.MaxPlayers) return null;
            if (_remotes.TryGetValue(slot, out Remote have)) return have;
            var kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
            GameObject prefab = kit != null ? kit.archer : null;
#if UNITY_EDITOR
            if (prefab == null) prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RiguliteArcher/Prefabs/P_RiguliteArcher.prefab");
#endif
            if (prefab == null) { Debug.LogWarning("[ArcherNet] no archer prefab for the other players"); return null; }
            // side by side in place order
            Vector3 at = _local.transform.position + _local.transform.right * 1.2f * (slot - _net.Slot);
            GameObject go = Instantiate(prefab, at, _local.transform.rotation);
            go.name = "OtherArcher_" + slot;
            var r = new Remote { Slot = slot, Ctrl = go.GetComponent<ArcherController>(), Pos = at, Yaw = go.transform.eulerAngles.y };
            r.Ctrl.Remote = true;
            r.Ctrl.InputOverride = new ArcherController.InputFrame { HasWorld = true };
            r.Combat = go.AddComponent<ArcherCombat>();
            r.Combat.Net = ArcherNet.IsHost ? ArcherCombat.NetRole.RemoteOnHost : ArcherCombat.NetRole.RemoteOnGuest;
            if (ArcherNet.IsHost) r.Combat.RemoteHurt += (damage, dir, heavy) =>
                _net.Send(new Dmg { to = slot, n = damage, x = dir.x, z = dir.z, h = heavy });
            r.Progress = go.AddComponent<ArcherProgress>();
            r.Revive = go.AddComponent<ArcherRevive>();
            ArcherDungeon.OtherArchers.Add(go.transform);
            _remotes[slot] = r;
            return r;
        }

        // ------------------------------------------------------------------ every frame
        private void LateUpdate() {
            using (ArcherPerf.Scope("Net")) Tick();
        }

        private void Tick() {
            if (_local == null) return;
            float dt = Time.deltaTime;
            Setup();

            // what the player pressed since the last message
            ArcherController.InputFrame inp = _local.LastInput;
            if (inp.Shoot) _flags |= Shoot;
            if (inp.Roll) _flags |= Roll;
            if (inp.Dash) _flags |= Dash;
            if (inp.Jump) _flags |= Jump;
            if (inp.Swap) _flags |= Swap;

            if (Time.unscaledTime >= _sendAt) {
                _sendAt = Time.unscaledTime + 1f / SendRate;
                SendArcher();
            }
            if (ArcherNet.IsHost && Time.unscaledTime >= _enemyAt) {
                _enemyAt = Time.unscaledTime + 1f / EnemyRate;
                SendEnemies();
                SendShots();
            }

            foreach (Remote r in _remotes.Values) DriveRemote(r, dt);
            if (ArcherNet.IsGuest) DrivePuppets(dt);
        }

        private void Setup() {
            if (_localCombat == null) {
                _localCombat = _local.GetComponent<ArcherCombat>();
                if (_localCombat != null) _localCombat.Net = ArcherNet.IsGuest ? ArcherCombat.NetRole.LocalGuest : ArcherCombat.NetRole.Local;
            }
            if (_localProgress == null) _localProgress = _local.GetComponent<ArcherProgress>();
            if (_spawner == null) _spawner = _local.GetComponent<ArcherEnemySpawner>();
            if (_dungeon == null) _dungeon = _local.GetComponent<ArcherDungeon>();
            if (!_paletteSet && _local.TryGetComponent(out ArcherPalette lp)) {
                lp.SetPlayer(_net.Slot);
                _paletteSet = true;
            }
            foreach (Remote r in _remotes.Values) {
                if (r.PaletteSet || r.Ctrl == null || !r.Ctrl.TryGetComponent(out ArcherPalette rp)) continue;
                rp.SetPlayer(r.Slot);
                r.PaletteSet = true;
            }
        }

        private void SendArcher() {
            Transform t = _local.transform;
            Vector3 m = _local.LastMove;
            _net.Send(new Arch {
                x = t.position.x, y = t.position.y, z = t.position.z, r = t.eulerAngles.y,
                mx = m.x, mz = m.z, f = _flags,
                hp = _localCombat != null ? _localCombat.Health : -1,
                lv = _localProgress != null ? _localProgress.Level : 0,
                w = _local.Weapon, d = _local.IsDead ? 1 : 0,
                rv = _localRevive != null && _localRevive.Busy ? _localRevive.TargetSlot + 1 : 0,
            });
            _flags = 0;
        }

        private void OnSkillCast(int skill, Vector3 point) => _net.Send(new Skill { k = skill, x = point.x, y = point.y, z = point.z });
        private void OnEmote(string state, float length, bool loop) => _net.Send(new Emote { s = state, l = length, lp = loop });

        // ------------------------------------------------------------------ the other archers
        private void DriveRemote(Remote r, float dt) {
            ArcherController ctrl = r.Ctrl;
            if (ctrl == null) return;
            var frame = new ArcherController.InputFrame { HasWorld = true, World = r.Heard ? r.Move : Vector3.zero };
            if (r.Heard) {
                frame.Shoot = (r.Flags & Shoot) != 0;
                frame.Roll = (r.Flags & Roll) != 0;
                frame.Dash = (r.Flags & Dash) != 0;
                frame.Jump = (r.Flags & Jump) != 0;
                frame.Swap = (r.Flags & Swap) != 0 && ctrl.Grounded;
                if (frame.Swap) r.WeaponWrongAt = -1f;
                r.Flags &= Swap & ~(frame.Swap ? Swap : 0);   // presses act once; a swap waits for the ground
                // dead or up as he is
                if (r.Dead && !ctrl.IsDead) ctrl.Kill();
                else if (!r.Dead && ctrl.IsDead) frame.Death = true;   // the Death press brings him back
                // on one knee by a fallen friend as long as he says so
                Transform friend = r.Reviving >= 0 ? ArcherOf(r.Reviving) : null;
                if (friend != null && !ctrl.IsDead) {
                    // a new revive (not the end of the one shown: his clip may end a moment before the word comes)
                    if (!ctrl.IsKneeling && ctrl.Grounded && r.Revive != null && r.Revive.TargetSlot != r.Reviving) {
                        Vector3 to = friend.position - ctrl.transform.position;
                        to.y = 0f;
                        if (to.sqrMagnitude > 1e-4f) { r.Yaw = Quaternion.LookRotation(to).eulerAngles.y; ctrl.transform.rotation = Quaternion.Euler(0f, r.Yaw, 0f); }
                        ctrl.Kneel();
                    }
                } else if (ctrl.IsKneeling && !ctrl.IsDead) ctrl.StopKneel();
                if (r.Revive != null) r.Revive.SetRemote(friend != null ? r.Reviving : -1, friend);
            }
            ctrl.InputOverride = frame;
            if (!r.Heard) return;

            r.Combat.NetHealth = r.Hp;
            if (r.Progress != null && r.Progress.Level < r.Level) {
                float need = r.Progress.XpNeeded - r.Progress.Xp;
                r.Progress.AddXp(need + 0.001f);
            }
            // the weapon: a swap can be lost on the way, so after a moment he is given what he holds
            if (ctrl.Weapon != r.Weapon) {
                if (r.WeaponWrongAt < 0f) r.WeaponWrongAt = Time.time;
                else if (Time.time - r.WeaponWrongAt > 0.4f) { ctrl.NetWeapon(r.Weapon); r.WeaponWrongAt = -1f; }
            } else r.WeaponWrongAt = -1f;

            // pulled to where he really is (a little ahead: the message is a moment old)
            Vector3 target = r.Pos + r.Vel * Mathf.Min(Time.unscaledTime - r.HeardAt + 0.05f, 0.25f);
            Vector3 err = target - ctrl.transform.position;
            var cc = ctrl.GetComponent<CharacterController>();
            if (err.magnitude > 2.5f || cc == null || !cc.enabled) {
                if (cc != null) cc.enabled = false;
                ctrl.transform.position = target;
                if (cc != null) cc.enabled = true;
            } else {
                Vector3 flat = new Vector3(err.x, 0f, err.z) * Mathf.Clamp01(8f * dt);
                cc.Move(flat);
            }
            if (r.Move.sqrMagnitude < 0.01f && ctrl.Grounded) {
                Quaternion want = Quaternion.Euler(0f, r.Yaw, 0f);
                ctrl.transform.rotation = Quaternion.Slerp(ctrl.transform.rotation, want, Mathf.Clamp01(10f * dt));
            }
        }

        // ------------------------------------------------------------------ host: enemies, shots, rooms
        private void OnSpawned(PackEnemy e, int kind, Vector3 point, float health) {
            int id = _nextId++;
            _ids[e] = id;
            _kinds[e] = kind;
            _net.Send(new Spawn { id = id, k = kind, x = point.x, y = point.y, z = point.z, h = health });
        }

        private readonly List<PackEnemy> _gone = new();
        private void SendEnemies() {
            _gone.Clear();
            foreach (var kv in _ids) if (kv.Key == null) _gone.Add(kv.Key);
            foreach (PackEnemy g in _gone) { _ids.Remove(g); _kinds.Remove(g); }
            int n = _ids.Count;
            var msg = new Enemies { i = new int[n], k = new int[n], an = new int[n], hp = new int[n], fl = new int[n], v = new float[n * 4] };
            int j = 0;
            foreach (var kv in _ids) {
                PackEnemy e = kv.Key;
                Transform t = e.transform;
                msg.i[j] = kv.Value;
                msg.k[j] = _kinds.TryGetValue(e, out int k) ? k : 0;
                msg.v[j * 4] = Round(t.position.x);
                msg.v[j * 4 + 1] = Round(t.position.y);
                msg.v[j * 4 + 2] = Round(t.position.z);
                msg.v[j * 4 + 3] = Mathf.Round(t.eulerAngles.y);
                msg.hp[j] = e.Health;
                Animator a = e.visual != null ? e.visual.GetComponentInChildren<Animator>() : e.GetComponentInChildren<Animator>();
                if (a != null && a.isActiveAndEnabled) {
                    AnimatorStateInfo st = a.IsInTransition(0) ? a.GetNextAnimatorStateInfo(0) : a.GetCurrentAnimatorStateInfo(0);
                    msg.an[j] = st.fullPathHash;
                }
                bool visible = true;
                var rend = e.GetComponentInChildren<SkinnedMeshRenderer>();
                if (rend != null) visible = rend.enabled;
                msg.fl[j] = (visible ? 1 : 0) | (e.Dead ? 2 : 0);
                j++;
            }
            if (n > 0 || _puppetsAnnounced) _net.Send(msg);
            _puppetsAnnounced = n > 0;
        }
        private bool _puppetsAnnounced;

        private static float Round(float v) => Mathf.Round(v * 100f) / 100f;

        private void SendShots() {
            foreach (PackShot s in FindObjectsByType<PackShot>(FindObjectsSortMode.None)) {
                if (s.hitsEnemies || !_shotsSeen.Add(s.GetInstanceID())) continue;
                Vector3 p = s.transform.position, f = s.transform.forward;
                _net.Send(new Orb { x = p.x, y = p.y, z = p.z, fx = f.x, fy = f.y, fz = f.z });
            }
            if (_shotsSeen.Count > 500) _shotsSeen.Clear();
        }

        private void OnGlob(Vector3 from, Vector3 to, float flight, float height, float radius, Color c) {
            if (!ArcherNet.IsHost) return;
            _net.Send(new Glob { ax = from.x, ay = from.y, az = from.z, bx = to.x, by = to.y, bz = to.z, fl = flight, hg = height, rd = radius, cr = c.r, cg = c.g, cb = c.b });
        }

        private void OnCleared(int room) => _net.Send(new Clear { r = room });

        // ------------------------------------------------------------------ messages in
        private void OnMessage(string type, int from, string json) {
            // what only the host's game decides comes only from the host
            bool fromHost = from == 0 && ArcherNet.IsGuest;
            switch (type) {
                case "a": {
                    Remote r = GetRemote(from);
                    if (r == null) break;
                    var m = JsonUtility.FromJson<Arch>(json);
                    var p = new Vector3(m.x, m.y, m.z);
                    float now = Time.unscaledTime;
                    if (r.Heard && now - r.HeardAt > 0.01f) {
                        Vector3 v = (p - r.Pos) / Mathf.Max(now - r.HeardAt, 0.03f);
                        v.y = 0f;
                        r.Vel = Vector3.ClampMagnitude(v, 12f);
                    }
                    r.Pos = p;
                    r.Yaw = m.r;
                    r.Move = new Vector3(m.mx, 0f, m.mz);
                    r.Flags |= m.f;
                    r.Hp = m.hp;
                    r.Level = m.lv;
                    r.Weapon = m.w;
                    r.Dead = m.d != 0;
                    r.Reviving = m.rv - 1;
                    r.HeardAt = now;
                    r.Heard = true;
                    break;
                }
                case "sk": {
                    Remote r = GetRemote(from);
                    if (r == null || r.Ctrl == null) break;
                    var m = JsonUtility.FromJson<Skill>(json);
                    if (r.Ctrl.Weapon != 2) r.Ctrl.NetWeapon(2);
                    r.Ctrl.CastSkill(m.k, new Vector3(m.x, m.y, m.z));
                    break;
                }
                case "em": {
                    Remote r = GetRemote(from);
                    if (r == null || r.Ctrl == null) break;
                    var m = JsonUtility.FromJson<Emote>(json);
                    r.Ctrl.PlayEmote(m.s, m.l, m.lp);
                    break;
                }
                case "rv": {
                    var m = JsonUtility.FromJson<Rv>(json);
                    if (m.to != _net.Slot || _local == null || !_local.IsDead) break;
                    if (_localCombat != null) _localCombat.ReviveHealth = ArcherRevive.Health;
                    _local.Revive();
                    break;
                }
                case "dmg": {
                    if (!fromHost || _localCombat == null) break;
                    var m = JsonUtility.FromJson<Dmg>(json);
                    if (m.to != _net.Slot) break;   // a hit on another guest
                    _localCombat.NetDamage(m.n, new Vector3(m.x, 0f, m.z), m.h);
                    break;
                }
                case "sp": {
                    if (!fromHost) break;
                    var m = JsonUtility.FromJson<Spawn>(json);
                    MakePuppet(m.id, m.k, new Vector3(m.x, m.y, m.z), m.h);
                    break;
                }
                case "es": {
                    if (!fromHost) break;
                    ReadEnemies(JsonUtility.FromJson<Enemies>(json));
                    break;
                }
                case "orb": {
                    if (!fromHost) break;
                    var m = JsonUtility.FromJson<Orb>(json);
                    PackShot prefab = OrbPrefab();
                    if (prefab == null) break;
                    var f = new Vector3(m.fx, m.fy, m.fz);
                    PackShot s = Instantiate(prefab, new Vector3(m.x, m.y, m.z), Quaternion.LookRotation(f.sqrMagnitude > 1e-4f ? f : Vector3.forward));
                    s.Launch(null);
                    break;
                }
                case "glob": {
                    if (!fromHost) break;
                    var m = JsonUtility.FromJson<Glob>(json);
                    ArcherPoisonGlob.Launch(new Vector3(m.ax, m.ay, m.az), new Vector3(m.bx, m.by, m.bz), m.fl, m.hg, m.rd, 0, false, new Color(m.cr, m.cg, m.cb));
                    break;
                }
                case "clr": {
                    if (!fromHost || _dungeon == null) break;
                    _dungeon.NetClear(JsonUtility.FromJson<Clear>(json).r);
                    break;
                }
            }
        }

        private PackShot OrbPrefab() {
            if (_orbPrefab != null) return _orbPrefab;
            var kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
            if (kit != null && kit.wisp is PackWisp w) _orbPrefab = w.projectilePrefab;
            return _orbPrefab;
        }

        // ------------------------------------------------------------------ guest: puppets
        private Puppet MakePuppet(int id, int kind, Vector3 point, float health) {
            if (_puppets.TryGetValue(id, out Puppet have)) return have;
            if (_spawner == null) return null;
            PackEnemy e = _spawner.SpawnAt(kind, point, health);
            if (e == null) return null;
            e.enabled = false;   // no thinking of its own: it follows the host's game
            var p = new Puppet {
                E = e,
                Anim = e.visual != null ? e.visual.GetComponentInChildren<Animator>() : e.GetComponentInChildren<Animator>(),
                Renderers = e.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                Pos = point,
                Yaw = e.transform.eulerAngles.y,
                SeenAt = Time.unscaledTime,
            };
            _puppets[id] = p;
            ArcherNet.Puppets.Add(e);
            return p;
        }

        private readonly List<int> _dropped = new();
        private void ReadEnemies(Enemies m) {
            if (m.i == null) return;
            float now = Time.unscaledTime;
            for (int j = 0; j < m.i.Length; j++) {
                var pos = new Vector3(m.v[j * 4], m.v[j * 4 + 1], m.v[j * 4 + 2]);
                Puppet p = _puppets.TryGetValue(m.i[j], out Puppet have) ? have : MakePuppet(m.i[j], m.k[j], pos, 1f);
                if (p == null || p.E == null) continue;
                p.Pos = pos;
                p.Yaw = m.v[j * 4 + 3];
                p.Hash = m.an[j];
                p.SeenAt = now;
                p.Visible = (m.fl[j] & 1) != 0;
                bool dead = (m.fl[j] & 2) != 0;
                if (!p.E.Dead) {
                    int lost = p.E.Health - m.hp[j];
                    if (dead) lost = Mathf.Max(lost, p.E.Health);
                    if (lost > 0) p.E.TakeHit(lost, HitDir(p.E.transform.position));
                }
            }
            // what the host's game no longer has (gone without dying here: out of step) goes too
            _dropped.Clear();
            foreach (var kv in _puppets) {
                if (kv.Value.E == null) { _dropped.Add(kv.Key); continue; }
                if (!kv.Value.E.Dead && now - kv.Value.SeenAt > 1.5f) { Destroy(kv.Value.E.gameObject); _dropped.Add(kv.Key); }
            }
            foreach (int id in _dropped) {
                if (_puppets.TryGetValue(id, out Puppet p) && p.E != null) ArcherNet.Puppets.Remove(p.E);
                _puppets.Remove(id);
            }
            ArcherNet.Puppets.RemoveAll(e => e == null);
        }

        /// a puppet is hit from the nearest archer
        private Vector3 HitDir(Vector3 at) {
            Vector3 from = _local.transform.position;
            foreach (Remote r in _remotes.Values)
                if (r.Ctrl != null && (r.Ctrl.transform.position - at).sqrMagnitude < (from - at).sqrMagnitude) from = r.Ctrl.transform.position;
            Vector3 d = at - from;
            d.y = 0f;
            return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
        }

        private void DrivePuppets(float dt) {
            float k = Mathf.Clamp01(12f * dt);
            foreach (Puppet p in _puppets.Values) {
                if (p.E == null) continue;
                Transform t = p.E.transform;
                if ((p.Pos - t.position).sqrMagnitude > 9f) t.position = p.Pos;
                else t.position = Vector3.Lerp(t.position, p.Pos, k);
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.Euler(0f, p.Yaw, 0f), k);
                if (p.Anim != null && p.Hash != 0 && p.Hash != p.AppliedHash && !p.E.Dead) {
                    if (p.Anim.HasState(0, p.Hash)) p.Anim.CrossFadeInFixedTime(p.Hash, 0.08f, 0);
                    p.AppliedHash = p.Hash;
                }
                if (p.Renderers != null && !p.E.Dead)
                    foreach (Renderer r in p.Renderers)
                        if (r != null && r.enabled != p.Visible) r.enabled = p.Visible;
            }
        }

        // ------------------------------------------------------------------ the party, for the revive (ArcherRevive) and the HUD
        /// the archer of a place in the party (this player's own or a copy); null if there is none
        public Transform ArcherOf(int slot) {
            if (slot == _net.Slot) return _local != null ? _local.transform : null;
            return _remotes.TryGetValue(slot, out Remote r) && r.Ctrl != null ? r.Ctrl.transform : null;
        }

        /// is this player down (and still in the party)
        public bool IsDown(int slot) {
            if (slot == _net.Slot) return _local != null && _local.IsDead;
            return _net.Peers.ContainsKey(slot) && _remotes.TryGetValue(slot, out Remote r) && r.Heard && r.Dead && r.Ctrl != null;
        }

        /// the nearest fallen friend within reach of a point
        public bool NearestDowned(Vector3 from, float reach, out int slot, out Transform archer) {
            slot = -1;
            archer = null;
            float best = reach;
            foreach (Remote r in _remotes.Values) {
                if (!IsDown(r.Slot)) continue;
                Vector3 d = r.Ctrl.transform.position - from;
                d.y = 0f;
                if (d.magnitude > best) continue;
                best = d.magnitude;
                slot = r.Slot;
                archer = r.Ctrl.transform;
            }
            return archer != null;
        }

        /// how many other players are still in the party
        public int OthersHere {
            get {
                int n = 0;
                foreach (int slot in _remotes.Keys) if (_net.Peers.ContainsKey(slot)) n++;
                return n;
            }
        }

        /// everyone still in the party is down (this player too)
        public bool PartyDown {
            get {
                if (_local == null || !_local.IsDead) return false;
                foreach (Remote r in _remotes.Values)
                    if (_net.Peers.ContainsKey(r.Slot) && !(r.Heard && r.Dead)) return false;
                return true;
            }
        }

        public void SendRevive(int slot) => _net.Send(new Rv { to = slot });

        // ------------------------------------------------------------------ the other players' names over their heads
        private static readonly Color[] TagColors = { new(0.6f, 1f, 0.95f), new(0.85f, 0.7f, 1f), new(1f, 0.7f, 0.88f) };
        private GUIStyle _tag;
        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || _net == null || Camera.main == null) return;
            _tag ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            float s = Screen.height / 1080f;
            _tag.fontSize = Mathf.RoundToInt(22 * s);
            foreach (Remote rem in _remotes.Values) {
                if (rem.Ctrl == null) continue;
                Vector3 sp = Camera.main.WorldToScreenPoint(rem.Ctrl.transform.position + Vector3.up * 1.45f);
                if (sp.z <= 0f) continue;
                string name = _net.NameOf(rem.Slot);
                if (!_net.Peers.ContainsKey(rem.Slot)) name += " (left)";
                else if (IsDown(rem.Slot) && _local != null && !_local.IsDead) {
                    Vector3 d = rem.Ctrl.transform.position - _local.transform.position;
                    d.y = 0f;
                    name += d.magnitude <= ArcherRevive.Reach ? "  -  R: revive" : "  (down)";
                }
                var r = new Rect(sp.x - 150f * s, Screen.height - sp.y - 14f * s, 300f * s, 28f * s);
                _tag.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
                GUI.Label(new Rect(r.x + 1.5f * s, r.y + 1.5f * s, r.width, r.height), name, _tag);
                _tag.normal.textColor = TagColors[Mathf.Clamp(rem.Slot, 0, TagColors.Length - 1)];
                GUI.Label(r, name, _tag);
            }
        }
    }
}
