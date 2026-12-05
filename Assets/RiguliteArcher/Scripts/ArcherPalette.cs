using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// The players' colours: everything teal on the archer (hood, cape, cuffs, trousers) is purple for the second
    /// player and pink for the third. Added by ArcherController. The atlases (Resources/ArcherPalette, _P2 and _P3)
    /// are the character's atlas with only those parts' hue moved (P3: Pipeline/palette_p3.py); they are put on the
    /// character's renderers through property blocks, so the material itself and the first player stay as they are.
    public class ArcherPalette : MonoBehaviour {
        private const string AtlasName = "T_RiguliteArcher_Atlas";
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [Tooltip("For testing: the next player's colours (teal, purple, pink)")]
        [SerializeField] private KeyCode _testKey = KeyCode.P;

        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private Texture2D[] _atlas;
        [System.NonSerialized] private bool _loaded;
        [System.NonSerialized] private MaterialPropertyBlock _block;
        private static readonly List<Material> s_mats = new();

        /// 0 the first player (the atlas as it is), 1 the second (purple), 2 the third (pink)
        public int Player { get; private set; }
        public bool SecondPlayer => Player == 1;

        public void SetSecondPlayer(bool on) => SetPlayer(on ? 1 : 0);

        public void SetPlayer(int player) {
            if (!_loaded) {
                _loaded = true;
                _atlas = new Texture2D[3];
                for (int i = 1; i < 3; i++) {
                    _atlas[i] = Resources.Load<Texture2D>("ArcherPalette/" + AtlasName + "_P" + (i + 1));
                    if (_atlas[i] == null) Debug.LogWarning("[ArcherPalette] Resources/ArcherPalette/" + AtlasName + "_P" + (i + 1) + " is missing");
                }
                _block = new MaterialPropertyBlock();
            }
            player = Mathf.Clamp(player, 0, 2);
            Texture2D want = _atlas[player];
            if (player > 0 && want == null)
                return;
            Player = player;
            bool on = player > 0;
            // every part of the character, also the ones a higher grade will switch on later
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) {
                r.GetSharedMaterials(s_mats);
                for (int i = 0; i < s_mats.Count; i++) {
                    Material m = s_mats[i];
                    if (m == null || !m.HasProperty(BaseMapId))
                        continue;
                    Texture own = m.GetTexture(BaseMapId);
                    if (own == null || own.name != AtlasName)
                        continue;
                    r.GetPropertyBlock(_block, i);
                    _block.SetTexture(BaseMapId, on ? want : own);
                    if (m.HasProperty(MainTexId)) _block.SetTexture(MainTexId, on ? want : own);
                    r.SetPropertyBlock(_block, i);
                }
            }
        }

        private void Update() {
            if (_ctrl == null) _ctrl = GetComponent<ArcherController>();
            if (ArcherControlsScroll.IsOpen || (_ctrl != null && _ctrl.InputOverride.HasValue))
                return;
            if (Input.GetKeyDown(_testKey)) SetPlayer((Player + 1) % 3);
        }
    }
}
