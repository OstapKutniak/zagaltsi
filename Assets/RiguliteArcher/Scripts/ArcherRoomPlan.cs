using System;
using System.Collections.Generic;

namespace Art.RiguliteArcher {
    /// The plan of one random room of the dungeon, made of the Roguelite Archer Kit modules (1 m floor tiles, low walls
    /// in 0.5 / 1 / 2 m pieces, L corners, columns, the 3 m gateway, decor). Pure logic: no Unity types, so it can be
    /// run and checked outside the editor. ArcherDungeon turns the pieces into objects.
    ///
    /// A room is W x H metres, its south-west corner at (0, 0). The way in is a gateway in the south wall (none in the
    /// start room), the way out a gateway in the north wall; a short bridge leads to the way in from the room before.
    /// The inside is one of several styles (court, hall of columns, split by walls, ruins, inner yard), checked so that
    /// a body can always walk from the way in to the way out.
    public sealed class ArcherRoomPlan {
        public const float Cell = 0.5f;
        public const float GateWidth = 3f;      // pillar 0.5 + arch 2 + pillar 0.5
        public const int BridgeLength = 2;      // metres between two rooms

        public enum Kind : byte { Floor, Wall, Cover, Gate, Decor, Bridge, Trap }

        public struct Piece {
            public string Key;       // module name without "P_RSG_Archer_"
            public Kind Kind;
            public float X, Y, Z;    // the min corner of its footprint once turned; for Decor the middle of it
            public float Yaw;
            public bool Alt;         // a floor tile in the alternative material
        }

        /// trap pieces: Key = "Trap_" + one of these, X / Z = the middle of the trap (ArcherTrap.Kind by name)
        public static readonly string[] TrapKinds = { "Spikes", "Pit", "Turret", "Pendulum" };

        public int Index;            // 1 = the start room
        public int Seed;
        public string Style = "";
        public int W, H;
        public float EntryX = -1f;   // left edge of the gateway in the south wall, -1 = none
        public float ExitX = -1f;    // left edge of the gateway in the north wall
        public float StartX, StartZ; // where the archer stands at first / comes in
        public readonly List<Piece> Pieces = new List<Piece>();
        public readonly List<float[]> Spawns = new List<float[]>();   // {x, z}: free reachable spots for enemies, shuffled
        public bool[,] Blocked;      // half-metre cells [x, z]
        public bool[,] Reach;        // cells a body can stand on, reachable from the way in
        public bool[,] Hazard;       // cells of traps (spikes, a pit, the swing of a pendulum): no enemy appears there

        private bool[,] _keep;       // nothing is built here (in front of the gates, around the start)
        private int _cw, _ch;
        private Random _rnd;

        private static readonly string[] Styles = { "court", "hall", "split", "ruins", "yard" };

        public static ArcherRoomPlan Generate(int index, int seed, string avoidStyle = null) {
            var p = new ArcherRoomPlan { Index = index, Seed = seed, _rnd = new Random(seed) };
            p.Build(avoidStyle);
            return p;
        }

        // ------------------------------------------------------------------ helpers
        private double R => _rnd.NextDouble();
        private int Int(int minInclusive, int maxExclusive) => _rnd.Next(minInclusive, maxExclusive);
        private static float Snap(double v) => (float)(Math.Round(v * 2.0) / 2.0);
        private static int C(float metres) => (int)Math.Round(metres / Cell);

        private void Mark(bool[,] grid, float x0, float z0, float x1, float z1, bool value = true) {
            for (int z = Math.Max(0, C(z0)); z < Math.Min(_ch, C(z1)); z++)
                for (int x = Math.Max(0, C(x0)); x < Math.Min(_cw, C(x1)); x++)
                    grid[x, z] = value;
        }

