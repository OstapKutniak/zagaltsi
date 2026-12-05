using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Art.RiguliteArcher {
    /// A game for up to three over the internet (Project Wardens in Telegram).
    ///
    /// The room server is the bot's Cloudflare worker (branch main, serverless/telegram-bot.worker.js): a room is a
    /// code, the host (place 0) and up to two guests (places 1 and 2) connect to wss://…/room/CODE, and whatever one
    /// sends the others get, with the sender's place added ("p"). The server counts nothing: the whole game (rooms,
    /// enemies, hits) runs in the host's game, ArcherNetGame keeps the others in step.
    ///
    /// Lobby: Host Game creates a room and shows its code and "Invite a friend" (Telegram's share sheet with a link to
    /// the bot: t.me/Zagaltsi_Bot?start=room_CODE; the bot answers the friend with a button that opens the game in
    /// that room). The game opened from such a link joins by itself; Find Game also takes a typed code.
    /// The host starts the match ("start" with the dungeon seed) and everyone loads the game scene.
    ///
    /// This object lives across scenes (DontDestroyOnLoad); the lobby panel is drawn here (IMGUI) over the menu.
    public class ArcherNet : MonoBehaviour {
        public const string Server = "wss://horugva-bot.priko1isf.workers.dev/room/";
        /// a build opened from this machine (http://127.0.0.1 or localhost) talks to `wrangler dev` on port 8787;
        /// in the editor the WARDENS_SERVER environment variable can point anywhere
        public static string ServerUrl {
            get {
#if UNITY_EDITOR
                string env = System.Environment.GetEnvironmentVariable("WARDENS_SERVER");
                if (!string.IsNullOrEmpty(env)) return env;
#endif
                string page = Application.absoluteURL ?? "";
                if (page.StartsWith("http://127.0.0.1") || page.StartsWith("http://localhost")) return "ws://127.0.0.1:8787/room/";
                return Server;
            }
        }
        /// the editor, or a build opened from this machine: the test keys work (N, M), the players' build has none
        public static bool LocalBuild {
            get {
#if UNITY_EDITOR
                return true;
#else
                if (Application.platform != RuntimePlatform.WebGLPlayer) return true;
                string page = Application.absoluteURL ?? "";
                return page.StartsWith("http://127.0.0.1") || page.StartsWith("http://localhost");
#endif
            }
        }
        public const string InviteLink ="https://t.me/Zagaltsi_Bot?start=room_";
        public const string GameScene = "Archer_Pack_Playground";
        public const string MenuScene = "Archer_Menu";
        public const int MaxPlayers = 3;

        public enum Role { None, Host, Guest }

        public static ArcherNet Instance { get; private set; }
        public static Role Mode => Instance != null ? Instance._role : Role.None;
        public static bool IsHost => Mode == Role.Host;
        public static bool IsGuest => Mode == Role.Guest;
        /// in a match over the network (in the game scene)
        public static bool InMatch => Instance != null && Instance._role != Role.None && Instance.Started;
        /// a guest's game only shows what the host's game decides: its shots and blasts hurt nobody
        public static bool Cosmetic => InMatch && IsGuest;

        /// the enemies the archers aim at: the host's real ones, or in a guest's game their puppets (ArcherNetGame)
        public static readonly List<PackEnemy> Puppets = new();
        public static IReadOnlyList<PackEnemy> Targets => Cosmetic ? Puppets : PackEnemy.All;

        public string Room { get; private set; } = "";
        /// this player's place: 0 the host, 1 and 2 the guests (also his colours: teal, purple, pink)
        public int Slot { get; private set; }
        /// the other players here now: place -> name
        public readonly SortedDictionary<int, string> Peers = new();
        public bool PeerHere => Peers.Count > 0;
        /// players in the party, this one too (1 alone)
        public static int PlayerCount => Instance != null && Instance._role != Role.None ? 1 + Instance.Peers.Count : 1;
        public string NameOf(int slot) =>
            Peers.TryGetValue(slot, out string n) && n.Length > 0 ? n : slot == 0 ? "Host" : "Friend " + slot;
        public bool Connected => _socket.State == ArcherNetSocket.Status.Open && _hello;
        public bool Started { get; private set; }
        public int Seed { get; private set; }
        public string Problem { get; private set; } = "";

        /// every message that is not the lobby's own: (type, the sender's place, the whole json)
        public event System.Action<string, int, string> Received;

        private readonly ArcherNetSocket _socket = new();
        private Role _role;
        private bool _hello;
        private float _retryAt = -1f;
        private int _retries;
        private string _typed = "";
        private bool _joinScreen;
        /// who this game is to the server, so a reconnect gets its old place back
        private readonly string _clientId = System.Guid.NewGuid().ToString("N").Substring(0, 12);

        [System.Serializable] private class Head { public string t; public int p; }
        [System.Serializable] private class PeerInfo { public int p; public string name; }
        [System.Serializable] private class Hello { public string t; public int you; public PeerInfo[] peers; }
        [System.Serializable] private class Peer { public string t; public int p; public bool on; public string name; }
        [System.Serializable] private class StartMsg { public string t = "start"; public int seed; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern string WardensStartParam();
        [DllImport("__Internal")] private static extern string WardensUserName();
        [DllImport("__Internal")] private static extern void WardensShare(string url, string text);
        [DllImport("__Internal")] private static extern void WardensCopy(string text);
#else
        private static string WardensStartParam() => System.Environment.GetEnvironmentVariable("WARDENS_ROOM") is string r && r.Length > 0 ? "room_" + r : "";
        private static string WardensUserName() => System.Environment.UserName;
        private static void WardensShare(string url, string text) { GUIUtility.systemCopyBuffer = url; Debug.Log("[ArcherNet] invite " + url); }
        private static void WardensCopy(string text) => GUIUtility.systemCopyBuffer = text;
#endif

        public static ArcherNet Ensure() {
            if (Instance != null) return Instance;
            var go = new GameObject("ArcherNet");
            DontDestroyOnLoad(go);
            return go.AddComponent<ArcherNet>();
        }

        /// opened from an invite link: straight into the friend's room
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FromLink() {
            string p = WardensStartParam() ?? "";
            if (!p.StartsWith("room_")) return;
            string code = Clean(p.Substring(5));
            if (code.Length >= 4) Ensure().Join(code);
        }

        private void Awake() {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy() {
            if (Instance == this) { _socket.Close(); Instance = null; }
        }

        // ------------------------------------------------------------------ lobby actions
        public void Host() {
            Leave();
            _role = Role.Host;
            Room = NewCode();
            Seed = Random.Range(1, int.MaxValue);
            Connect();
        }

        public void Join(string code) {
            Leave();
            _role = Role.Guest;
            Room = Clean(code);
            Connect();
        }

        public void Leave() {
            _socket.Close();
            _role = Role.None;
            _hello = false;
            Peers.Clear();
            Slot = 0;
            Started = false;
            Problem = "";
            _retries = 0;
            _retryAt = -1f;
            _joinScreen = false;
        }

        public void ShowJoin(bool on) {
            _joinScreen = on;
            if (on) { Leave(); _joinScreen = true; }
        }

        /// the host starts the match (Start Game on the Host screen)
        public void StartMatch() {
            if (_role != Role.Host) return;
            Started = true;
            Send(new StartMsg { seed = Seed });
            SceneManager.LoadScene(GameScene);
        }

        /// the whole party fell (or the host plays alone): the host starts a new run for everyone, a new dungeon
        public void Restart() {
            if (_role != Role.Host) return;
            Seed = Random.Range(1, int.MaxValue);
            StartMatch();
        }

        public void Invite() {
            WardensShare(InviteLink + Room, "Ходи до мене в загін у Project Wardens!");
        }

        public void Send(object message) {
            if (_socket.State == ArcherNetSocket.Status.Open) _socket.Send(JsonUtility.ToJson(message));
        }

        public void SendRaw(string json) {
            if (_socket.State == ArcherNetSocket.Status.Open) _socket.Send(json);
        }

        private void Connect() {
            _hello = false;
            string name = WardensUserName();
            if (string.IsNullOrEmpty(name)) name = _role == Role.Host ? "Host" : "Guest";
            _socket.Open(ServerUrl + Room + "?role=" + (_role == Role.Host ? "host" : "guest") + "&name=" + System.Uri.EscapeDataString(name)
                + "&id=" + _clientId);
        }

        private static string NewCode() {
            const string abc = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // nothing that reads two ways (0/O, 1/I)
            var c = new char[5];
            for (int i = 0; i < c.Length; i++) c[i] = abc[Random.Range(0, abc.Length)];
            return new string(c);
        }

        private static string Clean(string code) {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in (code ?? "").ToUpperInvariant())
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
            return sb.Length > 8 ? sb.ToString(0, 8) : sb.ToString();
        }

        // ------------------------------------------------------------------ the socket
        private void Update() {
            if (_role == Role.None) return;
            while (_socket.TryReceive(out string json)) Handle(json);

            var st = _socket.State;
            if (st == ArcherNetSocket.Status.Lost || st == ArcherNetSocket.Status.Closed) {
                _hello = false;
                if (_socket.CloseCode == 4004 || _socket.CloseCode == 4005) {   // a room nobody holds / a full one
                    Problem = _socket.CloseCode == 4004 ? "No party with the code " + Room : "The party " + Room + " is full (" + MaxPlayers + " players)";
                    _role = Role.None;
                    Peers.Clear();
                    return;
                }
                if (_retryAt < 0f) _retryAt = Time.unscaledTime + Mathf.Min(1f + _retries, 5f);
                else if (Time.unscaledTime >= _retryAt) {
                    _retryAt = -1f;
                    _retries++;
                    Problem = "Connection lost, reconnecting…";
                    Connect();
                }
            }
        }

        private void Handle(string json) {
            Head head;
            try { head = JsonUtility.FromJson<Head>(json); } catch { return; }
            if (head == null || string.IsNullOrEmpty(head.t)) return;
            switch (head.t) {
                case "hello": {
                    var h = JsonUtility.FromJson<Hello>(json);
                    _hello = true;
                    _retries = 0;
                    Problem = "";
                    Slot = h.you;
                    Peers.Clear();
                    if (h.peers != null) foreach (PeerInfo pi in h.peers) Peers[pi.p] = pi.name ?? "";
                    // a host back after a lost connection in the middle of a match: tell the guests again
                    if (_role == Role.Host && Started && PeerHere) Send(new StartMsg { seed = Seed });
                    return;
                }
                case "peer": {
                    var p = JsonUtility.FromJson<Peer>(json);
                    if (p.on) Peers[p.p] = p.name ?? "";
                    else Peers.Remove(p.p);
                    if (p.on && _role == Role.Host && Started) Send(new StartMsg { seed = Seed });
                    return;
                }
                case "nohost":
                    Problem = "No party with the code " + Room;
                    return;
                case "full":
                    Problem = "The party " + Room + " is full (" + MaxPlayers + " players)";
                    return;
                case "start": {
                    if (_role != Role.Guest || head.p != 0) return;
                    var s = JsonUtility.FromJson<StartMsg>(json);
                    bool fresh = !Started || s.seed != Seed;
                    Seed = s.seed;
                    Started = true;
                    if (fresh || SceneManager.GetActiveScene().name != GameScene) SceneManager.LoadScene(GameScene);
                    return;
                }
            }
            Received?.Invoke(head.t, head.p, json);
        }

        // ------------------------------------------------------------------ lobby panel (menu scene)
        private GUIStyle _box, _title, _text, _button, _field;

        private void OnGUI() {
            if (SceneManager.GetActiveScene().name != MenuScene) return;
            if (_role == Role.None && !_joinScreen && Problem.Length == 0) return;
            Styles();
            float s = Screen.height / 1080f;
            var r = new Rect(40f * s, Screen.height - 420f * s, 620f * s, 380f * s);
            GUI.Box(r, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(r.x + 28f * s, r.y + 22f * s, r.width - 56f * s, r.height - 44f * s));
            _title.fontSize = Mathf.RoundToInt(40 * s);
            _text.fontSize = Mathf.RoundToInt(26 * s);
            _button.fontSize = Mathf.RoundToInt(26 * s);
            _field.fontSize = Mathf.RoundToInt(34 * s);

            if (_role == Role.Host) {
                GUILayout.Label("Your party", _title);
                GUILayout.Label("Code: " + Room, _title);
                GUILayout.Label(!Connected ? (Problem.Length > 0 ? Problem : "Connecting…")
                    : PeerHere ? (Peers.Count > 1 ? "Friends here: " : "Friend here: ") + Names() + ". Press Start Game."
                      + (Peers.Count < MaxPlayers - 1 ? " One more can join." : "")
                    : "Waiting for friends (up to " + (MaxPlayers - 1) + ")…", _text);
                GUILayout.Space(10f * s);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Invite a friend", _button, GUILayout.Height(58f * s))) Invite();
                if (GUILayout.Button("Copy code", _button, GUILayout.Height(58f * s))) WardensCopy(Room);
                GUILayout.EndHorizontal();
                GUILayout.Label("The link opens the game in this party. Without a friend Start Game plays alone.", _text);
            } else if (_role == Role.Guest) {
                GUILayout.Label("Party " + Room, _title);
                GUILayout.Label(Problem.Length > 0 ? Problem : !Connected ? "Connecting…"
                    : "In the party of " + NameOf(0) + (Peers.Count > 1 ? " (" + PlayerCount + " players)" : "") + ". Waiting for the start…", _text);
                GUILayout.Space(10f * s);
                if (GUILayout.Button("Leave", _button, GUILayout.Height(58f * s))) Leave();
            } else {
                GUILayout.Label("Join a party", _title);
                if (Problem.Length > 0) GUILayout.Label(Problem, _text);
                GUILayout.Label("Code from your friend:", _text);
                _typed = Clean(GUILayout.TextField(_typed, 8, _field, GUILayout.Height(64f * s)));
                GUILayout.BeginHorizontal();
                GUI.enabled = _typed.Length >= 4;
                if (GUILayout.Button("Join", _button, GUILayout.Height(58f * s))) Join(_typed);
                GUI.enabled = true;
                if (GUILayout.Button("Close", _button, GUILayout.Height(58f * s))) { _joinScreen = false; Problem = ""; }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        private string Names() {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in Peers) {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(NameOf(kv.Key));
            }
            return sb.ToString();
        }

        private void Styles() {
            if (_box != null) return;
            var bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0.05f, 0.06f, 0.05f, 0.82f));
            bg.Apply();
            _box = new GUIStyle(GUI.skin.box) { normal = { background = bg } };
            _title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.86f, 0.55f) }, wordWrap = true };
            _text = new GUIStyle(GUI.skin.label) { normal = { textColor = new Color(0.95f, 0.92f, 0.85f) }, wordWrap = true };
            _button = new GUIStyle(GUI.skin.button);
            _field = new GUIStyle(GUI.skin.textField) { alignment = TextAnchor.MiddleCenter };
        }
    }
}
