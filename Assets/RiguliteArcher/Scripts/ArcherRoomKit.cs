using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher {
    /// What ArcherDungeon builds rooms from: the Roguelite Archer Kit's module prefabs, its materials and enemies.
    /// The asset (Resources/ArcherRoomKit) is filled in by the editor (ArcherDungeonSetup), so that a built player has
    /// the references too; in the editor the dungeon also finds everything by path without it.
    public class ArcherRoomKit : ScriptableObject {
        public GameObject[] modules;      // P_RSG_Archer_<key>
        public Material[] materials;      // M_RSG_Archer_<group>_URP and their _Contact_ twins
        public PackEnemy gel, wisp;
        public PackEnemy bat;             // ours: P_RiguliteArcher_Bat (ArcherBatSetup builds it)
        public PackEnemy turret;          // ours: P_RiguliteArcher_Turret (ArcherPlantTurretSetup builds it)
        public PackEnemy beetle;          // ours: P_RiguliteArcher_Beetle (ArcherBeetleSetup builds it)
        public Mesh[] trapMeshes;         // SM_RiguliteTrap_<part> (ArcherTrapSetup fills these three)
        public Material trapMaterial;
        public Shader groundWithHoles;    // the ground under the rooms, cut open under the pits
        public GameObject archer;         // P_RiguliteArcher: the other player's archer in a game on two (ArcherNetGame)

        public Mesh TrapMesh(string part) {
            if (trapMeshes == null) return null;
            string name = "SM_RiguliteTrap_" + part;
            foreach (Mesh m in trapMeshes)
                if (m != null && m.name == name) return m;
            return null;
        }

        public GameObject Module(string key) {
            if (modules == null) return null;
            string name = "P_RSG_Archer_" + key;
            foreach (GameObject m in modules)
                if (m != null && m.name == name) return m;
            return null;
        }

        public Material Material(string name) {
            if (materials == null) return null;
            foreach (Material m in materials)
                if (m != null && m.name == name) return m;
            return null;
        }
    }
}
