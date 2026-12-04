using UnityEditor;using UnityEngine;using System.IO;
[InitializeOnLoad] public static class ArcherTrapTaskDispatch {
static ArcherTrapTaskDispatch(){EditorApplication.delayCall+=Run;}
static void Run(){string path=Path.GetFullPath("../Context/Traps_Atlas/Foliage_Clearance_Dynamic/Fix_Report.json");if(File.Exists(path))return;try{RSG.Archer.Editor.ArcherFoliageClearanceFix.Run();}catch(System.Exception e){File.WriteAllText(Path.GetFullPath("../Context/Traps_Atlas/Foliage_Fix.error.txt"),e.ToString());Debug.LogException(e);}}
}