        /// nothing built in the rectangle grown by the margin, and nothing of the rectangle in a keep-clear zone
        private bool Fits(bool[,] blocked, float x0, float z0, float x1, float z1, float margin) {
            if (x0 < 0.5f || z0 < 0.5f || x1 > W - 0.5f || z1 > H - 0.5f)
                return false;
            for (int z = C(z0); z < C(z1); z++)
                for (int x = C(x0); x < C(x1); x++)
                    if (_keep[x, z]) return false;
            for (int z = Math.Max(0, C(z0 - margin)); z < Math.Min(_ch, C(z1 + margin)); z++)
                for (int x = Math.Max(0, C(x0 - margin)); x < Math.Min(_cw, C(x1 + margin)); x++)
                    if (blocked[x, z]) return false;
            return true;
        }

        private char Var(char first, int count) => (char)(first + Int(0, count));

        /// a straight wall from (x, z), in 2 / 1 / 0.5 m modules; now and then a second tier on top
        private void Run(List<Piece> pieces, bool[,] blocked, float x, float z, float length, bool alongZ, Kind kind, double tier) {
            while (length > 0.001f) {
                float l = length >= 1.999f && R < 0.8 ? 2f : length >= 0.999f && (length < 1.999f || R < 0.7) ? 1f : 0.5f;
                if (l > length + 0.001f) l = length >= 0.999f ? 1f : 0.5f;
                string key = l == 2f ? "LongWall_" + Var('A', 4) : "ShortMiddleWall_" + (l == 1f ? Var('E', 4) : Var('A', 4));
                pieces.Add(new Piece { Key = key, Kind = kind, X = x, Z = z, Yaw = alongZ ? 90f : 0f });
                Mark(blocked, x, z, x + (alongZ ? 0.5f : l), z + (alongZ ? l : 0.5f));
                if (R < tier) {
                    // a shorter block standing on this one
                    float tl = l >= 1f && R < 0.6 ? 1f : 0.5f;
                    float off = Snap(R * (l - tl));
                    pieces.Add(new Piece {
                        Key = "ShortMiddleWall_" + (tl == 1f ? Var('E', 4) : Var('A', 4)), Kind = kind, Y = 0.5f,
                        X = x + (alongZ ? 0f : off), Z = z + (alongZ ? off : 0f), Yaw = alongZ ? 90f : 0f,
                    });
                }
                if (alongZ) z += l; else x += l;
                length -= l;
            }
        }

        private void Column(List<Piece> pieces, bool[,] blocked, float x, float z) {
            // Column_C is the fallen one: 1 x 0.5 m; the rest stand on 0.5 x 0.5
            char v = Var('A', 5);
            bool wide = v == 'C';
            if (wide && !Fits(blocked, x, z, x + 1f, z + 0.5f, 0.5f)) { v = 'A'; wide = false; }
            pieces.Add(new Piece { Key = "Column_" + v, Kind = Kind.Cover, X = x, Z = z });
            Mark(blocked, x, z, x + (wide ? 1f : 0.5f), z + 0.5f);
        }

        private void Gateway(float x, float z, bool entry) {
            string pillar = entry ? "Gateway_Pillar_A" : "Gateway_Pillar_B";
            Pieces.Add(new Piece { Key = pillar, Kind = Kind.Gate, X = x, Z = z });
            Pieces.Add(new Piece { Key = "Gateway_Arch_A", Kind = Kind.Gate, X = x + 0.5f, Z = z });
            Pieces.Add(new Piece { Key = pillar, Kind = Kind.Gate, X = x + 2.5f, Z = z });
            Mark(Blocked, x, z, x + 0.5f, z + 0.5f);
            Mark(Blocked, x + 2.5f, z, x + 3f, z + 0.5f);
        }

