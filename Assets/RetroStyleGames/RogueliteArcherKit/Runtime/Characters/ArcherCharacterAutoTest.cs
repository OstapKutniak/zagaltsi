using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RSG.Archer.Characters
{
    /// <summary>Automated smoke test for the character test scene. Does nothing unless the player is started with
    /// <c>-archerAutoTest &lt;outputFolder&gt;</c>: a bot then drives the hero, logs AI/combat events and captures
    /// screenshots, and quits after the time limit.</summary>
    public class ArcherCharacterAutoTest : MonoBehaviour
    {
        public float duration = 75f;
        string dir;
        StreamWriter log;
        readonly Dictionary<string, int> shots = new Dictionary<string, int>();
        float start, nextPeriodic;
        Vector3 strafe = Vector3.right;
        float nextStrafe;
        bool owns;

        void Awake()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-archerAutoTest");
            if (i < 0 || i + 1 >= args.Length) { enabled = false; return; }
            dir = args[i + 1];
            Directory.CreateDirectory(dir);
            log = new StreamWriter(Path.Combine(dir, "AutoTest_Log.txt"), false) { AutoFlush = true };
            Application.targetFrameRate = 60;
            owns = true;
            ArcherEnemy.Log = Event;
            ArcherHeroController.ExternalMove = BotMove;
            ArcherHeroController.ExternalShoot = () => false;   // rely on the hero's auto-fire while standing still
            start = Time.time;
            Event("START scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " gpu=" + SystemInfo.graphicsDeviceName);
        }

        void Start()
        {
            if (!enabled) return;
            var hero = ArcherHeroController.Active;
            if (hero) { hero.maxHealth = 999; hero.Revive(hero.transform.position, hero.transform.rotation); }
        }

        void Event(string e)
        {
            if (log == null) return;
            log.WriteLine((Time.time - start).ToString("F2") + " " + e);
            string key = e.Split(' ')[0];
            if (key == "BLINK") return;
            int n; shots.TryGetValue(key, out n);
            if (n < 2 && key != "START") { shots[key] = n + 1; StartCoroutine(Capture(key + "_" + (n + 1), key.EndsWith("WINDUP") ? 0.35f : 0.05f)); }
        }

        IEnumerator Capture(string name, float delay)
        {
            yield return new WaitForSeconds(delay);
            yield return new WaitForEndOfFrame();
            // raw RGB24 dump (no extra engine modules needed); converted to PNG by the test runner
            int w = Screen.width, h = Screen.height;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            File.WriteAllBytes(Path.Combine(dir, name + "_" + w + "x" + h + ".rgb"), tex.GetRawTextureData());
            Destroy(tex);
        }

        Vector3 BotMove()
        {
            var hero = ArcherHeroController.Active;
            if (!hero) return Vector3.zero;
            var e = ArcherEnemy.FindNearest(hero.transform.position, 40f, true);
            if (!e) return Vector3.zero;
            Vector3 to = e.transform.position - hero.transform.position; to.y = 0;
            float d = to.magnitude;
            if (Time.time > nextStrafe) { strafe = -strafe; nextStrafe = Time.time + 1.2f; }
            // approach until in range, stand still to auto-fire, sidestep briefly every few seconds
            if (d > 5f) return to.normalized;
            if (d < 1.4f) return (-to.normalized + Vector3.Cross(Vector3.up, to.normalized) * 0.5f).normalized;
            if (Mathf.Repeat(Time.time - start, 4f) < 0.5f) return Vector3.Cross(Vector3.up, to.normalized) * strafe.x;
            return Vector3.zero;
        }

        void OnDestroy()
        {
            if (!owns) return;
            ArcherEnemy.Log = null; ArcherHeroController.ExternalMove = null; ArcherHeroController.ExternalShoot = null;
        }

        void Update()
        {
            if (log == null) return;
            if (Time.time >= nextPeriodic)
            {
                nextPeriodic = Time.time + 12f;
                StartCoroutine(Capture("Periodic_" + Mathf.RoundToInt(Time.time - start).ToString("000"), 0f));
                var hero = ArcherHeroController.Active;
                int alive = 0; foreach (var en in ArcherEnemy.All) if (en && !en.Dead) alive++;
                Event("STATUS heroHP=" + (hero ? hero.Health : -1) + " aliveEnemies=" + alive + " fps=" + (1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)).ToString("F0"));
            }
            if (Time.time - start > duration)
            {
                Event("END");
                log.Close(); log = null;
                Application.Quit();
            }
        }
    }
}
