using System.Collections.Generic;
using UnityEngine;

namespace Art.RiguliteArcher {
    /// Turns character / bow parts on and off per grade (see grades.json from the art brief).
    public class ArcherGrades : MonoBehaviour {
        // grade 0 is grade 1 without the hood and the scarf (bare head)
        private static readonly string[] FromL1 = { "Archer_Hood", "Archer_Scarf", "Archer_ScarfTail_A", "Archer_ScarfTail_B" };
        private static readonly string[] UpToL1 = { "Archer_Cuffs" };
        private static readonly string[] FromL2 = {
            "Archer_Bracers", "Archer_Vest", "Archer_ChestStraps", "Archer_StrapBuckle", "Bow_MetalBands", "Bow_MetalTips"
        };
        private static readonly string[] OnlyL3 = { "Archer_Cape", "Archer_CapeCoin", "Bow_GemPlate" };

        [SerializeField, Range(0, 3)] private int _grade = 3;

        private readonly Dictionary<string, GameObject> _parts = new();

        public int Grade => _grade;

        private void Awake() {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                _parts.TryAdd(t.name, t.gameObject);
            SetGrade(_grade);
        }

        public void SetGrade(int grade) {
            _grade = Mathf.Clamp(grade, 0, 3);
            if (_parts.Count == 0)
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    _parts.TryAdd(t.name, t.gameObject);
            foreach (string n in FromL1) Set(n, _grade >= 1);
            foreach (string n in UpToL1) Set(n, _grade <= 1);
            foreach (string n in FromL2) Set(n, _grade >= 2);
            foreach (string n in OnlyL3) Set(n, _grade == 3);
        }

        private void Set(string name, bool on) {
            if (_parts.TryGetValue(name, out GameObject go))
                go.SetActive(on);
        }
    }
}
