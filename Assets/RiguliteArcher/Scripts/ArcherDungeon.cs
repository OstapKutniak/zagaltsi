using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
using Piece = Art.RiguliteArcher.ArcherRoomPlan.Piece;
using Kind = Art.RiguliteArcher.ArcherRoomPlan.Kind;

namespace Art.RiguliteArcher {
    /// The run through random rooms. Added by ArcherController; nothing to set up.
    ///
    /// The scene's hand-built arena is switched off and rooms are put together from the Roguelite Archer Kit modules
    /// by ArcherRoomPlan, one after another to the north, a short bridge between two rooms:
    ///  - the start room has a gate on one side only; room N holds 2 x N enemies (3 x N on two players, 4 x N on
    ///    three), each a Gel or a Wisp at random;
    ///  - the room beyond the gate is already built, under a green fog of war: its shape just shows through;
    ///  - while enemies live the gate is sealed (red veil); the last one down, it opens (the veil turns green);
    ///  - stepping into the gate blows the fog away from the gate outward, and the room after the next is prepared;
    ///  - once inside the new room the way back is sealed, its enemies appear and the archer gets a point of health.
    [DefaultExecutionOrder(45)]
    public class ArcherDungeon : MonoBehaviour {
        private const string PrefabDir = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Prefabs/";
        private const string MaterialDir = "Assets/RetroStyleGames/RogueliteArcherKit/URP/Materials/";
        private const string ArenaPrefix = "P_RSG_Archer_Arena_";
        private const string TrapDir = "Assets/RiguliteArcher/Traps/";
        private const int MaxHoles = 16;
        private static readonly int HolesId = Shader.PropertyToID("_ArcherGroundHoles");
        private static readonly int HoleCountId = Shader.PropertyToID("_ArcherGroundHoleCount");
        /// Unity's built-in "Ignore Raycast" layer: the invisible walls of a room stop whoever walks, and ArcherArrow lets
        /// its arrows, bolts and orbs fly through them (over the low walls, as before)
        public const int InvisibleLayer = 2;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int FadeHeightId = Shader.PropertyToID("_ArcherFadeHeight");
        private static readonly int ContactYId = Shader.PropertyToID("_ArcherContactY");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("0 = a new run every time")]
        [SerializeField] private int _seed = 0;
        [SerializeField] private int _enemiesPerRoom = 2;
        [Tooltip("Chance that an enemy is a Wisp (the eye) and not a Gel (the drop)")]
        [SerializeField, Range(0f, 1f)] private float _wispChance = 0.5f;
        [Tooltip("Chance that an enemy is a bat (fast, one hit); the rest are split by the chance above")]
        [SerializeField, Range(0f, 1f)] private float _batChance = 0.3f;
        [Tooltip("Chance that an enemy is a plant turret (rooted, spits poison, digs in and comes up near the archer)")]
        [SerializeField, Range(0f, 1f)] private float _turretChance = 0.2f;
        [Tooltip("At most this many plant turrets in one room")]
        [SerializeField] private int _turretsPerRoom = 2;
        [Tooltip("Chance that an enemy is a beetle tank (slow, 8 health, slams its claws, rolls at the archer)")]
        [SerializeField, Range(0f, 1f)] private float _beetleChance = 0.15f;
        [SerializeField] private int _beetlesPerRoom = 1;
        [Tooltip("Beetles only from this room on")]
        [SerializeField] private int _beetleFromRoom = 2;
        [Tooltip("Enemies get tougher with depth: this much more health (0.25 = +25%) for every room,\n"
            + "counting from the room below (the rooms before it have the prefabs' own health)")]
        [SerializeField] private float _healthGrowth = 0.25f;
        [SerializeField] private int _healthGrowthFromRoom = 3;
        [SerializeField] private float _firstWaveDelay = 1.2f;

        [Header("Fog of war")]
        [SerializeField] private Color _fogDark = new(0.04f, 0.2f, 0.11f);
        [SerializeField] private Color _fogLight = new(0.27f, 0.72f, 0.36f);
        [SerializeField, ColorUsage(false, true)] private Color _fogRim = new(0.55f, 2.3f, 0.8f);
        [Tooltip("Alpha of one layer; with 7 layers 0.28 leaves the room just visible in the thinner patches")]
        [SerializeField, Range(0f, 1f)] private float _fogAlpha = 0.28f;
        [SerializeField] private int _fogLayers = 7;
        [SerializeField] private float _fogTop = 2.7f;
        [Tooltip("How far the room under the fog is darkened towards the colour of the ground around: 0 not at all, 1 all the way")]
        [SerializeField, Range(0f, 1f)] private float _fogShade = 0.5f;
        [Tooltip("How fast the clearing spreads from the gate, m/s")]
        [SerializeField] private float _revealSpeed = 8f;

        [Header("Gates")]
        [SerializeField, ColorUsage(false, true)] private Color _sealedColor = new(1f, 0.26f, 0.1f);
        [SerializeField, ColorUsage(false, true)] private Color _openColor = new(0.35f, 1f, 0.5f);

        // ------------------------------------------------------------------ a room in the world
        private class Room {
            public ArcherRoomPlan Plan;
            public Transform Root;
            public Vector3 Origin;                 // world position of the plan's (0, 0)
            public bool Built, Spawned, Cleared, Revealed;
            public float WaveAt = -1f;
            public GameObject ExitBlock, EntryBlock;
            public GateFx Exit, Entry;
            public FogBank Fog;
            public readonly List<PackEnemy> Enemies = new();
            public int Wanted;
            public readonly List<Shaded> Shaded = new();   // its pieces while they stand darkened under the fog
            public readonly List<Vector3> Pits = new();    // the middle of each pit (the ground under it is cut open)

            public Vector3 ExitPoint => Origin + new Vector3(Plan.ExitX + 1.5f, 0f, Plan.H - 0.25f);
            public Vector3 EntryPoint => Origin + new Vector3(Plan.EntryX + 1.5f, 0f, 0.25f);
            public int Alive {
                get {
                    int n = 0;
                    foreach (PackEnemy e in Enemies)
                        if (e != null && !e.Dead) n++;
                    return n;
                }
            }
        }

        /// a piece of a room under the fog: darkened (K = 1) until the clearing reaches it (K = 0)
        private class Shaded {
            public Renderer R;
            public Vector3 Center;
            public bool Contact;      // keeps its property block (the contact fade values live there)
            public float K = 1f;
        }

