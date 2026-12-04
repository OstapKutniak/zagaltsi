using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// The second player's colours: everything teal on the archer (hood, cape, cuffs, trousers) is purple.
    /// Added by ArcherController. The purple atlas (Resources/ArcherPalette) is the character's atlas with only the
    /// hue moved (scripts/palette_p2.py in the art pipeline); it is put on the character's renderers through property
    /// blocks, so the material itself and the first player stay as they are.
    public class ArcherPalette : MonoBehaviour {
        private const string AtlasName = "T_RiguliteArcher_Atlas";
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [Tooltip("For testing: switch between the first and the second player's colours")]
        [SerializeField] private KeyCode _testKey = KeyCode.P;

        [System.NonSerialized] private ArcherController _ctrl;
        [System.NonSerialized] private Texture2D _second;
        [System.NonSerialized] private bool _loaded;
        [System.NonSerialized] private MaterialPropertyBlock _block;
        private static readonly List<Material> s_mats = new();

        public bool SecondPlayer { get; private set; }

        public void SetSecondPlayer(bool on) {
            if (!_loaded) {
                _loaded = true;
                _second = Resources.Load<Texture2D>("ArcherPalette/" + AtlasName + "_P2");
                _block = new MaterialPropertyBlock();
                if (_second == null) Debug.LogWarning("[ArcherPalette] Resources/ArcherPalette/" + AtlasName + "_P2 is missing");
            }
            if (_second == null)
                return;
            SecondPlayer = on;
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
                    _block.SetTexture(BaseMapId, on ? _second : own);
                    if (m.HasProperty(MainTexId)) _block.SetTexture(MainTexId, on ? _second : own);
                    r.SetPropertyBlock(_block, i);
                }
            }
        }

        private void Update() {
            if (_ctrl == null) _ctrl = GetComponent<ArcherController>();
            if (ArcherControlsScroll.IsOpen || (_ctrl != null && _ctrl.InputOverride.HasValue))
                return;
            if (Input.GetKeyDown(_testKey)) SetSecondPlayer(!SecondPlayer);
        }
    }
}