        // ------------------------------------------------------------------ the room
        private void Build(string avoidStyle) {
            int grow = Math.Min((Index - 1) / 2, 3);
            W = Index == 1 ? Int(10, 12) : Int(10 + grow, 14 + grow);
            H = Index == 1 ? Int(8, 10) : Int(9 + grow, 12 + grow);
            _cw = W * 2;
            _ch = H * 2;
            Blocked = new bool[_cw, _ch];
            _keep = new bool[_cw, _ch];
            Hazard = new bool[_cw, _ch];
            ExitX = Int(2, W - 4);                           // whole metres: tile seams of two rooms line up
            EntryX = Index == 1 ? -1f : Int(2, W - 4);
            StartX = Index == 1 ? W * 0.5f : EntryX + 1.5f;
            StartZ = Index == 1 ? 2.5f : 1.25f;

            Floor();
            Perimeter();

            Mark(_keep, ExitX - 0.5f, H - 3.5f, ExitX + 3.5f, H - 0.5f);
            if (EntryX >= 0f) Mark(_keep, EntryX - 0.5f, 0.5f, EntryX + 3.5f, 3.5f);
            else Mark(_keep, StartX - 2f, 1f, StartX + 2f, 4.5f);

            // the inside: a style, tried until the way through is open
            var order = new List<string>(Styles);
            for (int i = order.Count - 1; i > 0; i--) { int j = Int(0, i + 1); (order[i], order[j]) = (order[j], order[i]); }
            if (avoidStyle != null && order[0] == avoidStyle) { order.RemoveAt(0); order.Add(avoidStyle); }
            if (Index == 1) { order.Remove("court"); order.Insert(0, "court"); }   // the start room is the simple one
            bool done = false;
            for (int attempt = 0; attempt < 24 && !done; attempt++) {
                string style = order[Math.Min(attempt / 4, order.Count - 1)];
                var pieces = new List<Piece>();
                var blocked = (bool[,])Blocked.Clone();
                Interior(style, pieces, blocked);
                if (pieces.Count == 0 || !Walkable(blocked, out bool[,] reach, out double share) || share < 0.6)
                    continue;
                Pieces.AddRange(pieces);
                Blocked = blocked;
                Reach = reach;
                Style = style;
                done = true;
            }
            if (!done) {
                Style = "open";
                Walkable(Blocked, out Reach, out _);
            }

            Traps();
            Decor();
            Walkable(Blocked, out Reach, out _);
            FindSpawns();
        }

        private void Floor() {
            // patches of the alternative tile, ragged at the edge
            var alt = new bool[W, H];
            int patches = Int(1, 4);
            for (int i = 0; i < patches; i++) {
                int pw = Int(2, 6), ph = Int(2, 5), px = Int(0, Math.Max(1, W - pw)), pz = Int(0, Math.Max(1, H - ph));
                for (int z = pz; z < Math.Min(H, pz + ph); z++)
                    for (int x = px; x < Math.Min(W, px + pw); x++) {
                        bool edge = x == px || z == pz || x == px + pw - 1 || z == pz + ph - 1;
                        if (R < (edge ? 0.6 : 0.95)) alt[x, z] = true;
                    }
            }
            for (int z = 0; z < H; z++)
                for (int x = 0; x < W; x++) {
                    double r = R;
                    char v = r < 0.55 ? 'A' : r < 0.8 ? 'B' : r < 0.95 ? 'C' : 'D';
                    Pieces.Add(new Piece { Key = "BaseTile_" + v, Kind = Kind.Floor, X = x, Z = z, Yaw = Int(0, 4) * 90f, Alt = alt[x, z] });
                }
            if (EntryX >= 0f)
                for (int z = -BridgeLength; z < 0; z++)
                    for (int x = 0; x < 3; x++)
                        Pieces.Add(new Piece { Key = "Bridge_" + (char)('A' + ((x + z + 8) % 4)), Kind = Kind.Bridge, X = EntryX + x, Z = z, Yaw = 90f });
        }