        [System.NonSerialized] private Color _shadeTint = Color.white;
        [System.NonSerialized] private bool _ready, _failed;
        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private ArcherEnemySpawner _spawner;
        [System.NonSerialized] private ArcherRoomKit _kit;
        [System.NonSerialized] private readonly List<Room> _rooms = new();
        [System.NonSerialized] private Room _current;
        [System.NonSerialized] private System.Random _rnd;
        [System.NonSerialized] private readonly Dictionary<string, GameObject> _modules = new();
        [System.NonSerialized] private readonly Dictionary<string, Material> _materials = new();
        [System.NonSerialized] private HashSet<string> _heightLimited;
        [System.NonSerialized] private float _contactFade = 0.075f, _smallFraction = 0.25f;
        [System.NonSerialized] private MaterialPropertyBlock _block;
        [System.NonSerialized] private Transform _ground;
        [System.NonSerialized] private Material _groundMat;
        [System.NonSerialized] private Shader _additive, _fogShader;
        [System.NonSerialized] private Texture2D _glowTex, _runeRingTex, _veilTex, _ringTex;
        [System.NonSerialized] private Material _trapMat;
        [System.NonSerialized] private readonly Dictionary<string, Mesh> _trapMeshes = new();
        [System.NonSerialized] private readonly Vector4[] _holes = new Vector4[MaxHoles];
        [System.NonSerialized] private readonly List<Flash> _flashes = new();
        [System.NonSerialized] private string _banner, _bannerSub;
        [System.NonSerialized] private float _bannerAt = -100f;
        [System.NonSerialized] private GUIStyle _big, _small;

        /// the room the archer fights in, 1 = the start room (0 before the run is set up)
        public int RoomNumber => _current != null ? _current.Plan.Index : 0;

        // ---- a game on two (ArcherNetGame): both games build the same rooms from the host's seed; only the host's
        // game brings enemies, and it tells the guest's when a room is cleared. Either archer opens the way on.
        /// the seed of a game on two (0 = alone)
        public static int NetSeed;
        /// the other players' archers (up to two)
        public static readonly List<Transform> OtherArchers = new();
        /// a room was cleared in the host's game (its number)
        public static event System.Action<int> RoomCleared;
        [System.NonSerialized] private int _netCleared;

        /// the guest's game: the host's game cleared this room
        public void NetClear(int room) => _netCleared = Mathf.Max(_netCleared, room);

        /// is any archer in this area
        private bool AnyArcher(System.Func<Vector3, bool> test) {
            if (test(transform.position)) return true;
            foreach (Transform other in OtherArchers)
                if (other != null && test(other.position)) return true;
            return false;
        }

        /// enemies a room brings for each step of depth: 2 alone, one more for every other player (3 on two, 4 on three)
        private int EnemiesPerRoom => _enemiesPerRoom + (ArcherNet.InMatch ? Mathf.Max(0, ArcherNet.PlayerCount - 1) : 0);

        private Room After(Room r) {
            int i = _rooms.IndexOf(r);
            return i >= 0 && i + 1 < _rooms.Count ? _rooms[i + 1] : null;
        }

        // ------------------------------------------------------------------ setup
        private void Setup() {
            _ready = true;
            _ctrl = GetComponent<ArcherController>();
            _kit = Resources.Load<ArcherRoomKit>("ArcherRoomKit");
            _additive = Shader.Find("RiguliteArcher/Additive Glow");
            _fogShader = Shader.Find("RiguliteArcher/Fog Of War");
            if (_fogShader != null && !_fogShader.isSupported) _fogShader = null;   // better no fog than a pink slab
            _glowTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherGlow");
            _runeRingTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherRuneRing");
            _block = new MaterialPropertyBlock();
            if (Module("BaseTile_A") == null || Module("LongWall_A") == null || Module("Gateway_Arch_A") == null) {
                // not the Roguelite Archer Kit project (or its modules moved): leave the scene as it is
                _failed = true;
                return;
            }

            // the floor level under the archer, then the hand-built arena goes
            float floorY = transform.position.y;
            float nearest = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(transform.position + Vector3.up * 0.6f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore)) {
                if (hit.distance >= nearest || hit.collider.transform.IsChildOf(transform))
                    continue;   // not the archer's own colliders
                nearest = hit.distance;
                floorY = hit.point.y;
            }
            foreach (GameObject root in gameObject.scene.GetRootGameObjects()) {
                // rooms and fog left by this script before a reload in Play mode: the run starts over
                if (root.name.StartsWith("ArcherRoom ") || root.name == "ArcherFogOfWar" || root.name == "ArcherGateShock") {
                    Destroy(root);
                    continue;
                }
                if (!root.name.StartsWith(ArenaPrefix))
                    continue;
                var blend = root.GetComponent<RSG.Archer.ArcherContactBlend>();
                if (blend != null) {
                    AddMaterials(blend.sourceMaterials);
                    AddMaterials(blend.contactMaterials);
                    _contactFade = blend.fadeHeight;
                    _smallFraction = blend.smallAssetHeightFraction;
                    if (blend.heightLimitedMaterials != null) {
                        _heightLimited = new HashSet<string>();
                        foreach (Material m in blend.heightLimitedMaterials)
                            if (m != null) _heightLimited.Add(m.name);
                    }
                }
                root.SetActive(false);
            }
            if (_kit != null) AddMaterials(_kit.materials);
            _heightLimited ??= new HashSet<string> { "M_RSG_Archer_Decor_URP", "M_RSG_Archer_Decor_Leaves_URP" };

            GameObject ground = GameObject.Find("Presentation Ground");
            if (ground != null && ground.TryGetComponent(out MeshRenderer gmr)) {
                _ground = ground.transform;
                _groundMat = gmr.material;   // our own copy: its bounds follow the rooms
                // the same ground, cut open under the pits (the pit goes deeper than the ground lies)
                Shader holes = _kit != null && _kit.groundWithHoles != null ? _kit.groundWithHoles : Shader.Find("RiguliteArcher/Ground With Holes");
                if (holes != null && holes.isSupported) _groundMat.shader = holes;
            }
            BuildTextures();
            ArcherTrapTarget.Archer = _ctrl;
            ArcherTrapTarget.Additive = _additive;
            ArcherTrapTarget.GlowTex = _glowTex;
            ArcherTrapTarget.RingTex = _ringTex;
            ArcherTrapTarget.TrailTex = Resources.Load<Texture2D>("ArcherVfx/T_ArcherTrail");
            _trapMat = _kit != null ? _kit.trapMaterial : null;
#if UNITY_EDITOR
            if (_trapMat == null) _trapMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(TrapDir + "M_RiguliteTrap.mat");
#endif

