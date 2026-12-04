using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Character test scene helper: spawns enemies on their spawn points, respawns defeated ones,
    /// R restarts the round, shows controls and hero health.</summary>
    public class ArcherCharacterTestDirector : MonoBehaviour
    {
        [System.Serializable]
        public class Spawn { public ArcherEnemy prefab; public Transform point; [HideInInspector] public ArcherEnemy live; }

        public ArcherHeroController hero;
        public Transform heroStart;
        public List<Spawn> spawns = new List<Spawn>();
        public float respawnDelay = 4f;
        public bool showHelp = true;

        void Start() { SpawnAll(); }

        void SpawnAll()
        {
            foreach (var s in spawns) SpawnOne(s);
        }

        void SpawnOne(Spawn s, Transform at = null)
        {
            if (!s.prefab || !s.point) return;
            if (!at) at = s.point;
            s.live = Instantiate(s.prefab, at.position, at.rotation);
            s.live.Defeated += e => StartCoroutine(Respawn(s));
        }

        IEnumerator Respawn(Spawn s)
        {
            yield return new WaitForSeconds(respawnDelay);
            // respawn on the spawn point farthest from the hero, so an enemy never pops in right next to the player
            Transform at = s.point;
            if (hero)
                foreach (var o in spawns)
                    if (o.point && (o.point.position - hero.transform.position).sqrMagnitude > (at.position - hero.transform.position).sqrMagnitude) at = o.point;
            if (!s.live || s.live.Dead) SpawnOne(s, at);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (Input.GetKeyDown(KeyCode.H)) showHelp = !showHelp;
        }

        public void Restart()
        {
            StopAllCoroutines();
            foreach (var s in spawns) if (s.live) Destroy(s.live.gameObject);
            if (hero && heroStart) hero.Revive(heroStart.position, heroStart.rotation);
            SpawnAll();
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            style.normal.textColor = Color.white;
            if (hero) GUI.Label(new Rect(16, 12, 400, 26), "HP " + hero.Health + " / " + hero.maxHealth + (hero.Dead ? "   — R: restart" : ""), style);
            if (!showHelp) return;
            style.fontSize = 13; style.fontStyle = FontStyle.Normal;
            GUI.Label(new Rect(16, Screen.height - 52, 620, 48), "WASD / arrows: run    Space / LMB: shoot (auto-fire when standing still)\nR: restart round    H: hide help", style);
        }
    }
}