        private void Perimeter() {
            // the four L corners (yaws as the kit's own arenas have them)
            Pieces.Add(new Piece { Key = "CornerWall_A", Kind = Kind.Wall, X = 0f, Z = 0f, Yaw = 270f });
            Pieces.Add(new Piece { Key = "CornerWall_B", Kind = Kind.Wall, X = W - 1.5f, Z = 0f, Yaw = 180f });
            Pieces.Add(new Piece { Key = "CornerWall_C", Kind = Kind.Wall, X = 0f, Z = H - 1.5f, Yaw = 0f });
            Pieces.Add(new Piece { Key = "CornerWall_D", Kind = Kind.Wall, X = W - 1.5f, Z = H - 1.5f, Yaw = 90f });
            foreach (float cx in new[] { 0f, W - 1.5f })
                foreach (float cz in new[] { 0f, H - 1.5f }) {
                    Mark(Blocked, cx, cz == 0f ? 0f : H - 0.5f, cx + 1.5f, cz == 0f ? 0.5f : H);
                    Mark(Blocked, cx == 0f ? 0f : W - 0.5f, cz, cx == 0f ? 0.5f : W, cz + 1.5f);
                }
            const double tier = 0.16;
            Side(0f, EntryX, true, tier);
            Side(H - 0.5f, ExitX, false, tier);
            Run(Pieces, Blocked, 0f, 1.5f, H - 3f, true, Kind.Wall, tier);
            Run(Pieces, Blocked, W - 0.5f, 1.5f, H - 3f, true, Kind.Wall, tier);
        }

        private void Side(float z, float gate, bool entry, double tier) {
            if (gate < 0f) {
                Run(Pieces, Blocked, 1.5f, z, W - 3f, false, Kind.Wall, tier);
                return;
            }
            Run(Pieces, Blocked, 1.5f, z, gate - 1.5f, false, Kind.Wall, tier);
            Gateway(gate, z, entry);
            Run(Pieces, Blocked, gate + GateWidth, z, W - 1.5f - gate - GateWidth, false, Kind.Wall, tier);
        }

        // ------------------------------------------------------------------ styles of the inside
        private void Interior(string style, List<Piece> pieces, bool[,] blocked) {
            switch (style) {
                case "court": Court(pieces, blocked); break;
                case "hall": Hall(pieces, blocked); break;
                case "split": Split(pieces, blocked); break;
                case "ruins": Ruins(pieces, blocked); break;
                case "yard": Yard(pieces, blocked); break;
            }
        }