            // What stands under the fog is darkened towards the ground around the rooms. It is done by the pieces' own
            // colour (a multiplier), so it is worked out for the kit's light stone: stone x tint = stone moved towards the ground.
            Color around = new Color(0.115f, 0.21f, 0.165f);
            if (_groundMat != null && _groundMat.HasProperty("_ColorA") && _groundMat.HasProperty("_ColorB"))
                around = Color.Lerp(_groundMat.GetColor("_ColorA"), _groundMat.GetColor("_ColorB"), 0.5f);
            var stone = new Color(0.62f, 0.64f, 0.6f);
            float a = Mathf.Clamp01(_fogShade);
            _shadeTint = new Color(1f - a + a * around.r / stone.r, 1f - a + a * around.g / stone.g, 1f - a + a * around.b / stone.b, 1f);

            int seed = _seed != 0 ? _seed : NetSeed != 0 ? NetSeed : System.Environment.TickCount;
            _rnd = new System.Random(seed);

            // the start room, under the archer's feet
            var plan = ArcherRoomPlan.Generate(1, _rnd.Next());
            var first = new Room { Plan = plan };
            first.Origin = new Vector3(Mathf.Round(transform.position.x - plan.StartX), floorY, Mathf.Round(transform.position.z - plan.StartZ));
            _rooms.Add(first);
            IEnumerator build = Build(first, int.MaxValue);
            while (build.MoveNext()) { }
            Physics.SyncTransforms();
            _current = first;
            ArcherTrap.ActiveRoom = first.Root;
            first.WaveAt = Time.time + _firstWaveDelay;
            Banner("Room 1", "Clear the room to open the gate");

            StartCoroutine(Prepare(first, true));
            FitGround();
            // every shader compiled now, not when its first thing shows up later (the stalls at the gates)
            ArcherPrewarm.Run(gameObject, Camera.main);
        }

        private void AddMaterials(Material[] mats) {
            if (mats == null) return;
            foreach (Material m in mats)
                if (m != null && !_materials.ContainsKey(m.name)) _materials.Add(m.name, m);
        }

        private GameObject Module(string key) {
            if (_modules.TryGetValue(key, out GameObject go))
                return go;
            go = _kit != null ? _kit.Module(key) : null;
#if UNITY_EDITOR
            if (go == null) go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "P_RSG_Archer_" + key + ".prefab");
#endif
            _modules[key] = go;
            return go;
        }

        private Material Mat(string name) {
            if (_materials.TryGetValue(name, out Material m))
                return m;
#if UNITY_EDITOR
            m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + name + ".mat");
#endif
            _materials[name] = m;
            return m;
        }

        // ------------------------------------------------------------------ building a room
        /// the next room beyond `from`: planned, placed and built over a few frames, under fog
        private IEnumerator Prepare(Room from, bool instantFog) {
            var plan = ArcherRoomPlan.Generate(from.Plan.Index + 1, _rnd.Next(), from.Plan.Style);
            var room = new Room { Plan = plan };
            room.Origin = from.Origin + new Vector3(from.Plan.ExitX - plan.EntryX, 0f, from.Plan.H + ArcherRoomPlan.BridgeLength);
            _rooms.Add(room);
            // the fog first: the room is put together underneath it
            if (_fogShader != null) {
                float x0 = Mathf.Min(room.Origin.x, from.Origin.x + from.Plan.ExitX) - 2.5f;
                float x1 = Mathf.Max(room.Origin.x + plan.W, from.Origin.x + from.Plan.ExitX + 3f) + 2.5f;
                var rect = new Vector4(x0, from.Origin.z + from.Plan.H + 0.15f, x1, room.Origin.z + plan.H + 2.6f);
                room.Fog = new FogBank(this, rect, room.Origin.y, instantFog);
            }
            FitGround();
            yield return null;
            // the fog closes over the place first, then the room is put together under it
            if (!instantFog && room.Fog != null) yield return new WaitForSeconds(0.6f);
            yield return Build(room, 28);
        }

        private IEnumerator Build(Room room, int perFrame) {
            ArcherRoomPlan plan = room.Plan;
            room.Root = new GameObject("ArcherRoom " + plan.Index + " (" + plan.Style + ")").transform;
            room.Root.position = room.Origin;
            int n = 0;
            foreach (Piece p in plan.Pieces) {
                using (ArcherPerf.Scope("Room build")) Place(room, p);
                if (++n % perFrame == 0) {
                    yield return null;
                    if (room.Root == null) yield break;   // the room was dropped meanwhile
                }
            }

            // invisible walls: nobody jumps over the low walls or falls off the bridge
            const float tall = 4f;
            float w = plan.W, h = plan.H;
            Wall(room, "West", 0f, 0f, 0.5f, h, tall);
            Wall(room, "East", w - 0.5f, 0f, w, h, tall);
            Side(room, "South", 0f, plan.EntryX, tall);
            Side(room, "North", h - 0.5f, plan.ExitX, tall);
            room.ExitBlock = Wall(room, "ExitSeal", plan.ExitX + 0.5f, h - 0.5f, plan.ExitX + 2.5f, h, tall);
            room.Exit = new GateFx(this, room.Root, room.ExitPoint, true);
            if (plan.EntryX >= 0f) {
                float g = ArcherRoomPlan.BridgeLength;
                Wall(room, "BridgeWest", plan.EntryX - 0.3f, -g, plan.EntryX, 0f, tall);
                Wall(room, "BridgeEast", plan.EntryX + 3f, -g, plan.EntryX + 3.3f, 0f, tall);
                room.EntryBlock = Wall(room, "EntrySeal", plan.EntryX + 0.5f, 0f, plan.EntryX + 2.5f, 0.5f, tall);
                room.EntryBlock.SetActive(false);
                room.Entry = new GateFx(this, room.Root, room.EntryPoint, false);
            }
            room.Built = true;
        }

        private void Side(Room room, string name, float z, float gate, float tall) {
            float w = room.Plan.W;
            if (gate < 0f) { Wall(room, name, 0f, z, w, z + 0.5f, tall); return; }
            Wall(room, name + " L", 0f, z, gate + 0.5f, z + 0.5f, tall);
            Wall(room, name + " R", gate + 2.5f, z, w, z + 0.5f, tall);
        }

        private static GameObject Wall(Room room, string name, float x0, float z0, float x1, float z1, float tall) {
            var go = new GameObject("Invisible " + name) { layer = InvisibleLayer };
            go.transform.SetParent(room.Root, false);
            go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, tall * 0.5f, (z0 + z1) * 0.5f);
            go.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, tall, z1 - z0);
            return go;
        }

        private static readonly List<Renderer> s_renderers = new();

        private Mesh TrapMesh(string part) {
            if (_trapMeshes.TryGetValue(part, out Mesh m))
                return m;
            m = _kit != null ? _kit.TrapMesh(part) : null;
#if UNITY_EDITOR
            if (m == null) m = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(TrapDir + "Models/SM_RiguliteTrap_" + part + ".fbx");
#endif
            _trapMeshes[part] = m;
            return m;
        }

        private void PlaceTrap(Room room, Piece p) {
            if (_trapMat == null || !System.Enum.TryParse(p.Key.Substring(5), out ArcherTrap.Kind kind))
                return;
            Vector3 at = room.Origin + new Vector3(p.X, p.Y, p.Z);
            ArcherTrap.Build(kind, room.Root, at, p.Yaw, TrapMesh, _trapMat, out List<Renderer> renderers);
            if (kind == ArcherTrap.Kind.Pit) {
                room.Pits.Add(at);
                UpdateHoles();
            }
            if (room.Fog != null && _fogShade > 0f)
                foreach (Renderer r in renderers) {
                    var shaded = new Shaded { R = r, Center = r.bounds.center };
                    room.Shaded.Add(shaded);
                    Tint(shaded);
                }
        }

        /// the ground is cut open under every pit of the rooms that stand (a global array: the ground shader reads it)
        private void UpdateHoles() {
            int n = 0;
            foreach (Room r in _rooms)
                foreach (Vector3 c in r.Pits)
                    if (n < MaxHoles) _holes[n++] = new Vector4(c.x - 0.5f, c.z - 0.5f, c.x + 0.5f, c.z + 0.5f);
            for (int i = n; i < MaxHoles; i++) _holes[i] = Vector4.zero;
            Shader.SetGlobalVectorArray(HolesId, _holes);
            Shader.SetGlobalFloat(HoleCountId, n);
        }

        private void Place(Room room, Piece p) {
            if (p.Kind == Kind.Trap) { PlaceTrap(room, p); return; }
            GameObject prefab = Module(p.Key);
            if (prefab == null)
                return;
            GameObject go = Instantiate(prefab, room.Root);
            go.name = p.Key;
            Transform t = go.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.Euler(0f, p.Yaw, 0f);
            go.GetComponentsInChildren(s_renderers);
            if (s_renderers.Count == 0)
                return;
            // like the kit's own scene builder: turn, then shift so the footprint starts where the plan says
            Bounds b = s_renderers[0].bounds;
            for (int i = 1; i < s_renderers.Count; i++) b.Encapsulate(s_renderers[i].bounds);
            Vector3 target = room.Origin + new Vector3(p.X, 0f, p.Z);
            if (p.Kind == Kind.Decor) t.position += new Vector3(target.x - b.center.x, 0f, target.z - b.center.z);
            else t.position += new Vector3(target.x - b.min.x, p.Y, target.z - b.min.z);

            // materials as the artist set them in the kit's arenas
            foreach (Renderer r in s_renderers) {
                if (r is not MeshRenderer)
                    continue;
                Material[] mats = r.sharedMaterials;
                bool changed = false, contact = false;
                float fade = _contactFade;
                for (int i = 0; i < mats.Length; i++) {
                    Material m = mats[i];
                    if (m == null) continue;
                    if (p.Kind == Kind.Floor) {
                        if (!p.Alt) continue;
                        Material alt = Mat("M_RSG_Archer_AlternativeTile_URP");
                        if (alt != null) { mats[i] = alt; changed = true; }
                        continue;
                    }
                    if (p.Kind == Kind.Bridge)
                        continue;
                    if ((p.Key == "Column_A" || p.Key == "Column_C") && m.name == "M_RSG_Archer_Column_URP") {
                        Material styled = Mat("M_RSG_Archer_ColumnStyled_URP");
                        if (styled != null) { m = mats[i] = styled; changed = true; }
                    }
                    // everything that stands on the floor fades into it at the foot (the kit's contact materials)
                    if (!m.name.EndsWith("_URP") || m.name.Contains("_Contact_"))
                        continue;
                    Material c = Mat(m.name.Substring(0, m.name.Length - 4) + "_Contact_URP");
                    if (c == null)
                        continue;
                    if (_heightLimited.Contains(m.name)) fade = Mathf.Min(fade, r.bounds.size.y * _smallFraction);
                    mats[i] = c;
                    changed = contact = true;
                }
                if (changed) r.sharedMaterials = mats;
                if (contact) {
                    r.GetPropertyBlock(_block);
                    _block.SetFloat(FadeHeightId, fade);
                    _block.SetFloat(ContactYId, room.Origin.y + p.Y);
                    r.SetPropertyBlock(_block);
                }
                if (room.Fog != null && _fogShade > 0f) {
                    var shaded = new Shaded { R = r, Center = r.bounds.center, Contact = contact };
                    room.Shaded.Add(shaded);
                    Tint(shaded);
                }
            }
        }

        private void Tint(Shaded s) {
            if (s.R == null) return;
            if (s.K <= 0f && !s.Contact) { s.R.SetPropertyBlock(null); return; }
            s.R.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, Color.Lerp(Color.white, _shadeTint, s.K));
            s.R.SetPropertyBlock(_block);
        }

        /// the clearing runs through the room: what it has passed gets its own colours back
        private void Unshade(Room room, Vector3 from, float radius) {
            bool left = false;
            foreach (Shaded s in room.Shaded) {
                if (s.K <= 0f) continue;
                float k = Edge(radius - 1.4f, radius + 0.4f, Flat(s.Center - from).magnitude);
                if (k < 0.02f) k = 0f;
                if (k > 0f) left = true;
                if (Mathf.Abs(k - s.K) < 0.02f && k > 0f) continue;
                s.K = k;
                Tint(s);
            }
            if (!left) room.Shaded.Clear();
        }

        /// the checkered ground under everything follows the rooms that exist
        private void FitGround() {
            if (_ground == null || _rooms.Count == 0)
                return;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (Room r in _rooms) {
                x0 = Mathf.Min(x0, r.Origin.x);
                z0 = Mathf.Min(z0, r.Origin.z - ArcherRoomPlan.BridgeLength);
                x1 = Mathf.Max(x1, r.Origin.x + r.Plan.W);
                z1 = Mathf.Max(z1, r.Origin.z + r.Plan.H);
            }
            const float margin = 6f;
            x0 -= margin; z0 -= margin; x1 += margin; z1 += margin;
            _ground.position = new Vector3((x0 + x1) * 0.5f, _rooms[0].Origin.y - 0.16f, (z0 + z1) * 0.5f);
            _ground.localScale = new Vector3((x1 - x0) / 10f, 1f, (z1 - z0) / 10f);   // Unity's plane is 10 x 10
            if (_groundMat != null) _groundMat.SetVector("_Bounds", new Vector4(x0, z0, x1, z1));
        }

        // ------------------------------------------------------------------ the run
        private void Update() {
            using (ArcherPerf.Scope("Dungeon")) Tick();
        }

        private void Tick() {
            if (!_ready) { Setup(); return; }
            if (_failed || _current == null)
                return;
            float dt = Time.deltaTime;
            Vector3 me = transform.position;
            Room cur = _current;
            // test keys, only in the editor and in a build opened from this machine, never in the guest's game:
            // N every enemy of the room falls, M steps through the open gate (into the gateway, then into the next room),
            // B a beetle tank comes up 5 m in front of the archer
            if (ArcherNet.LocalBuild && !ArcherNet.Cosmetic && !ArcherControlsScroll.IsOpen) {
                if (Input.GetKeyDown(KeyCode.N))
                    foreach (PackEnemy e in PackEnemy.All.ToArray())
                        if (e != null && !e.Dead) e.TakeHit(100000, Vector3.forward);
                if (Input.GetKeyDown(KeyCode.B)) {
                    if (_spawner == null) _spawner = GetComponent<ArcherEnemySpawner>();
                    Vector3 ahead = transform.forward;
                    ahead.y = 0f;
                    PackEnemy beetle = _spawner != null ? _spawner.SpawnAt(4, me + ahead.normalized * 5f) : null;
                    if (beetle != null) cur.Enemies.Add(beetle);
                }
                Room after = After(cur);
                if (Input.GetKeyDown(KeyCode.M) && cur.Cleared && after != null && after.Built)
                    Teleport(cur.Revealed ? after.EntryPoint + Vector3.forward * 2.2f : cur.ExitPoint + Vector3.forward * 0.3f);
            }

            if (cur.WaveAt > 0f && Time.time >= cur.WaveAt) {
                cur.WaveAt = -1f;
                if (!ArcherNet.Cosmetic) StartCoroutine(Wave(cur));   // the guest's enemies come from the host's game
            }
            bool clear = ArcherNet.Cosmetic ? _netCleared >= cur.Plan.Index : cur.Spawned && cur.Alive == 0;
            if (clear && !cur.Cleared) {
                cur.Cleared = true;
                if (ArcherNet.InMatch && !ArcherNet.Cosmetic) RoomCleared?.Invoke(cur.Plan.Index);
                if (cur.ExitBlock != null) cur.ExitBlock.SetActive(false);
                cur.Exit?.Open();
                ArcherAudio.Play("gate_open", 0.9f);
                ArcherAudio.Play("room_clear", 0.9f, 1f, 0.25f);
                Banner("The gate is open", "Room " + cur.Plan.Index + " cleared");
            }
            Room next = After(cur);
            if (cur.Cleared && !cur.Revealed && next != null && next.Built) {
                // in the gateway: the fog over the next room goes
                Vector3 gate = cur.ExitPoint;
                if (AnyArcher(p => p.z > gate.z - 0.2f && Mathf.Abs(p.x - gate.x) < 1.6f)) {
                    cur.Revealed = true;
                    cur.Exit?.Burst();
                    ArcherAudio.Play("fog_reveal");
                    Ring(gate + Vector3.up * 0.06f, _openColor, 9f, 0.9f);
                    if (next.Fog != null) next.Fog.Clear(gate, _revealSpeed);
                    StartCoroutine(Prepare(next, false));
                }
            }
            if (cur.Revealed && next != null && AnyArcher(p => p.z > next.Origin.z + 1.3f)) {
                // inside the new room: the way back closes, its enemies come
                _current = next;
                ArcherTrap.ActiveRoom = next.Root;
                // on two the way back stays open: the other archer may still be behind
                if (next.EntryBlock != null && !ArcherNet.InMatch) next.EntryBlock.SetActive(true);
                next.Entry?.Seal();
                ArcherAudio.Play("gate_seal");
                next.WaveAt = Time.time + 0.45f;
                Banner("Room " + next.Plan.Index, EnemiesPerRoom * next.Plan.Index + " enemies");
                // through the gate into a new room: a point of health back
                var combat = GetComponent<ArcherCombat>();
                if (combat != null) combat.Heal(1);
                // rooms far behind are let go
                while (_rooms.Count > 0 && _rooms[0].Plan.Index < next.Plan.Index - 1) {
                    Drop(_rooms[0]);
                    _rooms.RemoveAt(0);
                }
                UpdateHoles();
                FitGround();
            }

            foreach (Room r in _rooms) {
                r.Exit?.Tick(dt);
                r.Entry?.Tick(dt);
                if (r.Fog == null) continue;
                if (r.Fog.Clearing && r.Shaded.Count > 0) Unshade(r, r.Fog.From, r.Fog.Radius);
                if (r.Fog.Tick(dt)) {
                    r.Fog = null;
                    Unshade(r, Vector3.zero, 1e6f);   // the fog is gone: nothing stays dark
                }
            }
            for (int i = _flashes.Count - 1; i >= 0; i--)
                if (_flashes[i].Tick(dt)) _flashes.RemoveAt(i);
        }

        private void Teleport(Vector3 to) {
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.position = to + Vector3.up * 0.05f;
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        private void Drop(Room room) {
            room.Exit?.Dispose();
            room.Entry?.Dispose();
            room.Fog?.Dispose();
            if (room.Root != null) Destroy(room.Root.gameObject);
        }

        private IEnumerator Wave(Room room) {
            if (_spawner == null) _spawner = GetComponent<ArcherEnemySpawner>();
            room.Wanted = Mathf.Max(1, EnemiesPerRoom * room.Plan.Index);
            List<Vector3> points = SpawnPoints(room, room.Wanted);
            int turrets = 0, beetles = 0;
            foreach (Vector3 point in points) {
                if (_spawner != null) {
                    int kind = Random.value < _batChance ? 2 : Random.value < _wispChance ? 1 : 0;
                    if (kind != 2 && turrets < _turretsPerRoom && Random.value < _turretChance) {
                        kind = 3;
                        turrets++;
                    } else if (kind != 2 && room.Plan.Index >= _beetleFromRoom && beetles < _beetlesPerRoom && Random.value < _beetleChance) {
                        kind = 4;
                        beetles++;
                    }
                    float health = 1f + Mathf.Max(0f, _healthGrowth) * Mathf.Max(0, room.Plan.Index - _healthGrowthFromRoom + 1);
                    PackEnemy e;
                    using (ArcherPerf.Scope("Spawn " + kind)) e = _spawner.SpawnAt(kind, point, health);
                    if (e != null) room.Enemies.Add(e);
                }
                yield return new WaitForSeconds(0.12f);
            }
            room.Wanted = room.Enemies.Count;   // what really came (a cramped room may hold fewer)
            room.Spawned = true;
        }

        private List<Vector3> SpawnPoints(Room room, int count) {
            var result = new List<Vector3>();
            Vector3 me = transform.position;
            foreach (float apart in new[] { 1.8f, 1.1f, 0.6f }) {
                foreach (float[] s in room.Plan.Spawns) {
                    if (result.Count >= count) break;
                    Vector3 p = room.Origin + new Vector3(s[0], 0f, s[1]);
                    if (Flat(p - me).magnitude < 3.5f) continue;
                    bool free = true;
                    foreach (Vector3 q in result)
                        if (Flat(p - q).magnitude < apart) { free = false; break; }
                    if (free) result.Add(p);
                }
                if (result.Count >= count) break;
            }
            return result;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private void OnDestroy() {
            foreach (Room r in _rooms) Drop(r);
            _rooms.Clear();
            foreach (Flash f in _flashes) f.Dispose();
            _flashes.Clear();
            if (_groundMat != null) Destroy(_groundMat);
        }

        // ------------------------------------------------------------------ what it is made of
        private Material Glow(Texture tex, Color color, float intensity) {
            var m = new Material(_additive) { name = "ArcherDungeon " + (tex != null ? tex.name : "glow") };
            m.SetTexture(MainTexId, tex);
            m.SetColor(ColorId, color);
            m.SetFloat(IntensityId, intensity);
            return m;
        }

        private static float Edge(float e0, float e1, float x) {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private void BuildTextures() {
            // the veil in a gateway: soft streaks running up, fading at the sides and at the top
            _veilTex = Shape("ArcherGateVeil", 64, 128, true, (x, y) => {
                float streak = 0.5f + 0.5f * Mathf.Sin(x * 9f + Mathf.Sin(y * Mathf.PI) * 1.3f);
                float fine = 0.5f + 0.5f * Mathf.Sin(x * 23f + 1.7f + Mathf.Sin(y * Mathf.PI * 2f + 0.8f) * 0.9f);
                float side = 1f - Edge(0.72f, 1f, Mathf.Abs(x));
                return (0.3f + 0.45f * streak * streak + 0.25f * fine) * side;
            });
            _ringTex = Shape("ArcherGateRing", 256, 256, false, (x, y) => {
                float r = Mathf.Sqrt(x * x + y * y);
                float line = 1f - Edge(0.012f, 0.03f, Mathf.Abs(r - 0.9f));
                return (line + 0.45f * Mathf.Exp(-Mathf.Max(0.9f - r, 0f) * 9f) * (r < 0.9f ? 1f : 0f)) * (r < 0.98f ? 1f : 0f);
            });
        }

        /// white texture, alpha = shape(x, y) with x and y in -1..1
        private static Texture2D Shape(string name, int w, int h, bool repeatV, System.Func<float, float, float> shape) {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.HideAndDontSave };
            t.wrapModeU = TextureWrapMode.Clamp;
            t.wrapModeV = repeatV ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++) {
                    float x = (i + 0.5f) / w * 2f - 1f, y = (j + 0.5f) / h * 2f - 1f;
                    px[j * w + i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(shape(x, y))));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// a ring of light that spreads over the ground and fades
        private void Ring(Vector3 at, Color color, float size, float time) {
            if (_additive == null) return;
            _flashes.Add(new Flash(this, at, color, size, time));
        }

        private class Flash {
            private readonly Transform _t;
            private readonly Material _mat;
            private readonly float _size, _time;
            private float _age;

            public Flash(ArcherDungeon d, Vector3 at, Color color, float size, float time) {
                _size = size;
                _time = time;
                _mat = d.Glow(d._ringTex, color, 0f);
                _t = ArcherStaff.Quad("ArcherGateShock", null, _mat, 0.1f);
                _t.SetPositionAndRotation(at, Quaternion.Euler(90f, 0f, 0f));
            }

            public bool Tick(float dt) {
                _age += dt;
                float k = Mathf.Clamp01(_age / _time);
                float o = 1f - (1f - k) * (1f - k);
                _t.localScale = Vector3.one * (_size * Mathf.Lerp(0.08f, 1f, o));
                _mat.SetFloat(IntensityId, 2.6f * (1f - k) * (1f - k));
                if (k < 1f) return false;
                Dispose();
                return true;
            }

            public void Dispose() {
                if (_t != null) Destroy(_t.gameObject);
                if (_mat != null) Destroy(_mat);
            }
        }

        // ------------------------------------------------------------------ the veil in a gateway
        /// Sealed: a red veil with a turning sign. Open: it flares and turns into a thin green shimmer.
        /// The way-in gate has no veil until it is sealed behind the archer.
        private class GateFx {
            private readonly ArcherDungeon _d;
            private readonly Transform _root, _veil, _sign, _flare;
            private readonly Material _veilMat, _signMat, _flareMat, _moteMat;
            private readonly ParticleSystem _motes;
            private readonly Light _light;
            private float _seal, _sealTo, _show, _showTo, _burst = 1f, _scroll;

            public GateFx(ArcherDungeon d, Transform parent, Vector3 at, bool sealedNow) {
                _d = d;
                if (d._additive == null || d._glowTex == null)
                    return;
                _root = new GameObject("GateFx").transform;
                _root.SetParent(parent, false);
                _root.position = at;
                _veilMat = d.Glow(d._veilTex, d._sealedColor, 0f);
                // the veil fills the arch's own opening, not a square: the arch's top falls away to the sides
                // (2 m in the middle, 1.4 m at 0.9 m out), and a 1.9 x 1.84 quad stuck its corners out above the stone
                _veil = ArcherStaff.Quad("Veil", _root, _veilMat, 1f);
                _veil.GetComponent<MeshFilter>().sharedMesh = ArchVeil();
                _signMat = d.Glow(d._runeRingTex != null ? d._runeRingTex : d._ringTex, d._sealedColor, 0f);
                _sign = ArcherStaff.Quad("Sign", _root, _signMat, 1.15f);
                _sign.localPosition = new Vector3(0f, 0.95f, -0.03f);
                _flareMat = d.Glow(d._glowTex, d._openColor, 0f);
                _flare = ArcherStaff.Quad("Flare", _root, _flareMat, 1f);
                _flare.localPosition = new Vector3(0f, 0.95f, -0.05f);

                _moteMat = d.Glow(d._glowTex, d._sealedColor, 1.8f);
                _motes = ArcherStaff.Motes("Motes", _root, _moteMat);
                var main = _motes.main;
                main.maxParticles = 60;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
                var shape = _motes.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;   // a line across the threshold, throwing up
                shape.radius = 0.5f;   // inside the 1.16 m opening
                var em = _motes.emission;
                em.rateOverTime = 0f;
                _motes.transform.localPosition = new Vector3(0f, 0.05f, 0f);
                _motes.Play();

                var lg = new GameObject("Light");
                lg.transform.SetParent(_root, false);
                lg.transform.localPosition = new Vector3(0f, 1f, -0.4f);
                _light = lg.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.shadows = LightShadows.None;
                _light.range = 3.5f;
                _light.intensity = 0f;

                _seal = _sealTo = 1f;
                _show = _showTo = sealedNow ? 1f : 0f;
                Tick(0f);
            }

            // the opening of Gateway_Arch_A (measured on the mesh): straight jambs 0.58 m from the middle up to
            // 1.01 m, then a half circle of the same radius, top at 1.59 m. The veil goes 2 cm into the stone all
            // round, so no gap shows; u runs across, v up over the full height, as on the old quad.
            private const float OpeningHalf = 0.6f, OpeningSpring = 1.01f;
            private static Mesh _archVeil;

            private static Mesh ArchVeil() {
                if (_archVeil != null) return _archVeil;
                const int n = 24;
                float top = OpeningSpring + OpeningHalf;
                var v = new Vector3[(n + 1) * 2];
                var uv = new Vector2[v.Length];
                var tri = new int[n * 6];
                for (int i = 0; i <= n; i++) {
                    float x = Mathf.Lerp(-OpeningHalf, OpeningHalf, i / (float)n);
                    float y = OpeningSpring + Mathf.Sqrt(Mathf.Max(0f, OpeningHalf * OpeningHalf - x * x));
                    float u = i / (float)n;
                    v[i * 2] = new Vector3(x, 0f, 0f);
                    v[i * 2 + 1] = new Vector3(x, y, 0f);
                    uv[i * 2] = new Vector2(u, 0f);
                    uv[i * 2 + 1] = new Vector2(u, y / top);
                    if (i == n) break;
                    int k = i * 6, b = i * 2;
                    tri[k] = b; tri[k + 1] = b + 1; tri[k + 2] = b + 2;
                    tri[k + 3] = b + 2; tri[k + 4] = b + 1; tri[k + 5] = b + 3;
                }
                _archVeil = new Mesh { name = "ArcherGateVeil", vertices = v, uv = uv, triangles = tri, hideFlags = HideFlags.HideAndDontSave };
                _archVeil.RecalculateNormals();
                _archVeil.RecalculateBounds();
                return _archVeil;
            }

            /// the room is cleared: flare, and the veil thins into a green shimmer
            public void Open() {
                _sealTo = 0f;
                _showTo = 1f;
                _burst = 0f;
                if (_motes != null) _motes.Emit(24);
                if (_root != null) _d.Ring(_root.position + Vector3.up * 0.06f, _d._openColor, 4.5f, 0.6f);
            }

            /// the archer goes through
            public void Burst() {
                _burst = 0f;
                _showTo = 0.35f;
                if (_motes != null) _motes.Emit(40);
            }

            /// the way back closes
            public void Seal() {
                _seal = _sealTo = 1f;
                _showTo = 1f;
                _burst = 0.35f;
                if (_motes != null) _motes.Emit(16);
                if (_root != null) _d.Ring(_root.position + Vector3.up * 0.06f, _d._sealedColor, 3.5f, 0.5f);
            }

            public void Tick(float dt) {
                if (_root == null)
                    return;
                _seal = Mathf.MoveTowards(_seal, _sealTo, dt / 0.45f);
                _show = Mathf.MoveTowards(_show, _showTo, dt / 0.3f);
                _burst = Mathf.MoveTowards(_burst, 1f, dt / 0.5f);
                _scroll = Mathf.Repeat(_scroll + dt * Mathf.Lerp(0.55f, 0.22f, _seal), 1f);
                Color c = Color.Lerp(_d._openColor, _d._sealedColor, _seal);
                float t = Time.time;
                float pulse = 0.85f + 0.15f * Mathf.Sin(t * 3.1f);
                float flare = (1f - _burst) * (1f - _burst);
                _veilMat.SetColor(ColorId, c);
                _veilMat.SetFloat(IntensityId, _show * (Mathf.Lerp(0.5f, 1.25f, _seal) * pulse + 2.2f * flare));
                _veilMat.SetTextureOffset(MainTexId, new Vector2(0f, -_scroll));
                _signMat.SetColor(ColorId, c);
                _signMat.SetFloat(IntensityId, _show * _seal * 1.5f * pulse);
                _sign.localRotation = Quaternion.Euler(0f, 0f, t * 28f);
                _sign.localScale = Vector3.one * (1.15f * Mathf.Lerp(1.5f, 1f, _seal));
                _flareMat.SetFloat(IntensityId, 2.4f * flare);
                _flare.localScale = Vector3.one * Mathf.Lerp(4.5f, 1.2f, _burst);
                _moteMat.SetColor(ColorId, c);
                var em = _motes.emission;
                em.rateOverTime = 14f * _show;
                _light.color = c;
                _light.intensity = _show * (1.4f * pulse + 5f * flare);
            }

            public void Dispose() {
                foreach (Material m in new[] { _veilMat, _signMat, _flareMat, _moteMat })
                    if (m != null) Destroy(m);
            }
        }

        // ------------------------------------------------------------------ the fog of war over a room
        private class FogBank {
            private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
            private static readonly int RadiusId = Shader.PropertyToID("_Radius");
            private static readonly int OriginId = Shader.PropertyToID("_Origin");

            private readonly ArcherDungeon _d;
            private readonly GameObject _go;
            private readonly Material _mat;
            private readonly Mesh _mesh;
            private readonly Vector4 _rect;
            private float _in, _radius = -1f, _speed, _max;

            public bool Clearing => _radius >= 0f;
            public float Radius => _radius;
            public Vector3 From { get; private set; }

            public FogBank(ArcherDungeon d, Vector4 rect, float floorY, bool instant) {
                _d = d;
                _rect = rect;
                _mat = new Material(d._fogShader) { name = "ArcherFogOfWar" };
                _mat.SetColor("_ColorA", d._fogDark);
                _mat.SetColor("_ColorB", d._fogLight);
                _mat.SetColor("_RimColor", d._fogRim);
                _mat.SetVector("_Bounds", rect);
                _mat.SetVector("_HeightRange", new Vector4(floorY, floorY + d._fogTop, 0f, 0f));
                _mat.SetFloat(RadiusId, -100f);
                _in = instant ? 1f : 0f;
                _mat.SetFloat(AlphaId, d._fogAlpha * _in);

                // flat layers one above another, bottom first: seen from above they blend in the right order
                int layers = Mathf.Clamp(ArcherGraphics.FogLayers(d._fogLayers), 1, 16);
                var v = new Vector3[layers * 4];
                var tri = new int[layers * 6];
                for (int i = 0; i < layers; i++) {
                    float y = floorY + Mathf.Lerp(0.18f, d._fogTop, layers > 1 ? i / (layers - 1f) : 0.5f);
                    v[i * 4] = new Vector3(rect.x, y, rect.y);
                    v[i * 4 + 1] = new Vector3(rect.x, y, rect.w);
                    v[i * 4 + 2] = new Vector3(rect.z, y, rect.w);
                    v[i * 4 + 3] = new Vector3(rect.z, y, rect.y);
                    int o = i * 6, b = i * 4;
                    tri[o] = b; tri[o + 1] = b + 1; tri[o + 2] = b + 2;
                    tri[o + 3] = b; tri[o + 4] = b + 2; tri[o + 5] = b + 3;
                }
                _mesh = new Mesh { name = "ArcherFogOfWar", hideFlags = HideFlags.HideAndDontSave };
                _mesh.vertices = v;
                _mesh.triangles = tri;
                _mesh.RecalculateBounds();
                _go = new GameObject("ArcherFogOfWar");
                _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var mr = _go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
            }

            /// blow the fog away from a point
            public void Clear(Vector3 from, float speed) {
                if (_radius >= 0f) return;
                _radius = 0.05f;
                _speed = speed;
                From = from;
                _mat.SetVector(OriginId, new Vector4(from.x, from.z, 0f, 0f));
                foreach (float x in new[] { _rect.x, _rect.z })
                    foreach (float z in new[] { _rect.y, _rect.w })
                        _max = Mathf.Max(_max, Vector2.Distance(new Vector2(x, z), new Vector2(from.x, from.z)));
                _max += 2.5f;   // the edge of the clearing is ragged
            }

            /// true once the fog is gone (and its objects with it)
            public bool Tick(float dt) {
                if (_in < 1f) {
                    _in = Mathf.MoveTowards(_in, 1f, dt / 0.5f);
                    _mat.SetFloat(AlphaId, _d._fogAlpha * _in);
                }
                if (_radius < 0f)
                    return false;
                // slow at the gate, faster as it runs through the room
                _radius += dt * _speed * Mathf.Lerp(0.55f, 1.5f, Mathf.Clamp01(_radius / 6f));
                _mat.SetFloat(RadiusId, _radius);
                if (_radius < _max)
                    return false;
                Dispose();
                return true;
            }

            public void Dispose() {
                if (_go != null) Destroy(_go);
                if (_mat != null) Destroy(_mat);
                if (_mesh != null) Destroy(_mesh);
            }
        }

        // ------------------------------------------------------------------ on the screen
        private void Banner(string text, string sub) {
            _banner = text;
            _bannerSub = sub;
            _bannerAt = Time.unscaledTime;
        }

        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || _failed || _current == null || ArcherControlsScroll.IsOpen
                || (_ctrl != null && _ctrl.InputOverride.HasValue))
                return;
            if (_big == null) {
                _big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
                _small = new GUIStyle(_big);
            }
            Rect vis = ArcherScreen.Visible;
            float s = Mathf.Max(0.6f, Screen.height / 1080f);
            // top middle: the room and what is left in it
            Room cur = _current;
            string state = !cur.Spawned ? "Enemies are coming" : cur.Cleared ? "Gate open" : "Enemies " + cur.Alive + " / " + cur.Wanted;
            Color stateColor = cur.Cleared ? new Color(0.55f, 1f, 0.62f) : new Color(1f, 0.86f, 0.7f);
            _small.fontSize = Mathf.RoundToInt(20f * s);
            Text(new Rect(vis.center.x - 300f * s, vis.y + 14f * s, 600f * s, 28f * s), "Room " + cur.Plan.Index, _small, Color.white, 1f, s);
            _small.fontSize = Mathf.RoundToInt(15f * s);
            Text(new Rect(vis.center.x - 300f * s, vis.y + 40f * s, 600f * s, 22f * s), state, _small, stateColor, 1f, s);

            // the banner: comes in, stays, goes
            float age = Time.unscaledTime - _bannerAt;
            if (_banner != null && age < 2.6f) {
                float a = Mathf.Clamp01(age / 0.18f) * Mathf.Clamp01((2.6f - age) / 0.5f);
                float rise = (1f - Mathf.Clamp01(age / 0.25f)) * 14f * s;
                _big.fontSize = Mathf.RoundToInt(44f * s);
                Text(new Rect(vis.center.x - 500f * s, vis.y + vis.height * 0.2f + rise, 1000f * s, 56f * s), _banner, _big, Color.white, a, s);
                if (!string.IsNullOrEmpty(_bannerSub)) {
                    _small.fontSize = Mathf.RoundToInt(18f * s);
                    Text(new Rect(vis.center.x - 500f * s, vis.y + vis.height * 0.2f + 56f * s + rise, 1000f * s, 26f * s), _bannerSub, _small,
                        new Color(0.8f, 1f, 0.84f), a, s);
                }
            }
        }

        private static void Text(Rect r, string text, GUIStyle style, Color color, float alpha, float s) {
            style.normal.textColor = new Color(0f, 0f, 0f, 0.8f * alpha);
            float o = Mathf.Max(1f, 1.5f * s);
            for (int i = 0; i < 4; i++)
                GUI.Label(new Rect(r.x + (i < 2 ? -o : o), r.y + (i % 2 == 0 ? -o : o), r.width, r.height), text, style);
            color.a *= alpha;
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }
    }
}