        /// four pieces of cover around the middle and a column or two toward the corners (the kit's Courtyard)
        private void Court(List<Piece> pieces, bool[,] blocked) {
            float cx = W * 0.5f, cz = H * 0.5f;
            float dx = W * (0.2f + 0.07f * (float)R), dz = H * (0.17f + 0.07f * (float)R);
            bool alongZ = R < 0.3;
            float len = Index == 1 ? 0.5f : R < 0.45 ? 1f : R < 0.6 ? 0.5f : 2f;
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 }) {
                    float x = Snap(cx + sx * dx - (alongZ ? 0.25f : len * 0.5f)), z = Snap(cz + sz * dz - (alongZ ? len * 0.5f : 0.25f));
                    if (Fits(blocked, x, z, x + (alongZ ? 0.5f : len), z + (alongZ ? len : 0.5f), 1f))
                        Run(pieces, blocked, x, z, len, alongZ, Kind.Cover, 0.25);
                }
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 }) {
                    if (R < 0.3) continue;
                    float x = sx < 0 ? 1.5f + Snap(R) : W - 2f - Snap(R), z = sz < 0 ? 1.5f + Snap(R) : H - 2f - Snap(R);
                    if (Fits(blocked, x, z, x + 0.5f, z + 0.5f, 0.5f)) Column(pieces, blocked, x, z);
                }
        }

        /// rows of columns
        private void Hall(List<Piece> pieces, bool[,] blocked) {
            float step = R < 0.5 ? 3f : 2.5f;
            int nx = (int)Math.Floor((W - 4.5f) / step) + 1, nz = (int)Math.Floor((H - 4.5f) / step) + 1;
            float x0 = Snap((W - (nx - 1) * step - 0.5f) * 0.5f), z0 = Snap((H - (nz - 1) * step - 0.5f) * 0.5f);
            double skip = 0.12 + 0.2 * R;
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++) {
                    float x = x0 + ix * step, z = z0 + iz * step;
                    if (R < skip || !Fits(blocked, x, z, x + 0.5f, z + 0.5f, 0.5f)) continue;
                    Column(pieces, blocked, x, z);
                }
        }

        /// one or two walls across the room, each with gaps to pass through
        private void Split(List<Piece> pieces, bool[,] blocked) {
            int lines = H >= 12 && R < 0.55 ? 2 : 1;
            for (int i = 0; i < lines; i++) {
                float z = Snap(H * (i + 1f) / (lines + 1f) - 0.25f + (R - 0.5) * 1.0);
                z = Math.Max(4f, Math.Min(H - 4.5f, z));
                // gaps, 2 m each: one in each half, or a single wide one
                var gaps = new List<float>();
                if (R < 0.7) {
                    gaps.Add(Snap(0.5 + R * (W * 0.5 - 3.5)));
                    gaps.Add(Snap(W * 0.5 + 1.0 + R * (W * 0.5 - 3.5)));
                } else {
                    gaps.Add(Snap(1.5 + R * (W - 5.0)));
                }
                float x = 0.5f;
                foreach (float g in gaps) {
                    float gx = Math.Max(x, g);
                    if (gx - x > 0.001f) Run(pieces, blocked, x, z, gx - x, false, Kind.Cover, 0.2);
                    x = gx + (gaps.Count == 1 ? 3f : 2f);
                }
                if (W - 0.5f - x > 0.001f) Run(pieces, blocked, x, z, W - 0.5f - x, false, Kind.Cover, 0.2);
            }
        }

        /// broken walls here and there, some with a corner, and a few columns
        private void Ruins(List<Piece> pieces, bool[,] blocked) {
            int want = Math.Max(3, W * H / 20), made = 0;
            for (int attempt = 0; attempt < 80 && made < want; attempt++) {
                float len = Snap(1.0 + R * 2.0);
                bool alongZ = R < 0.5;
                float w = alongZ ? 0.5f : len, d = alongZ ? len : 0.5f;
                float x = Snap(1.5 + R * (W - 3.0 - w)), z = Snap(1.5 + R * (H - 3.0 - d));
                if (!Fits(blocked, x, z, x + w, z + d, 1.5f))
                    continue;
                // an arm at one end, at a right angle
                bool arm = R < 0.45;
                float al = Snap(1.0 + R * 1.0), ax = 0f, az = 0f, aw = 0f, ad = 0f;
                if (arm) {
                    bool far = R < 0.5, up = R < 0.5;
                    if (alongZ) { aw = al; ad = 0.5f; ax = up ? x + 0.5f : x - al; az = far ? z + len - 0.5f : z; }
                    else { aw = 0.5f; ad = al; ax = far ? x + len - 0.5f : x; az = up ? z + 0.5f : z - al; }
                    arm = Fits(blocked, ax, az, ax + aw, az + ad, 1.5f);
                }
                Run(pieces, blocked, x, z, len, alongZ, Kind.Cover, 0.3);
                if (arm) Run(pieces, blocked, ax, az, alongZ ? aw : ad, !alongZ, Kind.Cover, 0.3);
                made++;
            }
            for (int attempt = 0, cols = Int(1, 4); attempt < 30 && cols > 0; attempt++) {
                float x = Snap(1.5 + R * (W - 3.5)), z = Snap(1.5 + R * (H - 3.5));
                if (!Fits(blocked, x, z, x + 0.5f, z + 0.5f, 1f)) continue;
                Column(pieces, blocked, x, z);
                cols--;
            }
        }

        /// a walled yard in the middle, open on one side, columns at its mouth
        private void Yard(List<Piece> pieces, bool[,] blocked) {
            float rw = Snap(Math.Max(3.0, Math.Min(W - 7.0, W * (0.3 + 0.2 * R))));
            float rh = Snap(Math.Max(2.0, Math.Min(H - 8.0, H * (0.22 + 0.15 * R))));
            if (H - 8.0 < 2.0 || W - 7.0 < 3.0)
                return;
            float x0 = Snap((W - rw) * 0.5f + (R - 0.5)), z0 = Snap((H - rh) * 0.5f);
            int open = Int(0, 4);   // 0 south 1 north 2 west 3 east
            if (!Fits(blocked, x0, z0, x0 + rw, z0 + rh, 1.5f))
                return;
            if (open != 0) Run(pieces, blocked, x0, z0, rw, false, Kind.Cover, 0.3);
            if (open != 1) Run(pieces, blocked, x0, z0 + rh - 0.5f, rw, false, Kind.Cover, 0.3);
            if (open != 2) Run(pieces, blocked, x0, z0 + 0.5f, rh - 1f, true, Kind.Cover, 0.3);
            if (open != 3) Run(pieces, blocked, x0 + rw - 0.5f, z0 + 0.5f, rh - 1f, true, Kind.Cover, 0.3);
            // a column in each far corner of the room
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 }) {
                    if (R < 0.4) continue;
                    float x = sx < 0 ? 2f : W - 2.5f, z = sz < 0 ? 2f : H - 2.5f;
                    if (Fits(blocked, x, z, x + 0.5f, z + 0.5f, 0.5f)) Column(pieces, blocked, x, z);
                }
        }

        // ------------------------------------------------------------------ can it be walked
        private bool Stand(bool[,] blocked, int x, int z) {
            if (x < 1 || z < 1 || x >= _cw - 1 || z >= _ch - 1)
                return false;
            return !blocked[x, z] && !blocked[x - 1, z] && !blocked[x + 1, z] && !blocked[x, z - 1] && !blocked[x, z + 1];
        }

        /// flood from the way in over cells a body fits on; true if the way out is reached
        private bool Walkable(bool[,] blocked, out bool[,] reach, out double share) {
            reach = new bool[_cw, _ch];
            int sx = C(StartX), sz = C(Math.Max(StartZ, 1f));
            int ex = C(ExitX + 1.5f), ez = _ch - 3;
            var queue = new Queue<int>();
            if (Stand(blocked, sx, sz)) { reach[sx, sz] = true; queue.Enqueue(sx + sz * _cw); }
            int count = 0, free = 0;
            while (queue.Count > 0) {
                int c = queue.Dequeue();
                int x = c % _cw, z = c / _cw;
                count++;
                for (int d = 0; d < 4; d++) {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || nz < 0 || nx >= _cw || nz >= _ch || reach[nx, nz] || !Stand(blocked, nx, nz)) continue;
                    reach[nx, nz] = true;
                    queue.Enqueue(nx + nz * _cw);
                }
            }
            for (int z = 1; z < _ch - 1; z++)
                for (int x = 1; x < _cw - 1; x++)
                    if (Stand(blocked, x, z)) free++;
            share = free > 0 ? count / (double)free : 0.0;
            return reach[ex, ez];
        }

        // ------------------------------------------------------------------ traps
        /// Room 1: a pendulum and spikes; room 2: a turret, a pit and one more; then 2-4 of any kind.
        /// Each goes only where the way from the gate in to the gate out stays open.
        private void Traps() {
            var kinds = new List<string>();
            if (Index == 1) { kinds.Add("Pendulum"); kinds.Add("Spikes"); }
            else if (Index == 2) { kinds.Add("Turret"); kinds.Add("Pit"); kinds.Add(R < 0.5 ? "Spikes" : "Pendulum"); }
            else for (int i = 0, n = Math.Min(4, 2 + Index / 3); i < n; i++) kinds.Add(TrapKinds[Int(0, TrapKinds.Length)]);
            foreach (string kind in kinds) {
                bool placed = false;
                for (int attempt = 0; attempt < 150 && !placed; attempt++)
                    placed = TryTrap(kind);
                // the first two rooms always get theirs: one more round with the space around it a bit tighter
                for (int attempt = 0; attempt < 300 && !placed && Index <= 2; attempt++)
                    placed = TryTrap(kind, true);
            }
        }

        private bool TryTrap(string kind, bool tight = false) {
            var blocked = (bool[,])Blocked.Clone();
            float cx, cz, yaw = 0f;
            float hx, hz;   // the area kept clear around it (half sizes)
            switch (kind) {
                case "Spikes":
                case "Pit": {
                    // in place of a floor tile (whole metres)
                    int x = Int(1, W - 1), z = Int(2, H - 2);
                    cx = x + 0.5f; cz = z + 0.5f; hx = hz = 0.5f;
                    if (!Clear(cx, cz, 1f, 1f) || !Fits(Blocked, x, z, x + 1f, z + 1f, 0.5f)) return false;
                    yaw = Int(0, 4) * 90f;
                    if (kind == "Pit") Mark(blocked, x, z, x + 1f, z + 1f);
                    break;
                }
                case "Turret": {
                    float x = Snap(1.5 + R * (W - 3.5)), z = Snap(2.0 + R * (H - 4.5));
                    cx = x + 0.25f; cz = z + 0.25f; hx = hz = 0.25f;
                    if (!Clear(cx, cz, tight ? 1f : 1.5f, tight ? 1f : 1.5f) || !Fits(Blocked, x, z, x + 0.5f, z + 0.5f, tight ? 0f : 0.5f)) return false;
                    Mark(blocked, x, z, x + 0.5f, z + 0.5f);
                    break;
                }
                default: {   // Pendulum: 2 m frame; low enough to hit, the blade sweeps about 1 m to either side of it
                    // (its pillars stand 1.2 m apart: too narrow for the half-metre walk grid, so they are not
                    // marked blocked; they have colliders, and the area is kept clear and free of enemy spawns)
                    bool alongZ = R < 0.5;
                    yaw = alongZ ? 90f : 0f;
                    float x = Snap(2.0 + R * (W - 4.0)), z = Snap(2.0 + R * (H - 4.0));
                    cx = alongZ ? x + 0.25f : x; cz = alongZ ? z : z + 0.25f;
                    hx = 1f; hz = 1f;
                    float room = tight ? 2f : 2.5f;
                    if (!Clear(cx, cz, room, room) || !Fits(Blocked, cx - hx, cz - hz, cx + hx, cz + hz, 0f)) return false;
                    break;
                }
            }
            if (!Walkable(blocked, out bool[,] reach, out double share) || share < (tight ? 0.5 : 0.55))
                return false;
            int cxCell = (int)Math.Floor(cx / Cell), czCell = (int)Math.Floor(cz / Cell);
            if (cxCell < 0 || czCell < 0 || cxCell >= _cw || czCell >= _ch || !(reach[cxCell, czCell] || kind == "Pit" || kind == "Turret"))
                return false;
            Blocked = blocked;
            Reach = reach;
            Mark(_keep, cx - hx, cz - hz, cx + hx, cz + hz);
            Mark(Hazard, cx - hx - 0.5f, cz - hz - 0.5f, cx + hx + 0.5f, cz + hz + 0.5f);
            if (kind == "Spikes" || kind == "Pit") {
                float fx = cx - 0.5f, fz = cz - 0.5f;
                Pieces.RemoveAll(p => p.Kind == Kind.Floor && Math.Abs(p.X - fx) < 0.01f && Math.Abs(p.Z - fz) < 0.01f);
            }
            Pieces.Add(new Piece { Key = "Trap_" + kind, Kind = Kind.Trap, X = cx, Z = cz, Yaw = yaw });
            return true;
        }

        /// nothing built and nothing kept clear in a w x d rectangle around (cx, cz), inside the room
        private bool Clear(float cx, float cz, float w, float d) {
            float x0 = cx - w * 0.5f, z0 = cz - d * 0.5f, x1 = cx + w * 0.5f, z1 = cz + d * 0.5f;
            if (x0 < 0.5f || z0 < 0.5f || x1 > W - 0.5f || z1 > H - 0.5f) return false;
            for (int z = Math.Max(0, C(z0)); z < Math.Min(_ch, C(z1)); z++)
                for (int x = Math.Max(0, C(x0)); x < Math.Min(_cw, C(x1)); x++)
                    if (_keep[x, z] || Hazard[x, z]) return false;
            return true;
        }

        // ------------------------------------------------------------------ decor
        private void Decor() {
            int want = 6 + Int(0, Math.Max(1, W * H / 14));
            for (int attempt = 0, made = 0; attempt < 300 && made < want; attempt++) {
                int x = Int(1, _cw - 1), z = Int(1, _ch - 1);
                if (Blocked[x, z] || _keep[x, z])
                    continue;
                bool nearAny = false;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        nearAny |= Blocked[x + dx, z + dz];
                if (!nearAny)
                    continue;
                bool atRim = x == 1 || z == 1 || x == _cw - 2 || z == _ch - 2;
                double r = R;
                string key;
                bool solid = false;
                if (r < 0.22) key = "Decor_Leaves_A";
                else if (r < 0.42) key = "Decor_Leaves_B";
                else if (r < 0.62) key = "Decor_Rock_A";
                else if (r < 0.72) key = "Decor_Shard_A";
                else if (r < 0.82) key = "Decor_Slab_A";
                else if (r < 0.91) { key = "Decor_Masonry_A"; solid = true; }
                else { key = "Decor_Rock_B"; solid = true; }
                if (solid && !atRim)
                    continue;   // the big ones only lie along the outer wall, out of the way
                Pieces.Add(new Piece {
                    Key = key, Kind = Kind.Decor, Yaw = (float)(R * 360.0),
                    X = (x + 0.5f) * Cell + (float)(R - 0.5) * 0.2f, Z = (z + 0.5f) * Cell + (float)(R - 0.5) * 0.2f,
                });
                if (solid) Blocked[x, z] = true;
                made++;
            }
        }

        // ------------------------------------------------------------------ where enemies may appear
        private void FindSpawns() {
            foreach (float minDist in new[] { 4.5f, 3f, 1.5f }) {
                Spawns.Clear();
                for (int z = 2; z < _ch - 2; z++)
                    for (int x = 2; x < _cw - 2; x++) {
                        if (!Reach[x, z] || Hazard[x, z]) continue;
                        bool clear = true;
                        for (int dz = -1; dz <= 1 && clear; dz++)
                            for (int dx = -1; dx <= 1 && clear; dx++)
                                clear = !Blocked[x + dx, z + dz];
                        if (!clear) continue;
                        float px = (x + 0.5f) * Cell, pz = (z + 0.5f) * Cell;
                        float ddx = px - StartX, ddz = pz - StartZ;
                        if (ddx * ddx + ddz * ddz < minDist * minDist) continue;
                        Spawns.Add(new[] { px, pz });
                    }
                if (Spawns.Count >= 12)
                    break;
            }
            for (int i = Spawns.Count - 1; i > 0; i--) { int j = Int(0, i + 1); (Spawns[i], Spawns[j]) = (Spawns[j], Spawns[i]); }
        }

        /// the room as text, north at the top (for checking plans outside the game)
        public string ToAscii() {
            var sb = new System.Text.StringBuilder();
            sb.Append("room ").Append(Index).Append(" seed ").Append(Seed).Append(' ').Append(Style).Append(' ').Append(W).Append('x').Append(H)
              .Append(" entry ").Append(EntryX).Append(" exit ").Append(ExitX).Append(" pieces ").Append(Pieces.Count).Append(" spawns ").Append(Spawns.Count).Append('\n');
            var mark = new char[_cw, _ch];
            foreach (float[] s in Spawns) mark[C(s[0] - 0.25f), C(s[1] - 0.25f)] = ':';
            foreach (Piece p in Pieces)
                if (p.Kind == Kind.Decor) mark[Math.Min(_cw - 1, (int)(p.X / Cell)), Math.Min(_ch - 1, (int)(p.Z / Cell))] = '*';
            for (int z = _ch - 1; z >= 0; z--) {
                for (int x = 0; x < _cw; x++) {
                    char c = Blocked[x, z] ? '#' : mark[x, z] != 0 ? mark[x, z] : Reach != null && Reach[x, z] ? '.' : ' ';
                    if (C(StartX) == x && C(StartZ) == z) c = '@';
                    sb.Append(c);
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
